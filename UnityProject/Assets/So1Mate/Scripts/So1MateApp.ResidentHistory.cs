using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using UnityEngine;

namespace Mori {
 public sealed partial class So1MateApp {
  [Serializable] sealed class ConversationFile {public List<ChatLine> lines; public string runtimeThread;}
  [Serializable] sealed class ExtensionHistoryFile {
   public List<ExtensionActivity> activity;
   public List<NoticeBatch> notices;
   public List<ExtensionEventKey> eventKeys;
  }
  [Serializable] sealed class ExtensionEventKey {public string plugin,key,id,fingerprint;}
  const int ConversationLineLimit=300,ConversationCharacterBudget=300000;
  const int ExtensionActivityLimit=96,ExtensionKeyLimit=320;
  bool chatHistoryDirty,extensionHistoryDirty;
  float nextHistoryWrite;
  string ConversationPath=>Path.Combine(profileDirectory,"conversation-v1.json");
  string ExtensionHistoryPath=>Path.Combine(profileDirectory,"extension-history-v1.json");

  static T ReadResidentHistory<T>(string path) where T:class {
   try {return File.Exists(path)?JsonConvert.DeserializeObject<T>(File.ReadAllText(path)):null;}
   catch(Exception error)when(error is IOException or UnauthorizedAccessException or JsonException){
    Debug.LogWarning("Local history read: "+error.GetType().Name);return null;
   }
  }

  static void WriteResidentHistory(string path,object data){
   string target=path+".tmp";
   File.WriteAllText(target,JsonConvert.SerializeObject(data));
   if(File.Exists(path))File.Replace(target,path,null);
   else File.Move(target,path);
  }

  // A per-persona sidecar. Only confirmed compact choices, never a transcript.
  [Serializable] sealed class StyleFile {
   public string owner,insight,growth;public bool pending;public string[] values,relationship,promises;
   public List<string> decisions=new List<string>();
  }
  StyleFile styleBook;
  System.Threading.CancellationTokenSource styleCancel;
  float styleRetry;
  bool UseStyleArchive=>Settings.saveLocalConversation&&Settings.connection.includeMemory&&!string.IsNullOrWhiteSpace(memory.CurrentPersonaId);
  string StylePath(string id){
   using var sha=System.Security.Cryptography.SHA256.Create();
   var key=BitConverter.ToString(sha.ComputeHash(System.Text.Encoding.UTF8.GetBytes(id))).Replace("-","");
   return Path.Combine(profileDirectory,"aesthetic-"+key+".json");
  }
  void StopStyleReview(){
   styleCancel?.Cancel();styleCancel=null;styleBook=null;styleRetry=0;
   valuesCancel?.Cancel();valuesCancel=null;valueQueue.Clear();
  }
  static bool AddDecision(StyleFile b,string raw){
   if(string.IsNullOrEmpty(raw)||raw.Length>256)return false;
   string mark=raw.Split('~')[0];var f=mark.Split('|');
   if(f.Length!=4||f[0].Length<2||f[1].Length==0||mark.Length>128)return false;
   int i=b.decisions.FindIndex(d=>d.StartsWith(f[0]+"|",StringComparison.Ordinal));
   if(i>=0){
    var prev=b.decisions[i].Split('|');
    if(prev[1]==f[1]&&(prev[2]!=""||f[2]==""))return false;
    b.insight=null; // A revision invalidates positional citations.
    b.decisions.RemoveAt(i);
   }
   b.decisions.Add(mark);
   if(b.decisions.Count>32){b.insight=null;b.decisions.RemoveAt(0);}
   return true;
  }
  void StoreStyle(StyleFile book){
   try{WriteResidentHistory(StylePath(book.owner),book);}
   catch(Exception e)when(e is IOException or UnauthorizedAccessException or JsonException){Debug.LogWarning("Style save: "+e.GetType().Name);}
  }
  StyleFile StyleForTurn(string delivered){
   string owner=memory.CurrentPersonaId;
   bool changed=false;
   if(styleBook?.owner!=owner){
    StopStyleReview();
    var path=StylePath(owner);
    var b=ReadResidentHistory<StyleFile>(path);
    if(b==null&&File.Exists(path))return null;
    if(b!=null&&(b.owner!=owner||b.decisions==null||b.decisions.Count>32||
     b.decisions.Any(x=>string.IsNullOrEmpty(x)||x.Length>128||x.Split('|').Length!=4)))return null;
    styleBook=b??new StyleFile{owner=owner};
    if(b==null)foreach(var l in conversation.Where(l=>!l.historyExcluded&&l.role=="assistant"&&l.personaId==owner))changed|=AddDecision(styleBook,l.selfChoice);
   }
   changed|=AddDecision(styleBook,delivered);
   if(changed){
    styleCancel?.Cancel();styleCancel=null;styleRetry=0;
    styleBook.pending=true;StoreStyle(styleBook);
   }
   if(styleCancel==null&&(styleBook.pending||string.IsNullOrEmpty(styleBook.insight))&&Time.unscaledTime>=styleRetry&&
      Settings.connection.enabled&&Settings.connection.provider=="deepseek"&&
      styleBook.decisions.Count(d=>d.Split('|')[2].Length>=2)>=2)
    StartCoroutine(ReviewStyle(styleBook));
   return styleBook;
  }
  System.Collections.IEnumerator ReviewStyle(StyleFile book){
   using var cancel=new System.Threading.CancellationTokenSource();
   styleCancel=cancel;styleRetry=Time.unscaledTime+90;
   bool Valid()=>!cancel.IsCancellationRequested&&styleCancel==cancel&&UseStyleArchive&&
    styleBook==book&&book.owner==memory.CurrentPersonaId&&Settings.connection.enabled&&Settings.connection.provider=="deepseek";
   try{
    yield return null;
    if(!Valid())yield break;
    string payload=JsonUtility.ToJson(new ModelJob{profile=Settings.connection,persona=book.owner,
      directory=profileDirectory,distillStyle=true,selfChoices=book.decisions.ToArray(),prompt=""});
    var core=WorkerCall.CorePath;
    var task=System.Threading.Tasks.Task.Run(()=>WorkerCall.Run(core,"--model",payload,14000,cancel.Token));
    while(!task.IsCompleted){if(!Valid())cancel.Cancel();yield return null;}
    if(task.IsFaulted)_=task.Exception;
    if(task.IsFaulted||task.IsCanceled||!Valid())yield break;
    ModelWireResult wire;
    try{wire=JsonUtility.FromJson<ModelWireResult>(task.Result);}catch(ArgumentException){yield break;}
    string insight=wire?.reply?.text;
    if(wire?.status!=200||!string.IsNullOrEmpty(wire.error)||string.IsNullOrWhiteSpace(insight)||insight.Length>220)yield break;
    book.insight=insight;book.pending=false;StoreStyle(book);
   }finally{if(styleCancel==cancel)styleCancel=null;}
  }

  readonly Queue<(string question,string answer,ResponseRecord turn,string prior,string avatar,string voice)> valueQueue=new();
  System.Threading.CancellationTokenSource valuesCancel;
  void ClearRelationship(bool jokesOnly){
   valuesCancel?.Cancel();valuesCancel=null;valueQueue.Clear();
   var id=memory.CurrentPersonaId;
   var b=styleBook?.owner==id?styleBook:ReadResidentHistory<StyleFile>(StylePath(id));
   if(b?.owner!=id)return;if(!jokesOnly){b.promises=null;b.growth=null;}else if(b.relationship==null)return;
   b.relationship=jokesOnly?b.relationship.Where(x=>x!=null&&!(x.StartsWith("limit|")||x.StartsWith("play|")||x.StartsWith("allow|"))).ToArray():null;
   StoreStyle(b);
  }
  void QueueValueReview(string question,string answer,ResponseRecord response){
   if(!Settings.connection.enabled||Settings.connection.provider!="deepseek"||valueQueue.Count>=4)return;
   var book=StyleForTurn(null);
   if(book==null)return;
   // The queue holds a reference until animation and audio have produced their receipts.
   string prior=null;
   if(conversation.Count>=3&&conversation[^2].role=="user"&&conversation[^3] is {role:"assistant",historyExcluded:false} last&&
     last.personaId==response.personaId&&last.response?.id!=response.id)prior=last.response?.id;
   valueQueue.Enqueue((question,answer,response,prior,Settings.avatarId,DirectiveFor(response)?.style));
   if(valuesCancel==null)StartCoroutine(ReviewValues(book));
  }
  // Serial by delivery order. A later review may qualify, but never race, an earlier one.
  System.Collections.IEnumerator ReviewValues(StyleFile book){
   using var cancel=new System.Threading.CancellationTokenSource();
   valuesCancel=cancel;
   bool Valid()=>!cancel.IsCancellationRequested&&valuesCancel==cancel&&UseStyleArchive&&
    styleBook==book&&book.owner==memory.CurrentPersonaId&&Settings.connection.enabled&&Settings.connection.provider=="deepseek";
   try{
    yield return null;
    while(Valid()&&valueQueue.Count>0){
     // Keep background reflection off streamed playback and cues. Do not delay
     // receipts, explicit corrections or the durable delivered utterance.
     while(Valid()&&(ListeningNow||DesktopWaiting||modelStatusLive?.pending==true||
       speechPlayer?.Busy==true||stage!=null))yield return null;
     if(!Valid())yield break;
     var pair=valueQueue.Dequeue();
     bool learn=ChatBond&&!Bond.paused;
     var actual=pair.turn;
     var proof=learn?new GrowthDelivery{
      id=actual.id,prior=pair.prior,avatar=pair.avatar,voice=actual.speech?.state=="completed"?pair.voice:null,
      interrupted=actual.interruptedLine||!string.IsNullOrEmpty(actual.interruptUtc)&&
       !(actual.interruptSource=="bubble_hidden"&&actual.speech?.state=="completed")||
       actual.speech?.state is "interrupted" or "cancelled" or "failed"||actual.status is "interrupted" or "canceled",
      action=actual.action,face=actual.expression,bodyDone=actual.actionResult=="completed",
      faceShown=actual.expressionResult=="shown"
     }:null;
     var payload=JsonUtility.ToJson(new ModelJob{profile=Settings.connection,persona=book.owner,
       growthState=learn?book.growth:null,deliveryProof=proof,
       learnRelationship=learn,relationshipLedger=learn?book.relationship:null,promiseLedger=learn?book.promises:null,
       directory=profileDirectory,reviewValues=true,valueLedger=book.values,prompt=pair.question,context=pair.answer});
     var core=WorkerCall.CorePath;
     var task=System.Threading.Tasks.Task.Run(()=>WorkerCall.Run(core,"--model",payload,13000,cancel.Token));
     while(!task.IsCompleted){if(!Valid())cancel.Cancel();yield return null;}
     if(task.IsFaulted)_=task.Exception;
     if(!Valid())yield break;
     if(task.IsFaulted||task.IsCanceled)continue;
     ModelWireResult wire;
     try{wire=JsonUtility.FromJson<ModelWireResult>(task.Result);}catch(ArgumentException){continue;}
     var next=wire?.reply?.reviewedValues;
     if(wire?.status!=200||!string.IsNullOrEmpty(wire.error))continue;
     var ties=wire.reply?.reviewedRelationship;
     bool changed=false;
     if(learn&&ChatBond&&!Bond.paused&&wire.reply?.reviewedGrowth is {Length:>0 and <=49152} growth){
      book.growth=growth;changed=true;
     }
     var promises=wire.reply?.reviewedPromises;
     if(learn&&ChatBond&&!Bond.paused&&promises!=null&&promises.Length>0&&promises.Length<=24&&promises.All(x=>!string.IsNullOrEmpty(x)&&x.Length<=384)){
      book.promises=promises;changed=true;
     }
     if(learn&&ChatBond&&!Bond.paused&&ties!=null&&ties.Length>0&&ties.Length<=40&&ties.All(x=>!string.IsNullOrEmpty(x)&&x.Length<=96)){
      book.relationship=ties;changed=true;
     }
     if(next!=null&&next.Length>0&&next.Length<=32&&next.All(v=>!string.IsNullOrEmpty(v)&&v.Length<=128)){
      book.values=next;changed=true;
     }
     if(changed)StoreStyle(book);
    }
   }finally{if(valuesCancel==cancel){valuesCancel=null;valueQueue.Clear();}}
  }

  // The live transcript can still drive the current exchange. Exclusion sticks to
  // the turn as well, so a delayed reply or receipt cannot cross the boundary.
  static void ExcludeFromHistory(ChatLine line){
   line.historyExcluded=true;
   if(line.response!=null)line.response.historyExcluded=true;
  }
  void DeleteConversationFiles(bool includeArchives=false){
   File.Delete(ConversationPath+".tmp");
   File.Delete(ConversationPath);
   // SDK session logs mirror shared chat. Curated per-role memory is separate.
   var root=new DirectoryInfo(Path.Combine(profileDirectory,"Companion-v1"));
   if(!root.Exists||(root.Attributes&FileAttributes.ReparsePoint)!=0)return;
   foreach(var role in root.EnumerateDirectories()){
    if((role.Attributes&FileAttributes.ReparsePoint)!=0||!System.Text.RegularExpressions.Regex.IsMatch(role.Name,"^[a-f0-9]{20}$"))continue;
    if(includeArchives){
     var history=new FileInfo(Path.Combine(role.FullName,"dialogs-v1.json"));
     if(history.Exists&&(history.Attributes&FileAttributes.ReparsePoint)==0)history.Delete();
    }
    var outcomes=new FileInfo(Path.Combine(role.FullName,"outcomes.json"));
    if(outcomes.Exists&&(outcomes.Attributes&FileAttributes.ReparsePoint)==0)outcomes.Delete();
    var sessions=new DirectoryInfo(Path.Combine(role.FullName,"sessions"));
    if(!sessions.Exists||(sessions.Attributes&FileAttributes.ReparsePoint)!=0)continue;
    foreach(var scope in sessions.EnumerateDirectories()){
     if((scope.Attributes&FileAttributes.ReparsePoint)!=0||!System.Text.RegularExpressions.Regex.IsMatch(scope.Name,"^[a-f0-9]{20}$"))continue;
     var log=new DirectoryInfo(Path.Combine(scope.FullName,"sdk-v1"));
     if(log.Exists&&(log.Attributes&FileAttributes.ReparsePoint)==0)RemoveSdkChatCache(log);
    }
   }
  }
  static void RemoveSdkChatCache(DirectoryInfo dir){
   foreach(var entry in dir.EnumerateFileSystemInfos()){
    if((entry.Attributes&FileAttributes.ReparsePoint)!=0)continue;
    if(entry is DirectoryInfo child)RemoveSdkChatCache(child);
    else entry.Delete();
   }
   if(!dir.EnumerateFileSystemInfos().Any())dir.Delete();
  }
  void RestoreConversation(){
   if(!Settings.saveLocalConversation){
    // Recover from stopping between committing the preference and unlinking the files.
    try{DeleteConversationFiles(true);}
    catch(Exception error)when(error is IOException or UnauthorizedAccessException){
     Debug.LogWarning("Local history cleanup: "+error.GetType().Name);
    }
    return;
   }
   var saved=ReadResidentHistory<ConversationFile>(ConversationPath);
   var lines=saved?.lines;
   if(Settings.connection is {includeMemory:true,agentRuntime:"dsh"}&&lines!=null&&
      Guid.TryParseExact(saved.runtimeThread,"N",out var thread)&&
      lines.Any(x=>x?.response?.runtimeShared==true&&x.personaId==memory.CurrentPersonaId))
     agentSessionId=thread.ToString("N");
   if(lines!=null)conversation.AddRange(lines.Where(line=>line!=null&&line.text!=null).TakeLast(ConversationLineLimit));
   TrimConversation();
  }

  void TrimConversation(){
   int keep=0,total=0;
   for(int i=conversation.Count-1;i>=0&&keep<ConversationLineLimit;i--){
    total+=conversation[i].text.Length;
    if(keep>0&&total>ConversationCharacterBudget)break;
    keep++;
   }
   if(keep<conversation.Count)conversation.RemoveRange(0,conversation.Count-keep);
  }

  void SetLocalConversation(bool enabled){
   bool previous=Settings.saveLocalConversation;
   if(previous==enabled)return;
   if(Settings.connection.agentRuntime=="dsh"){CancelModelRequest(false);RotateAgentSession();session.ClearContext();}
   // Never reactivate a stale file left by a failed or interrupted cleanup.
   if(enabled)DeleteConversationFiles(true);
   Settings.saveLocalConversation=enabled;
   try {
    memory.Save();
    if(!enabled)DeleteConversationFiles(true);
   }catch {
    Settings.saveLocalConversation=previous;
    memory.Save();
    throw;
   }
   chatHistoryDirty=false;
   ClearLocalTasks(true);
   if(!enabled){
    foreach(var line in conversation)ExcludeFromHistory(line);
    if(currentResponse!=null)currentResponse.historyExcluded=true;
    StopStyleReview();
   }
  }

  void RestoreExtensionHistory(){
   var history=ReadResidentHistory<ExtensionHistoryFile>(ExtensionHistoryPath);
   if(history==null)return;
   if(history.activity!=null)extensionLog.AddRange(history.activity.Where(item=>item!=null&&item.id!=null).Take(ExtensionActivityLimit));
   foreach(var entry in extensionLog.Where(item=>item.status is "等待中" or "播放中")){
    entry.status="已中断";entry.detail="桌宠已重启。";
    extensionHistoryDirty=true;
   }
   if(history.notices!=null)noticeBatches.AddRange(history.notices.Where(item=>item!=null&&item.count>0));
   if(history.eventKeys==null)return;
   foreach(var item in history.eventKeys.TakeLast(ExtensionKeyLimit)){
    if(item?.plugin==null||item.key==null||item.id==null||item.fingerprint==null||!(item.key.StartsWith("event:",StringComparison.Ordinal)||item.key.StartsWith("presentation:",StringComparison.Ordinal)||item.key.StartsWith("agent:",StringComparison.Ordinal)))continue;
    var key=(item.plugin,item.key);
    if(extensionKeys.TryAdd(key,(item.id,item.fingerprint)))extensionKeyOrder.Enqueue(key);
   }
  }

  void TickResidentHistory(){
   if((!chatHistoryDirty&&!extensionHistoryDirty)||Time.unscaledTime<nextHistoryWrite)return;
   nextHistoryWrite=Time.unscaledTime+1;
   FlushResidentHistory();
  }

  void FlushResidentHistory(){
   if(chatHistoryDirty&&Settings.saveLocalConversation)
    try {
     var lines=conversation.Where(line=>!line.historyExcluded).ToList();
     if(lines.Count>0)WriteResidentHistory(ConversationPath,new ConversationFile{lines=lines,
       runtimeThread=Settings.connection is {includeMemory:true,agentRuntime:"dsh"}?agentSessionId:null});
     else DeleteConversationFiles();
     chatHistoryDirty=false;
    }
    catch(Exception error)when(error is IOException or UnauthorizedAccessException){Debug.LogWarning("Conversation history: "+error.GetType().Name);}
   SaveExtensionHistory();
  }

  bool SaveExtensionHistory(){
   if(!extensionHistoryDirty)return true;
   try {
    var keys=extensionKeyOrder.Select(key=>{
     var value=extensionKeys[key];
     return new ExtensionEventKey{plugin=key.Item1,key=key.Item2,id=value.id,fingerprint=value.fingerprint};
    }).ToList();
    WriteResidentHistory(ExtensionHistoryPath,new ExtensionHistoryFile{activity=extensionLog,notices=noticeBatches,eventKeys=keys});
    extensionHistoryDirty=false;
    return true;
   }catch(Exception error)when(error is IOException or UnauthorizedAccessException){
    Debug.LogWarning("Extension history: "+error.GetType().Name);
    return false;
   }
  }
 }
}
