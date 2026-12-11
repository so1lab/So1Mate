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
  internal static string Run(string executable,string mode,string payload,int timeout,CancellationToken cancellation=default){
   cancellation.ThrowIfCancellationRequested();
   using var proc=new Process{StartInfo=new ProcessStartInfo(executable,mode){UseShellExecute=false,CreateNoWindow=true,
    RedirectStandardInput=true,RedirectStandardOutput=true,StandardOutputEncoding=new UTF8Encoding(false)}};
   if(!File.Exists(executable))throw new IOException("找不到执行组件："+Path.GetFileName(executable));
   proc.Start();
   void Stop(){try{if(!proc.HasExited)proc.Kill();}catch(InvalidOperationException){}}
   using var registration=cancellation.Register(Stop);
   try{
    var output=proc.StandardOutput.ReadToEndAsync();
    var input=Encoding.UTF8.GetBytes(payload+"\n");
    var write=proc.StandardInput.BaseStream.WriteAsync(input,0,input.Length);
    if(!write.Wait(timeout))throw new IOException("组件接收请求超时。");
    proc.StandardInput.Close();
    if(!proc.WaitForExit(timeout))throw new IOException("组件执行超时。");
    cancellation.ThrowIfCancellationRequested();
    if(proc.ExitCode!=0)throw new IOException("组件未完成请求："+Path.GetFileName(executable));
    return output.GetAwaiter().GetResult();
   }finally{Stop();}
  }
 }
}
