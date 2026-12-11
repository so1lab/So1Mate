using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using UnityEngine;
namespace Mori {
 internal sealed class CoreClient : IDisposable {
  internal sealed class Item {
   public CoreEvent request;
   public CoreDecision reply;
   public Action<CoreDecision> finish;
  }
  readonly BlockingCollection<Item> outgoing=new BlockingCollection<Item>(64);
  readonly ConcurrentQueue<Item> incoming=new ConcurrentQueue<Item>();
  readonly string path;
  volatile bool stopping;
  public volatile bool Ready,SelfManagedChat,MemoryImport,CompanionPlanning;
  public CoreClient(string path){this.path=path;new Thread(Run){IsBackground=true,Name="Mori core transport"}.Start();}
  public void Send(CoreEvent e,Action<CoreDecision> finish=null){
   if(!outgoing.TryAdd(new Item{request=e,finish=finish}))finish?.Invoke(null);
  }
  public void Pump(){while(incoming.TryDequeue(out var item))item.finish?.Invoke(item.reply);}
  void Run(){
   Process child=null;
   DateTime retry=DateTime.MinValue;
   try{
    foreach(var item in outgoing.GetConsumingEnumerable()){
     if(stopping)break;
     try{
      if(child==null&&DateTime.UtcNow>=retry){
       var start=new ProcessStartInfo(path){UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,RedirectStandardOutput=true,StandardOutputEncoding=new UTF8Encoding(false)};
       child=Process.Start(start);
       var hello=new CoreEvent{id=Guid.NewGuid().ToString("N"),kind="hello",persona=item.request.persona};
       var caps=Exchange(child,hello);
       if(caps.kind!="ready")throw new IOException("Core handshake failed");
       SelfManagedChat=caps.selfManagedChat;CompanionPlanning=caps.companionPlanning;MemoryImport=caps.memoryImport;Ready=true;
      }
      if(child!=null)item.reply=Exchange(child,item.request);
     }catch(Exception){Ready=false;CompanionPlanning=false;MemoryImport=false;SelfManagedChat=false;Close(child);child=null;retry=DateTime.UtcNow.AddSeconds(2);}
     if(item.finish!=null)incoming.Enqueue(item);
    }
   }finally{Close(child);}
  }
  CoreDecision Exchange(Process child,CoreEvent request){
   var bytes=Encoding.UTF8.GetBytes(JsonUtility.ToJson(request)+"\n");
   var input=child.StandardInput.BaseStream;
   var write=input.WriteAsync(bytes,0,bytes.Length);
   if(!write.Wait(1500))throw new TimeoutException();
   input.Flush();
   var read=child.StandardOutput.ReadLineAsync();
   if(!read.Wait(1800)||read.Result==null)throw new IOException("Core timeout or exit");
   var reply=JsonUtility.FromJson<CoreDecision>(read.Result);
   if(reply==null||reply.version!=1||reply.id!=request.id||reply.kind=="error")throw new IOException("Invalid core reply");
   return reply;
  }
  static void Close(Process child){
   if(child==null)return;
   try{child.StandardInput.Close();if(!child.WaitForExit(150))child.Kill();}catch(InvalidOperationException){}catch(IOException){}
   finally{child.Dispose();}
  }
  public void Dispose(){stopping=true;outgoing.CompleteAdding();}
 }
}
