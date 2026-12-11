using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Newtonsoft.Json;

namespace Mori {
 internal sealed partial class PetMemory {
  sealed class Archive {
   public string format;
   public int version;
   public List<MemoryItem> preferences,experiences;
   public List<RelationshipView> relationships;
  }
  MemoryRequest stagedImport;
  string stagedOrigin;
  public string ImportTicket{get;private set;}
  public void CancelImport(){stagedImport=null;ImportTicket=null;stagedOrigin=null;}
  const string ArchiveFormat="mori.portable-memory";
  const string Extension=".morimemory";
  static string TransferPath(string value){
   if(string.IsNullOrWhiteSpace(value)||!Path.IsPathRooted(value)||!value.EndsWith(Extension,StringComparison.OrdinalIgnoreCase))
    throw new ArgumentException("请选择 .morimemory 记忆文件。");
   return Path.GetFullPath(value);
  }
  Archive CurrentArchive()=>new Archive{format=ArchiveFormat,version=1,preferences=Value.memories,experiences=Value.history,relationships=Value.relationships};
  public string ExportMemory(string value){
   if(!memoriesReady)throw new InvalidOperationException("记忆核心尚未就绪。");
   string target=TransferPath(value),temp=target+"."+Guid.NewGuid().ToString("N")+".tmp";
   try{
    File.WriteAllText(temp,JsonConvert.SerializeObject(CurrentArchive(),Formatting.Indented),new UTF8Encoding(false));
    if(File.Exists(target))File.Replace(temp,target,null);else File.Move(temp,target);
   }finally{if(File.Exists(temp))File.Delete(temp);}
   return "记忆文件已导出。";
  }
  static bool BlankRelation(RelationshipView r)=>r.revision==0&&!r.pauseLearning&&string.IsNullOrEmpty(r.mode)&&string.IsNullOrEmpty(r.quietDay)&&string.IsNullOrEmpty(r.lastId)&&string.IsNullOrEmpty(r.lastTime);
  public string PreviewMemory(string value){
   CancelImport();
   if(!memoriesReady)throw new InvalidOperationException("记忆核心尚未就绪。");
   string file=TransferPath(value);
   if(new FileInfo(file).Length>4*1024*1024)throw new ArgumentException("文件超过 4 MB。");
   var archive=JsonConvert.DeserializeObject<Archive>(File.ReadAllText(file));
   if(archive?.format!=ArchiveFormat||archive.version!=1||archive.preferences==null||archive.experiences==null||archive.relationships==null)
    throw new ArgumentException("无法识别此记忆文件。");
   var prefs=new List<MemoryItem>(Value.memories);
   var history=new List<MemoryItem>(Value.history);
   var relations=new List<RelationshipView>(Value.relationships);
   int local=0,addedRelations=0,skipped=0;
   foreach(var row in archive.preferences){
    if(row==null||string.IsNullOrWhiteSpace(row.id)||string.IsNullOrWhiteSpace(row.label)||string.IsNullOrWhiteSpace(row.content))throw new ArgumentException("偏好记录不完整。");
    if(prefs.Any(old=>old.id==row.id||(old.personaId??"")== (row.personaId??"")&&old.label==row.label)){skipped++;continue;}
    prefs.Add(row);if(row.localOnly)local++;
   }
   foreach(var row in archive.experiences){
    if(row==null||string.IsNullOrWhiteSpace(row.id))throw new ArgumentException("经历记录缺少 ID。");
    if(history.Any(old=>old.id==row.id)){skipped++;continue;}
    history.Add(row);
   }
   foreach(var row in archive.relationships){
    if(row==null||string.IsNullOrWhiteSpace(row.personaId))throw new ArgumentException("关系记录缺少人格 ID。");
    if(BlankRelation(row))continue;
    int index=relations.FindIndex(old=>old.personaId==row.personaId);
    if(index>=0&&!BlankRelation(relations[index])){skipped++;continue;}
    if(index>=0)relations[index]=row;else relations.Add(row);addedRelations++;
   }
   if(prefs.Count>48||history.Count>30)throw new ArgumentException("合并后超过容量（48 条偏好、30 条经历）。请先整理再导入。");
   stagedOrigin=JsonConvert.SerializeObject(CurrentArchive());
   stagedImport=new MemoryRequest{operation="import",seed=prefs,revision=lifeRevision,expectedMemories=new List<MemoryItem>(Value.memories),
    life=new LifeSnapshot{history=history,relationships=relations,task=Value.task}};
   ImportTicket=Guid.NewGuid().ToString("N");
   return $"将新增 {prefs.Count-Value.memories.Count} 条偏好（其中 {local} 条仅本地）、{history.Count-Value.history.Count} 条共同经历、{addedRelations} 份关系。重复或冲突跳过 {skipped} 条，保留当前核心的记录。";
  }
  public void CommitMemory(string ticket){
   if(stagedImport==null||string.IsNullOrEmpty(ticket)||ticket!=ImportTicket||stagedImport.revision!=lifeRevision||
      JsonConvert.SerializeObject(CurrentArchive())!=stagedOrigin)throw new InvalidOperationException("档案或预览已变更，请重新预览。");
   var request=stagedImport;CancelImport();SyncMemories(request);
  }
 }
}
