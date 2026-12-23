using System;
using System.Collections.Generic;
using UnityEngine;

namespace Mori {
 public sealed partial class So1MateApp {
  sealed class TravelTicket {
   internal CoreEvent request;
   internal CoreDecision result;
   internal bool ready;
   internal float until;
   internal DialogueWalk trip;
   internal string played;
  }
  TravelTicket travelTicket;
  float travelRate=1;
  bool WaitingForGait=>travelTicket!=null&&!travelTicket.ready;
  string TravelScene(){
   if(FlickJog)return "flick";
   if(FocusEdgeWalking)return focusEdgePhase==FocusEdgePhase.Returning?"focus_out":"focus_in";
   if(taskRunning)return "task";
   return dialogueWalk?.option.id switch{
    PeerMove=>"peer",GuideMove=>"guide",MoveIcon=>"icon",MoveCloser=>"closer",MoveAway=>"away",
    null=>"ambient",_=>"dialogue"
   };
  }
  bool TravelAllowed(ActionProfile item,bool run){
   if(item==null||item.skipTravel||item.restSequence)return false;
   int index=TravelStyles.FromKey(item.packKey);
   return index>0&&(index>6)==run&&MotionApproved(memory.Avatar(Settings.avatarId),item.id);
  }
  void ChooseTravel(bool run){
   travelRate=1;
   var styles=new List<string>(6);
   if(Settings.avatarId=="builtin")
    foreach(var action in memory.Value.actions)
     if(TravelAllowed(action,run))styles.Add(TravelStyles.Token(action));
   float distance=FocusEdgeWalking?Mathf.Abs(FocusEdgeDistance(feet.x)-
    (focusEdgePhase==FocusEdgePhase.Returning?FocusSafeInset:FocusBodyHeight*.48f)):Vector2.Distance(feet,goal);
   if(FlickJog)distance=flickHorizon;
   var request=new CoreEvent{id=Guid.NewGuid().ToString("N"),kind="gait",persona=memory.CurrentPersonaId,
    avatar=Settings.avatarId,quiet=mind.Quiet||QuietCompany||DesktopObservationQuiet,
    distance=distance,gait=new GaitQuery{scene=TravelScene(),running=run,styles=styles.ToArray()}};
   var ticket=travelTicket=new TravelTicket{request=request,trip=dialogueWalk,until=Time.realtimeSinceStartup+.12f};
   if(styles.Count==0||emotionCore?.Ready!=true||!emotionCore.Gaits){ticket.ready=true;return;}
   emotionCore.Send(request,r=>{
    if(ticket!=travelTicket||ticket.ready||!Current(request)||ticket.trip!=dialogueWalk)return;
    if(Time.realtimeSinceStartup<ticket.until&&r?.kind=="gait"&&Array.IndexOf(request.gait.styles,r.intent)>=0)ticket.result=r;
    ticket.ready=true;
   });
  }
  void DriveTravel(bool walk,bool run){
   bool changed=walk!=requestedWalk||run!=requestedFocusJog||
    travelTicket!=null&&(!Current(travelTicket.request)||travelTicket.trip!=dialogueWalk);
   if(changed){
    requestedWalk=walk;requestedFocusJog=run;
    travelTicket=null;travelRate=1;
    if(!walk&&!run){motions.StopAutomatic();return;}
    ChooseTravel(run);
   }
   var ticket=travelTicket;
   if(ticket==null||ticket.played!=null)return;
   if(!ticket.ready&&Time.realtimeSinceStartup<ticket.until)return;
   ticket.ready=true;
   travelStart=Time.time;
   var request=ticket.request;
   var reply=ticket.result;
   string style=reply?.intent??(run?"jog":"stroll");
   ActionProfile selected=null;
   if(Settings.avatarId=="builtin"){
    foreach(var a in memory.Value.actions){
     if(TravelStyles.Token(a)!=style||!TravelAllowed(a,run))continue;
     selected=a;break;
    }
   }
   // The ticket is consumed before playback. A late reply can never change
   // the feet in mid-stride or restart a trip after a grab or avatar switch.
   ticket.played=selected==null?"legacy":style;
   if(selected!=null){
    if(reply?.gaitPace is >=.85f and <=1.15f)travelRate=reply.gaitPace;
    motions.Play(-1,Debug.LogWarning,automaticWalk:true,customPath:memory.AssetPath(selected.id,".vrma"),
     packKey:selected.packKey,onStarted:()=>{
      if(travelTicket!=ticket||!Current(request))return;
      if(reply!=null)emotionCore.Send(new CoreEvent{kind="gait_started",id=Guid.NewGuid().ToString("N"),
       parentId=request.id,persona=request.persona,avatar=request.avatar,selection=style});
      if(!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("MORI_TEST_PROFILE")))
       Debug.Log($"GAIT_STYLE {request.gait.scene} {reply?.gaitMood??"fallback"} {style} {selected.label}");
     });
   }else if(run&&System.IO.File.Exists(ApplicationAsset("So1MateMotions/VRMA_Focus_Jog.vrma")))
    motions.Play(-1,Debug.LogWarning,automaticWalk:true,customPath:ApplicationAsset("So1MateMotions/VRMA_Focus_Jog.vrma"));
   else if(walk&&MotionApproved(memory.Avatar(Settings.avatarId),DesktopMotions.BuiltInId(1)))motions.Play(1,_=>{},automaticWalk:true);
   else motions.StopAutomatic();
  }
 }
}
