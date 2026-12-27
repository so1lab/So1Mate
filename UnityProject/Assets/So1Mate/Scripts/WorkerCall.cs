using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
namespace Mori {
 internal static class WorkerCall {
  internal static string CorePath {
   get {
    var folder=Directory.GetParent(UnityEngine.Application.dataPath).FullName;
    var current=Path.Combine(folder,"So1MateCore.exe");
    var previous=Path.Combine(folder,"so1petCore.exe");
    if(!File.Exists(current)&&File.Exists(previous))return previous;
    var legacy=Path.Combine(folder,"MoriCore.exe");
    return File.Exists(current)||!File.Exists(legacy)?current:legacy;
   }
  }
  const string Prefix="@so1-progress ";
  // One exclusive lease per model process. Never queue behind a previous turn,
  // and never replay a request after a pipe write (the provider may have billed it).
  sealed class ModelPipe : IDisposable {
   readonly Process child;
   readonly string path,scope;
   readonly DateTime stamp;
   int stopped;
   internal bool busy;
   internal ModelPipe(string path,string scope,DateTime stamp,string startup=null){
    this.path=path;this.scope=scope;this.stamp=stamp;
    var info=new ProcessStartInfo(path,"--model-pipe"){UseShellExecute=false,CreateNoWindow=true,
     RedirectStandardInput=true,RedirectStandardOutput=true,StandardOutputEncoding=new UTF8Encoding(false,true)};
    // An older Core can ignore this startup hint. It contains no conversation,
    // credential, grant to run a tool, or command to send to a provider.
    info.EnvironmentVariables.Remove("SO1MATE_PIPE_HINT");
    if(!String.IsNullOrEmpty(startup)&&startup.Length<=8192)info.EnvironmentVariables["SO1MATE_PIPE_HINT"]=startup;
    child=Process.Start(info)
     ??throw new IOException("无法启动模型组件。");
   }
   internal bool Matches(string file,string profile,DateTime modified)=>
    path==file&&scope==profile&&stamp==modified&&Volatile.Read(ref stopped)==0&&!child.HasExited;
   internal void Stop(){
    if(Interlocked.Exchange(ref stopped,1)!=0)return;
    try{if(!child.HasExited)child.Kill();}
    catch(InvalidOperationException){}catch(System.ComponentModel.Win32Exception){}
   }
   internal void Accept(string id){
    var message=Encoding.ASCII.GetBytes("@so1-accepted "+id+"\n");
    var stream=child.StandardInput.BaseStream;
    stream.Write(message,0,message.Length);stream.Flush();
   }
   public void Dispose(){
    Stop();
    try{child.StandardInput.Close();}catch(IOException){}
    try{child.StandardOutput.Close();}catch(IOException){}
    child.Dispose();
   }
   internal string Exchange(string turn,string payload,int timeout,CancellationToken cancellation,Action<string> progress){
    using var deadline=CancellationTokenSource.CreateLinkedTokenSource(cancellation);
    deadline.CancelAfter(timeout);
    using var abort=deadline.Token.Register(Stop);
    var input=child.StandardInput.BaseStream;
    var bytes=Encoding.UTF8.GetBytes(payload+"\n");
    input.Write(bytes,0,bytes.Length);input.Flush();
    string final="@so1-final "+turn+" ";
    int count=0;
    while(true){
     var line=child.StandardOutput.ReadLine();
     cancellation.ThrowIfCancellationRequested();
     if(deadline.IsCancellationRequested)throw new IOException("模型组件执行超时。");
     if(Volatile.Read(ref stopped)!=0)throw new IOException("模型组件已关闭。");
     if(line==null)throw new EndOfStreamException();
     if(line.StartsWith(Prefix,StringComparison.Ordinal)&&line.Length<=1536&&++count<=192){
      progress?.Invoke(line.Substring(Prefix.Length));continue;
     }
     if(!line.StartsWith(final,StringComparison.Ordinal)||line.Length<=final.Length||line[final.Length]!='{'||line[line.Length-1]!='}')
      throw new InvalidDataException("模型组件返回了不匹配的轮次。");
     return line.Substring(final.Length);
    }
   }
  }
  static readonly object pipeGate=new object();
  static ModelPipe currentPipe;
  static bool quitting;
  static void RetirePipe(){
   var old=currentPipe;currentPipe=null;
   if(old==null)return;
   if(old.busy)old.Stop();else old.Dispose();
  }
  internal static void DisposeModelPipe(){
   lock(pipeGate){quitting=true;RetirePipe();}
  }
  static int generation;
  internal static bool NeedsPipe=>!quitting&&Volatile.Read(ref currentPipe)==null;
  internal static void ResetConversationRuntime(){
   lock(pipeGate){generation++;RetirePipe();}
  }
  internal static void PrepareConversation(string executable,string scope,string startup){
   int ticket=Volatile.Read(ref generation);
   _=Task.Run(()=>{
    lock(pipeGate){
     if(quitting||ticket!=generation||currentPipe!=null)return;
     try{currentPipe=new ModelPipe(executable,scope,File.GetLastWriteTimeUtc(executable),startup);}
     catch(Exception){currentPipe=null;}
    }
   });
  }
  internal static void AcceptConversation(string id,string delivered){
   if(string.IsNullOrEmpty(id)||id.Length>120||id.IndexOfAny(new[]{'\r','\n',' '})>=0)return;
   lock(pipeGate){
    if(quitting||currentPipe==null||currentPipe.busy)return;
    try{
     // A new Core requests a receipt for the text actually shown in this
     // conversation. Older cores continue receiving just the bare turn ID.
     if(id.EndsWith("~D",StringComparison.Ordinal)){
      using(var hash=System.Security.Cryptography.SHA256.Create())
       id+=":"+Convert.ToBase64String(hash.ComputeHash(Encoding.UTF8.GetBytes(delivered??"")));
     }
     currentPipe.Accept(id);
    }
    catch(Exception){RetirePipe();}
   }
  }
  // Prime only the local executable. Never send a request or displace
  // an existing pipe. RunModel still checks scope and the binary timestamp.
  internal static void PrimeModelPipe(string executable,string scope){
   lock(pipeGate){
    if(quitting||currentPipe!=null)return;
    try{currentPipe=new ModelPipe(executable,scope,File.GetLastWriteTimeUtc(executable));}
    catch(Exception){currentPipe=null;} // actual launch errors belong to a real turn
   }
  }
  internal static string RunModel(string executable,string mode,string payload,int timeout,CancellationToken cancellation,
    Action<string> progress,string scope,string turn){
   cancellation.ThrowIfCancellationRequested();
   var stamp=File.GetLastWriteTimeUtc(executable);
   ModelPipe pipe=null;
   lock(pipeGate){
    cancellation.ThrowIfCancellationRequested();
    if(quitting)throw new OperationCanceledException();
    // A concurrent single-shot persona preview must not kill the foreground reply.
    if(currentPipe!=null&&(turn!=null||!currentPipe.busy)&&!currentPipe.Matches(executable,scope,stamp))RetirePipe();
    if(turn!=null&&mode=="--model"&&currentPipe?.busy!=true){
     pipe=currentPipe??=new ModelPipe(executable,scope,stamp);
     pipe.busy=true;
    }
   }
   if(pipe==null)return Run(executable,mode,payload,timeout,cancellation,progress);
   bool complete=false;
   try{
    var response=pipe.Exchange(turn,payload,timeout,cancellation,progress);
    cancellation.ThrowIfCancellationRequested();
    complete=true;return response;
   }finally{
    lock(pipeGate){
     pipe.busy=false;
     if(currentPipe!=pipe)pipe.Dispose();
     else if(!complete)RetirePipe();
    }
   }
  }
  static async Task<string> ReadFrames(StreamReader reader,Action<string> progress){
   var reply=new StringBuilder();
   int count=0;
   string line;
   while((line=await reader.ReadLineAsync().ConfigureAwait(false))!=null){
    if(line.StartsWith(Prefix,StringComparison.Ordinal)){
     if(line.Length<=1536&&count++<192)progress(line.Substring(Prefix.Length));
    }else reply.AppendLine(line);
   }
   return reply.ToString();
  }
  internal static string Run(string executable,string mode,string payload,int timeout,CancellationToken cancellation=default,Action<string> progress=null){
   cancellation.ThrowIfCancellationRequested();
   using var proc=new Process{StartInfo=new ProcessStartInfo(executable,mode){UseShellExecute=false,CreateNoWindow=true,
    RedirectStandardInput=true,RedirectStandardOutput=true,StandardOutputEncoding=new UTF8Encoding(false)}};
   if(!File.Exists(executable))throw new IOException("找不到执行组件："+Path.GetFileName(executable));
   proc.Start();
   void Stop(){try{if(!proc.HasExited)proc.Kill();}catch(InvalidOperationException){}}
   using var registration=cancellation.Register(Stop);
   try{
    var output=progress==null?proc.StandardOutput.ReadToEndAsync():ReadFrames(proc.StandardOutput,progress);
    var input=Encoding.UTF8.GetBytes(payload+"\n");
    var write=proc.StandardInput.BaseStream.WriteAsync(input,0,input.Length);
    if(!write.Wait(timeout))throw new IOException("组件接收请求超时。");
    proc.StandardInput.Close();
    if(!proc.WaitForExit(timeout))throw new IOException("组件执行超时。");
    cancellation.ThrowIfCancellationRequested();
    if(proc.ExitCode!=0)throw new IOException("组件未完成请求："+Path.GetFileName(executable));
    // Process exit does not guarantee EOF if another process inherited the
    // output handle. Never stall the Unity thread waiting for that handle.
    if(!output.IsCompleted&&!output.Wait(Math.Min(timeout,1000)))throw new IOException("组件输出未能按时关闭。");
    return output.GetAwaiter().GetResult();
   }finally{Stop();}
  }
 }
}
