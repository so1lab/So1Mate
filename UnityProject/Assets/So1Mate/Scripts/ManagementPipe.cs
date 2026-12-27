using System;
using System.Collections.Concurrent;
using System.IO;
using System.IO.Pipes;
using System.Threading;

namespace Mori {
 internal sealed class ManagementPipe : IDisposable {
  internal sealed class Message {
   public string Request,Response;
   public Action Delivered;
   public readonly DateTime Deadline=DateTime.UtcNow.AddMilliseconds(2400);
   public readonly ManualResetEventSlim Ready=new ManualResetEventSlim();
  }
  public readonly string Name="MoriPet-"+Guid.NewGuid().ToString("N");
  public readonly ConcurrentQueue<Message> Requests=new ConcurrentQueue<Message>();
  public readonly ConcurrentQueue<Action> Deliveries=new ConcurrentQueue<Action>();
  readonly Thread worker;
  volatile bool closed;

  public ManagementPipe() {
   worker=new Thread(Serve){IsBackground=true,Name="Mori management"};
   worker.Start();
  }

  void Serve() {
   while(!closed) {
    try {
     using var server=new NamedPipeServerStream(Name,PipeDirection.InOut,1,PipeTransmissionMode.Byte,PipeOptions.None);
     if(closed)return;
     server.WaitForConnection();
     if(closed)return;
     using var reader=new BinaryReader(server);
     using var writer=new BinaryWriter(server);
     int length=reader.ReadInt32();
     if(length<1)continue;
     using var request=new MemoryStream();
     var buffer=new byte[Math.Min(length,16384)];
     while(request.Length<length) {
      int read=reader.Read(buffer,0,Math.Min(buffer.Length,length-(int)request.Length));
      if(read==0)break;
      request.Write(buffer,0,read);
     }
     if(request.Length!=length)continue;
     var message=new Message{Request=System.Text.Encoding.UTF8.GetString(request.GetBuffer(),0,length)};
     Requests.Enqueue(message);
     if(!message.Ready.Wait(2500))continue;
     writer.Write(message.Response??"{}");writer.Flush();
     if(message.Delivered!=null)Deliveries.Enqueue(message.Delivered);
    } catch(IOException) {} catch(ObjectDisposedException) {}
   }
  }

  public void Dispose() {
   if(closed)return;
   closed=true;
   // The server owns its handle. Wake its blocking accept rather than closing that handle from Unity's main thread.
   try {
    using var wake=new NamedPipeClientStream(".",Name,PipeDirection.InOut);
    wake.Connect(120);
   } catch(IOException) {} catch(TimeoutException) {}
   worker.Join(250);
  }
 }
}
