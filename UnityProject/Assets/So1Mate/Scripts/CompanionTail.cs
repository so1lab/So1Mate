using System;
using System.Collections.Generic;
using UniVRM10;
using UnityEngine;

namespace Mori {
 public sealed class CompanionTail {
  public readonly Transform Pivot,Tip;
  public readonly Vector3 RestDirection;
  readonly Transform[] joints,spine;
  internal IReadOnlyList<Transform> Chain=>joints;
  internal bool IsBranch(Transform bone)=>!Tip.IsChildOf(bone);
  readonly Quaternion[] bindRotations,renderedRotations;
  readonly float[] bendLimits;
  readonly float reach;
  readonly Quaternion restFrame;
  readonly Quaternion[] linkBasis;

  CompanionTail(Transform pivot,Transform tip,Transform[] joints,Vector3 neutralUp) {
   Pivot=pivot;Tip=tip;this.joints=joints;
   int Order(Transform node){
    int order=0;
    while(node!=pivot){order++;node=node.parent;}
    return order;
   }
   System.Array.Sort(joints,(a,b)=>Order(a).CompareTo(Order(b)));
   bindRotations=new Quaternion[joints.Length];renderedRotations=new Quaternion[joints.Length];bendLimits=new float[joints.Length];
   for(int i=0;i<joints.Length;i++) {
    var joint=joints[i];int depth=Order(joint);
    bindRotations[i]=renderedRotations[i]=joint.localRotation;
    bendLimits[i]=Mathf.Min(18,10+depth*1.7f);
   }
   var path=new List<Transform>();
   for(var node=tip;node!=pivot;node=node.parent)path.Add(node);
   path.Reverse();spine=path.ToArray();
   var rest=pivot.InverseTransformPoint(tip.position);
   RestDirection=rest.normalized;reach=rest.magnitude;
   restFrame=Quaternion.LookRotation(RestDirection,pivot.InverseTransformDirection(neutralUp));
   linkBasis=new Quaternion[spine.Length-1];
   var lateral=pivot.rotation*restFrame*Vector3.right;
   for(int i=0;i<linkBasis.Length;i++){
    Vector3 axis=(spine[i+1].position-spine[i].position).normalized;
    if(axis.sqrMagnitude<.5f||Vector3.Cross(axis,lateral).sqrMagnitude<.0001f){linkBasis=null;break;}
    linkBasis[i]=Quaternion.Inverse(Quaternion.LookRotation(axis,Vector3.Cross(axis,lateral)))*spine[i].rotation;
   }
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
   if(avatar.TryGetComponent<UniGLTF.RuntimeGltfInstance>(out var loaded)){
    // UniVRM resets spring heads only. Restore the intermediate fork anchors
    // too, before recording neutral angles on an already simulated import.
    ImportedRigPose.RestoreRotations(loaded,root);
    avatar.Runtime.SpringBone.RestoreInitialTransform();
   }
   var pivot=new GameObject("Tail motion pivot").transform;
   pivot.SetParent(root.parent,false);
   pivot.localPosition=root.localPosition;
   root.SetParent(pivot,true);

   // Include the fin branches when measuring clearance, but leave all spring joints in UniVRM's solver.
   var tailJoints=new HashSet<Transform>();
   foreach(var spring in avatar.SpringBone.Springs)
    foreach(var joint in spring.Joints)
     if(joint!=null&&joint.transform.IsChildOf(pivot))tailJoints.Add(joint.transform);
   // A VRM0 spring description may only follow the first child at a fork.
   // Keep both sides of the fluke in the same contact and bend solver.
   foreach(var branch in root.GetComponentsInChildren<VRM10SpringBoneJoint>(true))
    for(var node=branch.transform;node!=pivot;node=node.parent)tailJoints.Add(node);
   var joints=new Transform[tailJoints.Count];tailJoints.CopyTo(joints);
   return new CompanionTail(pivot,tip,joints,avatar.transform.up);
  }

  // Aim each link using the fin's authored lateral axis. Start clear of
  // the hem, then bend under gravity. Never move or stretch a joint.
  internal void HangFromBack(float blend,float sway,float lag){
   if(blend<=0||linkBasis==null||linkBasis.Length<4)return;
   Quaternion parent=Pivot.rotation;
   for(int i=0;i<linkBasis.Length;i++){
    // Ignore the last virtual end when measuring the load-bearing arc.
    float u=Mathf.Clamp01(i/(linkBasis.Length-2f));
    float flex=u*u;
    float drop=(2f+74f*u+2.5f*sway+lag*(1.5f+7.5f*flex))*Mathf.Deg2Rad;
    var tangent=new Vector3(Mathf.Cos(drop),-Mathf.Sin(drop),.28f-.43f*u).normalized;
    float bank=-98f+52f*u+lag*3f;
    var frame=Quaternion.AngleAxis(bank,tangent)*Quaternion.LookRotation(tangent,Vector3.forward);
    var target=frame*linkBasis[i];
    var joint=spine[i];
    joint.localRotation=Quaternion.Slerp(joint.localRotation,Quaternion.Inverse(parent)*target,blend);
    parent=target;
   }
  }

  internal Quaternion Aim(Vector3 direction) => Quaternion.FromToRotation(RestDirection,Pivot.parent.InverseTransformDirection(direction));
  internal Quaternion AimForMotion(Vector3 direction) {
   // A roll reference keeps the fin from flipping when a lying pose points the tail's bind direction backwards.
   var worldFrame=Quaternion.LookRotation(direction,Vector3.up);
   return Quaternion.Inverse(Pivot.parent.rotation)*worldFrame*Quaternion.Inverse(restFrame);
  }
  internal Quaternion SeatAim(Transform body,float time,float swing){
   float drift=Mathf.Sin(time*1.75f);
   Vector3 rest=-body.forward*.69f+body.right*(.82f+.08f*drift)
    -Vector3.up*(.12f+.045f*Mathf.Sin(time*1.75f-.75f)+swing*.032f);
   return AimForMotion(rest.normalized)*Quaternion.AngleAxis(-24+drift*5,RestDirection);
  }

  internal float WorldReach=>reach*Pivot.lossyScale.x;

  internal void LimitSpringPose(float dt,float support=0) {
   // A long frame or a hard reversal can overshoot the visual model's useful bend range.
   float blend=1-Mathf.Exp(-Mathf.Min(dt,.065f)*22);
   for(int i=0;i<joints.Length;i++) {
    var limited=Quaternion.RotateTowards(bindRotations[i],joints[i].localRotation,Mathf.Lerp(bendLimits[i],2f,support));
    renderedRotations[i]=Quaternion.Slerp(renderedRotations[i],limited,blend);
    // Do not carry an old standing spring overshoot into a seated hold.
    if(support>0)renderedRotations[i]=Quaternion.RotateTowards(bindRotations[i],renderedRotations[i],Mathf.Lerp(bendLimits[i],2f,support));
    joints[i].localRotation=renderedRotations[i];
   }
  }

  // Distribute floor contact over the chain. Tilting the whole pivot to clear
  // a single low joint can throw a long fluke over the character's shoulder.
  internal void RestOnSurface(float floor,float weight){
   if(weight<=0||spine.Length<2)return;
   float reachNow=WorldReach;
   if(reachNow<.0001f)return;
   var direction=Vector3.ProjectOnPlane(Pivot.TransformDirection(RestDirection),Vector3.up);
   if(direction.sqrMagnitude<.001f)return;
   direction.Normalize();
   for(int i=0;i<spine.Length-1;i++){
    var parent=spine[i];
    var segment=spine[i+1].position-parent.position;
    float length=segment.magnitude;
    if(length<.00001f)continue;
    float travel=(float)(i+1)/(spine.Length-1);
    float line=floor+reachNow*(.055f+.05f*Mathf.SmoothStep(0,1,Mathf.InverseLerp(.50f,1,travel)));
    float rise=Mathf.Clamp((line-parent.position.y)/length,-.47f,.44f);
    var tangent=direction*Mathf.Sqrt(1-rise*rise)+Vector3.up*rise;
    var delta=Quaternion.FromToRotation(segment.normalized,tangent);
    parent.rotation=Quaternion.Slerp(Quaternion.identity,delta,weight)*parent.rotation;
   }
  }

  internal void SupportFins(float floor){
   // Work from the base out. Each corrective bend raises the entire downstream
   // branch, even if that branch points back toward the pelvis.
   foreach(var child in joints){
    var parent=child.parent;
    if(parent==null||parent==Pivot||child.position.y>=floor)continue;
    var link=child.position-parent.position;
    float length=link.magnitude;
    if(length<.00001f)continue;
    var level=Vector3.ProjectOnPlane(link,Vector3.up);
    if(level.sqrMagnitude<1e-10f)continue;
    float rise=Mathf.Clamp((floor-parent.position.y)/length,-1,1);
    var tangent=level.normalized*Mathf.Sqrt(1-rise*rise)+Vector3.up*rise;
    parent.rotation=Quaternion.FromToRotation(link.normalized,tangent)*parent.rotation;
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
