using UnityEngine;

namespace Mori {
 // Use actual arm lengths and knee locations, so a short-sleeved human rig and a chibi outfit share the pose.
 [DefaultExecutionOrder(11002)]
 internal sealed class SeatedPosture : MonoBehaviour {
  Transform facing;
  Transform head;
  SeatedArms arms;
  AnimationState playback;
  Quaternion headBefore;
  bool changedHead;

  internal void Bind(UniHumanoid.Humanoid humanoid,Transform model){
   facing=model;head=humanoid.GetBoneTransform(HumanBodyBones.Head);
   arms=new SeatedArms(humanoid);
  }

  internal void Play(AnimationState state)=>playback=state;
  internal void Stop(){RestoreHead();playback=null;}
  internal void RestoreHead(){
   if(!changedHead)return;
   head.localRotation=headBefore;changedHead=false;
  }

  void LateUpdate(){
   if(playback==null)return;
   float t=playback.normalizedTime;
   float weight=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.16f,.29f,t))*
    (1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(.69f,.82f,t)));
   if(weight<=.001f)return;
   arms.RestOnLegs(facing,weight,false);
   if(head==null)return;
   headBefore=head.localRotation;changedHead=true;
   var look=Quaternion.AngleAxis(4+Mathf.Sin(t*7)*3,Vector3.up)*Quaternion.AngleAxis(5,Vector3.forward);
   head.rotation=Quaternion.Slerp(head.rotation,look*head.rotation,weight);
  }
 }

 internal sealed class SeatedArms {
  readonly Transform hips;
  readonly Arm left,right;

  internal SeatedArms(UniHumanoid.Humanoid rig){
   hips=rig.GetBoneTransform(HumanBodyBones.Hips);
   left=new Arm(rig,true);right=new Arm(rig,false);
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
   internal Arm(UniHumanoid.Humanoid rig,bool left){
    shoulder=rig.GetBoneTransform(left?HumanBodyBones.LeftUpperArm:HumanBodyBones.RightUpperArm);
    elbow=rig.GetBoneTransform(left?HumanBodyBones.LeftLowerArm:HumanBodyBones.RightLowerArm);
    wrist=rig.GetBoneTransform(left?HumanBodyBones.LeftHand:HumanBodyBones.RightHand);
    knee=rig.GetBoneTransform(left?HumanBodyBones.LeftLowerLeg:HumanBodyBones.RightLowerLeg);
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
     Vector3.Lerp(hip,knee.position,alongLeg)+outward*(span*.25f)+Vector3.up*(span*.17f)+model.forward*(span*.10f);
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
   static Vector3 WaistTarget(Vector3 hip,Vector3 shoulderPosition,Transform frame,Vector3 outward,float span){
    var shoulderOffset=shoulderPosition-hip;
    float height=Mathf.Max(span*.36f,Vector3.Dot(shoulderOffset,frame.up)-span*.62f);
    float side=Mathf.Max(span*.42f,Vector3.Dot(shoulderOffset,outward)-span*.07f);
    return hip+outward*side+frame.up*height+frame.forward*(span*.31f);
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
