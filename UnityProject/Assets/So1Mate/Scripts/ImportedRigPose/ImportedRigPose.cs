using UniGLTF;
using UnityEngine;

namespace Mori {
 // Keep UniGLTF.Utils (not auto-referenced by Unity) behind a small API.
 public static class ImportedRigPose {
  public static void RestoreRotations(RuntimeGltfInstance model, Transform root) {
   var initial=model.InitialTransformStates;
   if(initial==null)return;
   foreach(var bone in root.GetComponentsInChildren<Transform>(true))
    if(initial.TryGetValue(bone,out var pose))bone.localRotation=pose.LocalRotation;
  }
 }
}
