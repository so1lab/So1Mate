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

  Rig incoming;
  Pose from, unblended;
  float started,duration;
  bool applied;
  public bool Active=>incoming!=null;

  public void Begin(Pose lastVisible,Rig target,float seconds){
   RestoreTargetPose();
   from=lastVisible;
   incoming=target;
   unblended=new Pose(target);
   started=Time.time;
   duration=seconds;
  }

  public void RestoreTargetPose(){
   if(!applied)return;
   Write(unblended,1,false);
   applied=false;
  }

  void LateUpdate(){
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
