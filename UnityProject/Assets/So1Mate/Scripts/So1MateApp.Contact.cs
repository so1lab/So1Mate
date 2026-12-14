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
   e.available=CanShowContact;
   if(!landing&&(!emotionCore.ContactCues||!e.available&&(e.kind!="pat"||!emotionCore.AffectiveState)))return;
   if(landing){
    e.distance=Vector2.Distance(feet,contactOrigin);
    e.selection=liftedFrom;
   }
   int generation=++contactGeneration;
   float expires=Time.unscaledTime+.65f;
   float side=landing&&Mathf.Abs(feet.x-contactOrigin.x)>10?Mathf.Sign(contactOrigin.x-feet.x):
    (e.kind=="pat"?grabMouse.x:Mouse.x)<feet.x?-1:1;
   emotionCore.Send(e,r=>{
    if(r?.kind!="react")return;
    bool apply=generation==contactGeneration&&e.available&&Current(e)&&CanShowContact&&
     e.state==mind.State&&Time.unscaledTime<expires&&(!landing||gripId==e.context)&&
     (e.kind!="approach"||contactNear)&&
     r.intent is "blink" or "balance" or "notice" or "puzzled" or "pout" or "nuzzle" or "sleepy" or "settle" or "glance_back" or "exhale";
    if(apply){
     contactBeat=new ContactBeat{source=e,kind=r.intent,start=Time.time,side=side,face=ContactFace(r.intent),
      weight=Mathf.Clamp01(r.strength),length=Mathf.Clamp(r.duration,.55f,2.5f)};
    }
    Receipt(e,r,apply);
   });
  }
  string ContactFace(string kind){
   var options=kind switch{
    "pout"=>new[]{"blend:jealous-pout","custom:dislike","blend:worried-pout","preset:angry"},
    "puzzled"=>new[]{"custom:think","blend:worried-pout","custom:daze"},
    _=>null
   };
   if(options!=null)foreach(var key in options){
    var face=pet.Expressions.Find(key);
    if(face!=null&&!face.binary&&GestureMemory.Permitted(face.chatMode,false))return face.id;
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
   if(age>=b.length||!Current(b.source)||!CanShowContact||b.source.state!=mind.State||
      b.kind=="notice"&&!contactNear||living!=null&&b.kind!="nuzzle"){
    contactBeat=null;return default;
   }
   float phase=age/b.length;
   float envelope=Mathf.SmoothStep(0,1,phase/.24f)*Mathf.SmoothStep(0,1,(1-phase)/.37f);
   float w=b.weight*envelope;
   var pose=new ContactPose{face=b.face,weight=w};
   float sign=b.side;
   switch(b.kind){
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
    b.rendered=true;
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
