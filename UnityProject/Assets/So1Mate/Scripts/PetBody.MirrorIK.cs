using UnityEngine;
namespace Mori {
 public sealed partial class PetBody {
  internal struct ArmGoal {
   public bool valid;
   public Vector2 wrist,elbow; // outward/up in shoulder widths
   public float tip;
  }
  struct Sleeve {
   public Transform forearm,wrist;
   public Vector3 forearmRest,wristRest;
   public void Extend(Transform a,Transform b,float factor){
    if(!a||!b||factor<=1.001f)return;
    forearm=a;wrist=b;forearmRest=a.localPosition;wristRest=b.localPosition;
    a.localPosition*=factor;b.localPosition*=factor;
   }
   public void Restore(){
    if(forearm)forearm.localPosition=forearmRest;
    if(wrist)wrist.localPosition=wristRest;
    this=default;
   }
  }
  Sleeve sleeveL,sleeveR;
  internal void ResetMirrorLengths(){sleeveL.Restore();sleeveR.Restore();}
  Vector3 mirrorPalmL,mirrorPalmR;
  float torsoRelease,armRelease,closeWeight;
  void DistributeMirror(ref ScreenPose screen){
   if(screen.mirrorHead||screen.mirrorTorso.sqrMagnitude>.001f)torsoRelease=.46f;
   if(torsoRelease<=0)return;
   torsoRelease-=Time.unscaledDeltaTime;
   var v=screen.mirrorTorso;
   v.z*=Mathf.Sign(model.forward.z);
   bool chest=rest.ContainsKey(HumanBodyBones.Chest),high=rest.ContainsKey(HumanBodyBones.UpperChest);
   if(chest)Pose(HumanBodyBones.Chest,v.x*.39f,v.y*.43f,v.z*.36f);
   if(high)Pose(HumanBodyBones.UpperChest,v.x*.18f,v.y*.19f,v.z*.16f);
   screen.mirrorTorso-=Vector3.Scale(screen.mirrorTorso,
     (chest?new Vector3(.39f,.43f,.36f):Vector3.zero)+(high?new Vector3(.18f,.19f,.16f):Vector3.zero));
   if(rest.ContainsKey(HumanBodyBones.Neck)){
    Pose(HumanBodyBones.Neck,screen.mirrorPitch*.3f,screen.mirrorYaw*.32f,screen.mirrorTilt*.27f*Mathf.Sign(model.forward.z));
    screen.mirrorPitch*=.7f;screen.mirrorYaw*=.68f;screen.mirrorTilt*=.73f;
   }
  }
  static float Ramp(float a,float b,float x)=>Mathf.SmoothStep(0,1,Mathf.InverseLerp(a,b,x));
  bool SolveMirror(ref ScreenPose s,ref Vector3 lu,ref Vector3 lf,ref Vector3 ru,ref Vector3 rf){
   mirrorPalmL=mirrorPalmR=Vector3.zero;
   float l=s.goalL.valid?s.mirrorLeft.z:0,r=s.goalR.valid?s.mirrorRight.z:0;
   if(l+r>0)armRelease=.45f;
   if(armRelease<=0){closeWeight=0;return false;}
   armRelease-=Time.unscaledDeltaTime;
   var a=s.goalL;var b=s.goalR;
   float y=Mathf.Min(a.wrist.y,b.wrist.y);
   float overhead=Ramp(.62f,1.22f,y);
   float gap=a.wrist.x+b.wrist.x;
   float together=(1-Ramp(.52f+overhead*.85f,.88f+overhead*.88f,gap))*
    (1-Ramp(.24f,.66f,Mathf.Abs(a.wrist.y-b.wrist.y)))*Ramp(-.92f,-.46f,y);
   float tips=1-Ramp(.27f,.51f,a.tip+b.tip);
   together=Mathf.Max(together,tips*(1-overhead)*Ramp(-.65f,-.38f,y)*(1-Ramp(.6f,.95f,gap)));
   closeWeight=Mathf.Lerp(closeWeight,together*Mathf.Min(l,r),1-Mathf.Exp(-20*Time.unscaledDeltaTime));
   bool ll=leftSide*model.right.x<0;
   SolveArm(true,ll?a:b,ll?l:r,ll?-1:1,overhead,ref lu,ref lf,ref sleeveL);
   SolveArm(false,ll?b:a,ll?r:l,ll?1:-1,overhead,ref ru,ref rf,ref sleeveR);
   return l+r>0;
  }
  void SolveArm(bool left,ArmGoal goal,float weight,float side,float overhead,ref Vector3 upper,ref Vector3 lower,ref Sleeve sleeve){
   var shoulder=left?HumanBodyBones.LeftShoulder:HumanBodyBones.RightShoulder;
   var arm=left?HumanBodyBones.LeftUpperArm:HumanBodyBones.RightUpperArm;
   var elbow=left?HumanBodyBones.LeftLowerArm:HumanBodyBones.RightLowerArm;
   var hand=left?HumanBodyBones.LeftHand:HumanBodyBones.RightHand;
   var a=animator.GetBoneTransform(arm);var b=animator.GetBoneTransform(elbow);var c=animator.GetBoneTransform(hand);
   if(!a||!b||!c)return;
   float lift=Ramp(.05f,1.25f,goal.wrist.y);
   Pose(shoulder,0,0,side*Mathf.Sign(model.forward.z)*weight*(lift*57+Ramp(-.55f,.22f,goal.elbow.y)*8));
   if(weight<=0)return;
   float u=Vector3.Distance(a.position,b.position),f=Vector3.Distance(b.position,c.position),len=u+f;
   if(len<.001f)return;
   var other=animator.GetBoneTransform(left?HumanBodyBones.RightUpperArm:HumanBodyBones.LeftUpperArm);
   var center=(a.position+other.position)*.5f;
   float near=Mathf.Min(weight,closeWeight);
   float crown=HeadWorld.y+FaceRadiusWorld*1.58f-center.y;
   float shortRig=Ramp(.95f,1.68f,crown/len);
   float high=Mathf.Clamp(crown/len,.91f,2.08f);
   float top=Ramp(.48f,1.22f,goal.wrist.y);
   float x=goal.wrist.x*.84f;
   x=Mathf.Lerp(x,Mathf.Max(x,.88f),Ramp(-.35f,.15f,goal.wrist.y)*(1-top));
   float y=Mathf.Lerp(goal.wrist.y*.65f,high*(.87f+.13f*near),top);
   x=Mathf.Lerp(x,Mathf.Lerp(.101f,.258f,overhead),near);
   y=Mathf.Lerp(y,Mathf.Lerp(Mathf.Clamp(goal.wrist.y*.37f,-.25f,.12f),high,overhead),near);
   float front=Mathf.Lerp(.16f,.76f,1-Ramp(.12f,.74f,Mathf.Abs(x)));
   front=Mathf.Lerp(front,.54f,top*near);
   Vector3 target=center+new Vector3(side*x,y,-front)*len;
   Vector3 reach=target-a.position;
   if(reach.sqrMagnitude<1e-7f)return;
   // Use the two segment lengths and a stable elbow plane. Only short rigs
   // get a bounded, frame-local sleeve extension for overhead targets.
   float arc=near*overhead;
   float extra=Mathf.Lerp(.08f,.52f,arc);
   float extension=Mathf.Clamp(reach.magnitude/len+extra-1,0,1.47f*shortRig);
   float factor=1+weight*top*extension;
   sleeve.Extend(vrm.Humanoid.GetBoneTransform(elbow),vrm.Humanoid.GetBoneTransform(hand),factor);
   u*=factor;f*=factor;
   float dist=Mathf.Clamp(reach.magnitude,Mathf.Abs(u-f)+.001f,(u+f)*.992f);
   var axis=reach.normalized;
   var pole=new Vector3(side*Mathf.Max(.28f,goal.elbow.x+.3f),Mathf.Min(-.18f,goal.elbow.y),.06f);
   pole=Vector3.Lerp(pole,new Vector3(side,-.3f,-.06f),top);
   var outDir=Vector3.ProjectOnPlane(pole,axis).normalized;
   float along=(u*u-f*f+dist*dist)/(2*dist);
   var joint=axis*along+outDir*Mathf.Sqrt(Mathf.Max(0,u*u-along*along));
   upper=Vector3.Slerp(upper,model.InverseTransformDirection(joint.normalized),weight);
   lower=Vector3.Slerp(lower,model.InverseTransformDirection((axis*dist-joint).normalized),weight);
   var palm=new Vector3(Mathf.Lerp(90+side*16,side<0?-32:212,overhead),side*Mathf.Lerp(72,4,overhead),near);
   if(side<0)mirrorPalmL=palm;else mirrorPalmR=palm;
  }
 }
}
