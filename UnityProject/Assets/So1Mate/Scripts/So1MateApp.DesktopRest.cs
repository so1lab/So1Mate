using System.Linq;
using UnityEngine;

namespace Mori {
 public sealed partial class So1MateApp {
  const float DesktopRestCooldown=90;
  string activeDesktopRest;
  bool ambientDesktopRest,proneDesktopRest,daydreamRest;
  int walksBeforeRest;
  float desktopRestAvailableAt;
  float groundSitScheduledAt=float.PositiveInfinity;

  ActionProfile GroundRestAction(string role)=>memory.Value.actions.Find(action=>
   action.restSequence&&(action.desktopRestRole??PetMemory.DesktopRestRole(action.label))==role);

  bool RestFitsDesktop(string role){
   float edge=role=="lie"?Mathf.Max(DesktopEdgeInset,pet.Root.localScale.x*205):DesktopEdgeInset*.72f;
   return CanPerform&&!placedHigh&&Mathf.Abs(feet.y-Ground())<=3&&feet.x>=edge&&feet.x<=W-edge;
  }

  bool CanOfferAmbientRest=>!holdDialoguePose&&!ControlsRecovery&&mind.Autonomous&&!mind.Quiet&&!QuietCompany&&!motions.ManualBusy&&
   !expressionPlayback.Manual&&!controlsVisible&&!desktopEditing&&!DesktopWaiting&&!desktopExpanded&&
   !WatchReportOffered&&pendingQuestion==null&&Time.unscaledTime>=desktopRestAvailableAt&&
   (Settings.avatarId=="builtin"||memory.Avatar(Settings.avatarId)?.motionApprovals!=null);

  void OnDesktopWalkArrived(){
   if(++walksBeforeRest>=3&&CanOfferAmbientRest)groundSitScheduledAt=Time.unscaledTime+1.1f;
  }

  void TickDesktopRest(){
   TickConversationSeat();
   if(ambientDesktopRest&&(mind.Quiet||TaskBusy))
    InterruptDesktopRest("让出桌宠交互");
   if(Time.unscaledTime<groundSitScheduledAt)return;
   groundSitScheduledAt=float.PositiveInfinity;
   if(!LifeEnabled&&CanOfferAmbientRest&&mind.State=="Idle")StartAmbientRest("sit");
  }

  bool StartAmbientRest(string role){
   var action=GroundRestAction(role);
   return CanOfferAmbientRest&&action!=null&&
    (Settings.avatarId=="builtin"||MotionApproved(memory.Avatar(Settings.avatarId),action.id))&&
    PlayDesktopRest(action,true,drift:role=="sit");
  }

  bool PlayDesktopRest(ActionProfile action,bool ambient=false,float resumeProgress=0,bool prone=false,bool side=false,bool drift=false){
   string role=action.desktopRestRole??PetMemory.DesktopRestRole(action.label);
   if(!RestFitsDesktop(role))return false;
   drift=drift&&role=="sit"&&!prone;
   var reason=drift?"坐在地上发呆。":prone?"趴在桌面上歇脚。":role=="lie"?"在桌面躺一小会儿。":"在桌面坐一小会儿。";
   if(!TryPlay(action.id,reason,ActionPlayback.Once,result=>{
    if(activity?.clip==action.id&&activity.phase=="running")EndActivity(result,result=="completed");
    FinishConversationSeat(result);
    activeDesktopRest=null;ambientDesktopRest=proneDesktopRest=daydreamRest=false;
    if(mind.State=="Rest")mind.Set("Idle",result=="completed"?"休息好了。":"结束休息。",3);
   },()=>{if(drift)motions.Drift();if(prone)motions.RestOnElbows(!side);if(side)motions.ListenOnSide();motions.ResumeRest(resumeProgress);})||!motions.ManualBusy)return false;
   activeDesktopRest=action.id;ambientDesktopRest=ambient;proneDesktopRest=prone;daydreamRest=drift;
   groundSitScheduledAt=float.PositiveInfinity;
   desktopRestAvailableAt=Time.unscaledTime+DesktopRestCooldown;
   walksBeforeRest=0;
   if(!ambient&&!prone)RememberQuickAction(action.id);
   mind.Set("Rest",reason,15);
   return true;
  }

  void InterruptDesktopRest(string reason){
   groundSitScheduledAt=float.PositiveInfinity;
   if(activeDesktopRest!=null)motions.Stop(reason);
  }

  // A lying model extends beyond the normal standing click capsule.
  bool HitDesktopRestBody(Vector2 point){
   if(activeDesktopRest==null||motions.Playback==null)return false;
   var skeleton=motions.VisibleHumanoid;
   Vector2 ScreenPoint(HumanBodyBones bone){
    var p=camera3d.WorldToScreenPoint(skeleton.GetBoneTransform(bone).position);
    return new Vector2(p.x/Scale,(Screen.height-p.y)/Scale);
   }
   var hip=ScreenPoint(HumanBodyBones.Hips);
   var head=ScreenPoint(HumanBodyBones.Head);
   float radius=Mathf.Max(18,pet.Root.localScale.x*48);
   bool NearBoneSegment(Vector2 a,Vector2 b){
    var delta=b-a;
    float t=Mathf.Clamp01(Vector2.Dot(point-a,delta)/Mathf.Max(1,delta.sqrMagnitude));
    return (point-a-t*delta).sqrMagnitude<=radius*radius;
   }
   return NearBoneSegment(head,hip)||NearBoneSegment(hip,ScreenPoint(HumanBodyBones.LeftFoot))||
    NearBoneSegment(hip,ScreenPoint(HumanBodyBones.RightFoot));
  }

  bool TryDesktopRestCommand(string command,out string reply){
   bool side=command is "侧躺" or "侧躺一下" or "侧躺一会" or "侧卧撑头";
   bool drift=command is "坐地发呆" or "坐着发呆" or "坐地上发呆";
   bool prone=side||command is "趴着晃脚" or "趴着踢腿" or "趴下" or "趴一下" or "趴一会儿" or "趴一会" or "趴着" or "趴着休息";
   string role=prone?"lie":drift?"sit":command switch {
    "坐地上" or "坐下" or "坐一会儿" or "坐一会"=>"sit",
    "躺下" or "躺一下" or "躺一会儿" or "躺一会"=>"lie",
    _=>null
   };
   reply=null;
   if(role==null)return false;
   var action=GroundRestAction(role);
   if(action==null){reply="动作库里还没有这条完整的休息动作。";return true;}
   reply=PlayDesktopRest(action,prone:prone,side:side,drift:drift)?(prone?"好，我趴一会儿。":role=="lie"?"好，我躺一小会儿。":"好，我就在这儿坐一会儿。"):
    "等我回到桌面底部、周围有空位了再试吧。";
   return true;
  }
 }
}
