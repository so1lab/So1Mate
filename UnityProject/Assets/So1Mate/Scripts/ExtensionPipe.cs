using System;
using System.Collections.Concurrent;
using System.ComponentModel;
using System.IO;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32.SafeHandles;

namespace Mori {
 internal sealed class ExtensionPipe : IDisposable {
  internal sealed class Request {
   public string Json;
   public readonly DateTime Deadline=DateTime.UtcNow.AddSeconds(2);
   public readonly TaskCompletionSource<string> Result=new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
  }

  const int Limit=16*1024,Workers=3;
  static readonly Encoding Utf8=new UTF8Encoding(false,true);
  public readonly string Name;
  readonly string sid;
  readonly CancellationTokenSource stop=new CancellationTokenSource();
  readonly ConcurrentDictionary<int,NamedPipeServerStream> listeners=new ConcurrentDictionary<int,NamedPipeServerStream>();
  readonly ConcurrentQueue<Request> requests=new ConcurrentQueue<Request>();
  volatile string status="正在启动本机接口…";
  public string Status=>status;
  int queued;

  public ExtensionPipe(string profile) {
   sid=CurrentUserSid();
   using var sha=SHA256.Create();
   Name="MoriPet.Extensions.v1."+BitConverter.ToString(sha.ComputeHash(Utf8.GetBytes(sid+"|"+profile.ToUpperInvariant())),0,10).Replace("-","");
   for(int i=0;i<Workers;i++){int worker=i;_ = Task.Run(()=>Serve(worker));}
  }

  async Task Serve(int worker){
   var cancellation=stop.Token;
   while(!cancellation.IsCancellationRequested){
    NamedPipeServerStream pipe=null;
    try {
     pipe=CreateListener();
     listeners[worker]=pipe;
     cancellation.ThrowIfCancellationRequested();
     status="本机 API v1 · 可配对";
     await pipe.WaitForConnectionAsync(cancellation).ConfigureAwait(false);
     using var requestLimit=CancellationTokenSource.CreateLinkedTokenSource(cancellation);
     requestLimit.CancelAfter(3700);
     using var interrupt=requestLimit.Token.Register(()=>pipe.Dispose());
     string line=await ReadLine(pipe,requestLimit.Token).ConfigureAwait(false);
     if(line==null)continue;
     if(Interlocked.Increment(ref queued)>12){
      Interlocked.Decrement(ref queued);
      continue;
     }
     var request=new Request{Json=line};requests.Enqueue(request);
     if(await Task.WhenAny(request.Result.Task,Task.Delay(2300,cancellation)).ConfigureAwait(false)!=request.Result.Task)continue;
     string answer=await request.Result.Task.ConfigureAwait(false);
     if(answer==null)continue;
     var bytes=Utf8.GetBytes(answer+"\n");
     await pipe.WriteAsync(bytes,0,bytes.Length,requestLimit.Token).ConfigureAwait(false);
    } catch(Exception error) when(error is IOException or ObjectDisposedException or OperationCanceledException or DecoderFallbackException) {}
      catch(Exception error) when(error is Win32Exception or NotSupportedException or UnauthorizedAccessException or InvalidOperationException or ArgumentException) {
       status="本机接口无法启动（"+error.GetType().Name+"）";return;
      }
    finally {listeners.TryRemove(worker,out _);pipe?.Dispose();}
   }
  }

  public bool Take(out Request request) {
   if(!requests.TryDequeue(out request))return false;
   Interlocked.Decrement(ref queued);return true;
  }

  static async Task<string> ReadLine(Stream pipe,CancellationToken token) {
   var bytes=new byte[Limit];
   int used=0;
   while(used<bytes.Length){
    int count=await pipe.ReadAsync(bytes,used,Math.Min(1024,bytes.Length-used),token).ConfigureAwait(false);
    if(count==0)return null;
    int newline=Array.IndexOf(bytes,(byte)'\n',used,count);
    if(newline>=0)return Utf8.GetString(bytes,0,newline).TrimEnd('\r');
    used+=count;
   }
   return null;
  }

  NamedPipeServerStream CreateListener(){
   if(!ConvertStringSecurityDescriptorToSecurityDescriptor("D:P(A;;GA;;;"+sid+")",1,out var descriptor,IntPtr.Zero))
    throw new Win32Exception(Marshal.GetLastWin32Error());
   try {
    var security=new SecurityAttributes{size=Marshal.SizeOf<SecurityAttributes>(),descriptor=descriptor};
    const uint duplexOverlapped=0x40000003, localByteMode=8; // PIPE_REJECT_REMOTE_CLIENTS
    var handle=CreateNamedPipe(@"\\.\pipe\"+Name,duplexOverlapped,localByteMode,Workers,Limit,Limit,0,ref security);
    if(handle.IsInvalid){int error=Marshal.GetLastWin32Error();handle.Dispose();throw new Win32Exception(error);}
    try{return new NamedPipeServerStream(PipeDirection.InOut,true,false,handle);}
    catch {handle.Dispose();throw;}
   } finally {LocalFree(descriptor);}
  }

  static string CurrentUserSid(){
   if(!OpenProcessToken(GetCurrentProcess(),8,out var token))throw new Win32Exception(Marshal.GetLastWin32Error());
   try {
    GetTokenInformation(token,1,IntPtr.Zero,0,out int size);
    if(size<=0)throw new Win32Exception(Marshal.GetLastWin32Error());
    var buffer=Marshal.AllocHGlobal(size);
    try {
     if(!GetTokenInformation(token,1,buffer,size,out _)||!ConvertSidToStringSid(Marshal.ReadIntPtr(buffer),out var sidText))
      throw new Win32Exception(Marshal.GetLastWin32Error());
     try{return Marshal.PtrToStringUni(sidText);}
     finally{LocalFree(sidText);}
    } finally {Marshal.FreeHGlobal(buffer);}
   } finally {CloseHandle(token);}
  }

  public void Dispose(){
   stop.Cancel();
   foreach(var pipe in listeners.Values)pipe.Dispose();
  }

  [StructLayout(LayoutKind.Sequential)]
  struct SecurityAttributes {public int size;public IntPtr descriptor;public int inherit;}
  [DllImport("advapi32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
  static extern bool ConvertStringSecurityDescriptorToSecurityDescriptor(string sddl,uint revision,out IntPtr descriptor,IntPtr size);
  [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
  static extern SafePipeHandle CreateNamedPipe(string name,uint openMode,uint pipeMode,uint maxInstances,uint output,uint input,uint timeout,ref SecurityAttributes security);
  [DllImport("kernel32.dll")] static extern IntPtr LocalFree(IntPtr memory);
  [DllImport("kernel32.dll")] static extern IntPtr GetCurrentProcess();
  [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr handle);
  [DllImport("advapi32.dll",SetLastError=true)] static extern bool OpenProcessToken(IntPtr process,uint access,out IntPtr token);
  [DllImport("advapi32.dll",SetLastError=true)] static extern bool GetTokenInformation(IntPtr token,int type,IntPtr data,int size,out int returned);
  [DllImport("advapi32.dll",CharSet=CharSet.Unicode,SetLastError=true)] static extern bool ConvertSidToStringSid(IntPtr sid,out IntPtr text);
 }
}
