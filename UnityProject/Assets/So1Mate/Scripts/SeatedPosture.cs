using UnityEngine;

namespace Mori {
 // Use actual arm lengths and knee locations, so a short-sleeved human rig and a chibi outfit share the pose.
 [DefaultExecutionOrder(11002)]
 internal sealed class SeatedPosture : MonoBehaviour {
  Transform facing;
  Transform head,spine;
  Transform leftThigh,rightThigh,leftKnee,rightKnee;
  Quaternion savedLeft,savedRight;
  // Keep knees close and slightly to one side without changing the feet's height.
  void SettleKnee(Transform thigh,Transform knee,float side,float weight){
   var axis=Vector3.ProjectOnPlane(knee.position-thigh.position,Vector3.up);
   if(axis.sqrMagnitude<1e-6f)return;
   var target=facing.forward+facing.right*(.21f-.064f*side);
   float degrees=Vector3.SignedAngle(axis,target,Vector3.up);
   thigh.rotation=Quaternion.AngleAxis(Mathf.Clamp(degrees,-51,51)*weight,Vector3.up)*thigh.rotation;
  }
  SeatedArms arms;
  AnimationState playback;
  Quaternion headBefore,spineBefore;
  bool changedHead;

  internal void Bind(UniHumanoid.Humanoid humanoid,Transform model,BodyFit fit){
   facing=model;spine=humanoid.GetBoneTransform(HumanBodyBones.Spine);head=humanoid.GetBoneTransform(HumanBodyBones.Head);
   leftThigh=humanoid.GetBoneTransform(HumanBodyBones.LeftUpperLeg);
   rightThigh=humanoid.GetBoneTransform(HumanBodyBones.RightUpperLeg);
   leftKnee=humanoid.GetBoneTransform(HumanBodyBones.LeftLowerLeg);
   rightKnee=humanoid.GetBoneTransform(HumanBodyBones.RightLowerLeg);
   arms=new SeatedArms(humanoid,fit);
  }

  internal void Play(AnimationState state)=>playback=state;
  bool listening;
  float cueAt=-10;
  string reaction;
  internal void Attend(bool active,string cue){
   listening=active;
   if(!active){reaction=null;cueAt=-10;}
   else if(cue!=null){reaction=cue;cueAt=Time.time;}
  }
  internal void Stop(){Attend(false,null);RestoreHead();playback=null;}
  internal void RestoreHead(){
   if(!changedHead)return;
   leftThigh.localRotation=savedLeft;rightThigh.localRotation=savedRight;
   head.localRotation=headBefore;spine.localRotation=spineBefore;changedHead=false;
  }

  void LateUpdate(){
   if(playback==null)return;
   float t=playback.normalizedTime;
   float weight=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.16f,.29f,t))*
    (1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(.69f,.82f,t)));
   if(weight<=.001f)return;
   if(head==null||spine==null)return;
   savedLeft=leftThigh.localRotation;savedRight=rightThigh.localRotation;
   float sign=Mathf.Sign(Vector3.Dot(leftThigh.position-rightThigh.position,facing.right));
   SettleKnee(leftThigh,leftKnee,sign,weight);SettleKnee(rightThigh,rightKnee,-sign,weight);
   headBefore=head.localRotation;spineBefore=spine.localRotation;changedHead=true;
   float settle=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.30f,.47f,t));
   float lean=weight*(listening?.34f:1);
   spine.rotation=Quaternion.Euler(2.5f*lean,lean*(4-8*settle),lean*(3-6*settle))*spine.rotation;
   arms.RestOnLegs(facing,weight,false);
   var look=Quaternion.Euler(2*Mathf.Sin(t*15),8-13*settle,5-4*settle);
   if(listening){
    float pulse=Mathf.Sin(Mathf.PI*Mathf.Clamp01((Time.time-cueAt)/1.08f));
    float tilt=reaction is "expect" or "idea" or "tease" or "hesitate"?7:0;
    float pitch=reaction=="startle"?-8:tilt==0?7:2;
    look=Quaternion.Euler(1.3f*Mathf.Sin(Time.time*1.65f)+pitch*pulse,2*Mathf.Sin(Time.time*.9f),2+tilt*pulse);
   }
   head.rotation=Quaternion.Slerp(head.rotation,look*head.rotation,weight);
  }
 }

 internal sealed class SeatedArms {
  readonly Transform hips;
  readonly Arm left,right;

  internal SeatedArms(UniHumanoid.Humanoid rig,BodyFit fit):this(rig.GetBoneTransform,fit){}
  internal SeatedArms(System.Func<HumanBodyBones,Transform> rig,BodyFit fit){
   hips=rig(HumanBodyBones.Hips);
   left=new Arm(rig,true,fit);right=new Arm(rig,false,fit);
  }

  internal void RestOnLegs(Transform frame,float weight,bool onLedge,float leftWeight=1,float rightWeight=1){
   if(hips==null||weight<=.001f)return;
   left.Place(hips.position,frame,weight*leftWeight,onLedge?.57f:.55f);
   right.Place(hips.position,frame,weight*rightWeight,onLedge?.77f:.73f);
  }

  internal void HandsOnHips(Transform frame,float leftWeight,float rightWeight){
   if(hips==null)return;
   if(leftWeight>.001f)left.Place(hips.position,frame,leftWeight,0,true);
   if(rightWeight>.001f)right.Place(hips.position,frame,rightWeight,0,true);
  }

  internal bool LooksLikeHandsOnHips(Transform frame)=>hips!=null&&
   left.HandByHip(hips.position,frame)&&right.HandByHip(hips.position,frame);

  sealed class Arm {
   readonly Transform shoulder,elbow,wrist,knee;
   readonly BodyFit fit;
   internal Arm(System.Func<HumanBodyBones,Transform> rig,bool left,BodyFit fit){
    this.fit=fit;
    shoulder=rig(left?HumanBodyBones.LeftUpperArm:HumanBodyBones.RightUpperArm);
    elbow=rig(left?HumanBodyBones.LeftLowerArm:HumanBodyBones.RightLowerArm);
    wrist=rig(left?HumanBodyBones.LeftHand:HumanBodyBones.RightHand);
    knee=rig(left?HumanBodyBones.LeftLowerLeg:HumanBodyBones.RightLowerLeg);
   }
   internal void Place(Vector3 hip,Transform model,float weight,float alongLeg,bool waist=false){
    if(shoulder==null||elbow==null||wrist==null||(!waist&&knee==null))return;
    var origin=shoulder.position;
    float upper=Vector3.Distance(origin,elbow.position),lower=Vector3.Distance(elbow.position,wrist.position);
    float span=upper+lower;
    if(upper<.0001f||lower<.0001f)return;
    var outward=Vector3.ProjectOnPlane(origin-hip,Vector3.up);
    outward=Vector3.Project(outward,model.right).normalized;
    var target=waist?WaistTarget(hip,origin,model,outward,span):
     Vector3.Lerp(hip,knee.position,alongLeg)+outward*(span*Mathf.Lerp(.25f,.085f,fit.Weight))+Vector3.up*(span*Mathf.Lerp(.17f,.105f,fit.Weight))+model.forward*(span*Mathf.Lerp(.10f,.04f,fit.Weight));
    var displacement=target-origin;
    if(displacement.sqrMagnitude<.000001f)return;
    float distance=Mathf.Clamp(displacement.magnitude,Mathf.Abs(upper-lower)+span*.03f,span*.94f);
    var direction=displacement.normalized;
    var pole=Vector3.ProjectOnPlane(outward*.9f-model.forward*(waist?.12f:.32f),direction).normalized;
    if(pole.sqrMagnitude<.001f)return;
    float along=(upper*upper+distance*distance-lower*lower)/(2*distance);
    float bend=Mathf.Sqrt(Mathf.Max(0,upper*upper-along*along));
    var desiredElbow=origin+direction*along+pole*bend;
    var desiredWrist=origin+direction*distance;
    Rotate(shoulder,elbow,desiredElbow,weight);
    Rotate(elbow,wrist,desiredWrist,weight);
   }
   internal bool HandByHip(Vector3 hip,Transform frame){
    if(shoulder==null||elbow==null||wrist==null)return false;
    float span=Vector3.Distance(shoulder.position,elbow.position)+Vector3.Distance(elbow.position,wrist.position);
    var outward=Vector3.Project(shoulder.position-hip,frame.right).normalized;
    var target=WaistTarget(hip,shoulder.position,frame,outward,span);
    return span>.001f&&Vector3.Dot(elbow.position-wrist.position,outward)>span*.10f&&
     Vector3.Distance(wrist.position,target)<span*.24f;
   }
   Vector3 WaistTarget(Vector3 hip,Vector3 shoulderPosition,Transform frame,Vector3 outward,float span){
    var shoulderOffset=shoulderPosition-hip;
    float height=Mathf.Max(span*.36f,Vector3.Dot(shoulderOffset,frame.up)-span*.62f);
    float side=Mathf.Max(span*.42f,Vector3.Dot(shoulderOffset,outward)-span*.07f);
    float halfWidth=Mathf.Abs(Vector3.Dot(shoulderOffset,outward));
    side=Mathf.Lerp(side,halfWidth*fit.Side*2,fit.Weight);
    height=Mathf.Lerp(height,Vector3.Dot(shoulderOffset,frame.up)*.25f,fit.Weight);
    return hip+outward*side+frame.up*height+frame.forward*(span*Mathf.Lerp(.31f,.16f,fit.Weight));
   }
   static void Rotate(Transform start,Transform end,Vector3 target,float weight){
    var current=end.position-start.position;var desired=target-start.position;
    if(current.sqrMagnitude<.000001f||desired.sqrMagnitude<.000001f)return;
    var delta=Quaternion.FromToRotation(current,desired);
    start.rotation=Quaternion.Slerp(Quaternion.identity,delta,weight)*start.rotation;
   }
  }
 }
}
