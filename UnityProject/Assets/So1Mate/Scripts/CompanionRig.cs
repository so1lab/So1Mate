using System;
using UnityEngine;
using UniVRM10;

namespace Mori {
 // A Resources prefab shares its material assets between instances. Clone each
 // unique material once per rig, before UniVRM binds its expressions by name.
 // User-imported avatars already have a RuntimeGltfInstance that owns theirs.
 internal sealed class CompanionMaterialOwner : MonoBehaviour {
  readonly System.Collections.Generic.Dictionary<Material,Material> copies=new();
  internal void Bind(){
   foreach(var renderer in GetComponentsInChildren<Renderer>(true)){
    var materials=renderer.sharedMaterials;
    for(int i=0;i<materials.Length;i++){
     var original=materials[i];if(!original)continue;
     if(!copies.TryGetValue(original,out var copy)){
      copy=new Material(original){name=original.name};
      copies.Add(original,copy);
     }
     materials[i]=copy;
    }
    renderer.sharedMaterials=materials;
   }
  }
  void OnDestroy(){foreach(var copy in copies.Values)if(copy)Destroy(copy);}
 }

 public static class CompanionRig {
  internal static GameObject InstantiateBuiltIn(){
   var prefab=Resources.Load<GameObject>("Companion");
   if(prefab==null||!prefab.TryGetComponent<Vrm10Instance>(out _))
    throw new InvalidOperationException("Companion VRM prefab is missing");
   // Never clone the live body. Its control bones can already be in a gesture.
   var instance=UnityEngine.Object.Instantiate(prefab);
   try{instance.AddComponent<CompanionMaterialOwner>().Bind();return instance;}
   catch{UnityEngine.Object.Destroy(instance);throw;}
  }

  public static Transform CreateFacingPivot(Transform avatar, Transform parent){
   if(Quaternion.Angle(avatar.rotation,Quaternion.identity)>.01f)
    throw new InvalidOperationException("Initialize the avatar in its neutral orientation.");
   var pivot=new GameObject("Display facing").transform;
   pivot.SetParent(parent,false);
   avatar.SetParent(pivot,false);
   pivot.localRotation=Quaternion.Euler(0,180,0);
   return pivot;
  }

  internal static void ApplyDesktopMaterials(Transform avatar){
   var adjusted=new System.Collections.Generic.HashSet<Material>();
   foreach(var renderer in avatar.GetComponentsInChildren<Renderer>(true)){
    // Both loaders own their materials. Preserve the objects bound to the expressions.
    foreach(var material in renderer.sharedMaterials){
     if(material==null||!adjusted.Add(material))continue;
     if(material.HasProperty("_EmissionColor"))material.SetColor("_EmissionColor",Color.black);

     // Tune the imported MToon base colors for this workwear model without changing scene lighting.
     string name=material.name.Replace(" (Instance)","");
     float brightness=name switch {"clothing"=>.87f,"head"=>.94f,"body"=>.93f,_=>1f};
     if(brightness<1f&&material.HasProperty("_Color")){
      Color tint=material.GetColor("_Color");
      material.SetColor("_Color",new Color(tint.r*brightness,tint.g*brightness,tint.b*brightness,tint.a));
      Debug.Log("Workwear brightness: "+name+" × "+brightness+" ("+material.shader.name+")");
     }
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

