using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using UnityEngine;

namespace Mori {
 public sealed partial class So1MateApp {
  // Native handles and animation objects stay in the host. Only semantic transitions cross IPC.
  sealed class BodyActivity {
   internal string traceId;
   internal string id=Guid.NewGuid().ToString("N"),kind,persona,avatar,phase,reason,grip,peer,clip;
   internal int sequence;
   internal IntPtr window;
   internal uint process;
   internal float fraction,remaining,progress,changed,due,deadline;
   internal bool ambient,resumed,prone,sideRest,drift;
  }
  BodyActivity activity;

  readonly Queue<ActivityEvent> activityJournal=new();
  readonly string loopMode=Environment.GetEnvironmentVariable("SO1MATE_ACTIVITY_MODE");
  bool ActivityEnabled=>loopMode!="off"&&emotionCore?.Ready==true&&emotionCore.ActivityLoop;
  bool ControlsRecovery=>loopMode!="observe"&&WaitingActivity;
  bool WaitingActivity=>activity?.phase is "paused" or "review" or "approved" or "returning";
  void TransitionActivity(BodyActivity a,string phase,string reason,Action<CoreDecision> callback=null){
   a.phase=phase;a.reason=reason;a.changed=Time.realtimeSinceStartup;
   a.traceId??=living?.source.id??a.id;
   var payload=new ActivityEvent{traceId=a.traceId,parentId=a.grip,activityId=a.id,sequence=++a.sequence,kind=a.kind,phase=phase,
    reason=reason,grip=a.grip,attention=a.peer==null?"":"peer",eligible=phase=="review"};
   if(activityJournal.Count>=64)activityJournal.Dequeue();
   activityJournal.Enqueue(payload);
   RecordRecovery(a,phase,reason);BodyFact(a,phase,reason);
   if(qaP7)Debug.Log("P7 body "+phase+" "+reason+" "+a.kind);
   if(!ActivityEnabled){callback?.Invoke(null);return;}
   var ev=Observe("activity");ev.traceId=a.traceId;ev.parentId=a.id;ev.persona=a.persona;ev.avatar=a.avatar;ev.activity=payload;
   emotionCore.Send(ev,callback);
  }
  void EndActivity(string reason,bool complete=false){
   if(activity==null)return;
   var a=activity;activity=null;
   TransitionActivity(a,complete?"completed":"cancelled",reason);
  }
  void TrackActivity(){
   if(!ActivityEnabled||dragging||avatarLoading||mind.State=="Fall")return;
   string kind=null;
   if(perched&&mind.State=="Perch"&&Time.time>=seatStarted+seatDuration)kind="window";
   else if(activeDesktopRest!=null&&motions.Playback!=null){
    var action=memory.Action(activeDesktopRest);
    if(action!=null)kind=action.desktopRestRole??PetMemory.DesktopRestRole(action.label);
   }else if(mind.State=="Sleep"&&Time.time<mind.Until)kind="nap";
   if(kind is not ("window" or "sit" or "lie" or "nap"))return;
   if(activity!=null&&(activity.kind!=kind||kind=="window"&&activity.window!=perchedWindow||
     kind is "sit" or "lie"&&activity.clip!=activeDesktopRest))EndActivity("replaced");
   if(activity==null){
    activity=new BodyActivity{kind=kind,persona=memory.CurrentPersonaId,avatar=Settings.avatarId,
     window=perchedWindow,process=DesktopBridge.SeatOwner(perchedWindow),fraction=perchFraction,
     clip=activeDesktopRest,ambient=ambientDesktopRest,prone=proneDesktopRest,drift=daydreamRest};
    TransitionActivity(activity,"running","observed");
   }
  }
  void PauseOnPickup(string grip){
   if(!ActivityEnabled||activity==null){
    return;
   }
   var a=activity;
   if(a.persona!=memory.CurrentPersonaId||a.avatar!=Settings.avatarId){EndActivity("identity");return;}
   if(a.phase=="running"){
    if(a.kind=="nap")a.remaining=Mathf.Max(0,mind.Until-Time.time);
    if(a.clip!=null){
     a.progress=motions.Playback?.normalizedTime??1;
     a.sideRest=a.prone&&motions.RestingOnSide;
    }
    a.peer=SocialGaze?stablePeer:null;
    // The drag flag is set on press. Preserve the last confirmed attention during the press.
    if(pressPeer!=null&&pressPeer==stablePeer)a.peer=pressPeer;
   }
   a.grip=grip;a.resumed=false;peerLookUntil=0;
   TransitionActivity(a,"paused","lifted");
  }
  string pressPeer;
  string ResumeBlock(BodyActivity a,out Rect edge){
   edge=default;
   if(!ActivityEnabled||a.persona!=memory.CurrentPersonaId||a.avatar!=Settings.avatarId||a.grip!=gripId)return "changed";
   if(holdDialoguePose||Time.unscaledTime<holdDialogueTravelUntil||mind.Quiet||QuietCompany||Settings.focus||avatarLoading||FocusEdgeHidesChat)return "restricted";
   if(perched||placedHigh||mind.State!="Idle"||TaskBusy||dialogueWalk!=null||motions.Busy||carrying||
      expressionPlayback.Manual||maidPerformanceOwner!=null||ComplaintPoseActive||pendingTurnCue!=null||stage!=null)return "occupied";
   if(a.kind=="window"){
    if(!Settings.windows||a.process==0||DesktopBridge.SeatOwner(a.window)!=a.process||
       !desktop.QueryWindow(a.window,out var bounds)||!TrySeatEdge(bounds,out edge))return "window_gone";
    float x=edge.x+edge.width*a.fraction;
    if(x<DesktopEdgeInset||x>W-DesktopEdgeInset||x<edge.xMin+18||x>edge.xMax-18)return "window_gone";
   }else if(a.kind=="nap"){
    if(a.remaining<.5f)return "finished";
   }else{
    if(a.progress>=.7f)return "finished";
    if(memory.Action(a.clip)?.restSequence!=true||!RestFitsDesktop(a.kind)||a.ambient&&!mind.Autonomous)return "unavailable";
   }
   return null;
  }
  void TickActivity(){
   var a=activity;
   if(a==null){TrackActivity();return;}
   if(a.persona!=memory.CurrentPersonaId||a.avatar!=Settings.avatarId||!ActivityEnabled){EndActivity("changed");return;}
   if(a.phase=="running"){
    if(a.kind=="window"&&(!perched||perchedWindow!=a.window)||a.kind=="nap"&&mind.State!="Sleep"||a.clip!=null&&activeDesktopRest!=a.clip)
     EndActivity("left");
    else if(a.kind=="nap"&&Time.time>=mind.Until){EndActivity("finished",true);mind.Set("Idle","打完盹了。",3);}
    return;
   }
   if(dragging||mind.State=="Fall"||Time.time<landingUntil)return;
   if(a.phase=="returning"){
    if(a.kind=="window"&&(!perched||perchedWindow!=a.window)||a.clip!=null&&activeDesktopRest!=a.clip||
       a.kind=="nap"&&mind.State!="Sleep"){EndActivity("interrupted");return;}
    if(Time.realtimeSinceStartup>a.deadline){EndActivity("timeout");return;}
    if(a.kind=="window"&&Time.time<seatStarted+seatDuration||a.clip!=null&&motions.Playback==null)return;
    a.resumed=true;TransitionActivity(a,"running","resumed");
    if(a.peer!=null&&stablePeer==a.peer&&candidatePeer==a.peer&&peerAbsentSince<0&&CanSocialLook){
     var targets=SocialWindows();
     if(targets?.Length==1&&Vector2.Distance(desktop.ToOverlay((int)targets[0].x,(int)targets[0].y)/Scale,peerLookTarget)<40)
      peerLookUntil=Time.unscaledTime+1.3f;
    }
    return;
   }
   if(gripId!=a.grip){EndActivity("superseded");return;}
   if(settlingGrip!=null)return;
   if(a.deadline==0){EndActivity("no_settle");return;}
   if(perched&&a.phase=="paused"&&a.kind=="window"){
    if(a.window!=perchedWindow||a.process==0||DesktopBridge.SeatOwner(perchedWindow)!=a.process){
     EndActivity("different_window");return;
    }
    if(!desktop.QueryWindow(perchedWindow,out var realBounds)||!TrySeatEdge(realBounds,out _)){
     EndActivity("window_gone");return;
    }
    if(Time.time<seatStarted+seatDuration)return;
    a.fraction=perchFraction;a.resumed=true;
    TransitionActivity(a,"running","placed_on_same_window");return;
   }
   if(Time.realtimeSinceStartup>a.deadline){EndActivity("expired");return;}
   if(Time.realtimeSinceStartup<a.due||a.phase=="review"||controlsVisible||desktopEditing||desktopLayoutOwner!=null)return;
   if(Coordinated&&CoordinatorWaits())return;
   var block=ResumeBlock(a,out var edge);
   if(block!=null){EndActivity(block);return;}
   if(a.phase=="paused"){
    int expected=a.sequence+1;
    TransitionActivity(a,"review","settled",reply=>{
     if(activity!=a||a.sequence!=expected||a.phase!="review")return;
     if(loopMode=="observe"){EndActivity("observed_"+reply?.intent);return;}
     if(reply?.activityId!=a.id||reply.sequence!=expected||reply.intent!="resume"){EndActivity("declined");return;}
     a.phase="approved";
    });
    return;
   }
   if(a.phase!="approved")return;
   TransitionActivity(a,"returning","accepted");a.deadline=Time.realtimeSinceStartup+4;
   if(a.kind=="window")StartWindowSeat(a.window,perchName,edge,edge.x+edge.width*a.fraction);
   else if(a.kind=="nap")mind.Set("Sleep","接着刚才的盹。",a.remaining);
   else if(!PlayDesktopRest(memory.Action(a.clip),a.ambient,a.progress,a.prone,a.sideRest,a.drift))EndActivity("failed");
   else ResumeConversationSeat(a);
  }
  // Offline fallback only. Connected models receive facts, never a prepared line.
  string ActivityStory(){
   var list=RecentEpisodes();
   if(list==null)return null;
   var e=list[list.Count-1];
   var after=e.recovery switch{
    "已重新坐回原窗沿"=>"你放下我以后，我又坐回原来的窗沿了。",
    "未恢复原活动"=>e.reason+"，我没回去。",
    _=>e.recovery+"。"
   };
   return "刚才我"+e.before+"，被你拎起来了。"+after;
  }
  bool TryRecallActivity(string prompt,out string text){
   text=ActivityStory();
   var recent=RecentLife();
   if(text==null&&recent!=null){
    var a=recent[recent.Count-1];
    text="刚才"+(a.action.StartsWith("我")?"":"我")+a.action.Replace("用户","你")+"，因为"+a.motive.Replace("用户","你")+"。";
   }
   return text!=null&&Regex.IsMatch(prompt,@"^(?:(?:那|所以|我想知道|还记得|刚才|刚刚|之前|我|你|被|把|提|揪|拎|起|来|放下|后|前|又|正|在|到底|的时候|[，, ])){1,16}(?:干(?:了)?(?:嘛|吗|啥|什么)|忙(?:啥|什么)|做(?:啥|什么)|休息|继续(?:了)?|回去(?:了)?|坐回去(?:了)?)(?:呀|呢|啦|啊|来着|了|吗|嘛|[？?！!。])*$")&&
    (prompt.Contains("刚")||prompt.Contains("之前")||prompt.Contains("放下")||prompt.Contains("起来")||prompt.Contains("起你")||prompt.Contains("起我"));
  }
 }
}
