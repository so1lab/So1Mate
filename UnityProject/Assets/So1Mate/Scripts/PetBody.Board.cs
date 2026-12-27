using UnityEngine;
namespace Mori {
 public sealed partial class PetBody {
  bool BoardLeft(float side){
   var l=animator.GetBoneTransform(HumanBodyBones.LeftUpperArm);
   var r=animator.GetBoneTransform(HumanBodyBones.RightUpperArm);
   return l&&r&&(l.position.x-r.position.x)*side>0;
  }
  internal Vector3 PlayTip(float side){
   var rig=BoardLeft(side)?leftHandRig:rightHandRig;
   if(rig==null||!rig.joint[5])return GuideJoint(true,side);
   var tip=rig.joint[5];return tip.position+(tip.position-tip.parent.position)*.86f;
  }
  // Preserve both measured limb lengths. Only the cursor travels beyond arm reach.
  void PlayBoardPose(ScreenPose pose){
   bool lead=BoardLeft(pose.playSide);
   Arm(lead,pose.playSide,true);
   if(!hoodie)Arm(!lead,-pose.playSide,false);
   void Arm(bool left,float side,bool active){
    var upper=animator.GetBoneTransform(left?HumanBodyBones.LeftUpperArm:HumanBodyBones.RightUpperArm);
    var fore=animator.GetBoneTransform(left?HumanBodyBones.LeftLowerArm:HumanBodyBones.RightLowerArm);
    var hand=animator.GetBoneTransform(left?HumanBodyBones.LeftHand:HumanBodyBones.RightHand);
    if(!upper||!fore||!hand)return;
    float length=(upper.position-fore.position).magnitude+(fore.position-hand.position).magnitude;
    var outward=Vector3.right*side;
    var cameraSide=Vector3.back;
    float extension=active?pose.pointWeight:0;
    float think=active?pose.ponder:0;
    var poised=outward*.36f+cameraSide*.46f-Vector3.up*.57f;
    var chin=outward*.09f+cameraSide*.73f+Vector3.up*.09f;
    var arm=Vector3.Lerp(poised,chin,think);
    Vector3 direction=new Vector3(pose.aim.x,Mathf.Clamp(pose.aim.y,-.62f,.68f),-.24f).normalized;
    Vector3 point=direction*(.79f+.2f*pose.press)-Vector3.up*.09f+cameraSide*.12f;
    arm=Vector3.Lerp(arm,point,extension);
    arm=Vector3.Lerp(arm,active?outward*.7f+Vector3.up*.58f+cameraSide*.28f:outward*.24f+cameraSide*.44f-Vector3.up*.53f,pose.cheer);
    float stance=active?pose.gameWeight:0;
    arm=Vector3.Lerp(arm,Vector3.Scale(pose.gameHand,new Vector3(side,1,-1)),stance);
    float weight=active?Mathf.Max(.74f,Mathf.Max(think,Mathf.Max(extension,pose.cheer))):.56f;
    ReachHand(upper,fore,hand,upper.position+arm*length,Vector3.up,outward,Mathf.Max(weight,stance));
    var rig=left?leftHandRig:rightHandRig;
    if(rig==null)return;
    var forward=Vector3.Lerp((hand.position-fore.position).normalized,direction,extension);
    if(think>.1f)forward=Vector3.Lerp(forward,Vector3.up*.7f+cameraSide*.3f,think);
    if(stance>.01f)forward=Vector3.Lerp(forward,Vector3.up*.46f+outward*.51f+cameraSide*.39f,stance*pose.gamePalm);
    var palm=Vector3.ProjectOnPlane(Vector3.down*.75f+Vector3.forward*.62f,forward).normalized;
    if(palm.sqrMagnitude>.1f&&forward.sqrMagnitude>.1f){
     var want=Quaternion.LookRotation(palm,forward)*Quaternion.Inverse(rig.frame);
     var relaxed=fore.rotation*rest[left?HumanBodyBones.LeftHand:HumanBodyBones.RightHand];
     hand.rotation=Quaternion.RotateTowards(relaxed,want,Mathf.Max(stance*.6f,Mathf.Max(think,extension))*85);
    }
    rig.active=true;
    RelaxHand(rig,Mathf.Lerp(.34f+.48f*Mathf.Max(pose.cheer,Mathf.Max(think,extension)),Mathf.Lerp(.91f,.21f,pose.gamePalm),stance));
    for(int k=3;k<=5;k++)if(rig.joint[k])rig.joint[k].localRotation=Quaternion.Slerp(rig.joint[k].localRotation,rig.neutral[k],extension);
   }
  }
 }
}