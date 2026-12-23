// This helper has no access to the chat pipe, model keys or conversation history.
// stdin: START / STOP (EOF cancels). stdout: listening, level, draft and one final result.
using System;
using System.Collections.Concurrent;
using System.IO;
using System.Text;
using System.Threading;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;
using SherpaOnnx;

internal static class VoiceWorker {
 const int Hz=16000, Block=1024;
 static readonly BlockingCollection<float[]> samples=new BlockingCollection<float[]>(750);
 static volatile bool stop,deviceLost;
 static void Emit(string message){Console.WriteLine(message);Console.Out.Flush();}
 static void Text(string type,string value){
  string clean=value.Trim().Replace("， ","，").Replace("。 ","。").Replace("？ ","？").Replace("！ ","！");
  Emit(type+" "+Convert.ToBase64String(Encoding.UTF8.GetBytes(clean)));
 }
 static string Env(string name){return Environment.GetEnvironmentVariable("SO1MATE_VOICE_"+name)??"";}
 static int Main(string[] args){
  if(args.Length==1&&args[0]=="--cuda-stream"&&Env("BACKEND")=="gpu")return CudaChild();
  if(args.Length>1||Console.ReadLine()!="START")return 2;
  Directory.SetCurrentDirectory(AppDomain.CurrentDomain.BaseDirectory);
  var input=new Thread(delegate(){
   try{
    for(;;){
     string cmd=Console.ReadLine();
     if(cmd==null||cmd=="CANCEL")Environment.Exit(2);
     if(cmd=="STOP")stop=true;
    }
   }catch(IOException){Environment.Exit(2);}
  }){IsBackground=true};
  input.Start();
  try{
   if(args.Length==1){
    using(var file=new WaveFileReader(args[0])){
     ISampleProvider audio=file.ToSampleProvider();
     if(audio.WaveFormat.Channels==2)audio=new StereoToMonoSampleProvider(audio);
     if(audio.WaveFormat.SampleRate!=Hz)audio=new WdlResamplingSampleProvider(audio,Hz);
     Emit("READY");
     for(int i=0;i<Hz*45;i+=Block){
      float[] block=new float[Block];
      if(audio.Read(block,0,Block)==0)break;
      samples.Add(block);
     }
     samples.CompleteAdding();
     Run(null);
    }
   }else{
    int device;
    if(!int.TryParse(Env("DEVICE"),out device))device=-1;
    bool meter=Env("METER")=="1";
    using(var mic=new WaveInEvent{DeviceNumber=device,WaveFormat=new WaveFormat(Hz,16,1),BufferMilliseconds=64,NumberOfBuffers=5}){
     mic.DataAvailable+=(s,e)=>{
      if(stop)return;
      var audio=new float[e.BytesRecorded/2];
      for(int i=0;i<audio.Length;i++)audio[i]=(short)(e.Buffer[2*i]|e.Buffer[2*i+1]<<8)/32768f;
      if(meter){Level(audio);return;}
      if(!samples.TryAdd(audio)){deviceLost=true;stop=true;}
     };
     mic.RecordingStopped+=(s,e)=>{if(!stop){deviceLost=true;stop=true;}};
     mic.StartRecording();Emit("READY");
     if(meter){for(int i=0;i<50&&!stop;i++)Thread.Sleep(100);stop=true;mic.StopRecording();return 0;}
     try{Run(mic);}finally{stop=true;}
    }
   }
   return 0;
  }catch(NAudio.MmException){Emit("MIC");return 3;}
   catch(Exception e){Emit("ERROR "+e.GetType().Name);return 4;}
 }
 static void Level(float[] audio){
  float peak=0;
  foreach(float x in audio)peak=Math.Max(peak,Math.Abs(x));
  Emit("LEVEL "+Math.Min(100,(int)(Math.Sqrt(peak)*100)));
 }
 // The microphone and silence detector always stay here. A failed native CUDA
 // provider must not terminate the process that owns the recording.
 sealed class LocalDecoder : IDisposable {
  readonly OnlineRecognizer model;
  readonly OnlineStream stream;
  internal LocalDecoder(bool cuda){
   var cfg=ModelConfig();
   cfg.ModelConfig.Provider=cuda?"cuda":"cpu";
   model=new OnlineRecognizer(cfg);
   try{stream=model.CreateStream();}catch{model.Dispose();throw;}
  }
  internal string Decode(float[] block,bool final){
   stream.AcceptWaveform(Hz,block);
   if(final)stream.InputFinished();
   while(model.IsReady(stream))model.Decode(stream);
   return model.GetResult(stream).Text??"";
  }
  public void Dispose(){stream.Dispose();model.Dispose();}
 }

 [System.Runtime.InteropServices.DllImport("kernel32.dll",CharSet=System.Runtime.InteropServices.CharSet.Unicode)]
 static extern IntPtr GetModuleHandle(string name);
 [System.Runtime.InteropServices.DllImport("nvcuda.dll")]
 static extern int cuDevicePrimaryCtxGetState(int device,out uint flags,out int active);
 static bool CudaActive(){
  uint flags;int active;
  return GetModuleHandle("onnxruntime_providers_cuda.dll")!=IntPtr.Zero&&
   cuDevicePrimaryCtxGetState(0,out flags,out active)==0&&active!=0;
 }
 static int CudaChild(){
  try{
   using(var reader=new BinaryReader(Console.OpenStandardInput()))
   using(var decoder=new LocalDecoder(true)){
    if(!CudaActive())return 5;
    Emit("CUDA");
    for(;;){
     // .NET Framework can prefix redirected stdin with a UTF-8 BOM.
     int first=reader.ReadByte();
     if(first==0xef&&reader.ReadUInt16()==0xbfbb)first=reader.ReadByte();
     int n=first|(reader.ReadByte()<<8)|(reader.ReadUInt16()<<16);
     if(n<=0||n>11200)return 2;
     var bytes=reader.ReadBytes(n*4);
     if(bytes.Length!=n*4)return 2;
     var data=new float[n];
     Buffer.BlockCopy(bytes,0,data,0,bytes.Length);
     bool final=reader.ReadBoolean();
     var result=decoder.Decode(data,final)??"";
     Text("RESULT",result);
     if(final)return 0;
    }
   }
  }catch(Exception){return 5;}
 }

 sealed class Decoder : IDisposable {
  System.Diagnostics.Process child;
  BinaryWriter writer;
  LocalDecoder cpu;
  readonly System.Collections.Generic.List<float[]> pending=new System.Collections.Generic.List<float[]>();
  internal Decoder(){
   bool requested=Env("BACKEND")=="gpu";
   if(requested){
    try{
     var folder=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"Cuda");
     string exe=Path.Combine(folder,"So1MateVoice.exe");
     if(!File.Exists(exe)||!File.Exists(Path.Combine(folder,"onnxruntime_providers_cuda.dll")))
      throw new FileNotFoundException();
     var proc=new System.Diagnostics.ProcessStartInfo(exe,"--cuda-stream"){
      UseShellExecute=false,CreateNoWindow=true,WorkingDirectory=folder,
      RedirectStandardInput=true,RedirectStandardOutput=true,RedirectStandardError=true
     };
     // Reuse an installed Qwen CUDA runtime without copying torch or model weights.
     string qwen=Environment.GetEnvironmentVariable("SO1MATE_QWEN_ROOT");
     if(string.IsNullOrWhiteSpace(qwen)){
      qwen=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"Qwen");
      var app=new DirectoryInfo(folder).Parent.Parent;
      if(!Directory.Exists(qwen)&&app.Parent!=null&&app.Parent.Parent!=null&&app.Parent.Parent.Name=="History")
       qwen=Path.Combine(app.Parent.Parent.Parent.FullName,"Work","QwenVoice");
     }
     string libs=Path.Combine(qwen,@"env\Lib\site-packages\torch\lib");
     if(Path.IsPathRooted(libs)&&File.Exists(Path.Combine(libs,"cudnn64_9.dll")))
      proc.EnvironmentVariables["PATH"]=libs+";"+proc.EnvironmentVariables["PATH"];
     child=System.Diagnostics.Process.Start(proc);
     child.BeginErrorReadLine();
     writer=new BinaryWriter(child.StandardInput.BaseStream);
     if(Read(10000)!="CUDA")throw new IOException();
     Emit("BACKEND CUDA");
     return;
    }catch(Exception){CloseChild();}
   }
   UseCpu(requested);
  }
  void UseCpu(bool fallback){
   Emit(fallback?"BACKEND FALLBACK":"BACKEND CPU");
   cpu=new LocalDecoder(false);
  }
  string Read(int timeout){
   var t=child.StandardOutput.ReadLineAsync();
   if(!t.Wait(timeout)||t.Result==null)throw new IOException();
   return t.Result;
  }
  internal string Decode(float[] block,bool final){
   if(cpu!=null)return cpu.Decode(block,final);
   pending.Add(block);
   try{
    var bytes=new byte[block.Length*4];
    Buffer.BlockCopy(block,0,bytes,0,bytes.Length);
    writer.Write(block.Length);writer.Write(bytes);writer.Write(final);writer.Flush();
    var result=Read(3500);
    if(!result.StartsWith("RESULT ",StringComparison.Ordinal))throw new IOException();
    return Encoding.UTF8.GetString(Convert.FromBase64String(result.Substring(7)));
   }catch(Exception){
    CloseChild();
    UseCpu(true);
    string result="";
    for(int i=0;i<pending.Count;i++)result=cpu.Decode(pending[i],final&&i==pending.Count-1);
    pending.Clear();
    return result;
   }
  }
  void CloseChild(){
   if(child==null)return;
   try{if(!child.HasExited)child.Kill();}catch(Exception){}
   child.Dispose();child=null;
  }
  public void Dispose(){CloseChild();if(cpu!=null)cpu.Dispose();pending.Clear();}
 }
 static OnlineRecognizerConfig ModelConfig(){
  var cfg=Activator.CreateInstance<OnlineRecognizerConfig>();
  string root=Env("MODEL");
  if(Env("ENGINE")=="ctc"){
   cfg.ModelConfig.Zipformer2Ctc.Model=Path.Combine(root,"model.int8.onnx");
  }else{
   cfg.ModelConfig.Transducer.Encoder=Path.Combine(root,"encoder.int8.onnx");
   cfg.ModelConfig.Transducer.Decoder=Path.Combine(root,"decoder.onnx");
   cfg.ModelConfig.Transducer.Joiner=Path.Combine(root,"joiner.int8.onnx");
  }
  cfg.ModelConfig.Tokens=Path.Combine(root,"tokens.txt");cfg.ModelConfig.NumThreads=3;
  return cfg;
 }
 static void Run(WaveInEvent mic){
  var v=Activator.CreateInstance<VadModelConfig>();
  v.SileroVad.Model="silero_vad.onnx";v.SileroVad.Threshold=0.38f;
  v.SileroVad.MinSpeechDuration=0.12f;v.SileroVad.MinSilenceDuration=0.34f;
  v.SileroVad.MaxSpeechDuration=46;v.NumThreads=1;v.SampleRate=Hz;
  using(var vad=new VoiceActivityDetector(v,48))
  using(var decoder=new Decoder()){
   int total=0,lastSpeech=0;
   string draft="";
   bool limit=false;
   while(!samples.IsCompleted){
    float[] audio;
    if(!samples.TryTake(out audio,100)){if(stop)break;continue;}
    total+=audio.Length;
    vad.AcceptWaveform(audio);
    if(vad.IsSpeechDetected())lastSpeech=total;
    while(!vad.IsEmpty()){lastSpeech=total;vad.Pop();}
    if(mic!=null)Level(audio);
    string next=decoder.Decode(audio,false);
    if(next!=draft&&lastSpeech>0){draft=next;Text("DRAFT",draft);}
    // Bound sessions using actual audio duration, independent of the rate of text updates.
    if(total>=Hz*45){limit=true;break;}
    if(Env("HOLD")!="1"&&(lastSpeech>0?total-lastSpeech>=Hz*2:total>=Hz*9))break;
    if(stop&&samples.Count==0)break;
   }
   stop=true;
   if(mic!=null)mic.StopRecording();
   if(deviceLost){Emit("MIC");return;}
   vad.Flush();
   if(lastSpeech==0&&vad.IsEmpty()){Emit("SILENT");return;}
   Text(limit?"LIMIT":"FINAL",decoder.Decode(new float[11200],true));
  }
 }
}