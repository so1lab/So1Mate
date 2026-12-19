using UnityEngine;
using H=UnityEngine.HumanBodyBones;

namespace Mori {
 // Post-process the displayed humanoid, after UniVRM but before transition blending.
 [DefaultExecutionOrder(11004)]
 internal sealed class FittedMotion : MonoBehaviour {
  enum Kind { General,Walk,Wave,Fold,Waist,Mouth,Cheek,Chest,Shrug }
  Kind kind;
  BodyFit fit;
  Transform hips,head;
  Limb left,right;
  bool playing,turned,sideCapture;
  float neutralSign;
  Quaternion initialHips;
  AnimationState clip;
  sealed class Limb {
   internal Transform arm,elbow,hand,index,little;
   Quaternion upper,lower,wrist;
   bool applied;
   internal Limb(UniHumanoid.Humanoid rig,bool left){
    arm=rig.GetBoneTransform(left?H.LeftUpperArm:H.RightUpperArm);
    elbow=rig.GetBoneTransform(left?H.LeftLowerArm:H.RightLowerArm);
    hand=rig.GetBoneTransform(left?H.LeftHand:H.RightHand);
    index=rig.GetBoneTransform(left?H.LeftIndexProximal:H.RightIndexProximal);
    little=rig.GetBoneTransform(left?H.LeftLittleProximal:H.RightLittleProximal);
   }
   internal bool Valid=>arm&&elbow&&hand;
   internal void Save(){
    upper=arm.localRotation;lower=elbow.localRotation;wrist=hand.localRotation;applied=true;
   }
   internal void Restore(){
    if(!applied||!Valid)return;
    arm.localRotation=upper;elbow.localRotation=lower;hand.localRotation=wrist;applied=false;
   }
  }
  internal void Bind(UniHumanoid.Humanoid rig,BodyFit profile){
   fit=profile;hips=rig.GetBoneTransform(H.Hips);head=rig.GetBoneTransform(H.Head);
   left=new Limb(rig,true);right=new Limb(rig,false);
   if(left.Valid&&right.Valid)neutralSign=Mathf.Sign(Vector3.Dot(right.arm.position-left.arm.position,transform.right));
  }
  internal void Begin(int index,string label,string intent,bool moving,bool skip,AnimationState state){
   playing=!skip;clip=state;sideCapture=false;
   string name=label??"";
   kind=moving||index==1?Kind.Walk:
    index==4||intent=="wave"||name.Contains("挥手")?Kind.Wave:
    name.Contains("抱臂")?Kind.Fold:name.Contains("叉腰")?Kind.Waist:
    name.Contains("掩嘴")||name.Contains("捂嘴")?Kind.Mouth:
    name.Contains("托腮")?Kind.Cheek:
    name.Contains("胸前")&&!name.Contains("受击")||name.Contains("拍胸")?Kind.Chest:
    name.Contains("摊手")||intent=="shrug"?Kind.Shrug:Kind.General;
  }
  internal void Restore(){
   left?.Restore();right?.Restore();
   if(turned&&hips)hips.localRotation=initialHips;
   turned=false;
  }
  internal void Stop(){Restore();playing=false;clip=null;}
  static float Blend(float a,float b,float value)=>Mathf.SmoothStep(0,1,Mathf.InverseLerp(a,b,value));
  void LateUpdate(){
   if(!playing||fit.Weight<=0||!hips||!head||!left.Valid||!right.Valid)return;
   // Some capture rigs start the shrug sideways with both arms extended.
   // Only reorient a side-on start, never a later turn within a gesture.
   if(kind==Kind.Shrug&&clip!=null){
    var axis=Vector3.ProjectOnPlane((right.arm.position-left.arm.position)*neutralSign,transform.up);
    float yaw=Vector3.SignedAngle(axis,transform.right,transform.up);
    if(clip.normalizedTime<.14f&&Mathf.Abs(yaw)>62&&Mathf.Abs(yaw)<122)sideCapture=true;
    if(sideCapture){
     initialHips=hips.localRotation;turned=true;
     hips.rotation=Quaternion.AngleAxis(yaw*fit.Weight,transform.up)*hips.rotation;
    }
   }
   Vector3 center=(left.arm.position+right.arm.position)*.5f;
   Vector3 across=right.arm.position-left.arm.position;
   float width=across.magnitude;
   if(width<.0001f)return;
   Vector3 side=across/width;
   if(Vector3.Dot(side,transform.right)<0)side=-side;
   var up=Vector3.ProjectOnPlane(center-hips.position,side).normalized;
   if(up.sqrMagnitude<.5f)return;
   var forward=Vector3.Cross(side,up);
   if(Vector3.Dot(forward,transform.forward)<0)forward=-forward;
   Adjust(left,center,side,up,forward,width);
   Adjust(right,center,side,up,forward,width);
  }
  void Adjust(Limb limb,Vector3 center,Vector3 side,Vector3 up,Vector3 front,float width){
   Vector3 a=limb.arm.position,b=limb.elbow.position,p=limb.hand.position;
   float reach=Vector3.Distance(a,b)+Vector3.Distance(b,p);
   if(reach<.0001f)return;
   Vector3 outside=Vector3.Dot(a-center,side)>0?side:-side;
   float high=Vector3.Dot(p-a,up)/reach,wide=Vector3.Dot(p-center,outside)/width;
   float depth=Vector3.Dot(p-center,front)/width;
   var target=p;
   float weight=0;
   var pole=up;
   if(kind==Kind.Shrug&&sideCapture){
    float t=Mathf.Clamp01(clip.normalizedTime);
    float rise=Blend(.035f,.23f,t)*(1-Blend(.71f,.97f,t));
    float accent=Mathf.Sin(t*Mathf.PI*5)*.042f*rise;
    var low=a+outside*(reach*.13f)-up*(reach*.95f)+front*(reach*.13f);
    var open=a+reach*(outside*.46f-up*(.21f+accent)+front*.47f);
    target=Vector3.Lerp(low,open,rise);pole=up+front*.45f;weight=1;
   }else if(kind==Kind.Wave&&high>-.20f){
    // Preserve the original wrist sweep, bend the elbow rather than foreshortening bones.
    var rest=center+outside*(width*.90f)+up*(reach*.29f)+front*(reach*.28f);
    target=Vector3.Lerp(p,rest,.56f);
    pole=up+front*.45f;
    weight=Blend(-.2f,.14f,high);
   }else if(kind==Kind.Fold&&wide<.55f){
    float layer=limb==left?.09f:-.09f;
    target=Vector3.Lerp(p,Vector3.Lerp(center,hips.position,.34f+layer)-outside*width*.28f+front*width*(fit.Front+.09f),.68f);
    weight=Blend(.55f,.02f,wide)*Blend(-.86f,-.54f,high);
   }else if(kind==Kind.Waist&&high<-.2f){
    target=Vector3.Lerp(hips.position,center,.27f)+outside*(width*fit.Side)+front*(width*.27f);
    weight=Blend(-.97f,-.76f,high)*Blend(-.2f,-.4f,high)*.82f;
    pole=up*.32f+front*.26f;
   }else if((kind==Kind.Mouth||kind==Kind.Cheek)&&high>-.30f){
    bool cheek=kind==Kind.Cheek;
    var near=head.position+front*width*(cheek?.43f:.61f)+outside*width*(cheek?.29f:.12f);
    target=near-up*width*(cheek?.11f:.05f);
    weight=Blend(-.30f,.09f,high)*.73f;
   }else if(kind==Kind.Chest&&wide<.57f){
    target=Vector3.Lerp(center,hips.position,.27f)+outside*width*.17f+front*width*(fit.Front+.1f);
    weight=Blend(.57f,.22f,wide)*Blend(-.84f,-.46f,high)*.76f;
   }else if(kind==Kind.Shrug&&wide>.72f){
    target=Vector3.Lerp(p,center+outside*width*1.13f-up*reach*.27f+front*reach*.49f,.44f);
    weight=Blend(.72f,1.2f,wide);
   }
   if(weight<=0){
    // A hanging arm can clear a coat without pinning the wrist or erasing its swing.
    if(high>-.52f||wide<.15f||Mathf.Abs(depth)>1.1f)return;
    float desired=Mathf.Clamp(wide,fit.Side,fit.Side+(kind==Kind.Wave?.26f:.48f));
    float shift=Mathf.Clamp((desired-wide)*width,-.28f*reach,.12f*reach);
    if(Mathf.Abs(shift)<.001f*reach)return;
    limb.Save();
    float fade=Blend(-.52f,-.89f,high)*Blend(.15f,.48f,wide)*fit.Weight;
    var turn=Quaternion.FromToRotation(p-a,p-a+outside*shift);
    limb.arm.rotation=Quaternion.Slerp(Quaternion.identity,turn,fade)*limb.arm.rotation;
    return;
   }
   limb.Save();
   var palm=limb.hand.rotation;
   PetBody.ReachHand(limb.arm,limb.elbow,limb.hand,target,pole,outside,weight*fit.Weight);
   if(sideCapture){
    if(limb.index&&limb.little){
     Vector3 fingers=(limb.index.position+limb.little.position)*.5f-limb.hand.position;
     Vector3 along=limb.hand.position-limb.elbow.position;
     var normal=Vector3.Cross(fingers,limb.index.position-limb.little.position)*(limb==left?-1:1);
     if(normal.sqrMagnitude>1e-10f&&along.sqrMagnitude>1e-8f){
      var direction=(along.normalized+front*.27f).normalized;
      var palmUp=Vector3.ProjectOnPlane(up+front*.25f,direction);
      if(palmUp.sqrMagnitude>.01f){
       var goal=Quaternion.LookRotation(direction,palmUp)*Quaternion.Inverse(Quaternion.LookRotation(fingers,normal))*limb.hand.rotation;
       limb.hand.rotation=Quaternion.RotateTowards(limb.hand.rotation,goal,95*fit.Weight);
      }
     }
    }
   }else limb.hand.rotation=Quaternion.Slerp(limb.hand.rotation,palm,.77f);
  }
 }
}
