using System;
using System.Collections.Generic;
using UnityEngine;

namespace Mori {
 public sealed partial class So1MateApp {
  [Serializable] sealed class NoticeBatch {
   public string plugin,topic,version;
   public int ruleIndex,count;
   public bool deferred;
  }
  readonly List<NoticeBatch> noticeBatches=new List<NoticeBatch>();

  void RecordExtensionNotice(ExtensionCatalog.Entry entry,string topic,int ruleIndex){
   var batch=noticeBatches.Find(item=>item.plugin==entry.Id&&item.topic==topic&&item.ruleIndex==ruleIndex&&item.version==entry.manifest.version);
   if(batch==null){
    batch=new NoticeBatch{plugin=entry.Id,topic=topic,ruleIndex=ruleIndex,version=entry.manifest.version};
    noticeBatches.Add(batch);
   }
   if(batch.count<int.MaxValue)batch.count++;
   batch.deferred|=mind.Quiet;
   extensionHistoryDirty=true;
  }

  void DeliverExtensionNotice(){
   if(noticeBatches.Count==0||extensionHistoryDirty)return;
   var policy=PresentationNow;
   if(!policy.AutomaticExtensionWindow||!policy.ExtensionBubble)return;
   for(int i=0;i<noticeBatches.Count;i++){
    var batch=noticeBatches[i];
    var entry=extensions.Find(batch.plugin);
    if(entry?.enabled!=true||!entry.automatic||entry.manifest.version!=batch.version||
      batch.ruleIndex<0||batch.ruleIndex>=entry.manifest.rules.Length||entry.manifest.rules[batch.ruleIndex].on!=batch.topic){
     noticeBatches.RemoveAt(i--);extensionHistoryDirty=true;
     continue;
    }
    var rule=entry.manifest.rules[batch.ruleIndex];
    var key=(batch.plugin,batch.ruleIndex);
    if(extensionCooldowns.TryGetValue(key,out var until)&&Time.unscaledTime<until)continue;
    string name=entry.manifest.name;
    string text=batch.count==1&&!batch.deferred?rule.bubble:
     batch.topic=="plugin.mori.qq.message.received"?$"QQ 机器人收到了 {batch.count} 条消息。":
     $"{name}有 {batch.count} 条待提醒的通知。";
    if(policy.ExtensionGesture)
     PlayExtensionGesture(new Presentation{intent=rule.intent,receipt=new ExtensionActivity{topic=batch.topic}});
    SetDesktopReply(text,name,7);
    extensionBubbleOwner=batch.plugin;
    Activity(batch.plugin,batch.topic,"已执行",text);
    noticeBatches.RemoveAt(i);
    extensionCooldowns[key]=Time.unscaledTime+rule.cooldownSeconds;
    SaveExtensionHistory();
    break;
   }
  }
 }
}
