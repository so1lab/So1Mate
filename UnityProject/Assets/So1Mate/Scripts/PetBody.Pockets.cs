using UnityEngine;

namespace Mori {
 public sealed partial class PetBody {
  // Fit to the commissioned hoodie only. Ratios are relative to the arm span,
  // so desktop scale, facing and the avatar's root offset don't move the cuffs.
  bool hoodie;
  internal bool HasHoodie=>hoodie;
  Transform pocketSpine;
  float pocketTime;
  int pocketFrame=-2;
  internal Vector2 Tucked {get;private set;}
  void BindHoodie(){
   pocketSpine=animator.GetBoneTransform(HumanBodyBones.Spine);
   hoodie=pocketSpine&&leftHandRig!=null&&rightHandRig!=null&&
    (vrm.Vrm.Meta?.Name?.StartsWith("守一大肥鱼",System.StringComparison.Ordinal)??false);
  }

  void TuckHands(bool allowed,ref Vector3 lu,ref Vector3 ll,ref Vector3 ru,ref Vector3 rl,float boardSide){
   Tucked=default;
   if(!hoodie)return;
   // Start already tucked. After a gesture, walk or drag, ease back in.
   // The preview can sample multiple times per frame or only once per request.
   if(pocketFrame==-2)pocketTime=.78f;
   else if(pocketFrame!=Time.frameCount){
    if(pocketFrame+1!=Time.frameCount)pocketTime=.78f; // The motion rig blends back to this pose.
    pocketTime=Mathf.Min(.78f,pocketTime+Time.deltaTime);
   }
   pocketFrame=Time.frameCount;
   if(!allowed){pocketTime=0;return;}
   float l=boardSide!=0&&BoardLeft(boardSide)?0:TuckSide(true,leftSide,ref lu,ref ll);
   float r=boardSide!=0&&!BoardLeft(boardSide)?0:TuckSide(false,-leftSide,ref ru,ref rl);
   Tucked=new Vector2(l,r);
  }

  float TuckSide(bool left,float side,ref Vector3 upper,ref Vector3 lower){
   float blend=Ease(Mathf.InverseLerp(left?.08f:0,left?.76f:.63f,pocketTime));
   if(blend<.001f)return 0;
   var wrist=(left?leftHandRig:rightHandRig).wrist;
   var arm=animator.GetBoneTransform(left?HumanBodyBones.LeftUpperArm:HumanBodyBones.RightUpperArm);
   var forearm=animator.GetBoneTransform(left?HumanBodyBones.LeftLowerArm:HumanBodyBones.RightLowerArm);
   float a=Vector3.Distance(arm.position,forearm.position),b=Vector3.Distance(forearm.position,wrist.position);
   float span=a+b;
   if(span<.0001f)return 0;
   var outwards=model.right*side;
   // The pocket is sewn low on the hoodie. Pull slightly away from the fabric
   // on the way in and out, then let the pads of the fingers turn inward.
   float arc=4*blend*(1-blend);
   Vector3 target=pocketSpine.position+span*(outwards*(.398f+.195f*arc)
    +model.up*(.014f+.09f*arc)+model.forward*(.357f+.15f*arc));
   var offset=target-arm.position;
   var axis=offset.normalized;
   float d=Mathf.Clamp(offset.magnitude,Mathf.Abs(a-b)+span*.01f,span*.99f);
   float along=(a*a+d*d-b*b)/(2*d);
   var pole=Vector3.ProjectOnPlane(outwards*.79f-model.forward*.48f,axis).normalized;
   var elbow=axis*along+pole*Mathf.Sqrt(Mathf.Max(0,a*a-along*along));
   upper=Vector3.Slerp(upper.normalized,model.InverseTransformDirection(elbow).normalized,blend);
   lower=Vector3.Slerp(lower.normalized,model.InverseTransformDirection(axis*d-elbow).normalized,blend);
   return blend;
  }

  void TurnCuff(HandRig hand,float side,float weight){
   if(weight<=0||hand==null)return;
   var wrist=hand.wrist;
   if(!rest.TryGetValue(hand==leftHandRig?HumanBodyBones.LeftHand:HumanBodyBones.RightHand,out var bind))return;
   // Solve from the bind pose every frame. Accumulating the correction here
   // would keep the palm turned in when it is already coming out.
   var neutral=wrist.parent.rotation*bind;
   Vector3 toward=neutral*hand.frame*Vector3.up;
   Vector3 inside=model.TransformDirection(new Vector3(-side*.81f,-.55f,-.46f));
   var delta=Quaternion.FromToRotation(toward,inside);
   var desired=Quaternion.Slerp(Quaternion.identity,delta,Ease(weight))*neutral;
   wrist.rotation=Quaternion.Slerp(wrist.rotation,desired,1-(1-Ease(weight))*Mathf.Exp(-Time.deltaTime*31));
   RelaxHand(hand,Mathf.Lerp(.26f,.17f,weight));
   hand.active=true;
  }
 }
}
