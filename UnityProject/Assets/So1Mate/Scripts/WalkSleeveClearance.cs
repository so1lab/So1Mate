using UnityEngine;

namespace Mori {
 // Applied after UniVRM writes the motion, before the pose audit samples it.
 [DefaultExecutionOrder(11005)]
 public sealed class WalkSleeveClearance : MonoBehaviour {
  Transform left,right;
  float leftSign,rightSign;
  const float OutwardDegrees=11f;

  public void Bind(UniHumanoid.Humanoid humanoid){
   left=humanoid.GetBoneTransform(HumanBodyBones.LeftUpperArm);
   right=humanoid.GetBoneTransform(HumanBodyBones.RightUpperArm);
   leftSign=Mathf.Sign(transform.InverseTransformVector(left.position-right.position).x);
   rightSign=-leftSign;
  }

  void LateUpdate(){
   left.rotation=Quaternion.AngleAxis(leftSign*OutwardDegrees,transform.forward)*left.rotation;
   right.rotation=Quaternion.AngleAxis(rightSign*OutwardDegrees,transform.forward)*right.rotation;
  }
 }
}
