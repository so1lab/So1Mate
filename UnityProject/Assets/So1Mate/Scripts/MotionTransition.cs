using UnityEngine;

namespace Mori {
 // Mix the last visible pose with the incoming pose after all animation drivers.
 [DefaultExecutionOrder(11006)]
 public sealed class MotionTransition : MonoBehaviour {
  public sealed class Rig {
   internal readonly Transform[] Bones=new Transform[(int)HumanBodyBones.LastBone];
   internal readonly CompanionTail Tail;
   public Rig(UniHumanoid.Humanoid humanoid,CompanionTail tail=null){
    Tail=tail;
    for(int i=0;i<Bones.Length;i++)Bones[i]=humanoid.GetBoneTransform((HumanBodyBones)i);
   }
  }

  public sealed class Pose {
   internal readonly Quaternion[] Rotations=new Quaternion[(int)HumanBodyBones.LastBone];
   internal readonly bool[] Available=new bool[(int)HumanBodyBones.LastBone];
   internal Vector3 Hips;
   internal Quaternion TailRotation;
   internal bool HasTail;
   public Pose(Rig rig){Read(rig);}
   internal void Read(Rig rig){
    for(int i=0;i<rig.Bones.Length;i++){
     var bone=rig.Bones[i];
     Available[i]=bone!=null;
     if(bone!=null)Rotations[i]=bone.localRotation;
    }
    var hips=rig.Bones[(int)HumanBodyBones.Hips];
    if(hips!=null)Hips=hips.localPosition;
    HasTail=rig.Tail!=null;
    if(HasTail)TailRotation=rig.Tail.Pivot.localRotation;
   }
  }

  // The VRMA rig is separate from the idle body. Bind in its rest pose so
  // nonstandard bone axes do not change the meaning of "looking down".
  sealed class PitchJoint {
   readonly Transform bone;
   readonly Vector3 localFront;
   Quaternion raw;
   bool applied;
   internal PitchJoint(Transform bone,Vector3 front){
    this.bone=bone;
    if(bone)localFront=bone.InverseTransformDirection(front);
   }
   internal Vector3? Aim=>bone?bone.TransformDirection(localFront):(Vector3?)null;
   internal void Lift(Vector3 axis,float degrees){
    if(!bone||degrees<=0)return;
    raw=bone.localRotation;applied=true;
    bone.rotation=Quaternion.AngleAxis(degrees,axis)*bone.rotation;
   }
   internal void Restore(){
    if(applied&&bone)bone.localRotation=raw;
    applied=false;
   }
  }
  PitchJoint chest,neck,head;
  bool dialogue;
  internal bool Framed {get;private set;}
  internal Vector3? MotionHeadAim=>head?.Aim;
  internal void BindMotionHead(Rig rig,Transform model){
   var torso=rig.Bones[(int)HumanBodyBones.UpperChest]??rig.Bones[(int)HumanBodyBones.Chest]??rig.Bones[(int)HumanBodyBones.Spine];
   chest=new PitchJoint(torso,model.forward);
   neck=new PitchJoint(rig.Bones[(int)HumanBodyBones.Neck],model.forward);
   head=new PitchJoint(rig.Bones[(int)HumanBodyBones.Head],model.forward);
  }
  static float Down(Vector3 aim)=>Mathf.Asin(Mathf.Clamp(-aim.y,-1,1))*Mathf.Rad2Deg;
  void FrameDialogue(){
   if(!dialogue||!(MotionHeadAim is Vector3 aim))return;
   // Leave ordinary nods intact. Gradually compress deeper bows toward 18°,
   // retaining the original timing, yaw and tilt. Correct only the joints
   // contributing to the bow; pulling back the head alone strains the neck.
   float pitch=Down(aim),excess=pitch-9;
   if(excess<=0)return;
   var axis=Vector3.Cross(aim,Vector3.up);
   if(axis.sqrMagnitude<1e-6f)axis=Vector3.right;
   axis.Normalize();
   float torso=Down(chest.Aim??Vector3.forward);
   float collar=neck.Aim is Vector3 n?Down(n):torso;
   float a=Mathf.Max(0,torso),b=Mathf.Max(0,collar-torso),c=Mathf.Max(0,pitch-collar);
   float lift=(excess-9*(1-Mathf.Exp(-excess/9)))/(a+b+c);
   chest.Lift(axis,a*lift);
   neck.Lift(axis,b*lift);
   head.Lift(axis,c*lift);
   Framed=true;
  }
  internal void ReleaseFraming(){
   if(!dialogue)return;
   RestoreTargetPose();
   dialogue=false;
  }

  Rig incoming;
  Pose from, unblended;
  float started,duration;
  bool applied;
  public bool Active=>incoming!=null;

  public void Begin(Pose lastVisible,Rig target,float seconds,bool dialogue=false){
   RestoreTargetPose();
   this.dialogue=dialogue;
   from=lastVisible;
   incoming=target;
   unblended=new Pose(target);
   started=Time.time;
   duration=seconds;
  }

  public void RestoreTargetPose(){
   if(applied){Write(unblended,1,false);applied=false;}
   if(Framed){head.Restore();neck.Restore();chest.Restore();Framed=false;}
  }

  void LateUpdate(){
   // Guard the incoming sample only. Cross-fade from the actual outgoing pose.
   FrameDialogue();
   if(incoming==null)return;
   float weight=Mathf.Clamp01((Time.time-started)/duration);
   if(weight>=1){incoming=null;return;}
   unblended.Read(incoming);
   Write(from,Mathf.SmoothStep(0,1,weight),true);
   applied=true;
  }

  void Write(Pose pose,float weight,bool blend){
   for(int i=0;i<incoming.Bones.Length;i++){
    var bone=incoming.Bones[i];
    if(bone==null||!pose.Available[i])continue;
    bone.localRotation=blend?Quaternion.Slerp(pose.Rotations[i],bone.localRotation,weight):pose.Rotations[i];
   }
   int hipsIndex=(int)HumanBodyBones.Hips;
   var hips=incoming.Bones[hipsIndex];
   if(hips!=null&&pose.Available[hipsIndex])
    hips.localPosition=blend?Vector3.Lerp(pose.Hips,hips.localPosition,weight):pose.Hips;
   var tail=incoming.Tail;
   if(tail!=null&&pose.HasTail)
    tail.Pivot.localRotation=blend?Quaternion.Slerp(pose.TailRotation,tail.Pivot.localRotation,weight):pose.TailRotation;
  }
 }
}
