using System;
using System.IO;
using System.Linq;
using System.Collections;
using UnityEngine;
namespace Mori {
 public sealed partial class So1MateApp {
  // Only sample actual local receipts. Scheduling, reconciliation and semantic
  // interpretation live in the replaceable core. No text/audio is copied here.
  string observedGrip;
  int contextEpoch;
  sealed class StageObservation {
   internal ResponseRecord owner;
   internal float at;
   internal string heard;
  }
  readonly System.Collections.Generic.List<StageObservation> stageObservations=new();
  bool CognitionOn=>Coordinated&&emotionCore.Cognition;
  CompanionIntent AcceptedSchedule=>CognitionOn&&resolvedIntent?.cognitionVersion==1&&
   resolvedIntent.contextEpoch==contextEpoch&&resolvedIntent.revision==worldRevision&&
   worldOwner==memory.CurrentPersonaId+"/"+Settings.avatarId?resolvedIntent:null;
  void ClearObservations(){
   contextEpoch++;stageObservations.Clear();worldKey=null;resolvedIntent=null;worldDue=0;
  }
  void WatchStage(ResponseRecord r,string heard=null){
   if(!CognitionOn||r==null||r.personaId!=memory.CurrentPersonaId||string.IsNullOrEmpty(r.id)||
      Settings.connection?.includeMemory!=true)return;
   if(worldOwner!=memory.CurrentPersonaId+"/"+Settings.avatarId)ReadFrame();
   var item=stageObservations.Find(v=>v.owner==r);
   if(item==null){
    if(stageObservations.Count>=4)stageObservations.RemoveAt(0);
    stageObservations.Add(item=new StageObservation{owner=r,at=Time.unscaledTime});
   }
   if(heard!=null)item.heard=heard;
  }
  ChannelFact[] Observations(bool recentBody,AutonomousExperience life,CapabilityRun run){
   var facts=new System.Collections.Generic.List<ChannelFact>();
   void Add(string kind,string key,string subject,string state,string reason=null,ResponseRecord r=null,string note=null){
    if(string.IsNullOrEmpty(key)||string.IsNullOrEmpty(state)||state=="none")return;
    facts.Add(new ChannelFact{kind=kind,key=key,subject=subject,state=state,reason=reason,note=note,turn=r?.id,input=r?.inputRevision??0});
   }
   stageObservations.RemoveAll(v=>Time.unscaledTime-v.at>150||v.owner.personaId!=memory.CurrentPersonaId);
   foreach(var item in stageObservations){
    var r=item.owner;
    if(item.heard!=null)Add("hearing",r.id,item.heard,"倾听时的初步反应",null,r);
    var sp=r.speech;
    if(sp!=null)Add("speech",r.id,sp.playedMs>0?"有实际音频播放":"没有确认播出",sp.state,sp.reason,r);
    var hit=GestureTraces(r).LastOrDefault();
    if(hit!=null&&!string.IsNullOrEmpty(hit.target))Add("gesture",r.id,hit.target,hit.status,hit.reason,r);
    else if(!string.IsNullOrEmpty(r.action))Add("gesture",r.id,memory.Action(r.action)?.label??StageGestureLabel(r.action),r.actionResult,r.bodyReason,r);
    if(!string.IsNullOrEmpty(r.expression))Add("face",r.id,pet?.Expressions?.Find(r.expression)?.label??r.expression,r.expressionResult,null,r);
    if(!string.IsNullOrEmpty(r.movement))Add("move",r.id,r.movement,r.movementResult,r.movementReason,r);
   }
   if(recentBody)Add("recovery",observedGrip??bodyEvent,lastInterrupted,lastRecovery);
   if(life!=null)Add("life",life.ticket,life.action,life.result,life.motive);
   if(run!=null)Add("task",run.id,run.name,run.status=="succeeded"&&run.delegation?.verified==true?"verified":run.status,
     run.toolId==FolderCapability.Id&&run.status=="succeeded"?"read_observation":null,run.response,
     run.toolId==FolderCapability.Id&&run.status=="succeeded"?Limit(run.detail,80):null);
   return facts.ToArray();
  }
  int worldRevision;
  float worldDue,worldSent,lifeSeen,taskSeen,qaReceiptAfter;
  string worldKey,worldOwner;
  CompanionIntent resolvedIntent;
  float bodySeen;
  string lastInterrupted,lastRecovery,bodyEvent;
  void BodyFact(BodyActivity a,string phase,string reason){
   if(!Coordinated||a.persona!=memory.CurrentPersonaId||a.avatar!=Settings.avatarId)return;
   if(phase=="paused"){
    lastInterrupted=a.prone?"趴着休息":LifeAction(a.kind)??a.kind;bodyEvent=a.id;observedGrip=a.grip;lastRecovery="被提起打断，尚未恢复";
   }else if(bodyEvent!=a.id)return;
   else if(phase=="running"&&a.resumed)lastRecovery="放下后已实际恢复";
   else if(phase=="cancelled")lastRecovery=(a.resumed?"恢复过，后来已结束":"未恢复")+" ("+reason+")";
   else if(phase=="completed")lastRecovery=a.resumed?"恢复后已完成":"已完成";
   bodySeen=Time.unscaledTime;worldDue=0;
  }
  AutonomousExperience previousLife;
  CapabilityRun previousOperation;
  bool Coordinated=>emotionCore?.Ready==true&&emotionCore.Coordinates;
  bool CoordinatorAllowsLife=>CognitionOn?AcceptedSchedule?.allowLife==true:!Coordinated||resolvedIntent==null||resolvedIntent.allowLife;
  bool CoordinatorAllowsShare=>!CognitionOn||AcceptedSchedule?.allowShare==true;
  CompanionFrame DialogueFrame(){
   var f=ReadFrame();f.chat=true;
   if(CognitionOn&&!f.privateHistory&&resolvedIntent?.contextEpoch==contextEpoch)f.recent=resolvedIntent.recent;
   if(qaP7)Debug.Log("COGNITION submit "+JsonUtility.ToJson(f));
   return f;
  }
  void LastLife(AutonomousExperience x){previousLife=x;lifeSeen=Time.unscaledTime;worldDue=0;}
  void LastOperation(CapabilityRun x){previousOperation=x;taskSeen=Time.unscaledTime;worldDue=0;}
  CompanionFrame ReadFrame(){
   var id=memory.CurrentPersonaId;
   var owner=id+"/"+Settings.avatarId;
   if(worldOwner!=owner){
    ClearObservations();observedGrip=null;worldOwner=owner;lastInterrupted=lastRecovery=bodyEvent=null;previousLife=null;previousOperation=null;resolvedIntent=null;worldKey=null;
   }
   var active=capabilityJobs.Find(j=>j.persona==id&&CapabilityJournal.Pending(j.run));
   var run=active?.run??(Time.unscaledTime-taskSeen<150?previousOperation:null);
   var prior=Time.unscaledTime-lifeSeen<150?previousLife:null;
   var item=living?.entry??prior;
   bool recentBody=lastInterrupted!=null&&Time.unscaledTime-bodySeen<150;
   bool resting=activity!=null;
   var life=CurrentLifeView;
   bool privateHistory=Settings.connection?.includeMemory!=true;
   return new CompanionFrame{
    cognitionVersion=CognitionOn?1:0,contextEpoch=contextEpoch,privateHistory=privateHistory,
    listening=ListeningNow,voiceRestricted=Settings.focus||QuietCompany||mind.Quiet,
    playing=speechPlayer?.Busy==true,performing=stage!=null||pendingTurnCue!=null||dialogueWalk!=null,
    interruptionId=recentBody?observedGrip:null,mood=privateHistory?null:Feeling?.feeling,
    lessSharing=!privateHistory&&Bond?.paused==false&&Bond.items?.Any(v=>v.key=="sharing"&&v.confirmed&&v.direction<0)==true,
    observed=!CognitionOn||privateHistory?null:Observations(recentBody,living?.entry??prior,run),
    touch=emotionCore?.Touch(id,Settings.avatarId),
    handMode=!Settings.handEnabled?"off":qaHands?"replay":Learning?"learning":imitating?"mirror":handPipe?.ready==true?"ready":"waiting",
    chronicle=emotionCore?.Timeline(id,Settings.avatarId),drive=life?.drive,driveReason=life?.driveReason,opportunity=life?.opportunity,appraisal=life?.appraisal,drivePhase=life?.drivePhase,persona=id,avatar=Settings.avatarId,revision=worldRevision,posture=DialoguePosture,
    turn=currentResponse?.id,chat=modelStatusLive.pending||desktopEditing||DesktopWaiting||speechPlayer?.Busy==true||stage!=null||pendingTurnCue!=null,
    held=dragging||mind.State=="Fall"||Time.time<landingUntil,quiet=mind.Quiet||QuietCompany||Settings.focus||holdDialoguePose||DesktopObservationQuiet,
    manual=motions.ManualBusy||controlsVisible||imitating,task=TaskBusy||taskSequence!=null||active!=null,
    interruptedBody=recentBody?lastInterrupted:null,recovery=recentBody?lastRecovery:null,
    priorLife=prior?.action,priorMotive=prior?.motive,priorResult=prior?.result,
    scanResult=run?.toolId==FolderCapability.Id&&run.status=="succeeded"?Limit(run.detail,80):null,
    operationId=run?.id,operation=run?.name,status=run?.status,observation=run?.observation,
    recovering=WaitingActivity,activityId=resting?activity.id:item?.ticket,
    activity=resting?LifeAction(activity.kind):item?.action,reason=resting&&living?.body!=activity?null:item?.motive,
    progress=resting?activity.phase:item?.result};
  }
  void PumpCoordinator(){
   if(!Coordinated){resolvedIntent=null;worldKey=null;return;}
   if(Time.unscaledTime<worldDue)return;
   worldDue=Time.unscaledTime+.10f;
   var state=ReadFrame();state.revision=0;
   var signature=JsonUtility.ToJson(state);
   if(worldKey==signature&&resolvedIntent?.revision==worldRevision)return;
   if(worldKey==signature&&Time.unscaledTime-worldSent<2)return;
   worldSent=Time.unscaledTime;worldKey=signature;state.revision=++worldRevision;
   var ev=Observe("world");ev.frame=state;ev.parentId=state.turn;ev.traceId=state.activityId??state.operationId??state.turn??ev.id;
   emotionCore.Send(ev,r=>{
    if(!Current(ev)||worldRevision!=state.revision||contextEpoch!=state.contextEpoch)return;
    if(r?.next==null||r.next.revision!=state.revision){worldKey=null;resolvedIntent=null;return;}
    if(qaP7&&(resolvedIntent?.focus!=r.next.focus||resolvedIntent?.body!=r.next.body||resolvedIntent?.subject!=r.next.subject))
     Debug.Log("P7 decision "+JsonUtility.ToJson(r.next)+" facts="+JsonUtility.ToJson(state));
    resolvedIntent=r.next;
   });
  }
  bool CoordinatorWaits(){
   var f=ReadFrame();
   if(f.quiet)return false; // permanent restrictions still pass through ResumeBlock
   if(f.chat||f.manual||f.task)return true;
   if(CognitionOn)return AcceptedSchedule?.waitForBody!=false;
   if(resolvedIntent!=null&&resolvedIntent.revision==worldRevision)return resolvedIntent.waitForBody;
   return worldKey!=null;
  }
  bool qaP7;
  string qaFolder;
  IEnumerator CoordinatorScene(int round,string root){
   if(!desktop.HasStartupVirtualDesktop||Settings.avatarId!="builtin"||!Coordinated||string.IsNullOrEmpty(Environment.GetEnvironmentVariable("MORI_TEST_PROFILE")))throw new InvalidOperationException("P7 QA guard");
   qaP7=true;
   if(round==1){
    mind.Autonomous=true;lifeAfter=0;goalCheckNear=true;
    var limit=Time.realtimeSinceStartup+55;
    while(living?.entry==null&&Time.realtimeSinceStartup<limit)yield return null;
    goalCheckNear=false;
    Debug.Log("P7 autonomous "+JsonUtility.ToJson(living?.entry));
   }
   if(round==2||round==4){
    if(round==2){
     qaFolder=Directory.CreateDirectory(Path.Combine(root,"P7ReadOnly")).FullName;
     File.WriteAllText(Path.Combine(qaFolder,"sample.txt"),"QA");
     capabilityJournal.ConfigureFolder(new CapabilityFolder{grantId=Guid.NewGuid().ToString("N"),path=qaFolder,afterFocus=true});
    }else File.WriteAllText(Path.Combine(qaFolder,"delta.txt"),"QA");
    qaReceiptAfter=Time.realtimeSinceStartup+5;
    OnCapabilityFocusEnded();
    yield return new WaitForSecondsRealtime(.5f);
   }
   if(round==4){
    if(perched)ReturnGround();
    yield return new WaitForSecondsRealtime(.6f);
    mind.Set("Sleep","打个盹",18);yield return new WaitForSecondsRealtime(.45f);
    var pos=BackGripOnScreen();liftCheckRunning=true;BeginDrag(pos);UpdateDrag(pos+new Vector2(34,-65));
    yield return new WaitForSecondsRealtime(.6f);
    EndDrag();liftCheckRunning=false;
   }
   if(round==5)yield return new WaitForSecondsRealtime(3);
   if(round==6){
    var until=Time.realtimeSinceStartup+6;
    while(speechPlayer.Busy&&Time.realtimeSinceStartup<until)yield return null;
   }
   if(round==3&&capabilityJobs.Count>0)yield return new WaitForSecondsRealtime(3);
   Debug.Log("P7 before "+round+" "+JsonUtility.ToJson(ReadFrame()));
  }
 }
}
