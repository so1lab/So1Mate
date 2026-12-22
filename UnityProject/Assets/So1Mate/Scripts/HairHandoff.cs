using UnityEngine;
using UniVRM10;
namespace Mori {
 // A dormant rig has no useful world-space hair velocity. Blend in only the head springs
 // after UniVRM's job, once per activation. The tail and the rest of the physics stay live.
 [DefaultExecutionOrder(11014)]
 internal sealed class HairHandoff : MonoBehaviour {
  VRM10SpringBoneJoint[] strands;
  Quaternion[] bind;
  float born;
  internal void Bind(Transform head){
   strands=head.GetComponentsInChildren<VRM10SpringBoneJoint>(true);
   bind=new Quaternion[strands.Length];
   for(int i=0;i<bind.Length;i++)bind[i]=strands[i].transform.localRotation;
  }
  void OnEnable(){born=Time.time;}
  void LateUpdate(){
   if(strands==null)return;
   float t=Time.time-born;
   if(t>.44f)return;
   float mix=BeatCurve.Rise(t,.14f,.44f);
   for(int i=0;i<strands.Length;i++){
    var joint=strands[i].transform;
    joint.localRotation=Quaternion.Slerp(bind[i],joint.localRotation,mix);
   }
  }
 }
}
