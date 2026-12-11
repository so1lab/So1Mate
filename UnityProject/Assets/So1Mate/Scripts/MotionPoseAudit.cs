using System.Globalization;
using System.IO;
using UnityEngine;

namespace Mori {
 // Records the displayed bones in the model's own coordinate system.
 public sealed class MotionPoseAudit {
  static readonly HumanBodyBones[] Bones={
   HumanBodyBones.Hips,HumanBodyBones.LeftUpperArm,HumanBodyBones.LeftLowerArm,
   HumanBodyBones.LeftHand,HumanBodyBones.RightUpperArm,HumanBodyBones.RightLowerArm,
   HumanBodyBones.RightHand,HumanBodyBones.LeftFoot,HumanBodyBones.RightFoot
  };
  static readonly string[] Axes={"x","y","z"};
  readonly Transform root;
  readonly Transform[] joints=new Transform[Bones.Length];
  readonly StreamWriter output;

  public MotionPoseAudit(UniHumanoid.Humanoid humanoid,string path){
   root=humanoid.transform;
   for(int i=0;i<Bones.Length;i++){
    joints[i]=humanoid.GetBoneTransform(Bones[i]);
    if(joints[i]==null)throw new System.InvalidOperationException("Audit bone missing: "+Bones[i]);
   }
   output=new StreamWriter(path);
   output.Write("seconds,stage");
   foreach(var bone in Bones)foreach(var axis in Axes)output.Write(","+bone+"_"+axis);
   output.WriteLine();
  }

  public void Write(float time,string stage){
   output.Write(time.ToString("F4",CultureInfo.InvariantCulture)+","+stage);
   foreach(var joint in joints){
    var p=root.InverseTransformPoint(joint.position);
    output.Write(string.Format(CultureInfo.InvariantCulture,",{0:F5},{1:F5},{2:F5}",p.x,p.y,p.z));
   }
   output.WriteLine();
  }

  public void Close()=>output.Dispose();
 }
}
