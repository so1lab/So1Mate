using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using UnityEngine;

namespace Mori {
 public sealed partial class So1MateApp {
  // A pickup is an episode even when the interrupted activity itself continues.
  // No handles, window titles, prompts, or account data leave the host.
  [Serializable] sealed class HandlingEpisode {
   public int order;
   [NonSerialized] internal string traceId;
   public string turnId,before,interruption,release,landing,recovery,reason,attention,reaction;
   [NonSerialized] internal string grip,greeting;
   [NonSerialized] internal float at;
   [NonSerialized] internal bool sealedResult,filed;
  }
  [Serializable] sealed class EmbodiedExperience {
   public string now;
   public HandlingEpisode[] chronological;
   public GoalView goal;
   public IdeaView itinerary;
   public AutonomousExperience[] autonomous;
   public string lastCommandedWalk;
  }
  [Serializable] sealed class TurnTrace {
   public string id,channel,target,status,reason,posture;
   public float from,to,destination;
  }
  static string StageGestureLabel(string id)=>id switch {
   "bow"=>"鞠躬","nod"=>"点头","tilt"=>"歪头","shrug"=>"摊手","lean_forward"=>"探身",
   "small_laugh"=>"忍笑","shake"=>"摇头","blink"=>"眨眼",_=>id
  };
  System.Collections.Generic.IEnumerable<TurnTrace> GestureTraces(ResponseRecord r){
   if(r.plan?.version==2&&r.effects!=null){
    // Omit planned cues and discarded punch lines. A later skipped action never hides a real interruption.
    foreach(var e in r.effects.Where(x=>x.channel=="action"&&!string.IsNullOrEmpty(x.startedUtc)).OrderBy(x=>x.startedUtc))
     yield return new TurnTrace{id=r.id,channel="gesture",target=StageGestureLabel(e.target),status=e.state,
      reason=e.detail,posture=r.requestPosture};
   }else yield return new TurnTrace{id=r.id,channel="gesture",target=memory.Action(r.action)?.label??r.action,status=r.actionResult,
     reason=r.bodyReason,posture=r.completionPosture??r.requestPosture};
  }
  TurnTrace[] TurnReceipts(){
   var prior=conversation.Where(line=>line.role=="assistant"&&line.personaId==memory.CurrentPersonaId&&line.response?.id!=null)
    .Select(line=>line.response).Reverse().GroupBy(r=>r.id).Select(group=>group.First()).ToList();
   var moves=prior.Where(r=>!string.IsNullOrEmpty(r.movement)).Take(4)
    .Select(r=>new TurnTrace{id=r.id,channel="movement",target=r.movement,status=r.movementResult,reason=r.movementReason,
     posture=r.requestPosture,from=r.moveFromX,to=r.moveToX,destination=r.moveTargetX});
   var gestures=prior.Where(r=>!string.IsNullOrEmpty(r.action)).Take(4)
    .SelectMany(GestureTraces);
   var result=moves.Concat(gestures).OrderByDescending(trace=>prior.FindIndex(r=>r.id==trace.id)).ToArray();
   return result.Length==0?null:result;
  }
  sealed class EpisodeBuffer {
   internal int count;
   internal readonly List<HandlingEpisode> entries=new();
  }
  readonly Dictionary<string,EpisodeBuffer> experiences=new();
  [DllImport("user32.dll",EntryPoint="IsWindow")]
  static extern bool WindowStillExists(IntPtr handle);

  List<HandlingEpisode> RecentEpisodes(){
   if(loopMode=="observe"||!experiences.TryGetValue(memory.CurrentPersonaId,out var buffer))return null;
   var now=Time.realtimeSinceStartup;
   buffer.entries.RemoveAll(x=>now-x.at>1800&&(x.grip!=gripId||!dragging&&!WaitingActivity));

   return buffer.entries.Count==0?null:buffer.entries;
  }
  string PhysicalNow(){
   if(dragging&&moved)return "被用户提在空中，尚未松手";
   if(mind.State=="Fall")return "已松手，正在下落";
   if(Time.time<landingUntil)return "落地缓冲中";
   if(perched)return Time.time>=seatStarted+seatDuration?"坐在窗沿上":"正在靠近窗沿，还未坐稳";
   if(placedHigh)return "在桌面高处";
   if(mind.State=="Sleep")return "打盹";
   if(conversationSeat!=null&&activeDesktopRest!=null)
    return seatLeaving?"正在起身":motions.InSeatLoop?"坐在地上":"正在坐下，还没有坐稳";
   if(activeDesktopRest!=null&&motions.Musing)return "偏坐在地上发呆";
   if(activeDesktopRest!=null&&motions.Paddling)return "趴着晃脚";
   if(activeDesktopRest!=null&&proneDesktopRest)return motions.RestingOnSide?"侧卧撑着头听你说":"趴着休息";
   if(activeDesktopRest!=null)return memory.Action(activeDesktopRest)?.desktopRestRole=="lie"?"躺着休息":"地坐休息";
   if(mind.State=="Walk")return "正在行走";
   return Mathf.Abs(feet.y-Ground())<4?"站在桌面底部，脚已着地":BehaviorMind.Label(mind.State);
  }
  string BodyEvidence(){
   // A receipt closing a social goal can arrive after chat starts. It does
   // not change what the body did and must not cause a second model request.
   var snapshot=EpisodeSnapshot();
   if(snapshot==null)return null;
   snapshot.goal=null;
   return snapshot.chronological==null&&snapshot.autonomous==null?null:JsonUtility.ToJson(snapshot);
  }
  void ConfirmGreeting(LifeChoice choice){
   if(choice.motive!="greet"||string.IsNullOrEmpty(choice.goalId))return;
   var e=RecentEpisodes()?.LastOrDefault(x=>x.greeting==choice.goalId);
   if(e==null||e.landing==null)return;
   e.recovery=choice.kind=="wave"?"放下后接着打招呼，已经挥过手":"放下后又看向鼠标，接着刚才的打算";
   e.sealedResult=true;
  }
  EmbodiedExperience EpisodeSnapshot(){
   var list=RecentEpisodes();
   var autonomous=RecentLife();
   if(autonomous!=null&&Settings.connection?.includeMemory!=true)
    foreach(var item in autonomous){item.habitContext=null;item.sharedFeeling=null;}
   var itinerary=CurrentLifeView?.idea;
   if(list==null&&autonomous==null&&CurrentLifeView?.goal==null&&itinerary==null)return null;
   var move=conversation.LastOrDefault(m=>m.role=="assistant"&&m.personaId==memory.CurrentPersonaId&&
     !string.IsNullOrEmpty(m.response?.movement))?.response;
   return new EmbodiedExperience{itinerary=itinerary,goal=CurrentLifeView?.goal,now=PhysicalNow(),chronological=list?.ToArray(),autonomous=autonomous?.ToArray(),lastCommandedWalk=move?.movementResult};
  }
  void OpenEpisode(string grip){
   if(!ActivityEnabled||loopMode=="observe")return;
   string key=memory.CurrentPersonaId;
   if(!experiences.TryGetValue(key,out var buffer))experiences[key]=buffer=new EpisodeBuffer();
   var list=buffer.entries;
   var old=list.LastOrDefault();
   if(old!=null&&!old.sealedResult){
    old.recovery="再次被提起，前一次恢复未完成";old.sealedResult=true;
   }
   if(list.Count>=8)list.RemoveAt(0);
   if(living?.entry!=null&&Current(living.source))living.entry.interruptedBy=buffer.count+1;
   var interrupted=dialogueWalk?.response??stage?.owner??activeDialogueClip??seatedGestureOwner??dialogueNodOwner;
   list.Add(new HandlingEpisode{traceId=interrupted?.traceId??interrupted?.id??living?.source.id??activity?.id??grip,turnId=interrupted?.id,order=++buffer.count,grip=grip,at=Time.realtimeSinceStartup,
    greeting=living?.choice.motive=="greet"?living.choice.goalId:null,
    before=living?.choice.motive=="greet"&&living.entry!=null?living.entry.action:PhysicalNow(),interruption="被用户提起，离开原处",recovery="尚未恢复",
    attention=pressPeer!=null&&pressPeer==stablePeer?"看向同伴":null});
  }
  HandlingEpisode Pickup(string grip){
   var e=RecentEpisodes()?.LastOrDefault();
   return e?.grip==grip?e:null;
  }
  void RecordDrop(string grip,bool interrupted){
   var e=Pickup(grip);if(e==null)return;
   e.release=interrupted?"拖拽中断":"用户松手";
  }
  void RecordLanding(string grip){
   var e=Pickup(grip);if(e==null)return;
   e.landing=PhysicalNow();
   if(e.greeting!=null){e.recovery="落地时打招呼已中断";e.sealedResult=true;return;}
   if(!WaitingActivity&&!e.sealedResult){e.recovery="未自动恢复";e.sealedResult=true;}
  }
  void RecordRecovery(BodyActivity a,string phase,string reason){
   if(a.grip==null||a.persona!=memory.CurrentPersonaId)return;
   var e=Pickup(a.grip);
   if(e==null||e.sealedResult)return;
   if(phase=="returning"){e.recovery="正尝试恢复，尚未确认成功";return;}
   if(phase=="running"&&a.resumed){
    e.recovery=a.kind=="window"?"已重新坐回原窗沿":"已继续原来的休息";
    e.sealedResult=true;
   }else if(phase=="cancelled"||phase=="completed"){
    e.recovery="未恢复原活动";
    e.reason=reason switch {
     "window_gone" when Settings.windows&&a.window!=IntPtr.Zero&&!WindowStillExists(a.window)=>"原窗口已关闭，窗沿消失",
     "different_window"=>"实际落在另一扇窗口的窗沿，未回原窗",
     "window_gone"=>"原窗沿不可用，具体原因未确认",
     "user_stop"=>"用户要求停止","occupied"=>"其他交互占用身体",
     "restricted"=>"受当前行为限制","finished"=>"原活动已接近结束",
     "lost_capture"=>"拖拽被中断","changed"=>"角色或运行环境变化",_=>"原因未确认"};
    e.sealedResult=true;
   }
  }
 }
}
