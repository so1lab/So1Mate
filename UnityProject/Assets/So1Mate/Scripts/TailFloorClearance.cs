using UnityEngine;

namespace Mori {
 // The first pass aims the spring chain. This pass checks the actual fin joints after it has flexed.
 [DefaultExecutionOrder(11012)]
 internal sealed class TailFloorClearance : MonoBehaviour {
  CompanionTail tail;
  Transform stage;
  internal bool RestSequence {get;set;}

  internal void Bind(CompanionTail rig,Transform stageRoot){tail=rig;stage=stageRoot;}

  void LateUpdate() {
   tail.LimitSpringPose(Time.deltaTime);
   float clearance=(RestSequence?.036f:.012f)*transform.lossyScale.y;
   float missing=stage.position.y+clearance-tail.LowestJoint;
   if(missing<=0)return;
   Vector3 horizontal=Vector3.ProjectOnPlane(tail.Tip.position-tail.Pivot.position,Vector3.up);
   if(horizontal.sqrMagnitude<.000001f)return;
   float lift=Mathf.Min(36,Mathf.Atan2(missing*1.15f,horizontal.magnitude)*Mathf.Rad2Deg);
   Vector3 axis=Vector3.Cross(horizontal.normalized,Vector3.up);
   tail.Pivot.rotation=Quaternion.AngleAxis(lift,axis)*tail.Pivot.rotation;
  }
 }
}
