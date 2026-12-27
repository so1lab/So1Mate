using System;
using UnityEngine;

namespace Mori {
 public sealed partial class So1MateApp {
  // Overlay only. Never own the movement state, chat bubble, or expression slot.
  sealed class ContactBeat {
   public CoreEvent source;
   public string kind,face;
   public float start,length,weight,side;
   public bool rendered;
  }
  ContactBeat contactBeat;
  int contactGeneration;
  Vector2 contactOrigin;
  string liftedFrom;
  bool contactNear;
  float contactEntered,lastApproach=-10;
  bool CanShowContact=>!holdDialoguePose&&!QuietCompany&&!Settings.focus&&!DesktopObservationQuiet&&!FocusEdgeHidesChat&&
   !dragging&&!TaskBusy&&!avatarLoading&&!motions.Busy&&!expressionPlayback.Manual&&!mind.Quiet&&!controlsVisible&&
   !DesktopEngaged&&!DesktopWaiting&&!WatchReportOffered&&pendingQuestion==null&&!SocialGaze&&!MaidPerformanceActive&&
   !ComplaintPoseActive&&!desktopInventoryGaze&&!carrying&&!sharingNow&&pendingTurnCue==null&&stage==null&&
   seatedGestureOwner==null&&Time.time>=dialogueNodUntil&&Time.time>=landingUntil&&
   (mind.State is "Idle" or "Sleep"||perched&&Time.time>=seatStarted+seatDuration);
  // Deliberate finger contact can take priority over passive gaze and conversation
  // cooldowns. Never interrupt a live performance, quiet request or active input.
  string FingerPause=>HandPause(false);
  string FlickPause=>HandPause(!Settings.handRequireV&&Settings.handEnabled);
  string HandPause(bool explicitGesture){
    if(holdDialoguePose||QuietCompany||Settings.focus||mind.Quiet)return "安静陪伴中";
    if(desktopSession is "locked" or "suspended")return "系统已暂停";
    if(DesktopObservationQuiet&&!gestureAwake&&!explicitGesture)return "全屏静默中";
    if(dragging||TaskBusy||avatarLoading||controlsVisible||carrying)return "正在操作";
    if(motions.ManualBusy||expressionPlayback.Manual)return "正在试播";
    if(desktopEditing||desktopExpanded||session.WaitingForReply||pendingInput!=null)return "正在对话";
    if(MaidPerformanceActive||ComplaintPoseActive||sharingNow||pendingTurnCue!=null||
       stage!=null||seatedGestureOwner!=null||Time.time<dialogueNodUntil)return "正在演出";
    if(Time.time<landingUntil||!(mind.State is "Idle" or "Look"||perched&&Time.time>=seatStarted+seatDuration))
     return "等待站稳或坐稳";
    return null;
  }
  bool CanFingerContact=>FingerPause==null;
  bool ContactAllowed(CoreEvent e)=>e.kind is "stroke" or "poke"?Settings.handFingerTouch&&CanFingerContact:CanShowContact;
  void StopContact(){
   contactGeneration++;
   contactBeat=null;
  }
  static bool BuiltInApproach(ReactionProfile r)=>r.trigger=="靠近"&&r.name=="探头打招呼"&&
   string.IsNullOrEmpty(r.motionId)&&r.expression=="开心"&&r.cooldown==42&&string.IsNullOrEmpty(r.line);
  void TrackApproach(bool near){
   if(!near||dragging){contactNear=false;return;}
   if(!contactNear){contactNear=true;contactEntered=Time.time;return;}
   if(Time.time-contactEntered<.32f)return;
   // Consume this visit even when another performance owns the body.
   contactEntered=float.PositiveInfinity;
   if(!mind.Autonomous||!emotionCore.ContactCues||!CanShowContact||mind.Initiative<.05f||
      mind.State=="Sleep"||living!=null||contactBeat!=null||Time.time-lastApproach<2||
      !Settings.reactions.Exists(r=>r.enabled&&BuiltInApproach(r))||
      Settings.reactions.Exists(r=>r.enabled&&r.trigger=="靠近"&&!BuiltInApproach(r)))return;
   lastApproach=Time.time;
   SendContact(Observe("approach"));
  }
  void SendContact(CoreEvent e){
   bool landing=e.kind=="settled";
   e.available=ContactAllowed(e);
   if(!landing&&(!emotionCore.ContactCues||!e.available&&(e.kind!="pat"||!emotionCore.AffectiveState)))return;
   if(landing){
    e.distance=Vector2.Distance(feet,contactOrigin);
    e.selection=liftedFrom;
   }
   int generation=++contactGeneration;
   float expires=Time.unscaledTime+.65f;
   float side=e.kind is "stroke" or "poke"?(finger.x<HandFace().x?-1:1):landing&&Mathf.Abs(feet.x-contactOrigin.x)>10?Mathf.Sign(contactOrigin.x-feet.x):
    (e.kind=="pat"?grabMouse.x:Mouse.x)<feet.x?-1:1;
   emotionCore.Send(e,r=>{
    if(r?.kind!="react")return;
    bool apply=generation==contactGeneration&&e.available&&Current(e)&&ContactAllowed(e)&&
     e.state==mind.State&&Time.unscaledTime<expires&&(!landing||gripId==e.context)&&
     (e.kind!="approach"||contactNear)&&
     r.intent is "blink" or "balance" or "notice" or "puzzled" or "pout" or "nuzzle" or "sleepy" or "settle" or "glance_back" or "exhale" or "flinch";
    if(apply){
     contactBeat=new ContactBeat{source=e,kind=r.intent,start=Time.time,side=side,face=ContactFace(r.intent),
      weight=Mathf.Clamp01(r.strength),length=Mathf.Clamp(r.duration,.55f,2.5f)};
    }
    Receipt(e,r,apply);
   });
  }
  string ContactFace(string kind){
   var options=kind switch{
    "impact"=>new[]{"custom:surprise","preset:surprised","custom:daze"},
    "annoyed" when pet.Expressions.SimpleFish=>new[]{"custom:压眉生气","preset:angry"},
    "pout" when pet.Expressions.SimpleFish=>new[]{"custom:压眉生气","custom:半眼吐槽","custom:dislike"},
    "puzzled" when pet.Expressions.SimpleFish=>new[]{"custom:晕晕圈圈","custom:think","preset:surprised"},
    "annoyed"=>new[]{"preset:angry","custom:dislike"},
    "pout"=>new[]{"blend:jealous-pout","custom:dislike","blend:worried-pout","preset:angry"},
    "puzzled" when pet.Expressions.ReviewedFish=>new[]{"blend:ponder-up","blend:hesitant","preset:surprised"},
    "puzzled"=>new[]{"custom:think","blend:worried-pout","custom:daze"},
    _=>null
   };
   if(options!=null)foreach(var key in options){
    var face=pet.Expressions.Find(key);
    if(face!=null&&!face.binary&&(GestureMemory.Permitted(face.chatMode,false)||
       pet.Expressions.ReviewedFish&&face.chatMode==GestureChatMode.Auto&&GestureMemory.AutomaticFace(face,default)))return face.id;
   }
   return null;
  }
  internal struct ContactPose {
   internal float lean,dip,blink,smile,arms,weight;
   internal string face;
  }
  ContactPose ContactFrame(ref Vector2 gaze){
   var b=contactBeat;
   if(b==null)return default;
   float age=Time.time-b.start;
   if(age>=b.length||!Current(b.source)||!ContactAllowed(b.source)||b.source.state!=mind.State||
      b.kind=="notice"&&!contactNear||living!=null&&b.kind!="nuzzle"&&b.source.kind!="poke"){
    contactBeat=null;return default;
   }
   float phase=age/b.length;
   float envelope=Mathf.SmoothStep(0,1,phase/.24f)*Mathf.SmoothStep(0,1,(1-phase)/.37f);
   float w=b.weight*envelope;
   var pose=new ContactPose{face=b.face,weight=w};
   float sign=b.side;
   switch(b.kind){
    case "flinch":
     float recoil=Mathf.Sin(Mathf.PI*Mathf.Clamp01(age/.35f))*b.weight;
     pose.blink=Mathf.Sin(Mathf.PI*Mathf.Clamp01(age/.23f))*b.weight;
     pose.dip=-7*recoil+3*w;pose.lean=-sign*(8*recoil+4*w);
     gaze=Vector2.Lerp(gaze,new Vector2(sign*.62f,.1f),w);
     break;
    case "conversation_glance":
    case "conversation_lean":
     gaze=Vector2.Lerp(gaze,new Vector2(0,.08f),w);
     pose.lean=(b.kind=="conversation_lean"?8:3)*sign*w;
     pose.dip=(b.kind=="conversation_lean"?9:1)*w;pose.smile=.28f*w;break;
    case "pout":
     pose.lean=-8*sign*w;pose.dip=-5*w;
     if(!perched&&!WaitingActivity&&mind.State=="Idle")pose.arms=w;
     gaze=Vector2.Lerp(gaze,new Vector2(-sign*.9f,.15f),w);break;
    case "puzzled":pose.lean=11*sign*w;pose.dip=-3*w;break;
    case "glance_back":
     gaze=Vector2.Lerp(gaze,new Vector2(sign,.85f),w);pose.lean=5*sign*w;break;
    case "blink":pose.blink=w;break;
    case "nuzzle":pose.lean=8*sign*w;pose.dip=5*w;pose.smile=.56f*w;pose.blink=w;break;
    case "sleepy":pose.dip=9*w;pose.blink=w;pose.lean=5*w;break;
    case "exhale":pose.dip=7*w;pose.blink=w*.82f;break;
    case "settle":pose.lean=5*sign*w;pose.smile=.25f*w;break;
    case "notice":pose.lean=7*sign*w;pose.smile=.22f*w;break;
    default:
     pose.dip=Mathf.Sin(phase*Mathf.PI*2)*w*4;
     pose.blink=Mathf.Sin(Mathf.PI*Mathf.Clamp01(age/.24f))*Mathf.Min(1,b.weight*1.4f);break;
   }
   if(!b.rendered&&envelope>.45f){
    if(testingShare&&b.kind.StartsWith("conversation_",StringComparison.Ordinal))Debug.Log("WINDOW C rendered="+b.kind);
    b.rendered=true;
    if(b.source.kind is "stroke" or "poke" or "pat")BodyFeedback(b.source.id,b.source.kind,"rendered",b.kind);
    if(b.source.kind=="stroke")ObserveBond("touch","pat");
    if(desktop.IsolatedContact&&b.source.kind is "stroke" or "poke")
     Debug.Log("HAND rendered "+b.source.kind+" "+b.kind+" lean="+pose.lean+" blink="+pose.blink+" smile="+pose.smile);
    if(b.source.kind is "pat" or "settled")ObserveBond("touch",b.source.kind=="pat"?"pat":"lift");
    if(b.source.kind=="settled"){
     lastCoreReaction=b.source.context;
     var episode=Pickup(b.source.context);
     if(episode!=null)episode.reaction=b.kind switch{
      "pout"=>pose.arms>0?"偏过头，双手叉腰":"偏了偏头","puzzled"=>"疑惑地歪了歪头",
      "glance_back"=>"回头看向原来的方向","sleepy"=>"困倦地低头眨眼","exhale"=>"低了低头",
      "settle"=>perched?"坐稳后轻轻歪头":"站稳后轻轻歪头",_=>"轻轻缓了一下"};
    }
   }
   return pose;
  }
 }
}
