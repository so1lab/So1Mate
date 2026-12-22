using UnityEngine;
using B=UnityEngine.HumanBodyBones;

namespace Mori {
 // These beats are authored in normalized time. Ends fade before the ordinary pose resumes.
 internal static class BeatCurve {
  internal static float Rise(float t,float a,float b)=>Mathf.SmoothStep(0,1,Mathf.InverseLerp(a,b,t));
  internal static float Hold(float t,float a,float b,float c,float d)=>Rise(t,a,b)*(1-Rise(t,c,d));
 }
 public sealed partial class So1MateApp {
  float studyStart=-1,studyLevel,listenSince=-1;
  Vector2 studyAim;
  bool ledgeListened;
  bool TryNamedDaily(string text){
   var label=text;
   if(GestureMemory.TryName(text,out var name,out var kind)&&kind=="action")label=name;
   var entry=System.Array.Find(DailySet,item=>item.label==label||"daily."+item.id==label);
   if(entry.id==0||memory.Value.actions.Exists(a=>a.label==label))return false;
   var plan=PlanGestures(text);
   var hint=plan.actions.Find(h=>h.id=="daily."+entry.id);
   if(hint==null){
    ShowChatLine(DailyLedgeOnly(entry.id)&&!perched?"要先坐上窗沿。":"现在这个姿势不方便做这个动作。","本机 · 动作与表情");
    return true;
   }
   hint.named=hint.requested=true;
   var owner=currentResponse;
   owner.goal="named_gesture";owner.pendingBody=BodyGoal("play_asset",hint.id,"none","named_asset");
   if(ApplyChatGesture(plan,null,hint.id,owner))
    StartCoroutine(PublishAfterGesture(owner,hint,shown=>ShowChatLine(shown==null?"动作没能开始。":"（"+shown+"）","本机 · 动作与表情")));
   else ShowChatLine("动作没能开始。","本机 · 动作与表情");
   return true;
  }
  void AttendPosture(){
   if(proneDesktopRest&&(desktopEditing||ListeningNow)&&!holdDialoguePose&&!mind.Quiet)motions.ListenOnSide();
   if(!perched||!(desktopEditing||ListeningNow)||holdDialoguePose){
    listenSince=-1;ledgeListened=false;return;
   }
   if(listenSince<0)listenSince=Time.time;
   if(!ledgeListened&&Time.time-listenSince>1.6f&&SafeDaily&&!QuietCompany&&CanNod&&
      dailyId==0&&seatedGesture==SeatedGesture.None&&Time.time>=seatStarted+seatDuration)
    ledgeListened=StartDaily(21);
  }

  // A moving target is sampled each frame, rather than captured at the beginning of the pose.
  void ShapeAttention(ref Vector2 gaze,ref PetBody.ScreenPose body,ref ContactPose contact){
   if(focusEdgePhase==FocusEdgePhase.Tucked&&!dragging){
    float open=BeatCurve.Rise(focusPeek,.16f,.94f);
    body.wall=open;body.wallSide=focusEdgeSide;
    body.toWall=(FocusSideX(5)-feet.x)/95f;
    gaze=new Vector2(-focusEdgeSide*.79f,.08f);
    body.eyes=new Vector2(gaze.x*open,0);
    body.twist-=focusEdgeSide*13*open;body.bend+=open*4;
    contact.lean-=focusEdgeSide*9*open;
    studyLevel=0;studyStart=-1;return;
   }
   if(!SafeDaily||perched||QuietCompany||dailyId!=0&&dailyId!=13||mind.State=="Walk"||TaskBusy){
    studyStart=-1;studyLevel=0;return;
   }
   bool active=Time.time<pointAtUntil&&(guidance==null||guidance.reached);
   if(active){
    if(studyStart<0)studyStart=Time.time;
    var delta=(iconPoint-feet)/Mathf.Max(1,95*pet.Root.lossyScale.y);
    Vector2 target=new Vector2(Mathf.Clamp(delta.x/1.15f,-1,1),Mathf.Clamp((-delta.y-2.14f)/1.75f,-1,.55f));
    studyAim=Vector2.Lerp(studyAim,target,1-Mathf.Exp(-Time.deltaTime*13));
   }else studyStart=-1;
   float age=Time.time-studyStart;
   float watch=active?1-BeatCurve.Rise(age,1.14f,1.72f):0;
   if(active&&guidance?.follow!=null)watch=1-BeatCurve.Hold(age,1.14f,1.72f,2.1f,2.65f);
   studyLevel=Mathf.MoveTowards(studyLevel,watch,Time.deltaTime*3);
   if(studyLevel<=0)return;
   float lean=studyLevel*BeatCurve.Rise(age,.12f,.55f);
   body.bend+=lean*(8+16*Mathf.Max(0,-studyAim.y));
   body.turn-=studyAim.x*lean*17;body.twist+=studyAim.x*lean*13;
   contact.lean-=studyAim.x*lean*4;
   if(dailyId!=13){
    gaze=Vector2.Lerp(gaze,studyAim,studyLevel);
    body.eyes=studyAim*watch;
   }
  }

  void ResponseStyle(DailyPose pose,ref Vector2 gaze,ref float nod,ref ContactPose face,ref PetBody.ScreenPose body){
   float t=pose.phase,w=pose.weight;
   switch(pose.id){
    case -19:{
     float wait=BeatCurve.Hold(t,.03f,.26f,.47f,.7f),offer=BeatCurve.Hold(t,.4f,.61f,.78f,1);
     face.lean+=12*wait-5*offer;nod+=4*wait-6*offer;
     body.twist-=wait*4;body.turn+=10*offer;body.bend+=6*offer;
     gaze=Vector2.Lerp(gaze,new Vector2(-.62f*wait,.49f*wait),w);
     body.eyes=new Vector2(-.65f*wait,.55f*wait);break;
    }
    case -20:{
     float hold=BeatCurve.Hold(t,0,.14f,.36f,.5f),laugh=BeatCurve.Hold(t,.29f,.47f,.68f,.91f);
     float shake=Mathf.Sin(t*57)*hold,rock=Mathf.Sin(t*42)*laugh;
     body.bend+=hold*6+shake*2.6f+laugh*23+rock*5;
     body.twist+=4*hold-6*laugh;face.lean+=6*hold+4*rock;
     face.smile+=w*.83f;face.blink=Mathf.Max(face.blink,laugh*.93f);
     nod+=hold*3-laugh*7+rock*4;
     body.eyes=Vector2.zero;gaze*=1-w;break;
    }
    case -21:{
     float settle=BeatCurve.Hold(t,.04f,.31f,.8f,.99f);
     body.bend+=settle*21;body.twist-=settle*8;
     face.lean-=settle*13;face.smile+=.22f*settle;
     nod+=settle*(-5+5*BeatCurve.Hold(t,.54f,.6f,.62f,.71f));
     gaze=Vector2.Lerp(gaze,new Vector2(.18f,.34f),settle);body.eyes=gaze*settle;break;
    }
    case -22:{
     float spin=BeatCurve.Hold(t,0,.2f,.48f,.84f);
     body.turn+=pose.side*18*spin;body.bend+=BeatCurve.Hold(t,0,.15f,.25f,.5f)*8;
     gaze=Vector2.Lerp(gaze,new Vector2(-pose.side*spin,.17f),w);
     body.eyes=new Vector2(-pose.side*spin,.12f)*w;face.lean+=7*pose.side*w;break;
    }
   }
  }
 }

 public sealed partial class PetBody {
  void ResponseAxes(DailyPose p,ref Vector3 a,ref Vector3 b,ref Vector3 c,ref Vector3 d){
   float t=p.phase,w=p.weight;
   switch(p.id){
    case -19:{
     float lift=BeatCurve.Hold(t,.05f,.27f,.42f,.66f);
     float open=BeatCurve.Hold(t,.40f,.61f,.78f,.97f);
     c=Vector3.Slerp(c,new Vector3(-leftSide*.60f,-.8f,.28f),w);
     d=Vector3.Slerp(d,new Vector3(leftSide*.32f,.92f,.39f),lift);
     d=Vector3.Slerp(d,new Vector3(-leftSide*.7f,.48f,.94f),open);
     a=Vector3.Slerp(a,new Vector3(leftSide*.45f,-.9f,-.07f),open);
     b=Vector3.Slerp(b,new Vector3(-leftSide*.31f,-.85f,.45f),open);break;
    }
    case -20:{
     float bend=BeatCurve.Hold(t,.28f,.53f,.78f,.98f);
     c=Vector3.Slerp(c,new Vector3(-leftSide*.64f,-.79f,.4f),w);
     d=Vector3.Slerp(d,new Vector3(leftSide*.62f,.77f,.28f),w);
     a=Vector3.Slerp(a,new Vector3(leftSide*.48f,-1,.31f),w);
     b=Vector3.Slerp(b,new Vector3(-leftSide*.97f,.26f,.36f),w);
     d=Vector3.Slerp(d,new Vector3(leftSide*.73f,.55f,.42f),bend);break;
    }
    case -21:{
     float s=BeatCurve.Hold(t,.06f,.29f,.8f,.99f);
     c=Vector3.Slerp(c,new Vector3(-leftSide*.17f,-.91f,.62f),s);
     d=Vector3.Slerp(d,new Vector3(leftSide*.14f,.98f,-.12f),s);break;
    }
   }
  }
  void CloseToFace(DailyPose p){
   var a=animator.GetBoneTransform(B.RightUpperArm);
   var b=animator.GetBoneTransform(B.RightLowerArm);
   var h=animator.GetBoneTransform(B.RightHand);
   if(!a||!b||!h)return;
   float t=p.phase;
   if(p.id==-19){
    float offer=BeatCurve.Hold(t,.42f,.58f,.79f,.98f);
    if(rightHandRig!=null){
     var fingers=(h.position-b.position).normalized;
     var normal=Vector3.ProjectOnPlane(Vector3.up,fingers);
     if(normal.sqrMagnitude>.02f)h.rotation=Quaternion.Slerp(h.rotation,
      Quaternion.LookRotation(normal,fingers)*Quaternion.Inverse(rightHandRig.frame),offer*.94f);
    }
    return;
   }
   bool seated=p.id==-21;
   if(!seated&&p.id!=-20)return;
   float hold=BeatCurve.Hold(t,.055f,.26f,seated?.79f:.68f,.96f);
   float radius=FaceRadiusWorld;
   var target=FaceCenterWorld+radius*(seated?new Vector3(-.195f-.14f*Fit.Weight,-.55f-.49f*Fit.Weight,-.26f):new Vector3(-.24f,-.37f,-.52f));
   var pole=Vector3.left;
   if(seated){
    var knee=animator.GetBoneTransform(B.RightLowerLeg);
    var support=knee.position+Vector3.up*Root.lossyScale.y*.09f;
    pole=(support-a.position).normalized;
   }
   ReachHand(a,b,h,target,Vector3.up,pole,hold);
   if(rightHandRig!=null){
    var axis=seated?(Vector3.up+(.42f-.24f*Fit.Weight)*Vector3.right).normalized:(Vector3.up+Vector3.right*.94f).normalized;
    var palm=seated?(Vector3.right+Vector3.forward*.44f).normalized:Vector3.forward;
    h.rotation=Quaternion.Slerp(h.rotation,Quaternion.LookRotation(palm,axis)*Quaternion.Inverse(rightHandRig.frame),hold*.91f);
   }
  }
  void PeekAtEdge(ScreenPose screen){
   if(screen.wall<=0)return;
   bool left=screen.wallSide*leftSide*model.right.x<0;
   var a=animator.GetBoneTransform(left?B.LeftUpperArm:B.RightUpperArm);
   var b=animator.GetBoneTransform(left?B.LeftLowerArm:B.RightLowerArm);
   var h=animator.GetBoneTransform(left?B.LeftHand:B.RightHand);
   var palm=left?leftHandRig:rightHandRig;
   float scale=Root.lossyScale.y;
   var pt=Root.position+Vector3.right*screen.toWall+Vector3.up*(1.43f*scale)+Vector3.back*.48f*scale;
   ReachHand(a,b,h,pt,Vector3.up,-Vector3.right*screen.wallSide,screen.wall);
   if(palm!=null)h.rotation=Quaternion.Slerp(h.rotation,Quaternion.LookRotation(Vector3.right*screen.wallSide,Vector3.up)*Quaternion.Inverse(palm.frame),screen.wall);
  }
  void BrakeStep(DailyPose p){
   float t=p.phase;
   float u=BeatCurve.Rise(t,.06f,.56f);
   Root.rotation=Quaternion.Euler(0,Mathf.LerpAngle(p.initialYaw,-7,u),0);
   float lift=BeatCurve.Hold(t,.025f,.17f,.21f,.39f);
   bool lead=p.side*leftSide*model.right.x>0;
   var fwd=model.forward;
   float stride=BeatCurve.Hold(t,0,.24f,.36f,.65f)*.17f;
   var l=approachLeft.Goal(Root,fwd,lead?stride:-stride*.3f,lead?lift*.32f:0);
   var r=approachRight.Goal(Root,fwd,lead?-stride*.3f:stride,lead?0:lift*.32f);
   float drop=Mathf.Max(approachLeft.Drop(l,Root.lossyScale.y),approachRight.Drop(r,Root.lossyScale.y));
   hips.position-=Vector3.up*drop*p.weight;
   approachLeft.Solve(Root,l,fwd,0,p.weight);approachRight.Solve(Root,r,fwd,0,p.weight);
  }
 }
}

