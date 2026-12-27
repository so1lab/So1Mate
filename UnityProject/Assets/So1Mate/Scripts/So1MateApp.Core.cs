using System;
using System.IO;
using UnityEngine;
namespace Mori {
 public sealed partial class So1MateApp {
  CoreClient emotionCore;
  float nextCoreTick,heldSeconds;
  string gripId,settlingGrip;
  int dialogueGeneration;
  bool coreQuestion,tickPending;
  string lastCoreReaction;
  CoreEvent Observe(string kind,string context=null){
   string id=Guid.NewGuid().ToString("N");
   var pickup=kind is "lift" or "release" or "settled"?Pickup(context):null;
   return new CoreEvent{kind=kind,id=id,traceId=pickup?.traceId??(kind=="receipt"?context:null)??id,
    parentId=pickup?.turnId??(kind=="receipt"?context:null),context=context,persona=memory.CurrentPersonaId,
    avatar=Settings.avatarId,tone=memory.CurrentPersona.tone,state=mind.State,posture=DialoguePosture,quiet=mind.Quiet,
    observation=desktopObservation,initiative=mind.Initiative,affinity=mind.Affinity};
  }
  bool Current(CoreEvent e)=>e.avatar==Settings.avatarId&&e.persona==memory.CurrentPersonaId;
  void Receipt(CoreEvent e,CoreDecision r,bool applied){
   var ack=Observe("receipt",e.id);ack.persona=e.persona;ack.avatar=e.avatar;
   ack.selection=r.kind;ack.text=r.intent;ack.outcome=applied?"applied":"skipped";
   emotionCore.Send(ack);
  }
  readonly System.Collections.Generic.Dictionary<string,float> quietCompanyUntil=new System.Collections.Generic.Dictionary<string,float>();
  readonly System.Collections.Generic.HashSet<string> companySuccess=new System.Collections.Generic.HashSet<string>();
  bool QuietCompany=>memory!=null&&quietCompanyUntil.TryGetValue(memory.CurrentPersonaId,out float until)&&Time.realtimeSinceStartup<until;
  readonly System.Collections.Generic.Dictionary<string,(string interaction,float at)> recentHandling=new();
  void NoteHandling(string interaction){
   recentHandling[memory.CurrentPersonaId]=(interaction,Time.realtimeSinceStartup);
  }
  string RecentHandling()=>recentHandling.TryGetValue(memory.CurrentPersonaId,out var item)&&
   Time.realtimeSinceStartup-item.at<120?item.interaction:null;
  void KeepQuietCompany(float seconds){
   quietCompanyUntil[memory.CurrentPersonaId]=Time.realtimeSinceStartup+seconds;
   QuietQueries();
  }
  void ApplyCompany(CoreDecision reply){
   if(reply.intent=="resume")quietCompanyUntil.Remove(memory.CurrentPersonaId);
   else if(reply.intent=="quiet_company"){
    if(reply.reportedSuccess)companySuccess.Add(memory.CurrentPersonaId);else companySuccess.Remove(memory.CurrentPersonaId);
    KeepQuietCompany(Mathf.Clamp(reply.duration,1,600));
   }
   if(currentResponse!=null){
    currentResponse.goal=reply.intent;
    currentResponse.action=reply.pose;currentResponse.expression=reply.face;
    currentResponse.actionResult=string.IsNullOrEmpty(reply.pose)?"none":"skipped";
    currentResponse.expressionResult=string.IsNullOrEmpty(reply.face)?"none":"skipped";
   }
   string line=WithoutSelfAction(reply.text,out _);
   PresentChat(string.IsNullOrWhiteSpace(line)?"我听见啦。":line,"So1Mate Core");
   if(reply.pose=="Nod")StartDialogueNod(currentResponse);
   if(reply.pose=="Look"&&CanStyleBody&&mind.State is ("Idle" or "Walk" or "Look" or "Wave" or "Sleep")){
    if(currentResponse!=null)currentResponse.actionResult="started";
    motions.StopAutomatic();mind.Set("Look","听见了，轻轻看你一眼。",1.4f);
   }
   if(CanStyleFace){
    var face=pet.Expressions.Find(reply.face);
    if(face!=null&&!face.binary&&GestureMemory.Permitted(face.chatMode,false)){
     if(currentResponse!=null)currentResponse.expressionResult="shown";
     expressionPlayback.Show(face.id,Mathf.Min(reply.expressionStyle=="subdued"?.22f:.3f,memory.CurrentPersona.expressionStrength),1.5f,false);
    }
   }
  }
  bool FreeToRoam=>!imitating&&stage==null&&dialogueWalk==null&&!placedHigh&&!desktopInventoryGaze&&maidPerformanceOwner==null&&!ComplaintPoseActive&&Time.unscaledTime>=peerLookUntil&&!holdDialoguePose&&Time.unscaledTime>=holdDialogueTravelUntil&&!DesktopObservationQuiet&&!Settings.focus&&!FocusEdgeHidesChat&&!QuietCompany&&mind.Autonomous&&PresentationNow.AmbientMovement&&!perched&&Time.time>=mind.Until;
  void Think(bool near){
   TickDiary();
   if(QuietCompany&&CanPerform&&!motions.ManualBusy&&((mind.State is "Look" or "Wave" or "Sleep")&&Time.time>=mind.Until))mind.Set("Idle","按约定安静陪伴。",2);
   if(tickPending||ControlsRecovery||Time.unscaledTime<nextCoreTick)return;
   nextCoreTick=Time.unscaledTime+.55f;tickPending=true;
   TrackShareAnswer();
   var e=Observe("tick");if(Coordinated)e.frame=ReadFrame();e.available=FreeToRoam;e.near=near;
   if(LifeEnabled){e.available=CanChooseLife;e.life=PerceiveLife(near,e.available);OfferArcade(e);}
   if(qaDrive&&e.life!=null&&Time.unscaledTime<qaBusyUntil){e.life.task=true;e.life.canShare=false;}
   var offered=desktop.LastExternal.Handle;
   float stamp=mind.Until;
   emotionCore.Send(e,r=>{
    tickPending=false;
    if(e.frame!=null&&r?.next!=null&&e.frame.revision!=worldRevision&&r.kind is ("life" or "life_share" or "pose")){
     Receipt(e,r,false);return;
    }
    if(e.life!=null){
     AcceptLifeView(e,r);
     AcceptAttention(e,r);
     if(r?.kind=="arcade"&&r.intent==MineId&&e.selection==MineId&&Current(e)&&mind.Until==stamp&&CanOfferArcade){
      ToggleArcade();return;
     }
     if(r?.kind=="plan_life")PlanLife(e,r.ideaOffer);
     else if(r?.kind=="life_share")TryShareLife(e,r.share,stamp);
     else if(r?.kind=="life")ChooseLife(e,r.life,stamp,offered);
     return;
    }
    if(LifeEnabled||r?.kind!="pose")return;
    bool apply=Current(e)&&FreeToRoam&&mind.Until==stamp&&mind.State==e.state&&mind.Quiet==e.quiet&&
     (r.intent is "Idle" or "Look" or "Wave" or "Sleep");
    if(apply){
     bool resting=r.intent=="Sleep"&&StartAmbientRest(near?"sit":"lie");
     if(!resting)mind.Set(r.intent,r.text,Mathf.Clamp(r.duration,1,15));
    }
    Receipt(e,r,apply);
   });
  }
  void BodyFeedback(string ticket,string type,string phase,string detail=null){
   if(!Coordinated||string.IsNullOrEmpty(ticket))return;
   var e=Observe("body_feedback",ticket);e.selection=type;e.outcome=phase;e.text=detail;
   if(type=="flick"&&phase=="Air")emotionCore.Send(e,r=>ApplyImpact(ticket,r));
   else emotionCore.Send(e);
  }
  void SenseLift(){
   SignalGoal("lift");
   NoteHandling("lifted");
   settlingGrip=null;
   var lifted=Observe("lift",gripId);lifted.selection=handGrip?"hand":"mouse";emotionCore.Send(lifted);
  }
  void SenseRelease(bool interrupted){
   if(gripId==null)return;
   NoteHandling(interrupted?"handling_interrupted":"released");
   RecordDrop(gripId,interrupted);
   heldSeconds=Time.time-liftStarted;
   var e=Observe("release",gripId);e.outcome=interrupted?"interrupted":"released";e.duration=heldSeconds;emotionCore.Send(e);
   settlingGrip=interrupted?null:gripId;
   if(interrupted&&WaitingActivity)EndActivity("lost_capture");
  }
  void SenseSettled(){
   if(settlingGrip==null||dragging||mind.State=="Fall"||Time.time<landingUntil||(perched&&Time.time<seatStarted+seatDuration))return;
   RecordLanding(settlingGrip);
   var e=Observe("settled",settlingGrip);settlingGrip=null;e.duration=heldSeconds;
   if(WaitingActivity){
    activity.due=Time.realtimeSinceStartup+.45f;
    activity.deadline=activity.due+(Coordinated?60:6);
   }
   SendContact(e);
  }
  void CoreDialogue(string kind,string context,string choice,string text,string originalPrompt=null){
   var e=Observe(kind,context);e.selection=choice;e.text=text;
   int generation=dialogueGeneration;
   emotionCore.Send(e,r=>{
    bool current=Current(e)&&generation==dialogueGeneration;
    if(!current){if(r!=null)Receipt(e,r,false);return;}
    if(r==null){AddChat("notice","情绪核心暂时没有回应，可以再问一次。","本机");return;}
    switch(r.kind){
     case "ask" when r.options?.Length==2 && !string.IsNullOrWhiteSpace(r.text):
      AskQuestion(r.text,r.options);coreQuestion=true;break;
     case "speak" when r.intent=="quiet_company":ApplyCompany(r);break;
     case "speak":PresentChat(r.text,"情绪核心",scene:r.intent);break;
     case "continue":ContinueWrittenAnswer(originalPrompt,text);break;
     default:Receipt(e,r,false);return;
    }
    Receipt(e,r,true);
   });
  }
 }
}
