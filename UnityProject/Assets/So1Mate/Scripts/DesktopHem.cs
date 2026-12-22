using UnityEngine;
using System.Collections.Generic;
namespace Mori {
 // UniVRM schedules spring integration at 11010. Limit fabric only after that job.
 // A VRoid skirt already inherits motion from each upper leg. Leave hair and tails alone.
 [DefaultExecutionOrder(11013)]
 internal sealed class DesktopHem : MonoBehaviour {
  sealed class Joint {
   internal Transform bone;
   internal Quaternion rest;
   internal float limit;
  }
  readonly List<Joint> hem=new();
  internal bool Guard;
  internal void Bind(){
   foreach(var joint in transform.GetComponentsInChildren<Transform>(true)){
    string name=joint.name;
    if(!name.StartsWith("J_Sec_",System.StringComparison.Ordinal)||!name.Contains("Skirt")||joint.childCount==0)continue;
    hem.Add(new Joint{bone=joint,rest=joint.localRotation,limit=name.EndsWith("2",System.StringComparison.Ordinal)?7:11});
   }
   enabled=hem.Count>0;
  }
  void LateUpdate(){
   if(!Guard)return;
   foreach(var j in hem)
    j.bone.localRotation=Quaternion.RotateTowards(j.rest,j.bone.localRotation,j.limit);
  }
 }
}

