using UnityEngine;

namespace Mori {
 // The first pass aims the spring chain. This pass checks the actual fin joints after it has flexed.
 [DefaultExecutionOrder(11013)]
 internal sealed class TailFloorClearance : MonoBehaviour {
  CompanionTail tail;
  MotionTailDriver driver;
  Transform stage;
  internal bool RestSequence {get;set;}

  internal void Bind(CompanionTail rig,Transform stageRoot){tail=rig;stage=stageRoot;driver=GetComponent<MotionTailDriver>();}

  void LateUpdate() {
   float height=(tail.Pivot.position.y-stage.position.y)/Mathf.Max(.0001f,tail.WorldReach);
   float support=Mathf.SmoothStep(0,1,Mathf.InverseLerp(RestSequence?.86f:.59f,.34f,height));
   // A chair limits spring travel like a ledge, but the fin can still hang
   // in the air. Only floor contact should flatten the chain.
   tail.LimitSpringPose(Time.deltaTime,Mathf.Max(support,driver!=null?driver.ChairSupport:0));
   tail.RestOnSurface(stage.position.y,support);
   float clearance=Mathf.Lerp((RestSequence?.036f:.012f)*transform.lossyScale.y,.035f*tail.WorldReach,support);
   if(support>0)tail.SupportFins(stage.position.y+Mathf.Min(clearance,.035f*tail.WorldReach));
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
