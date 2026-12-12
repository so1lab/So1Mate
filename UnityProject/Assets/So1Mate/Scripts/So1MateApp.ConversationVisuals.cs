using System;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEngine;

namespace Mori {
 public sealed partial class So1MateApp {
  const string ProtestEffect="visual.popup.protest",ExcitedEffect="visual.popup.excited";
  static readonly Regex SuppressConversationPopups=new(@"(?:别|不要|不用|不许|不准|禁止|无需|免得).{0,9}(?:弹窗|弹出来|刷屏|闹腾|打扰|整活)|(?:只|光)(?:说话|聊天|说一句)");
  static readonly ToolHint[] ConversationVisuals={
   new(){id=ProtestEffect,name="满屏小抗议",description="角色自己对当轮玩闹明显不服、吃醋、闹小脾气或憋不住想吐槽时，短暂弹出一簇抗议小窗。"},
   new(){id=ExcitedEffect,name="兴奋弹窗",description="角色和用户一起特别兴奋、准备大声庆祝或接住一个夸张的共同笑点时，短暂弹出一簇兴奋小窗。"}
  };
  static readonly string[] ConversationProtestLines={
   "抗议。","我有意见。","我刚才听见了。","你再说一遍？","这一局我不服。","认真不高兴中。",
   "我的表情已经说明一切。","哼。","容我发个小脾气。","给我一点缓冲时间。","我先抱怨一下。",
   "这事得让我说两句。","申请重来。","让我缓缓。","这一票我投反对。","你看我的眉毛。",
   "我不接受这个结果。","谁定的规矩？","说好公平一点呢。","我有补充意见。","给我个机会反驳。",
   "表面风平浪静。","其实还有一点气。","碎碎念开始。","先让我把这一句说完。",
   "我可认真了三秒。","嘴上说没事。","心里还在嘀咕。","不许偷笑。","你还真笑了？",
   "我这叫据理力争。","好，我数到三。","一。","二。","算了，我不数了。","本次抗议已送达。"
  };
  static readonly string[] ConversationExcitedLines={
   "捕获好消息！","等一下，我要消化一下。","真的诶！","这也太可以了。","开心信号收到！","好耶！",
   "这一刻值得留一下。","我要多开心一会儿。","连我都坐不住了。","这一秒有点亮。","高兴快装不下了。",
   "再给这个好消息鼓个掌。","我这边也收到喜报了。","这一波漂亮！","等等，让我再开心一次。",
   "有点想哼首歌。","你听见我这边的欢呼没？","今天可是个好日子。","刚才还在憋着呢。",
   "这下终于可以笑了。","就爱听这种消息。","值得记下来！","这份快乐我也要一份。",
   "笑容藏不住啦。","喜悦持续加载中。","开心进度条满了。","我听了都想蹦一下。",
   "不用冷静，先庆祝。","让我再回味一下。","现在嘴角有自己的想法。","这个想给全桌面看。",
   "先放一朵看不见的礼花。","能量突然充满。","嘿嘿，还是很开心。","我还能再欢呼一次。","好耶，值得庆祝！"
  };
  float nextConversationPopupAt;
  ResponseRecord complaintPoseOwner;
  string complaintFace;

  bool ComplaintPoseActive=>complaintPoseOwner!=null&&complaintPoseOwner==currentResponse&&
   ProtestVisible&&!Settings.focus&&!QuietCompany&&!holdDialoguePose&&!avatarLoading&&
   !dragging&&!carrying&&!TaskBusy&&!controlsVisible&&!motions.ManualBusy&&!expressionPlayback.Manual;

  void TickComplaintPose(){
   if(complaintPoseOwner!=null&&!ComplaintPoseActive)ClearComplaintPose();
  }

  void ClearComplaintPose(){
   if(complaintPoseOwner!=null&&!expressionPlayback.Manual&&complaintFace!=null&&expressionPlayback.ActiveId==complaintFace)
    expressionPlayback.Clear();
   complaintPoseOwner=null;complaintFace=null;
  }

  ToolHint[] OfferConversationVisuals(string prompt,bool still)=>
   !still&&!SuppressConversationPopups.IsMatch(prompt??"")&&CanShowConversationPopups()
    ?ConversationVisuals:Array.Empty<ToolHint>();

  bool CanShowConversationPopups(bool ownMotion=false)=>overlay&&Time.unscaledTime>=nextConversationPopupAt&&
   !ProtestVisible&&!MaidPerformanceActive&&!Settings.focus&&!QuietCompany&&!holdDialoguePose&&
   !DesktopObservationQuiet&&!TaskBusy&&capabilityJobs.Count==0&&!dragging&&!carrying&&
   !planOpen&&(ownMotion||!motions.ManualBusy)&&!expressionPlayback.Manual&&CanStyleFace;

  string SelectConversationVisual(ConversationReply reply,GesturePlan plan,string prompt,bool busy){
   var id=reply.visualEffect;
   if(string.IsNullOrEmpty(id)||plan?.visualEffects==null||!plan.visualEffects.Any(item=>item.id==id)||
      plan.still||plan.epoch!=bodyEpoch||plan.avatarRevision!=gestureAvatarRevision||
      busy||reply.company=="quiet"||reply.delivery=="quiet"||
      id==ProtestEffect&&RequestedSpokenAction(prompt)!=null||
      reply.bodyRequest is "move" or "recall_move" or "inventory"||
      SuppressConversationPopups.IsMatch(prompt??"")||!CanShowConversationPopups())
    return null;
   return id;
  }

  void PlayConversationVisual(ResponseRecord owner,string id){
   bool ownMotion=owner?.action!=null&&owner.action==lastChatMotion&&
    owner.actionResult is "loading" or "started" or "completed";
   if(owner==null||owner!=currentResponse||owner.delivery=="quiet"||!CanShowConversationPopups(ownMotion)){
    RecordTurnEffect(owner,"visual",id,"skipped","桌面状态已变化，这次收起弹窗表现。");
    return;
   }
   if(owner.plan!=null)owner.plan.visualEffectId=id;
   StartProtest(id==ProtestEffect?ConversationProtestLines:ConversationExcitedLines);
   if(ProtestVisible){
    nextConversationPopupAt=Time.unscaledTime+45;
    RecordTurnEffect(owner,"visual",id,"shown","已显示对话情绪弹窗。",owner.plan?.segments.FirstOrDefault()?.id);
    if(id==ProtestEffect){
     complaintPoseOwner=owner;
     complaintFace=ShowProtestExpression(ProtestDuration+.15f);
     if(complaintFace!=null){
      if(owner.plan!=null)owner.plan.expressionId=complaintFace;
      owner.expression=complaintFace;owner.expressionResult="started";
      RecordTurnEffect(owner,"expression",complaintFace,"started","抗议弹窗期间撇嘴。");
     }
    }
   }else RecordTurnEffect(owner,"visual",id,"skipped","桌面空间不足。");
  }
 }
}
