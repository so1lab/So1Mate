using UnityEngine;

namespace Mori {
 // One neutral-pose measurement shared by the procedural and VRMA rigs.
 // All positions are normalized in the pet root, before the user sets size or yaw.
 internal sealed class BodyFit {
  internal bool Original;
  internal readonly bool Builtin;
  readonly float factor,span,arm,leg,torso;
  readonly Vector3 center;
  readonly int[] widths=new int[64],depths=new int[64],sleeves=new int[64];
  float width,depth,sleeve;
  internal float Weight=>Original||Builtin?0:factor;
  internal float Stride=>Mathf.Lerp(1,Mathf.Clamp(leg/1.03f,.9f,1.36f),Weight);
  internal float Travel=>Mathf.Sqrt(Stride);
  internal float ArmOut=>Mathf.Lerp(.61f,Mathf.Clamp(.105f+2*(width+sleeve-.5f)*span/Mathf.Max(.01f,arm),.12f,.46f),Weight);
  internal float Side=>Mathf.Clamp(width+sleeve+.04f,.61f,.94f);
  internal float Front=>Mathf.Clamp(depth+sleeve+.08f,.42f,.94f);
  internal BodyFit(Animator rig,Transform root,bool imported){
   Builtin=!imported;
   Vector3 P(HumanBodyBones b)=>root.InverseTransformPoint(rig.GetBoneTransform(b).position);
   float Chain(HumanBodyBones a,HumanBodyBones b,HumanBodyBones c){
    if(!rig.GetBoneTransform(a)||!rig.GetBoneTransform(b)||!rig.GetBoneTransform(c))return 0;
    return Vector3.Distance(P(a),P(b))+Vector3.Distance(P(b),P(c));
   }
   var l=P(HumanBodyBones.LeftUpperArm);var r=P(HumanBodyBones.RightUpperArm);
   center=(l+r)*.5f;span=Vector3.Distance(l,r);
   torso=center.y-P(HumanBodyBones.Hips).y;
   arm=.5f*(Chain(HumanBodyBones.LeftUpperArm,HumanBodyBones.LeftLowerArm,HumanBodyBones.LeftHand)+
    Chain(HumanBodyBones.RightUpperArm,HumanBodyBones.RightLowerArm,HumanBodyBones.RightHand));
   leg=.5f*(Chain(HumanBodyBones.LeftUpperLeg,HumanBodyBones.LeftLowerLeg,HumanBodyBones.LeftFoot)+
    Chain(HumanBodyBones.RightUpperLeg,HumanBodyBones.RightLowerLeg,HumanBodyBones.RightFoot));
   if(span<.06f||arm<.1f||torso<.1f||leg<.1f)return;
   factor=Mathf.SmoothStep(0,1,.55f*Mathf.InverseLerp(1.22f,2.05f,arm/span)+.45f*Mathf.InverseLerp(.76f,1.08f,arm/torso));
  }
  // Reuse the sole pass. Trim outliers (hair, wings, accessories) with a
  // central torso slice, a sleeve slice and bounded percentiles.
  internal void Sample(Vector3 point){
   if(Builtin||factor<=0)return;
   var q=point-center;
   float x=Mathf.Abs(q.x)/span,z=Mathf.Abs(q.z)/span;
   if(q.y<-.22f*torso&&q.y>-.96f*torso&&z<.55f&&x<.71f){
    if(z<.29f)widths[(int)(x*64)]++;
    if(x<.4f)depths[(int)(z*64)]++;
   }else if(x>.5f+.12f*arm/span&&x<.5f+.42f*arm/span){
    float radius=Mathf.Sqrt(q.y*q.y+q.z*q.z)/span;
    if(radius<.27f)sleeves[(int)(radius*64)]++;
   }
  }
  static float Quantile(int[] bins,float fraction,float fallback){
   int n=0;foreach(int count in bins)n+=count;
   if(n<12)return fallback;
   int left=Mathf.CeilToInt(n*fraction);
   for(int i=0;i<bins.Length;i++)if((left-=bins[i])<=0)return (i+.5f)/64;
   return fallback;
  }
  internal void Finish(){
   width=Mathf.Clamp(Quantile(widths,.96f,.47f),.36f,.62f);
   depth=Mathf.Clamp(Quantile(depths,.90f,.32f),.20f,.47f);
   sleeve=Mathf.Clamp(Quantile(sleeves,.88f,.14f),.08f,.24f);
  }
  internal BodyFitView View()=>new BodyFitView{original=Original,builtin=Builtin,weight=Weight,
   armRatio=arm/Mathf.Max(span,.001f),legRatio=leg/2.85f,stride=Stride,armDegrees=Mathf.Atan(ArmOut)*Mathf.Rad2Deg};
 }
}
