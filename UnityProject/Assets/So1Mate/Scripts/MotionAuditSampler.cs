using UnityEngine;

namespace Mori {
 [DefaultExecutionOrder(11010)]
 public sealed class MotionAuditSampler : MonoBehaviour {
  public MotionPoseAudit Audit;
  public float Started;

  void LateUpdate()=>Audit?.Write(Time.time-Started,"displayed");
 }
}
