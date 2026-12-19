using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;

namespace Mori {
 internal sealed class CapabilityJournal {
  const int RetainedRuns=256;
  sealed class Data {
   public int schema=1;
   public CapabilityFolder folder=new CapabilityFolder();
   public List<CapabilityRun> runs=new List<CapabilityRun>();
  }

  readonly string path;
  Data data=new Data();
  public CapabilityFolder Folder=>data.folder;
  public IReadOnlyList<CapabilityRun> Runs=>data.runs;
  public string Notice {get;private set;}
  public bool Available=>Notice==null;
  public CapabilityRun Find(string id)=>data.runs.Find(run=>run.id==id);
  public static bool Pending(CapabilityRun run)=>run.status is "awaiting_confirmation" or "queued" or "running";
  public static string Now()=>DateTime.UtcNow.ToString("o");

  public CapabilityJournal(string directory) {
   path=Path.Combine(directory,"capabilities-v1.json");
   if(!File.Exists(path))return;
   try {
    if(new FileInfo(path).Length>1024*1024)throw new InvalidDataException();
    var saved=ExtensionCatalog.ReadJson(File.ReadAllText(path)).ToObject<Data>();
    if(saved?.schema!=1||saved.folder==null||saved.runs==null||saved.runs.Count>RetainedRuns||
       saved.runs.Any(run=>run==null||!Guid.TryParseExact(run.id,"N",out _))||
       saved.folder.baseline?.Length>FolderCapability.MaxItems)throw new InvalidDataException();
    data=saved;
   } catch(Exception error) when(error is IOException or UnauthorizedAccessException or InvalidDataException or JsonException) {
    Notice="能力档案无法读取，原档案已保留。";return;
   }
   if(data.runs.Any(Pending)){
    var restored=data.runs.Select(run=>{
     if(!Pending(run))return run;
     var copy=run.Copy();copy.status="interrupted";copy.updatedAt=Now();copy.detail="桌宠退出，执行未完成。可以重新发起。";
     if(copy.delegation!=null){
      copy.delegation.phase="interrupted";copy.delegation.reason="restart";copy.delegation.verified=false;
      copy.detail=run.status=="running"?"上次整理在核验前中断，请先检查目录。不会自动重试。":"上次确认已失效，未恢复执行。";
      if(copy.response!=null)copy.response.delegation=copy.delegation;
     }
     if(copy.response!=null){
      copy.response.status=copy.status;copy.response.detail=copy.detail;
      So1MateApp.RecordTurnEffect(copy.response,"operation",copy.id,copy.status,copy.detail);
     }
     return copy;
    }).ToList();
    try {Commit(data.folder,restored);}
    catch(IOException) {}
   }
  }

  public void ConfigureFolder(CapabilityFolder folder)=>Commit(folder,data.runs);

  public void Record(CapabilityRun run,string[] baseline=null) {
   var list=data.runs.Where(item=>item.id!=run.id).ToList();
   list.Insert(0,run);
   if(list.Count>RetainedRuns)list.RemoveAt(list.FindLastIndex(item=>!Pending(item)));
   var folder=data.folder;
   if(baseline!=null&&folder.grantId==run.grantId)
    folder=new CapabilityFolder{path=folder.path,grantId=folder.grantId,afterFocus=folder.afterFocus,baseline=baseline};
   Commit(folder,list);
  }

  void Commit(CapabilityFolder folder,List<CapabilityRun> runs) {
   if(!Available)throw new IOException(Notice);
   var updated=new Data{folder=folder,runs=runs};
   try{
    var temp=path+".tmp";
    File.WriteAllText(temp,JsonConvert.SerializeObject(updated,Formatting.None));
    if(File.Exists(path))File.Replace(temp,path,null);
    else File.Move(temp,path);
   }catch(Exception error)when(error is IOException or UnauthorizedAccessException){
    Notice="本机能力记录无法保存。请检查档案目录的写入权限，再重启桌宠。";
    throw new IOException(Notice,error);
   }
   data=updated;
  }
 }
}
