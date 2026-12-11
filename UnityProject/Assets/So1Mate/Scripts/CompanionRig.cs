using System;
using UnityEngine;
using UniVRM10;

namespace Mori {
 public static class CompanionRig {
  public static Transform CreateFacingPivot(Transform avatar, Transform parent){
   if(Quaternion.Angle(avatar.rotation,Quaternion.identity)>.01f)
    throw new InvalidOperationException("Initialize the avatar in its neutral orientation.");
   var pivot=new GameObject("Display facing").transform;
   pivot.SetParent(parent,false);
   avatar.SetParent(pivot,false);
   pivot.localRotation=Quaternion.Euler(0,180,0);
   return pivot;
  }

  public static void ApplyDesktopMaterials(Transform avatar, bool ownsMaterials){
   var adjusted=new System.Collections.Generic.HashSet<Material>();
   foreach(var renderer in avatar.GetComponentsInChildren<Renderer>(true)){
    // Runtime import owns its materials. Keep those instances for VRM expression bindings.
    foreach(var material in ownsMaterials?renderer.sharedMaterials:renderer.materials){
     if(material==null||!adjusted.Add(material))continue;
     if(material.HasProperty("_EmissionColor"))material.SetColor("_EmissionColor",Color.black);


    }
   }
   Debug.Log("Desktop material profile applied to "+adjusted.Count+" materials.");
  }

  public static void Validate(Animator animator){
   if(animator==null||animator.avatar==null||!animator.avatar.isValid||!animator.isHuman)
    throw new InvalidOperationException("Companion requires a valid Humanoid Avatar.");
   foreach(var side in new[]{
    new[]{HumanBodyBones.LeftUpperArm,HumanBodyBones.LeftLowerArm,HumanBodyBones.LeftHand,HumanBodyBones.LeftUpperLeg,HumanBodyBones.LeftLowerLeg,HumanBodyBones.LeftFoot,HumanBodyBones.LeftToes},
    new[]{HumanBodyBones.RightUpperArm,HumanBodyBones.RightLowerArm,HumanBodyBones.RightHand,HumanBodyBones.RightUpperLeg,HumanBodyBones.RightLowerLeg,HumanBodyBones.RightFoot,HumanBodyBones.RightToes}}){
    var arm=Bone(animator,side[0]);var elbow=Bone(animator,side[1]);var hand=Bone(animator,side[2]);
    var thigh=Bone(animator,side[3]);var knee=Bone(animator,side[4]);var foot=Bone(animator,side[5]);var toes=Bone(animator,side[6]);
    float outward=side[0]==HumanBodyBones.LeftUpperArm?-1:1;
    Vector3 Local(Transform from,Transform to)=>animator.transform.InverseTransformVector(to.position-from.position).normalized;
    if(!elbow.IsChildOf(arm)||!hand.IsChildOf(elbow)||!knee.IsChildOf(thigh)||!foot.IsChildOf(knee)||!toes.IsChildOf(foot)||
       Local(arm,elbow).x*outward<.75f||Local(elbow,hand).x*outward<.65f||
       Local(thigh,knee).y>-.7f||Local(knee,foot).y>-.7f||Local(foot,toes).z<.35f)
     throw new InvalidOperationException("Unexpected reference pose or bone hierarchy: "+side[0]);
   }
   Debug.Log("Companion reference rig verified: outward arms, downward legs, forward toes.");
  }

  static Transform Bone(Animator animator,HumanBodyBones bone){
   var result=animator.GetBoneTransform(bone);
   if(result==null)throw new InvalidOperationException("Missing companion bone: "+bone);
   return result;
  }
 }
}

