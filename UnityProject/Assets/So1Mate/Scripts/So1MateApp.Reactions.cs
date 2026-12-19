using System;
using System.Collections.Generic;
using UnityEngine;

namespace Mori {
 public sealed partial class So1MateApp {
  readonly Dictionary<string,float> ruleCooldowns=new Dictionary<string,float>();
  readonly Dictionary<string,float> reactionEvents=new Dictionary<string,float>();
  float nextAnyReaction;

  void SaveReaction(ReactionProfile input) {
   if(!string.IsNullOrEmpty(input.motionId)&&memory.Action(input.motionId)?.localMotion!=true)
    throw new InvalidOperationException("先在动作库为这个动作开启「自主行为」。");
   var existing=Settings.reactions.Find(r=>r.id==input.id);
   if(existing==null&&Settings.reactions.Count>=12)throw new InvalidOperationException("最多同时管理 12 条自主行为。");
   var face=pet.Expressions.Find(input.expression);
   if(face==null&&!string.IsNullOrEmpty(input.expression)&&input.expression!="自然"&&input.expression!=existing?.expression)
    throw new ArgumentException("当前模型没有这个表情。");
   var profile=new ReactionProfile{id=existing?.id??Guid.NewGuid().ToString("N"),name=Required(input.name,26,"行为名称"),motionId=input.motionId??"",
    trigger=input.trigger is "空闲" or "结束专注" or "任务完成"?input.trigger:"靠近",expression=face?.id??input.expression,
    line=Limit(input.line,110),enabled=input.enabled,cooldown=Bound(input.cooldown,6,300)};
   if(existing==null)Settings.reactions.Add(profile);
   else Settings.reactions[Settings.reactions.IndexOf(existing)]=profile;
   Settings.reaction=Settings.reactions[0];memory.Save();nextAnyReaction=Time.time+2;
  }

  void QueueReaction(string eventName) {
   reactionEvents[eventName]=Time.time+12;
   if(eventName=="结束专注")EmitExtensionEvent("focus.ended");
   if(eventName=="任务完成")EmitExtensionEvent("task.completed");
  }

  void TickReactions(bool entered) {
   if(QuietCompany||holdDialoguePose||dragging||Settings.focus||!mind.Autonomous||!PresentationNow.AutomaticReaction||
      Time.time<watchReportUntil||Time.time<nextAnyReaction||mind.Initiative<.05f)return;
   ReactionProfile best=null;int priority=0;
   foreach(var rule in Settings.reactions) {
    if(!rule.enabled||BuiltInApproach(rule)||ruleCooldowns.TryGetValue(rule.id,out float next)&&Time.time<next)continue;
    int score=rule.trigger switch {
     "任务完成" when HasReactionEvent("任务完成")=>4,
     "结束专注" when HasReactionEvent("结束专注")=>3,
     "靠近" when entered=>2,
     "空闲" when mind.State=="Idle"=>1,
     _=>0
    };
    if(score>priority){best=rule;priority=score;}
   }
   if(best==null)return;
   ruleCooldowns[best.id]=Time.time+best.cooldown*Mathf.Lerp(1.45f,.65f,mind.Initiative);
   nextAnyReaction=Time.time+5;reactionEvents.Remove(best.trigger);
   PlayReaction(best,false);
  }

  bool HasReactionEvent(string name)=>reactionEvents.TryGetValue(name,out float until)&&until>Time.time;

  void PreviewReaction(string id) {
   var rule=Settings.reactions.Find(r=>r.id==id)??throw new ArgumentException("请先保存这条行为。");
   if(!PresentationNow.BodyAvailable)throw new InvalidOperationException("等大肥鱼站稳并结束当前工作后再预览。");
   PlayReaction(rule,true);
  }

  void PlayReaction(ReactionProfile rule,bool preview) {
   string reason=(preview?"预览行为 · ":"自主行为 · ")+rule.name;
   if(memory.Action(rule.motionId)?.localMotion!=true||!preview&&!MotionApproved(memory.Avatar(Settings.avatarId),rule.motionId)||!TryPlay(rule.motionId,reason))mind.Set("Look",reason,4);
   Express(rule.expression);
   if(!mind.Quiet&&!memory.Preference("自主行为只做表情")&&!string.IsNullOrEmpty(rule.line))Say(rule.line,3.5f);
  }
 }
}
