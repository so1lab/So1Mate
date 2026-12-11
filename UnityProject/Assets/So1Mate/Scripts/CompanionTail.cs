using System;
using System.Collections.Generic;
using UniVRM10;
using UnityEngine;

namespace Mori {
 public sealed class CompanionTail {
  public readonly Transform Pivot,Tip;
  public readonly Vector3 RestDirection;
  readonly Transform[] joints;
  readonly Quaternion[] bindRotations,renderedRotations;
  readonly float[] bendLimits;
  readonly float reach;
  readonly Quaternion restFrame;

  CompanionTail(Transform pivot,Transform tip,Transform[] joints,Vector3 neutralUp) {
   Pivot=pivot;Tip=tip;this.joints=joints;
   bindRotations=new Quaternion[joints.Length];renderedRotations=new Quaternion[joints.Length];bendLimits=new float[joints.Length];
   for(int i=0;i<joints.Length;i++) {
    var joint=joints[i];int depth=0;
    for(var current=joint;current!=pivot;current=current.parent)depth++;
    bindRotations[i]=renderedRotations[i]=joint.localRotation;
    bendLimits[i]=Mathf.Min(18,10+depth*1.7f);
   }
   var rest=pivot.InverseTransformPoint(tip.position);
   RestDirection=rest.normalized;reach=rest.magnitude;
   restFrame=Quaternion.LookRotation(RestDirection,pivot.InverseTransformDirection(neutralUp));
  }

  internal static CompanionTail Bind(Vrm10Instance avatar) {
   Vrm10InstanceSpringBone.Spring main=null;
   foreach(var spring in avatar.SpringBone.Springs) {
    if(spring.Joints.Count<2||spring.Joints[0]==null||spring.Joints[spring.Joints.Count-1]==null)continue;
    if(string.Equals(spring.Name,"Tail",StringComparison.OrdinalIgnoreCase)){main=spring;break;}
    if(spring.Joints[0].name.StartsWith("tail",StringComparison.OrdinalIgnoreCase)&&
      (main==null||spring.Joints.Count>main.Joints.Count))main=spring;
   }
   if(main==null)return null;

   var root=main.Joints[0].transform;
   var tip=main.Joints[main.Joints.Count-1].transform;
   if(root.parent==null||!tip.IsChildOf(root)||(tip.position-root.position).sqrMagnitude<.000001f)return null;
   var pivot=new GameObject("Tail motion pivot").transform;
   pivot.SetParent(root.parent,false);
   pivot.localPosition=root.localPosition;
   root.SetParent(pivot,true);

   // Include the fin branches when measuring clearance, but leave all spring joints in UniVRM's solver.
   var tailJoints=new HashSet<Transform>();
   foreach(var spring in avatar.SpringBone.Springs)
    foreach(var joint in spring.Joints)
     if(joint!=null&&joint.transform.IsChildOf(pivot))tailJoints.Add(joint.transform);
   var joints=new Transform[tailJoints.Count];tailJoints.CopyTo(joints);
   return new CompanionTail(pivot,tip,joints,avatar.transform.up);
  }

  internal Quaternion Aim(Vector3 direction) => Quaternion.FromToRotation(RestDirection,Pivot.parent.InverseTransformDirection(direction));
  internal Quaternion AimForMotion(Vector3 direction) {
   // A roll reference keeps the fin from flipping when a lying pose points the tail's bind direction backwards.
   var worldFrame=Quaternion.LookRotation(direction,Vector3.up);
   return Quaternion.Inverse(Pivot.parent.rotation)*worldFrame*Quaternion.Inverse(restFrame);
  }
  internal float WorldReach=>reach*Pivot.lossyScale.x;

  internal void LimitSpringPose(float dt) {
   // A long frame or a hard reversal can overshoot the visual model's useful bend range.
   float blend=1-Mathf.Exp(-Mathf.Min(dt,.065f)*22);
   for(int i=0;i<joints.Length;i++) {
    var limited=Quaternion.RotateTowards(bindRotations[i],joints[i].localRotation,bendLimits[i]);
    renderedRotations[i]=Quaternion.Slerp(renderedRotations[i],limited,blend);
    joints[i].localRotation=renderedRotations[i];
   }
  }

  internal float LowestJoint {
   get {
    float y=Tip.position.y;
    foreach(var joint in joints)y=Mathf.Min(y,joint.position.y);
    return y;
   }
  }
 }
}
