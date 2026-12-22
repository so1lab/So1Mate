using UnityEngine;
using B=UnityEngine.HumanBodyBones;
using static Mori.BeatCurve;

namespace Mori {
 // The same windows drive gaze, arm paths and hand orientation.
 internal static class Everyday {
  internal static float Duration(int clip)=>clip switch{
   -23=>4.1f,-24=>3.45f,-25=>3.36f,-26=>3.7f,-27=>3.16f,-28=>3.22f,-29=>2.8f,-30=>5.34f,-31=>2.58f,-32=>4.54f,_=>0
  };
  internal static float First(float t)=>Hold(t,.10f,.29f,.44f,.65f);
  internal static float Second(float t)=>Hold(t,.45f,.64f,.82f,.99f);
  internal static float Call(float t)=>Hold(t,.31f,.51f,.76f,.94f);
  internal static float Spring(float t)=>Hold(t,.26f,.41f,.42f,.57f);
  internal static float Dip(float t)=>Hold(t,.05f,.19f,.21f,.32f)+.71f*Hold(t,.46f,.56f,.58f,.7f);
  internal static float Shift(float t)=>Hold(t,.04f,.29f,.52f,.86f)-.39f*Hold(t,.59f,.75f,.79f,.98f);
  internal static float Stretch(float t)=>Hold(t,.48f,.65f,.76f,.96f);
 }
 public sealed partial class So1MateApp {
  float typingAt=-1,casualDue=-1,casualNext,typingNext;
  bool casualSeat,typingSeen;
  // One small response per editing session. A long pause is not a new session.
  void CompanionPause(){
   bool writing=desktopEditing&&!perched&&!ListeningNow;
   if(!writing){typingAt=-1;typingSeen=false;}
   else if(typingAt<0)typingAt=Time.time;
   bool available=SafeDaily&&!QuietCompany&&!TaskBusy&&!DesktopObservationQuiet&&dailyId==0&&
    !placedHigh&&!carrying&&guidance==null&&!motions.Busy&&!QuestionPinned&&
    !gestureAwake&&Time.time>=pointAtUntil&&Time.time>=dialogueNodUntil&&
    !session.WaitingForReply&&(currentResponse==null||!Voicing(currentResponse))&&CanNod&&
    (perched?CanUseSeatedGesture&&Time.time>=seatStarted+seatDuration&&seatedGesture==SeatedGesture.None:mind.State=="Idle");
   if(!available||writing||DesktopEngaged||!Settings.autonomous||!mind.Autonomous||ListeningNow){
    casualDue=-1;
    if(available&&writing&&!typingSeen&&Time.time>=typingNext&&Time.time-typingAt>1.35f&&Time.time-typingAt<3.5f&&StartDaily(24)){
     typingSeen=true;typingNext=Time.time+32;
    }
    return;
   }
   if(casualDue<0||casualSeat!=perched){casualDue=Time.time+(perched?85:47);casualSeat=perched;}
   if(Time.time<casualNext||Time.time<casualDue)return;
   if(StartDaily(perched?30:23,null,null,lifeSide)){
    casualNext=Time.time+(perched?235:125);
    casualDue=-1;
   }
  }
  void EverydayStyle(DailyPose p,ref Vector2 gaze,ref float nod,ref ContactPose face,ref PetBody.ScreenPose body){
   float t=p.phase,w=p.weight,x=0,y=0;
   switch(p.id){
    case -23:{
     float s=Everyday.Shift(t)*p.side;
     body.twist-=s*6;face.lean+=s*5;nod+=2*w;
     x=.64f*s;y=.1f*s;face.blink=Mathf.Max(face.blink,Hold(t,.52f,.55f,.56f,.61f));break;
    }
    case -24:{
     float tip=Hold(t,.16f,.39f,.52f,.82f);
     face.smile+=.23f*w;body.bend+=7*tip;face.lean-=8*tip;
     nod+=4*Hold(t,.58f,.65f,.66f,.75f)-tip*3;y=.3f*tip;break;
    }
    case -25:{
     float thought=Hold(t,.03f,.19f,.3f,.53f);
     x=-.62f*thought;y=.42f*thought;
     body.turn+=7*thought-9*Everyday.Second(t);body.bend+=Everyday.Second(t)*7;
     face.lean+=6*thought;nod+=5*Hold(t,.52f,.61f,.63f,.76f);break;
    }
    case -26:{
     float a=Hold(t,.02f,.16f,.32f,.51f),b=Hold(t,.39f,.54f,.69f,.84f);
     x=b-a;y=-(a+b)*.49f;
     body.turn+=12*(Everyday.First(t)-Everyday.Second(t));face.lean+=7*x;
     nod+=3*(a+b)-4*Hold(t,.75f,.84f,.85f,.98f);break;
    }
    case -27:{
     float lift=Everyday.Call(t);
     x=.12f*w;y=.48f*lift;body.turn+=9*lift;body.twist+=9*lift;
     face.lean-=7*lift;face.smile+=.68f*w;nod-=lift*6;break;
    }
    case -28:{
     float proud=Hold(t,.08f,.28f,.55f,.87f);
     x=.97f*Hold(t,.06f,.25f,.47f,.66f)-.47f*Hold(t,.54f,.65f,.74f,.9f);
     body.turn-=proud*20;body.twist+=proud*8;face.lean-=9*proud;nod-=11*proud;
     face.smile+=.64f*w;face.blink=Mathf.Max(face.blink,.89f*Hold(t,.32f,.38f,.46f,.54f));break;
    }
    case -29:{
     float jump=Everyday.Spring(t),dip=Everyday.Dip(t);
     body.bend+=dip*14-jump*5;body.turn+=13*Hold(t,0,.18f,.22f,.43f)-10*jump;
     face.lean+=10*Hold(t,.36f,.53f,.75f,.97f);face.smile+=.86f*w;
     face.blink=Mathf.Max(face.blink,.9f*Hold(t,.34f,.4f,.48f,.59f));nod+=5*dip-jump*7;break;
    }
    case -30:{
     float high=Everyday.Stretch(t),turn=Hold(t,0,.1f,.16f,.27f)-Hold(t,.24f,.33f,.41f,.52f);
     body.turn+=turn*14;body.bend+=5*w-14*high;face.lean+=6*turn+6*high;
     nod+=6*w-13*high;face.blink=Mathf.Max(face.blink,.94f*Hold(t,.55f,.63f,.76f,.87f));
     face.smile+=.38f*high;x=-.4f*turn;break;
    }
   }
   gaze=Vector2.Lerp(gaze,new Vector2(x,y),w);body.eyes=new Vector2(x,y)*w;
  }
 }

 public sealed partial class PetBody {
  void EverydayAxes(DailyPose p,ref Vector3 a,ref Vector3 b,ref Vector3 c,ref Vector3 d){
   float t=p.phase,w=p.weight;
   Vector3 Axis(Vector3 now,float side,float x,float y,float z,float k)=>
    Vector3.Slerp(now,new Vector3(x*side*leftSide,y,z).normalized,k);
   switch(p.id){
    case -23:{
     float swing=Everyday.Shift(t)*p.side;
     a=Axis(a,1,.36f,-1,.17f*swing,w);b=Axis(b,1,-.21f,-1,.25f,w);
     c=Axis(c,-1,.36f,-1,-.17f*swing,w);d=Axis(d,-1,-.21f,-1,.24f,w);break;
    }
    case -24:{
     float l=Hold(t,.04f,.26f,.81f,.97f),r=Hold(t,.11f,.32f,.74f,.94f);
     a=Axis(a,1,.19f,-1,.48f,l);b=Axis(b,1,-.86f,-.45f,.58f,l);
     c=Axis(c,-1,.13f,-1,.61f,r);d=Axis(d,-1,-.91f,-.26f,.5f,r);break;
    }
    case -25:{
     float open=Everyday.Second(t);
     a=Axis(a,1,.12f,-1,.63f,w);b=Axis(b,1,-1,.26f,.28f,w);
     c=Axis(c,-1,.22f,-.88f,.69f,w);d=Axis(d,-1,-.21f,.85f,.58f,w);
     c=Axis(c,-1,.53f,-.85f,.69f,open);
     d=Axis(d,-1,.55f,.42f,.91f,open);break;
    }
    case -26:{
     float l=Everyday.Second(t),r=Everyday.First(t);
     a=Axis(a,1,.77f,-.85f,.25f,l);b=Axis(b,1,.48f,.56f,.79f,l);
     c=Axis(c,-1,.77f,-.85f,.25f,r);d=Axis(d,-1,.49f,.54f,.79f,r);break;
    }
    case -27:{
     float up=Everyday.Call(t);
     float wave=Mathf.Sin(33*t)*.58f;
     c=Axis(c,-1,.92f,-.26f,.48f,w);
     c=Axis(c,-1,.85f,.98f,.26f,up);
     d=Axis(d,-1,.21f+wave,.94f,.32f,w);
     a=Axis(a,1,.42f,-1,.13f,up);b=Axis(b,1,-.59f,-.71f,.5f,up);break;
    }
    case -28:{
     c=Axis(c,-1,.88f,-.89f,.06f,w);d=Axis(d,-1,-.92f,-.45f,.61f,w);
     a=Axis(a,1,.45f,-1,-.12f,w);b=Axis(b,1,-.28f,-1,.04f,w);break;
    }
    case -29:{
     float open=Hold(t,.20f,.41f,.65f,.97f);
     a=Axis(a,1,.57f,-.8f,-.26f,w);b=Axis(b,1,-.4f,.53f,.86f,w);
     c=Axis(c,-1,.52f,-.78f,-.28f,w);d=Axis(d,-1,-.42f,.48f,.81f,w);
     a=Axis(a,1,.95f,-.17f,.44f,open);b=Axis(b,1,.74f,.18f,.72f,open);
     c=Axis(c,-1,.88f,.44f,.45f,open);d=Axis(d,-1,.31f,.85f,.44f,open);break;
    }
    case -30:{
     float l=Hold(t,.02f,.12f,.17f,.28f),r=Hold(t,.23f,.33f,.41f,.52f),high=Everyday.Stretch(t);
     a=Axis(a,1,-.68f,-.31f,.79f,l);b=Axis(b,1,-1,.24f,.08f,l);
     c=Axis(c,-1,.39f,-1,.74f,l);d=Axis(d,-1,-.45f,1,.23f,l);
     c=Axis(c,-1,-.68f,-.31f,.79f,r);d=Axis(d,-1,-1,.24f,.08f,r);
     a=Axis(a,1,.39f,-1,.74f,r);b=Axis(b,1,-.45f,1,.23f,r);
     float spread=Hold(t,.42f,.54f,.87f,.99f);
     a=Axis(a,1,1,-.4f,.31f,spread);b=Axis(b,1,.82f,.15f,.65f,spread);
     c=Axis(c,-1,1,-.4f,.31f,spread);d=Axis(d,-1,.82f,.15f,.65f,spread);
     a=Axis(a,1,.77f,.83f,.26f,high);b=Axis(b,1,.08f,1,.21f,high);
     c=Axis(c,-1,.77f,.83f,.26f,high);d=Axis(d,-1,.08f,1,.21f,high);break;
    }
   }
  }

  Vector3 EverydayOffset(DailyPose p){
   float t=p.phase;
   float shift=p.id switch{-23=>.084f*Everyday.Shift(t)*p.side,-28=>-.059f*p.weight,_=>0};
   float spring=p.id==-29?Everyday.Spring(t)*.135f-Everyday.Dip(t)*.084f:0;
   return hips.parent.InverseTransformVector(new Vector3(shift,spring,0)*Root.lossyScale.y);
  }
  void EverydayFinish(DailyPose p){
   float t=p.phase;
   if(p.id is -23 or -28 or -29){
    var forward=model.forward;
    float hop=p.id==-29?Everyday.Spring(t):0;
    var l=approachLeft.Goal(Root,forward,0,hop*.55f);
    var r=approachRight.Goal(Root,forward,0,hop*.62f);
    approachLeft.Solve(Root,l,forward,hop*13,p.weight);
    approachRight.Solve(Root,r,forward,hop*19,p.weight);
    if(p.id==-28)seatedArms.HandsOnHips(model,0,p.weight);
    if(p.id!=-29)return;
   }
   void Palm(bool left,float strength,Vector3 normal){
    var rig=left?leftHandRig:rightHandRig;
    if(rig==null||strength<.001f)return;
    var h=animator.GetBoneTransform(left?B.LeftHand:B.RightHand);
    var b=animator.GetBoneTransform(left?B.LeftLowerArm:B.RightLowerArm);
    if(!b||!h)return;
    var axis=(h.position-b.position).normalized;
    var n=Vector3.ProjectOnPlane(normal,axis);
    if(n.sqrMagnitude>.05f)h.rotation=Quaternion.Slerp(h.rotation,Quaternion.LookRotation(n,axis)*Quaternion.Inverse(rig.frame),strength);
   }
   if(p.id==-24){
    var a=animator.GetBoneTransform(B.LeftUpperArm);var c=animator.GetBoneTransform(B.RightUpperArm);
    var b=animator.GetBoneTransform(B.LeftLowerArm);var d=animator.GetBoneTransform(B.RightLowerArm);
    var l=animator.GetBoneTransform(B.LeftHand);var r=animator.GetBoneTransform(B.RightHand);
    if(!a||!b||!l||!c||!d||!r)return;
    var span=Vector3.Distance(a.position,b.position)+Vector3.Distance(b.position,l.position);
    var offset=(a.position-c.position).normalized;
    var mid=(a.position+c.position)*.5f+span*(model.forward*.57f-Vector3.up*.56f);
    ReachHand(a,b,l,mid+span*(offset*.119f-Vector3.up*.084f),Vector3.up,offset,Hold(t,.04f,.26f,.81f,.97f));
    ReachHand(c,d,r,mid+span*(-offset*.13f+model.forward*.115f),Vector3.up,-offset,Hold(t,.11f,.32f,.74f,.94f));
   }
   if(p.id==-25){
    var a=animator.GetBoneTransform(B.LeftUpperArm);var b=animator.GetBoneTransform(B.LeftLowerArm);
    var l=animator.GetBoneTransform(B.LeftHand);var elbow=animator.GetBoneTransform(B.RightLowerArm);
    if(a&&b&&l&&elbow){
     var offset=(a.position-elbow.position).normalized;
     var anchor=elbow.position+(offset*.084f-Vector3.up*.035f+model.forward*.042f)*Root.lossyScale.y;
     ReachHand(a,b,l,anchor,Vector3.up,offset,Hold(t,.06f,.28f,.42f,.67f));
    }
    Palm(false,Everyday.Second(t),Vector3.up);
   }
   if(p.id==-26){Palm(false,Everyday.First(t),Vector3.up);Palm(true,Everyday.Second(t),Vector3.up);}
   if(p.id is -27 or -29)Palm(false,p.weight,model.forward);
  }
 }
}

