using System;
using System.Linq;
using UnityEngine;

namespace Mori {
 public sealed partial class So1MateApp {
  [Serializable] sealed class InteractionView {
   public bool listening,canSit;
   public string posture;
  }
  [Serializable] sealed class ChoiceView {public string category,quote;}
  float listenUntil,seatUntil,nextListenerBeat;
  string listenPersona,listenAvatar;
  ResponseRecord conversationSeat,riseOwner;
  bool seatLeaving,seatReached;
  string pausedSeatId;
  ResponseRecord pausedSeat;
  void ResumeConversationSeat(BodyActivity a){
   if(a.id!=pausedSeatId||pausedSeat==null||!InConversation||a.kind!="sit")return;
   conversationSeat=pausedSeat;pausedSeat=null;pausedSeatId=null;
   seatReached=false;seatLeaving=false;
   RecordTurnEffect(conversationSeat,"recovery",a.id,"started");
  }
  bool InConversation=>listenPersona==memory.CurrentPersonaId&&listenAvatar==Settings.avatarId&&Time.unscaledTime<listenUntil;
  float SeatFootClearance(){
   if(conversationSeat==null||motions.Playback==null)return 0;
   float t=motions.Playback.normalizedTime;
   return 36f*pet.Root.localScale.y*Mathf.SmoothStep(0,1,Mathf.InverseLerp(.1f,.32f,t))*
    (1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(.7f,.96f,t)));
  }
  bool FloorReady=>!holdDialoguePose&&!TaskBusy&&!Settings.focus&&!controlsVisible&&!motions.ManualBusy&&
   !carrying&&!avatarLoading&&!dragging&&RestFitsDesktop("sit")&&GroundRestAction("sit")!=null;
  InteractionView InteractionNow()=>new InteractionView{
   listening=InConversation,canSit=FloorReady,posture=PhysicalNow()
  };
  // Personal opinions are the character's own past words. Never write them into user facts.
  ChoiceView[] PriorChoices(){
   var items=conversation.Where(l=>l.role=="assistant"&&l.personaId==memory.CurrentPersonaId&&
    l.response?.viewOp=="choose"&&!l.response.interruptedLine&&!string.IsNullOrEmpty(l.response.choiceQuote)&&
    l.text.Contains(l.response.choiceQuote)).Reverse().GroupBy(l=>l.response.viewKey).Take(4)
    .Select(g=>new ChoiceView{category=g.Key,quote=g.First().response.choiceQuote}).ToArray();
   return items.Length==0?null:items;
  }
  void EndListeningSession(){
   listenUntil=0;listenPersona=listenAvatar=null;pausedSeat=null;pausedSeatId=null;
   ReleaseConversationSeat(null);
  }
  void ReleaseConversationSeat(ResponseRecord owner){
   if(conversationSeat==null||seatLeaving)return;
   seatLeaving=true;riseOwner=owner;
   motions.KeepSeat(false);
   if(owner!=null){owner.action="stand";SetGestureReceipt(owner,"started");}
  }
  void FinishConversationSeat(string result){
   if(conversationSeat==null)return;
   if(activity?.phase=="paused"&&InConversation&&!seatLeaving){
    pausedSeatId=activity.id;pausedSeat=conversationSeat;
   }
   if(!seatReached)SetGestureReceipt(conversationSeat,result=="failed"?"failed":"interrupted","seat_not_reached");
   RecordTurnEffect(conversationSeat,"posture","floor",result);
   if(riseOwner!=null)SetGestureReceipt(riseOwner,result);
   conversationSeat=riseOwner=null;seatLeaving=seatReached=false;
   chatHistoryDirty=Settings.saveLocalConversation;
  }
  void TickConversationSeat(){
   if(holdDialoguePose&&seatReached&&!seatLeaving&&!Settings.focus&&!avatarLoading&&
      conversationSeat?.personaId==memory.CurrentPersonaId){
    motions.PauseSeat();
    listenUntil+=Time.unscaledDeltaTime;seatUntil+=Time.unscaledDeltaTime;
    return;
   }
   if(listenPersona!=null&&(!InConversation||Settings.focus||avatarLoading||holdDialoguePose))EndListeningSession();
   if(conversationSeat==null||seatLeaving)return;
   if(!InConversation&&Time.unscaledTime>=seatUntil||Settings.focus||avatarLoading||holdDialoguePose||
      conversationSeat.personaId!=memory.CurrentPersonaId){ReleaseConversationSeat(null);return;}
   if(activeDesktopRest==null||motions.Playback==null)return;
   if(conversationSeat.actionResult=="loading")SetGestureReceipt(conversationSeat,"started");
   motions.KeepSeat(true);
   if(!seatReached&&motions.InSeatLoop){
    seatReached=true;
    if(conversationSeat.effects?.Exists(e=>e.channel=="recovery"&&e.state=="started")==true){
     var recovery=conversationSeat.effects.Find(e=>e.channel=="recovery"&&e.state=="started");
     RecordTurnEffect(conversationSeat,"recovery",recovery.target,"completed");
    }else SetGestureReceipt(conversationSeat,"completed");
    RecordTurnEffect(conversationSeat,"posture","floor","started");
   }
  }
  bool SitForConversation(ResponseRecord owner){
   if(perched&&Time.time>=seatStarted+seatDuration||conversationSeat!=null&&seatReached&&!seatLeaving){
    RecordTurnEffect(owner,"posture",perched?"ledge":"floor","succeeded","already_seated");
    seatUntil=Time.unscaledTime+45;return true;
   }
   owner.action="sit";
   var action=GroundRestAction("sit");
   if(!FloorReady||!PlayDesktopRest(action)){
    SetGestureReceipt(owner,"skipped",action==null?"missing":"posture_or_busy");return false;
   }
   conversationSeat=owner;seatLeaving=seatReached=false;
   seatUntil=Time.unscaledTime+45;
   SetGestureReceipt(owner,"loading");return true;
  }
  // A model can still speak in the past tense. Publish a posture turn only once
  // its own clip has reached the target and never after a replacement turn.
  System.Collections.IEnumerator SpeakWhenSettled(ResponseRecord owner,GesturePlan plan,string face,string line,string source){
   float until=Time.unscaledTime+9;
   while(owner==currentResponse&&Time.unscaledTime<until&&owner.actionResult is ("loading" or "started"))
    yield return null;
   if(owner!=currentResponse||plan.avatarRevision!=gestureAvatarRevision||owner.personaId!=memory.CurrentPersonaId)yield break;
   if(owner.actionResult!="completed"){
    if(owner.actionResult is "loading" or "started")InterruptDesktopRest("姿态切换超时");
    line=PhysicalNow()+"。";
    session.UseDisplayedReply(line);
    AttachTurnPlan(owner,BuildTurnPlan(line,action:owner.action));
   }else if(face!=null&&!holdDialoguePose&&!ListeningNow&&plan.epoch==bodyEpoch)
    ApplyChatGesture(plan,face,null,owner);
   ShowChatLine(line,source);
  }
  bool HandleInteraction(ConversationTurn turn,ConversationReply r,GesturePlan plan,string line,string source,
                         bool retrospective,string requested){
   var owner=currentResponse;
   if(owner==null||turn.traceId!=owner.id||plan==null||plan.avatarRevision!=gestureAvatarRevision)return false;
   owner.viewOp=r.viewOp;owner.viewKey=r.viewKey;
   if(r.viewOp=="choose"&&r.viewKey is ("name" or "food" or "hobby" or "style")&&
      r.choiceQuote is {Length:>=2 and <=64}&&line.Contains(r.choiceQuote))owner.choiceQuote=r.choiceQuote;
   bool directed=r.postureOp is ("sit" or "stand")&&r.postureQuote is {Length:>=2 and <=80}&&turn.Prompt.Contains(r.postureQuote);
   // The speaker's preference for a plain answer cannot revoke a separate, verified
   // movement request. User restrictions, permissions and changed epochs still win.
   string restriction=plan.epoch!=bodyEpoch?"changed":ListeningNow?"voice":holdDialoguePose||plan.still?"still":
    Settings.focus?"focus":TextConstraint(turn.Prompt)||!directed&&r.textOnly?"text_only":
    dragging||TaskBusy||avatarLoading?"occupied":null;
   bool blocked=restriction!=null;
   if((r.listenOp=="end"||directed&&r.postureOp=="stand"&&r.listenOp!="continue")&&!blocked){
    pausedSeat=null;pausedSeatId=null;
    owner.listenOp="end";listenUntil=0;listenPersona=listenAvatar=null;
    if(!directed)ReleaseConversationSeat(null);
   }
   if(!blocked&&!retrospective&&(r.listenOp=="begin"||InConversation&&r.listenOp=="continue")){
    listenPersona=memory.CurrentPersonaId;listenAvatar=Settings.avatarId;
    listenUntil=Time.unscaledTime+180;owner.listenOp=r.listenOp;
   }
   bool listener=owner.listenOp!=null||InConversation&&r.viewOp==null&&EmptyCue(r.bodyRequest);
   bool social=r.viewOp is "choose" or "peer_name" or "ambiguous";
   if(!directed&&!listener&&!social)return false;
   if(retrospective||requested!=null||!EmptyCue(r.intent)||!EmptyCue(r.moveId)||
     r.bodyRequest is "move" or "recall_move"||!EmptyCue(r.visualEffect)&&!directed)return false;
   if(blocked){
    if(!directed)return false;
    owner.action=r.postureOp;SetGestureReceipt(owner,"skipped",restriction);
    line=PhysicalNow()+"。";session.UseDisplayedReply(line);ShowChatLine(line,source);return true;
   }
   bool success=true;
   if(directed){
    owner.postureOp=r.postureOp;
    if(r.postureOp=="sit")success=SitForConversation(owner);
    else if(conversationSeat!=null&&!seatLeaving)ReleaseConversationSeat(owner);
    else if(DialoguePosture=="standing")RecordTurnEffect(owner,"posture","standing","succeeded","already_standing");
    else{owner.action="stand";SetGestureReceipt(owner,"skipped","posture_or_busy");success=false;}
   }
   if(!directed&&!listener&&(!EmptyCue(r.bodyRequest)||r.performance?.version==2||
      r.arc!=null&&r.participation=="act"))return false;
   if(!directed&&!listener&&r.participation=="words"&&r.reactionCue=="none")return false;
   string cue=RoleVocabulary.Known(r.reactionCue)?r.reactionCue:
    RoleVocabulary.Known(r.arc?.accent)?r.arc.accent:
    r.listenOp=="begin"?"expect":r.viewOp=="choose"?"compare":r.viewOp=="peer_name"?"tease":null;
   bool gentle=!r.textOnly&&!QuietCompany&&!mind.Quiet&&r.company!="quiet"&&r.delivery!="quiet";
   string face=null;
   if(gentle&&cue!=null){
    face=PickFace(plan,cue,RoleVocabulary.Tone(cue),r.expression);
    if(face!=null&&Time.time-LastExpression(face)<7)face=null;
   }
   if(!success){
    line=PhysicalNow()+"。"+(r.postureOp=="sit"?"现在还坐不下来。":"现在还起不来。");
    session.UseDisplayedReply(line);
   }
   owner.presentationReason=directed?"posture":listener?"listening":"opinion";
   owner.reactionCue=cue;
   AttachTurnPlan(owner,BuildTurnPlan(line,action:owner.action,expression:face));
   if(directed&&owner.actionResult is ("loading" or "started")){
    StartCoroutine(SpeakWhenSettled(owner,plan,face,line,source));return true;
   }
   // Preserve the listener/opinion state and its receipts. Only an explicit small
   // performance may borrow the body. A failed or stale quote falls back to the face.
   if(!directed&&gentle&&turn.performanceV2&&r.arc!=null&&
      (r.participation=="act"||r.participation=="face"&&r.arc.SpokenLookOnly(line))&&
      r.arc.when!="after_read"&&r.viewOp!="recall"&&!turn.AfterChoice&&
      line==r.text?.Trim()&&!r.describeAction&&EmptyCue(r.actionId)&&EmptyCue(r.actionIntent)&&
      r.options?.Length is (null or 0)&&StageFree){
    var score=ComposeArc(ResolveSpokenArc(r.arc,plan,true,out _),line,Calm(plan)||r.expressionTone=="comfort",DialoguePosture!="standing",false);
    if(score!=null&&score.beats.Any(b=>!EmptyCue(b.gaze)||!EmptyCue(b.gesture))&&BeatClock.Valid(score,line)){
     r.performance=score;r.participation="act";
     if(TryStage(r,plan,line,source))return true;
     r.performance=null;
    }
   }
   if(face!=null)ApplyChatGesture(plan,face,null,owner);
   if(gentle&&cue!=null&&Time.unscaledTime>=nextListenerBeat&&seatReached&&!seatLeaving){
    motions.KeepSeat(true,cue);nextListenerBeat=Time.unscaledTime+3;
    RecordTurnEffect(owner,"attention",cue,"shown");
   }
   ShowChatLine(line,source);
   return true;
  }
 }
}
