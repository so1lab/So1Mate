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
 static void Run(WaveInEvent mic){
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
  var v=Activator.CreateInstance<VadModelConfig>();
  v.SileroVad.Model="silero_vad.onnx";v.SileroVad.Threshold=0.38f;
  v.SileroVad.MinSpeechDuration=0.12f;v.SileroVad.MinSilenceDuration=0.34f;
  v.SileroVad.MaxSpeechDuration=46;v.NumThreads=1;v.SampleRate=Hz;
  using(var vad=new VoiceActivityDetector(v,48))
  using(var model=new OnlineRecognizer(cfg))
  using(var stream=model.CreateStream()){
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
    stream.AcceptWaveform(Hz,audio);
    while(model.IsReady(stream)){
     model.Decode(stream);
     string next=model.GetResult(stream).Text;
     if(next!=draft&&lastSpeech>0){draft=next;Text("DRAFT",draft);}
    }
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
   stream.AcceptWaveform(Hz,new float[11200]);stream.InputFinished();
   while(model.IsReady(stream))model.Decode(stream);
   Text(limit?"LIMIT":"FINAL",model.GetResult(stream).Text);
  }
 }
}