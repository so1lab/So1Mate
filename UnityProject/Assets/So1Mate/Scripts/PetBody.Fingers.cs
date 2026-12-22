using UnityEngine;
namespace Mori {
 public sealed partial class PetBody {
  internal sealed class HandRig {
   internal Transform wrist;
   internal Quaternion frame;
   internal Transform[] joint=new Transform[15];
   internal Vector3[] bend=new Vector3[15],fan=new Vector3[15];
   internal Quaternion[] neutral=new Quaternion[15];
   internal bool active;
  }
  HandRig leftHandRig,rightHandRig;
  internal int DigitCount {get;private set;}
  void BindDigits(){
   DigitCount=0;
   leftHandRig=BindHand(true);rightHandRig=BindHand(false);
  }
  HandRig BindHand(bool left){
   var hand=MeasureHand(left,animator.GetBoneTransform);
   if(hand!=null)foreach(var j in hand.joint)if(j!=null)DigitCount++;
   return hand;
  }
  internal static HandRig MeasureHand(bool left,System.Func<HumanBodyBones,Transform> bone){
   var rig=new HandRig();
   var wrist=rig.wrist=bone(left?HumanBodyBones.LeftHand:HumanBodyBones.RightHand);
   int first=(int)(left?HumanBodyBones.LeftThumbProximal:HumanBodyBones.RightThumbProximal);
   for(int i=0;i<15;i++)rig.joint[i]=bone((HumanBodyBones)(first+i));
   var index=rig.joint[3];var little=rig.joint[12];
   if(!wrist||!index||!little)return null;
   var along=((index.position+little.position)*.5f-wrist.position).normalized;
   var across=(index.position-little.position).normalized;
   var axis=Vector3.Cross(along,across).normalized;
   if(axis.sqrMagnitude<.1f)return null;
   var palm=axis*(left?-1:1);
   rig.frame=Quaternion.Inverse(wrist.rotation)*Quaternion.LookRotation(palm,along);
   for(int i=0;i<15;i++){
    Transform j=rig.joint[i];if(!j)continue;
    Vector3 dir=i%3!=2&&rig.joint[i+1]?rig.joint[i+1].position-j.position:j.position-j.parent.position;
    rig.bend[i]=j.InverseTransformDirection(Vector3.Cross(dir.normalized,i<3?palm*.75f-across:palm).normalized);
    rig.fan[i]=j.InverseTransformDirection(axis);
    rig.neutral[i]=j.localRotation;

   }
   return rig;
  }
  static readonly float[] BendAngles={32,38,45,62,77,44};
  static readonly float[] FanAngles={0,14,-7,-4,-9};
  internal static void RelaxHand(HandRig rig,float curl){
   if(rig==null)return;
   for(int i=0;i<15;i++){
    var j=rig.joint[i];
    if(j)j.localRotation=rig.neutral[i]*Quaternion.AngleAxis(BendAngles[i<3?i:3+i%3]*curl,rig.bend[i]);
   }
  }
  static bool ApplyHand(HandRig rig,float[] values,Vector3 palmGoal){
   if(rig==null||values==null&&!rig.active&&palmGoal.z<=0)return false;
   float gain=1-Mathf.Exp(-21*Time.unscaledDeltaTime);
   bool live=values!=null||palmGoal.z>0;
   if(live){
    var w=rig.wrist;
    var arm=w.position-w.parent.position;
    float a=Mathf.Atan2(arm.y,arm.x)*Mathf.Rad2Deg;
    float natural=values==null?90:a+Mathf.Clamp(Mathf.DeltaAngle(a,values[6]),-55,55);
    float angle=Mathf.LerpAngle(natural,palmGoal.x,palmGoal.z)*Mathf.Deg2Rad;
    var target=Quaternion.LookRotation(Quaternion.AngleAxis(palmGoal.y*palmGoal.z,Vector3.up)*Vector3.back,new Vector3(Mathf.Cos(angle),Mathf.Sin(angle),0))*Quaternion.Inverse(rig.frame);
    w.rotation=Quaternion.Slerp(w.rotation,target,gain);
   }
   rig.active=live;
   for(int i=0;i<15;i++){
    var j=rig.joint[i];if(!j)continue;
    var target=rig.neutral[i];
    if(live){
     float curl=values==null?0:Mathf.Clamp01(values[i/3]);
     // Preserve observed fingers for chest-level contact, even when only the index tips meet.
     if(Mathf.Abs(palmGoal.y)<25)curl=Mathf.Lerp(curl,i<3?.68f:.32f,palmGoal.z);
     if(i%3==0)target*=Quaternion.AngleAxis(FanAngles[i/3]*(values==null?0:Mathf.Clamp01(values[5])*(1-palmGoal.z))*(1-curl),rig.fan[i]);
     target*=Quaternion.AngleAxis(BendAngles[i<3?i:3+i%3]*curl,rig.bend[i]);
    }
    if(!live&&Quaternion.Angle(j.localRotation,target)<.35f)j.localRotation=target;
    else {j.localRotation=Quaternion.Slerp(j.localRotation,target,gain);rig.active=true;}
   }
   return live;
  }
  internal float CurlSample(bool screenLeft,int digit){
   var rig=screenLeft==(leftSide*model.right.x<0)?leftHandRig:rightHandRig;
   int i=digit*3+1;
   return rig==null||!rig.joint[i]?-1:Quaternion.Angle(rig.neutral[i],rig.joint[i].localRotation);
  }
 }
}
