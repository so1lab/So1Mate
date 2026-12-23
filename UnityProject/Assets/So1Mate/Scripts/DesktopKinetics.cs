using UnityEngine;
using B=UnityEngine.HumanBodyBones;

namespace Mori {
 // An additive pass on the visible skeleton. Restore before the next VRM retarget,
 // and let MotionTransition blend the corrected pose (including during interruptions).
 [DefaultExecutionOrder(11005)]
 internal sealed partial class DesktopKinetics : MonoBehaviour {
  Transform root,hip,basis;
  PetBody.HandRig palmL,palmR;
  BodyFit fit;
  MotionTransition.Rig bones;
  MotionTransition.Pose source,bind;
  PetBody.ApproachLeg left,right;
  AnimationState clip;
  bool running,automatic,talking,applied,prone;
  float phase,length,sign,weight;
  Vector3 hipOrigin;
  Transform Bone(B b)=>bones.Bones[(int)b];
  float Leg=>Mathf.Min(left.Span,right.Span);
  internal void Bind(Transform stage,MotionTransition.Rig rig,BodyFit body){
   root=stage;fit=body;bones=rig;
   bind=new MotionTransition.Pose(rig);source=new MotionTransition.Pose(rig);
   basis=transform.parent;
   palmL=PetBody.MeasureHand(true,Bone);palmR=PetBody.MeasureHand(false,Bone);
   left=new PetBody.ApproachLeg(Bone,basis,true);
   right=new PetBody.ApproachLeg(Bone,basis,false);
   hip=Bone(B.Hips);
   hipOrigin=transform.InverseTransformPoint(hip.position);
   BindGait();
   sign=Mathf.Sign(transform.InverseTransformVector(Bone(B.LeftUpperArm).position-Bone(B.RightUpperArm).position).x);
   enabled=false;
  }
  internal void Begin(int index,string name,AnimationState state,bool auto){
   clip=state;automatic=auto;running=name=="VRMA_Focus_Jog";talking=index==3;daydream=flutter=prone=false;
   length=running?1.82f:1.16f;
   phase=running?.11f:.20f;weight=1;
   BeginGait(name);
   enabled=AuthoredGait||talking||running||index==1;
  }
  internal void RestOnElbows(bool playful){flutter=playful;prone=true;listen=0;requested=false;proneBase??=new MotionTransition.Pose(bones);enabled=true;}
  internal void Restore(){
   if(!applied)return;
   Write(source);
   applied=false;
  }
  void Write(MotionTransition.Pose pose){
   for(int i=0;i<pose.Rotations.Length;i++)
    if(pose.Available[i])bones.Bones[i].localRotation=pose.Rotations[i];
   hip.localPosition=pose.Hips;
  }
  internal void End(){Restore();enabled=false;clip=null;}
  internal bool Advance(float pixelsPerSecond){
   if(!enabled||!automatic||clip==null||Leg<.001f)return false;
   // One cycle includes both steps. Vary cadence with leg length and actual displacement.
   float distance=pixelsPerSecond/Mathf.Max(1,95*root.lossyScale.y*Leg);
   float rate=distance/length;
   if(AuthoredGait){
    float effort=Mathf.InverseLerp(running?.44f:.27f,running?2.16f:.84f,distance);
    weight=Mathf.MoveTowards(weight,effort,Time.deltaTime*7);
    phase=Mathf.Repeat(phase+rate*Time.deltaTime,2);
    SampleTravel();
    return true;
   }
   phase=Mathf.Repeat(phase+rate*Time.deltaTime,1);
   clip.speed=rate*clip.length;
   weight=Mathf.MoveTowards(weight,Mathf.Clamp01(distance/(running?1.35f:.58f)),Time.deltaTime*5);
   return true;
  }
  void LateUpdate(){
   if(clip==null)return;
   source.Read(bones);applied=true;
   if(daydream){Daydream(Mathf.Clamp01(clip.normalizedTime));return;}
   if(prone){float t=Mathf.Clamp01(clip.normalizedTime);BellyRest(t);RollToListen(t);return;}
   float time=Mathf.Repeat(clip.normalizedTime,1);
   if(talking){Explain(time);return;}
   if(AuthoredGait){NaturalGait();return;}
   if(!automatic)phase=time;
   Step();
  }
  void Turn(B b,float pitch,float yaw=0,float tilt=0){
   var part=Bone(b);
   if(part!=null)part.rotation=transform.rotation*Quaternion.Euler(pitch,yaw,tilt)*Quaternion.Inverse(transform.rotation)*part.rotation;
  }
  void Aim(B a,B b,Vector3 direction){
   var start=Bone(a);var end=Bone(b);
   if(start==null||end==null)return;
   start.rotation=Quaternion.FromToRotation(end.position-start.position,transform.TransformDirection(direction))*start.rotation;
  }
  static float Pulse(float t,float a,float b,float c,float d)=>
   Mathf.SmoothStep(0,1,Mathf.InverseLerp(a,b,t))*(1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(c,d,t)));
  void Explain(float t){
   // Look to the side before offering the hand. Hold through the emphasis, settle last.
   float glance=Pulse(t,0,.13f,.25f,.49f);
   float offer=Pulse(t,.10f,.30f,.44f,.76f);
   float beat=Pulse(t,.46f,.57f,.58f,.71f);
   Turn(B.Spine,3*offer,7*offer,-2.8f*offer);
   Turn(B.Head,-4*glance+6*beat,13*glance-6*offer,4*offer);
   Turn(B.RightLowerArm,-11*offer+5*beat,0,5*offer);
   Turn(B.RightHand,-8*beat,0,-9*offer);
   var arm=Bone(B.RightUpperArm);
   var hand=Bone(B.RightHand);
   var elbow=Bone(B.RightLowerArm);
   var axis=transform.TransformDirection(new Vector3(-sign*.48f,-.84f,.33f));
   arm.rotation=Quaternion.Slerp(arm.rotation,Quaternion.FromToRotation(elbow.position-arm.position,axis)*arm.rotation,.65f*offer);
   var reach=transform.TransformDirection(new Vector3(-sign*.48f,.47f+.26f*beat,1));
   elbow.rotation=Quaternion.Slerp(elbow.rotation,Quaternion.FromToRotation(hand.position-elbow.position,reach)*elbow.rotation,.76f*offer);
  }
  struct Contact {internal Vector3 position;internal float pitch;}
  Contact Foot(PetBody.ApproachLeg leg,float t,Vector3 axis){
   float stance=running?.37f:.60f;
   float u=Mathf.Clamp01((t-stance)/(1-stance));
   // Cubic swing matches the backwards velocity at both ends of ground contact.
   float travel=stance*.5f-t;
   float lift=0,pitch=0;
   if(t>stance){
    travel=stance*(Mathf.SmoothStep(0,1,u)-.5f)-(1-stance)*u*(1-u)*(1-2*u);
    float arch=Mathf.Sin(u*Mathf.PI);
    lift=arch*arch*(1.32f-.64f*u)*(running?.91f:.31f);
    pitch=(running?37:17)*Pulse(u,0,.26f,.38f,.78f)-7*Pulse(u,.65f,.85f,.89f,1);
   }
   return new Contact{position=leg.Goal(basis,axis,travel*length,lift*weight),pitch=pitch*weight};
  }
  void Step(){
   Write(bind);
   float size=root.lossyScale.y,span=Leg*size;
   Vector3 forward=transform.forward;
   Vector3 axis=forward;
   if(automatic&&Mathf.Abs(forward.x)>.65f)axis.x=Mathf.Sign(forward.x);
   var a=Foot(left,phase,axis);var b=Foot(right,Mathf.Repeat(phase+.5f,1),axis);
   float cycle=2*Mathf.PI*phase;
   float cross=Mathf.Cos(cycle-(running?.15f:.27f))*weight;
   float shift=Mathf.Sin(cycle-.15f)*weight;
   float compression=.5f+.5f*Mathf.Cos(2*cycle-(running?1.8f:.54f));
   float side=(running?.023f:.042f)*sign*shift;
   float height=running?.059f-.127f*compression:-.020f-.048f*compression;
   hip.position=transform.TransformPoint(hipOrigin)+span*(transform.right*side+Vector3.up*height*weight);
   Turn(B.Hips,0,-sign*cross*(running?7:5),-2.4f*shift*sign);
   float drop=Mathf.Max(left.Drop(a.position,size),right.Drop(b.position,size));
   hip.position-=Vector3.up*drop;
   left.Solve(basis,a.position,forward,a.pitch,1);right.Solve(basis,b.position,forward,b.pitch,1);
   Turn(B.Spine,(running?12:4)*weight+compression*1.5f,sign*cross*(running?16:10),sign*shift*3.3f);
   Turn(B.Head,(running?-8:-3)*weight-2.7f*compression+1.8f*shift,
    sign*cross*(running?-7:-4)+2*shift,-shift*sign*2.8f);
   float swing=Mathf.Cos(cycle-.28f)*weight;
   Arm(true,-swing,sign);Arm(false,swing,-sign);
  }
  void Arm(bool l,float swing,float side){
   float width=Mathf.Clamp(fit.ArmOut*.76f,.16f,.54f);
   float upper=(running?-18:-5)+(running?39:20)*swing;
   float lower=upper+(running?82:21)+(running?5:4)*swing;
   B a=l?B.LeftUpperArm:B.RightUpperArm,b=l?B.LeftLowerArm:B.RightLowerArm,c=l?B.LeftHand:B.RightHand;
   Vector3 Dir(float degrees,float spread)=>new Vector3(side*spread,-Mathf.Cos(degrees*Mathf.Deg2Rad),Mathf.Sin(degrees*Mathf.Deg2Rad));
   Aim(a,b,Dir(upper,width));
   Aim(b,c,Dir(lower,running?-.09f:width*.27f));
   PetBody.RelaxHand(l?palmL:palmR,running?.78f:.32f);
  }
  // Keep the same rest clock when changing posture. Release before the get-up section.
  MotionTransition.Pose proneBase;
  float listen;
  bool requested;
  internal bool OnSide=>prone&&enabled&&listen>.52f;
  internal void ListenOnSide(){if(enabled&&prone&&clip!=null&&clip.normalizedTime<.66f)requested=true;}
  void RollToListen(float t){
   float want=requested?BeatCurve.Hold(t,.255f,.38f,.63f,.758f):0;
   listen=Mathf.MoveTowards(listen,want,Time.deltaTime*1.6f);
   if(t>=.77f)listen=0;
   if(listen<=0)return;
   float w=Mathf.SmoothStep(0,1,listen);
   proneBase.Read(bones);Write(bind);
   float scale=root.lossyScale.y;
   float breathe=Mathf.Sin(t*24);
   Vector3 along=Vector3.right;
   var fw=Vector3.back;
   var up=Vector3.up;
   hip.position=root.position+scale*(-along*.015f+up*.34f);
   hip.rotation=Quaternion.AngleAxis(-84,Vector3.forward)*Quaternion.FromToRotation(transform.forward,fw)*hip.rotation;
   void Roll(B name,float degrees){
    var part=Bone(name);if(part!=null)part.rotation=Quaternion.AngleAxis(degrees,Vector3.forward)*part.rotation;
   }
   Roll(B.Spine,21+1.6f*breathe);Roll(B.Chest,9);Roll(B.Neck,9);Roll(B.Head,21);
   var head=Bone(B.Head);
   head.rotation=Quaternion.AngleAxis(breathe*5,Vector3.up)*head.rotation;
   void Point(B a,B b,Vector3 v)=>Aim(a,b,transform.InverseTransformDirection(v));
   bool support=sign<0;
   for(int i=0;i<2;i++){
    bool l=i==0,under=l==support;
    B a=l?B.LeftUpperLeg:B.RightUpperLeg,b=l?B.LeftLowerLeg:B.RightLowerLeg,h=l?B.LeftFoot:B.RightFoot;
    Point(a,b,under?-along-up*.19f:-along+fw*.56f-up*.42f);
    Point(b,h,under?-along-fw*.08f-up*.11f:-along-fw*(.68f+.10f*breathe)-up*.21f);
    Roll(h,10);
   }
   var arm=support?B.LeftUpperArm:B.RightUpperArm;
   var elbow=support?B.LeftLowerArm:B.RightLowerArm;
   var hand=support?B.LeftHand:B.RightHand;
   var shoulder=Bone(arm);var hinge=Bone(elbow);var wrist=Bone(hand);
   float aLen=Vector3.Distance(shoulder.position,hinge.position);
   float fore=Vector3.Distance(hinge.position,wrist.position);
   float dy=Mathf.Clamp(shoulder.position.y-root.position.y-.09f*scale,.01f,aLen*.98f);
   float dx=Mathf.Sqrt(Mathf.Max(0,aLen*aLen-dy*dy));
   Point(arm,elbow,(along+fw*.43f).normalized*dx-up*dy);
   var cheek=head.position+fw*(fore*.38f)+along*(fore*.18f)+up*(fore*.04f);
   PetBody.ReachHand(shoulder,hinge,wrist,cheek,up,along+fw*.20f,.98f);
   var cradle=support?palmL:palmR;
   if(cradle!=null)wrist.rotation=Quaternion.LookRotation((up-along*.5f).normalized,(up*.50f+fw+along*.32f).normalized)*Quaternion.Inverse(cradle.frame);
   var high=support?B.RightUpperArm:B.LeftUpperArm;
   var forearm=support?B.RightLowerArm:B.LeftLowerArm;
   var other=support?B.RightHand:B.LeftHand;
   Point(high,forearm,-up*.58f-along*.90f+fw*.54f);
   Point(forearm,other,-up*.57f-along*.72f+fw*.15f);
   PetBody.RelaxHand(palmL,.27f);PetBody.RelaxHand(palmR,.27f);
   float bottom=Mathf.Min(hinge.position.y,Bone(other).position.y);
   bottom=Mathf.Min(bottom,Mathf.Min(left.ankle.position.y,right.ankle.position.y));
   hip.position+=up*(root.position.y+.094f*scale-bottom);
   for(int i=0;i<proneBase.Rotations.Length;i++)if(proneBase.Available[i])
    bones.Bones[i].localRotation=Quaternion.Slerp(proneBase.Rotations[i],bones.Bones[i].localRotation,w);
   hip.localPosition=Vector3.Lerp(proneBase.Hips,hip.localPosition,w);
   hip.position+=up*(.12f*scale*w*(1-w));
  }

  void BellyRest(float t){
   // Kneel, take weight on both forearms, then relax one ankle at a time.
   Write(bind);
   float kneel=Pulse(t,0,.13f,.87f,1),down=Pulse(t,.08f,.24f,.76f,.91f);
   float breathe=Mathf.Sin(t*17)*down,look=Pulse(t,.28f,.39f,.48f,.63f);
   float yaw=-32*Pulse(t,0,.18f,.82f,1);
   var center=transform.TransformPoint(hipOrigin);
   var forward=Quaternion.AngleAxis(yaw,Vector3.up)*transform.forward;
   float scale=root.lossyScale.y;
   hip.position=center+scale*(-forward*(.32f*kneel-.25f*down)-Vector3.up*Mathf.Lerp(0,root.InverseTransformPoint(center).y-.29f,kneel));
   Turn(B.Hips,23*kneel+63*down,yaw);
   void LocalTurn(B bone,float angle){
    var b=Bone(bone);
    if(b!=null)b.rotation=Quaternion.AngleAxis(angle,Vector3.Cross(Vector3.up,forward))*b.rotation;
   }
   LocalTurn(B.Spine,-9*down+breathe);
   LocalTurn(B.Chest,-6*down);
   LocalTurn(B.Neck,-13*down);
   LocalTurn(B.Head,-11*kneel-30*down);
   Turn(B.Head,0,16*look,5*look);
   for(int i=0;i<2;i++){
    bool l=i==0;float side=l?sign:-sign;
    float kick=Pulse(t,l?.27f:.37f,l?.36f:.45f,l?.38f:.49f,l?.49f:.61f)+.68f*Pulse(t,l?.58f:.61f,l?.67f:.69f,.70f,.76f);
    if(flutter)kick=Scull(t,l)*1.33f;
    B thigh=l?B.LeftUpperLeg:B.RightUpperLeg,knee=l?B.LeftLowerLeg:B.RightLowerLeg,foot=l?B.LeftFoot:B.RightFoot;
    B arm=l?B.LeftUpperArm:B.RightUpperArm,elbow=l?B.LeftLowerArm:B.RightLowerArm,hand=l?B.LeftHand:B.RightHand;
    void Point(B start,B end,float angle,float outwards){
     float r=angle*Mathf.Deg2Rad;
     Aim(start,end,Quaternion.Euler(0,yaw,0)*new Vector3(outwards*side,-Mathf.Cos(r),Mathf.Sin(r)));
    }
    Point(thigh,knee,54*kneel-135*down,.09f*down);
    Point(knee,foot,-83*kneel-50*down-30*kick,.095f*down);
    LocalTurn(foot,27*kneel+12*kick);
    Point(arm,elbow,35*kneel-22*down,.38f-.23f*down);
    Point(elbow,hand,62*kneel+72*down,-.24f*down+.16f*(1-down));
    PetBody.RelaxHand(l?palmL:palmR,.28f-.12f*down);
   }
   // Keep hands, knees and boots above the support plane throughout the transition.
   float floor=float.PositiveInfinity;
   void Contact(B b,float margin){floor=Mathf.Min(floor,Bone(b).position.y-margin*scale);}
   Contact(B.LeftLowerArm,.106f);Contact(B.RightLowerArm,.106f);
   Contact(B.LeftHand,.078f);Contact(B.RightHand,.078f);
   Contact(B.LeftLowerLeg,.108f);Contact(B.RightLowerLeg,.108f);
   Contact(B.LeftFoot,.106f);Contact(B.RightFoot,.106f);
   hip.position+=Vector3.up*(root.position.y-floor);
   // Long legs can put a tall model's elbows well above the ground.
   // Pitch around the pelvis to seat the forearms; counter-rotate the neck.
   float hands=(Bone(B.LeftLowerArm).position.y+Bone(B.RightLowerArm).position.y)*.5f;
   var pivot=Bone(B.Spine);
   var radius=Vector3.Dot(Bone(B.LeftLowerArm).position-pivot.position,forward);
   if(down>.001f&&radius>.1f*scale){
    float correction=Mathf.Clamp(Mathf.Atan2(hands-root.position.y-.103f*scale,radius)*Mathf.Rad2Deg,-6,24)*down;
    LocalTurn(B.Spine,correction);LocalTurn(B.Head,-correction);
    LocalTurn(B.LeftLowerArm,-correction);LocalTurn(B.RightLowerArm,-correction);
   }
   if(flutter)ProneGlance(t,forward);
  }
 }
}

