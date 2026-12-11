using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using UnityEngine;

namespace Mori {
 public sealed partial class So1MateApp {
  [Serializable] sealed class ConversationFile {public List<ChatLine> lines;}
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

  void RestoreConversation(){
   if(!Settings.saveLocalConversation)return;
   var lines=ReadResidentHistory<ConversationFile>(ConversationPath)?.lines;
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
   Settings.saveLocalConversation=enabled;
   try {
    memory.Save();
    if(!enabled){File.Delete(ConversationPath+".tmp");File.Delete(ConversationPath);chatHistoryDirty=false;}
   }catch {
    Settings.saveLocalConversation=previous;
    memory.Save();
    throw;
   }
   if(enabled)chatHistoryDirty=true;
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
    if(item?.plugin==null||item.key==null||item.id==null||item.fingerprint==null||!(item.key.StartsWith("event:",StringComparison.Ordinal)||item.key.StartsWith("presentation:",StringComparison.Ordinal)))continue;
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
    try {WriteResidentHistory(ConversationPath,new ConversationFile{lines=conversation});chatHistoryDirty=false;}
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
