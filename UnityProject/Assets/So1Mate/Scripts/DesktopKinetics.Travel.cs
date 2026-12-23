using UnityEngine;
using B=UnityEngine.HumanBodyBones;

namespace Mori {
 // Calibrations are bound to pack IDs, never display names or guessed intents.
 // Rows 1–6 are walks, 7–12 are runs in the CC0 everyday set.
 internal sealed partial class DesktopKinetics {
  // start and period in 30 Hz source frames. Contact is the left support
  // phase, not the first frame of the take. The two longer loops keep both
  // alternating strides to preserve the shoulder variations.
  readonly struct TravelCycle {
   internal readonly int first,frames,strides;
   internal readonly float distance,contact,stance;
   internal TravelCycle(int begin,int count,float length,float start,float support,int loops=1){
    first=begin;frames=count;distance=length;contact=start;stance=support;strides=loops;
   }
  }
  static readonly TravelCycle[] Cycles={
   default,
   new(180,42,1.18f,.03f,.56f),new(90,71,1.22f,.085f,.54f,2),
   new(161,34,1.25f,.12f,.53f),new(369,30,1.16f,.03f,.53f),
   new(100,54,1.22f,.00f,.58f),new(36,35,1.32f,.14f,.54f),
   new(101,50,1.92f,.18f,.32f,2),new(41,25,1.78f,.245f,.29f),
   new(80,27,1.65f,.21f,.30f),new(56,28,2.02f,.19f,.28f),
   new(11,21,2.13f,.23f,.28f),new(95,27,1.86f,.18f,.31f)
  };
  TravelCycle cycleFit;
  int gait;
  Vector3 headAxis;
  float restLean;
  internal bool AuthoredRun=>AuthoredGait&&running;
  internal bool AuthoredGait=>gait>0;
  void BindGait(){
   headAxis=Bone(B.Head).InverseTransformDirection(transform.forward);
   restLean=Lean();
  }
  float Lean(){
   var delta=transform.InverseTransformDirection((Bone(B.Neck)??Bone(B.Head)).position-hip.position);
   return Mathf.Atan2(delta.z,delta.y)*Mathf.Rad2Deg;
  }
  void BeginGait(string id){
   gait=TravelStyles.FromKey(id);
   if(!AuthoredGait)return;
   running=gait>=7;
   if(!automatic)return;
   cycleFit=Cycles[gait];length=cycleFit.distance;
   phase=running?.28f:.24f;
   weight=0;clip.speed=0;
   SampleTravel();
  }
  // Calibrated cycles with matched endpoints, sampled by distance. Manual
  // playback still uses the whole take, including variations and user speed.
  void SampleTravel(){
   float fraction=Mathf.Repeat(phase,cycleFit.strides)/cycleFit.strides;
   clip.time=(cycleFit.first+fraction*cycleFit.frames)/30f;
  }
  void NaturalGait(){
   float size=basis.lossyScale.y,span=Leg*size;
   if(span<.001f)return;
   Vector3 forward=transform.forward,up=Vector3.up;
   var head=Bone(B.Head);
   var gaze=transform.InverseTransformDirection(head.TransformDirection(headAxis));
   float pitch=Mathf.Asin(Mathf.Clamp(-gaze.y,-1,1))*Mathf.Rad2Deg;
   float yaw=Mathf.Atan2(gaze.x,gaze.z)*Mathf.Rad2Deg;
   float lean=Lean()-restLean;
   float drive=gait switch{4=>4,5=>6,11=>12,7=>8,_=>running?7:2};
   float desiredLean=drive+Mathf.Clamp((lean-drive)*.32f,-2.5f,3.5f);
   float bow=gait==5?Mathf.Clamp(pitch*.35f,7,17):Mathf.Clamp(pitch*.22f,-4,6);
   if(running)bow+=2;
   float spine=(desiredLean-lean)*1.32f;
   Turn(B.Spine,spine);
   float undo=bow-pitch-spine;
   float swivel=Mathf.Clamp(yaw*.32f,-9,9)-yaw;
   if(Bone(B.Neck)!=null){
    Turn(B.Neck,undo*.45f,swivel*.45f);
    Turn(B.Head,undo*.55f,swivel*.55f);
   }else Turn(B.Head,undo,swivel);
   // Hands keep their authored timing and asymmetry. Counter the change
   // in spine pitch so arms do not swing behind the body during correction.
   foreach(var arm in UpperArms){
    Turn(arm,-spine*.82f);
    var a=Bone(arm);
    var wrist=Bone(arm==B.LeftUpperArm?B.LeftHand:B.RightHand);
    float side=arm==B.LeftUpperArm?sign:-sign;
    float width=Vector3.Dot(wrist.position-hip.position,transform.right)*side/span;
    float excess=width-Mathf.Clamp(width,.40f,.54f);
    Turn(arm,0,0,-side*Mathf.Clamp(excess*45,-9,11));
   }
   if(running||gait==4){
    // Derive the counter-swing from the actual leg split, including
    // asymmetric strides. Keep the original shoulder and elbow accents.
    float split=Vector3.Dot(left.ankle.position-right.ankle.position,forward)/span;
    float pulse=Mathf.Clamp(split*1.36f,-1,1);
    Pump(true,-pulse);Pump(false,pulse);
   }
   float floor=left.Goal(basis,forward,0,0).y;
   float low=Mathf.Min(left.ankle.position.y,right.ankle.position.y);
   // Toe-running takes have a higher ankle baseline. Keep genuine flight
   // above this envelope instead of sticking the nearest shoe to the floor.
   float offset=gait switch{8 or 9 or 10 or 12=>.126f,11=>.085f,_=>.09f};
   float flight=running?Mathf.Clamp((low-floor-offset*span)*.75f,0,.16f*span):0;
   flight*=weight;
   float target=floor+flight;
   var l=AdaptFoot(left,forward,low,target,span,phase);
   var r=AdaptFoot(right,forward,low,target,span,Mathf.Repeat(phase+.5f,2));
   float home=transform.TransformPoint(hipOrigin).y;
   float height=Mathf.Lerp(home-.024f*span,hip.position.y+target-low,.35f+.65f*weight);
   hip.position+=up*(Mathf.Clamp(height,home-span*(running?.15f:.09f),home+flight)-hip.position.y);
   hip.position-=up*Mathf.Max(left.Drop(l.position,size),right.Drop(r.position,size));
   left.Solve(basis,l.position,forward,l.pitch,1);
   right.Solve(basis,r.position,forward,r.pitch,1);
  }
  void Pump(bool isLeft,float swing){
   float side=isLeft?sign:-sign;
   B arm=isLeft?B.LeftUpperArm:B.RightUpperArm;
   B elbow=isLeft?B.LeftLowerArm:B.RightLowerArm;
   B wrist=isLeft?B.LeftHand:B.RightHand;
   float energy=gait==4?.62f:gait==11?1.16f:1;
   float amplitude=energy*(.52f+.48f*weight);
   float lift=(-19+39*swing)*amplitude;
   float bend=lift+Mathf.Lerp(30,85,amplitude)+swing*7;
   float influence=gait is 8 or 9 or 10 or 12?.44f:.68f;
   BlendAim(arm,elbow,lift,side*.32f,influence);
   BlendAim(elbow,wrist,bend,-side*.09f,influence);
   PetBody.RelaxHand(isLeft?palmL:palmR,running?.59f:.32f);
  }
  void BlendAim(B a,B b,float angle,float spread,float gain){
   var joint=Bone(a);var initial=joint.rotation;
   float rad=angle*Mathf.Deg2Rad;
   Aim(a,b,new Vector3(spread,-Mathf.Cos(rad),Mathf.Sin(rad)));
   joint.rotation=Quaternion.Slerp(initial,joint.rotation,gain);
  }
  static readonly B[] UpperArms={B.LeftUpperArm,B.RightUpperArm};
  Contact AdaptFoot(PetBody.ApproachLeg leg,Vector3 forward,float low,float floor,float span,float cycle){
   Vector3 neutral=leg.Goal(basis,forward,0,0),delta=leg.ankle.position-neutral;
   float stride=Vector3.Dot(delta,forward)/span;
   float lift=Mathf.Max(0,(leg.ankle.position.y-low)/span);
   float across=Vector3.Dot(delta,transform.right)/span;
   Vector3 sourceForward=leg.ankle.rotation*Quaternion.Inverse(basis.rotation*leg.RestFoot)*forward;
   float angle=Mathf.Asin(Mathf.Clamp(-sourceForward.y,-1,1))*Mathf.Rad2Deg;
   float swing=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.018f,.19f,lift));
   float pitch=Mathf.Clamp(angle*(.29f+.48f*swing),-10,45);
   float rise=Mathf.Abs(Mathf.Sin(pitch*Mathf.Deg2Rad))*(pitch<0?.105f:.19f);
   lift=Mathf.Max(Mathf.Min(lift*.86f,.49f),rise);
   var axis=forward;
   if(automatic){
    // A planted foot must travel backwards at the same speed as the stage.
    // In the swing interval return to the captured arc, with a soft toe-off.
    float start=cycleFit.contact;
    float contact=cycleFit.stance;
    float u=Mathf.Repeat(cycle-start,1);
    float plant=1-Mathf.SmoothStep(0,1,Mathf.Clamp01(Mathf.Min(u-contact,1-u)/.14f));
    float t=u>(1+contact)*.5f?u-1:u;
    float planted=(contact*.5f-t)*length-(running?.055f:.015f);
    stride=Mathf.Lerp(stride*(running?1.14f:.81f),planted,plant)*(.31f+.69f*weight);
    lift=Mathf.Lerp(lift,rise,plant)*weight;
    pitch*=weight;
    across*=.24f;
    if(Mathf.Abs(axis.x)>.65f)axis.x=Mathf.Sign(axis.x);
   }else stride*=running?.93f:.84f;
   Vector3 pos=neutral+span*(axis*stride+transform.right*Mathf.Clamp(across,-.115f,.115f));
   pos.y=floor+lift*span;
   return new Contact{position=pos,pitch=pitch};
  }
 }
}
