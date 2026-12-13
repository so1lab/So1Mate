using System;
using System.IO;
using System.Diagnostics;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;

internal sealed class VoiceModel {
 internal readonly string Id,Name,Archive,Hash,Size;
 internal readonly long Bytes;
 internal readonly string[] Files;
 internal string Folder {get{return Path.Combine(VoiceOptions.Models,Archive);}}
 internal string Url {get{return "https://github.com/k2-fsa/sherpa-onnx/releases/download/asr-models/"+Archive+".tar.bz2";}}
 VoiceModel(string id,string name,string archive,string hash,long bytes,string size,params string[] files){
  Id=id;Name=name;Archive=archive;Hash=hash;Bytes=bytes;Size=size;Files=files;
 }
 internal static readonly VoiceModel[] All={
  new VoiceModel("xasr","X-ASR","sherpa-onnx-x-asr-160ms-streaming-zipformer-transducer-zh-en-punct-int8-2026-06-05",
   "8A6FCA056E1A342546EDD78BE4D50274E2C01898E7B8AE8FC336F6410319C399",133898007,"128 MB",
   "encoder.int8.onnx|155278641|68633DCED8B8891BE5B9309496CD939BBEBA9188F1C1774957196F11A491AA25",
   "decoder.onnx|11309084|A1CBC9EAC2D5E3FB6617A218C67AD6DAAA7F4E0FD225F08B2C22AB0413C8C257",
   "joiner.int8.onnx|2581422|AEDB7FA697B2AB43F20499826FFF7C997EEA7D67DB77BE97769AEEEB726E63B3",
   "tokens.txt|58806|B818A60878B9AAE978CBB8AD594ACBD403D76D1AF2E31EF4197C84E2DBDBA27C"),
  new VoiceModel("ctc","Zipformer 轻量版","sherpa-onnx-streaming-zipformer-small-ctc-zh-int8-2025-04-01",
   "B3B309F7CE4A737195FCC6963EA19B0653A7D3401580AF5AE0D3E284CBB71F0B",21264113,"20 MB",
   "model.int8.onnx|26342340|68C9C943840F7D9CF3E8A4970BA50F404FEB5277F611FA82B7E72267786FA84A",
   "tokens.txt|13366|6FED8C6C248516F38E7FAA19404B57413E8CE259F1CBC1FA4AEBC86EAC32FDFD")
 };
 static bool Normal(string path){return (File.GetAttributes(path)&FileAttributes.ReparsePoint)==0;}
 static string Digest(string file){
  using(var sha=SHA256.Create())using(var stream=File.OpenRead(file))
   return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-","");
 }
 bool Valid(string dir,bool full){
  if(!Directory.Exists(dir)||!Normal(dir))return false;
  foreach(string spec in Files){
   string[] f=spec.Split('|');string path=Path.Combine(dir,f[0]);
   if(!File.Exists(path)||!Normal(path)||new FileInfo(path).Length!=long.Parse(f[1])||full&&Digest(path)!=f[2])return false;
  }
  return true;
 }
 internal bool Installed {get{try{return Valid(Folder,false);}catch(Exception){return false;}}}
 internal bool Verify(){return Valid(Folder,true);}
 static void RunTool(string tool,string args,CancellationToken token,Action tick){
  var start=new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,tool),args){CreateNoWindow=true,UseShellExecute=false};
  if(tool=="curl.exe"&&string.IsNullOrEmpty(Environment.GetEnvironmentVariable("HTTPS_PROXY"))&&string.IsNullOrEmpty(Environment.GetEnvironmentVariable("ALL_PROXY"))){
   // curl on Windows does not pick up the system browser's configured proxy.
   var proxy=System.Net.WebRequest.GetSystemWebProxy();
   var origin=new Uri("https://github.com");
   var endpoint=proxy.GetProxy(origin);
   if(endpoint!=null&&endpoint!=origin&&(endpoint.Scheme=="http"||endpoint.Scheme=="https")&&endpoint.UserInfo=="")
    start.EnvironmentVariables["HTTPS_PROXY"]=endpoint.GetLeftPart(UriPartial.Authority);
  }
  using(var child=Process.Start(start)){
   try{
    while(!child.WaitForExit(200)){token.ThrowIfCancellationRequested();if(tick!=null)tick();}
    if(child.ExitCode!=0)throw new IOException(tool=="curl.exe"?"下载失败（"+child.ExitCode+"），请重试或导入离线包。":"无法解压模型，请检查磁盘空间和 Windows tar。");
   }finally{if(!child.HasExited){child.Kill();child.WaitForExit();}}
  }
 }
 internal void Install(string source,Action<string> report,CancellationToken token){
  string root=VoiceOptions.Models;
  Directory.CreateDirectory(root);
  string work=Path.Combine(root,".stage-"+Guid.NewGuid().ToString("N"));
  string stage=Path.Combine(work,Archive),file=Path.Combine(work,"model.tar.bz2"),old=Path.Combine(work,"old");
  Directory.CreateDirectory(work);
  try{
   token.ThrowIfCancellationRequested();
   if(source==null){
    report("正在连接 GitHub…");
    RunTool("curl.exe","-q -fsSL --proto =https --proto-redir =https --connect-timeout 15 --max-time 600 --retry 2 --max-filesize "+Bytes+" -o \""+file+"\" \""+Url+"\"",token,()=>{
     if(File.Exists(file))report("正在下载  "+(100*new FileInfo(file).Length/Bytes)+"%");
    });
   }else{
    if(new FileInfo(source).Length!=Bytes)throw new InvalidDataException("包大小不匹配，请选择对应的原始 .tar.bz2。");
    File.Copy(source,file);
   }
   report("校验下载包…");
   if(new FileInfo(file).Length!=Bytes||Digest(file)!=Hash)throw new InvalidDataException("模型包校验失败，原模型未改动。");
   token.ThrowIfCancellationRequested();
   report("正在解压并核对模型…");
   string prefix=(Id=="ctc"?"./":"")+Archive+"/";
   RunTool("tar.exe","-xf \""+file+"\" -C \""+work+"\" "+string.Join(" ",Files.Select(x=>prefix+x.Split('|')[0])),token,null);
   if(!Valid(stage,true))throw new InvalidDataException("模型内容校验失败。");
   token.ThrowIfCancellationRequested();
   if(Directory.Exists(Folder)){CheckOwnedFiles(Folder);Directory.Move(Folder,old);}
   try{Directory.Move(stage,Folder);}
   catch{if(Directory.Exists(old)&&!Directory.Exists(Folder))Directory.Move(old,Folder);throw;}
   if(Directory.Exists(old))RemoveFiles(old);
  }finally{
   if(File.Exists(file))File.Delete(file);
   if(Directory.Exists(stage))RemoveFiles(stage);
   if(Directory.Exists(work)&&!Directory.EnumerateFileSystemEntries(work).Any())Directory.Delete(work);
  }
 }
 void CheckOwnedFiles(string dir){
  if(!Normal(dir)||Directory.GetFileSystemEntries(dir).Any(p=>!Normal(p)||!File.Exists(p)||!Files.Any(x=>x.Split('|')[0]==Path.GetFileName(p))))
   throw new IOException("模型目录含有其他文件，已保留，请先检查。");
 }
 void RemoveFiles(string dir){
  CheckOwnedFiles(dir);
  foreach(string spec in Files)File.Delete(Path.Combine(dir,spec.Split('|')[0]));
  Directory.Delete(dir);
 }
 internal void Remove(){RemoveFiles(Folder);}
}
