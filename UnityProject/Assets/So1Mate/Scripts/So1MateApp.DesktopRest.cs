using System.Linq;
using UnityEngine;

namespace Mori {
 public sealed partial class So1MateApp {
  const float DesktopRestCooldown=90;
  string activeDesktopRest;
  bool ambientDesktopRest;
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
    PlayDesktopRest(action,true);
  }

  bool PlayDesktopRest(ActionProfile action,bool ambient=false,float resumeProgress=0){
   string role=action.desktopRestRole??PetMemory.DesktopRestRole(action.label);
   if(!RestFitsDesktop(role))return false;
   var reason=role=="lie"?"在桌面躺一小会儿。":"在桌面坐一小会儿。";
   if(!TryPlay(action.id,reason,ActionPlayback.Once,result=>{
    if(activity?.clip==action.id&&activity.phase=="running")EndActivity(result,result=="completed");
    FinishConversationSeat(result);
    activeDesktopRest=null;ambientDesktopRest=false;
    if(mind.State=="Rest")mind.Set("Idle",result=="completed"?"休息好了。":"结束休息。",3);
   },()=>motions.ResumeRest(resumeProgress))||!motions.ManualBusy)return false;
   activeDesktopRest=action.id;ambientDesktopRest=ambient;
   groundSitScheduledAt=float.PositiveInfinity;
   desktopRestAvailableAt=Time.unscaledTime+DesktopRestCooldown;
   walksBeforeRest=0;
   if(!ambient)RememberQuickAction(action.id);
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
   string role=command switch {
    "坐地上" or "坐下" or "坐一会儿" or "坐一会"=>"sit",
    "躺下" or "躺一下" or "躺一会儿" or "躺一会"=>"lie",
    _=>null
   };
   reply=null;
   if(role==null)return false;
   var action=GroundRestAction(role);
   if(action==null){reply="动作库里还没有这条完整的休息动作。";return true;}
   reply=PlayDesktopRest(action)?(role=="lie"?"好，我躺一小会儿。":"好，我就在这儿坐一会儿。"):
    "等我回到桌面底部、周围有空位了再试吧。";
   return true;
  }
 }
}
