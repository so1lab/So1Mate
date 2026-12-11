using System;
using System.IO;
using System.Net;
using System.Text;
using System.Threading;

internal static class AnonymousMetrics {
 static readonly string Folder=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"So1Mate","Metrics");
 static Timer retry;
 static int busy;

 static bool Disabled(){
  return Environment.GetEnvironmentVariable("SO1MATE_DISABLE_METRICS")=="1" ||
   !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("MORI_TEST_PROFILE")) ||
   !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("MORI_MANAGER_QA"));
 }

 internal static void Start(){
  if(Disabled() || retry!=null)return;
  retry=new Timer(delegate { Flush(); },null,0,300000);
 }

 internal static void RecommendationShown(){
  if(Disabled())return;
  try {
   Directory.CreateDirectory(Folder);
   File.WriteAllText(Path.Combine(Folder,Guid.NewGuid().ToString("N")+".open"),"");
   ThreadPool.QueueUserWorkItem(delegate { Flush(); });
  } catch(IOException){} catch(UnauthorizedAccessException){}
 }

 static string FirstRunToken(){
  string path=Path.Combine(Folder,"first.id");
  if(!File.Exists(path)){
   string id=Guid.NewGuid().ToString("N"),tmp=Path.Combine(Folder,id+".tmp");
   File.WriteAllText(tmp,id);
   try { File.Move(tmp,path); }
   catch(IOException){if(!File.Exists(path))throw;}
   finally { File.Delete(tmp); }
  }
  return File.ReadAllText(path);
 }

 static void Flush(){
  if(Disabled() || Interlocked.Exchange(ref busy,1)!=0)return;
  try {
   Directory.CreateDirectory(Folder);
   string done=Path.Combine(Folder,"first.sent");
   if(!File.Exists(done) && (retry!=null || File.Exists(Path.Combine(Folder,"first.id"))) && Send("first_run",FirstRunToken()))File.WriteAllText(done,"");
   foreach(string file in Directory.GetFiles(Folder,"*.open")){
    if(!Send("recommendation_open",Path.GetFileNameWithoutExtension(file)))break;
    File.Delete(file);
   }
  } catch(IOException){} catch(UnauthorizedAccessException){} catch(WebException){}
  finally { Interlocked.Exchange(ref busy,0); }
 }

 static bool Send(string kind,string id){
  Guid parsed;if(!Guid.TryParseExact(id,"N",out parsed))return false;
  ServicePointManager.SecurityProtocol|=SecurityProtocolType.Tls12;
  var req=(HttpWebRequest)WebRequest.Create("https://so1lab.com/api/so1mate/metrics");
  req.Method="POST";req.AllowAutoRedirect=false;req.Timeout=8000;req.ReadWriteTimeout=8000;
  byte[] data=Encoding.ASCII.GetBytes(kind+":"+id);
  req.ContentLength=data.Length;
  using(var body=req.GetRequestStream())body.Write(data,0,data.Length);
  using(var res=(HttpWebResponse)req.GetResponse())return res.StatusCode==HttpStatusCode.NoContent;
 }
}
