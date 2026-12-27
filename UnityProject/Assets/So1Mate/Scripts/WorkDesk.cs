using System;
using System.IO;
using UnityEngine;

namespace Mori {
 internal struct DeskPose {
  internal float amount,seat,hinge,place,tap,scroll,scan,lean,chin,glance,stretch,scratch,check,time,trouble;
 }
 internal sealed class WorkDesk {
  internal readonly Transform deck,lid;
  static Mesh[] parts;
  static Material[] paint;
  static Vector4[] curves;
  readonly AudioSource keys;
  readonly Light glow;
  static AudioClip click;
  int lastKey;
  internal WorkDesk(Transform parent) {
   if(parts==null)Load();
   deck=new GameObject("Pocket notebook").transform;deck.SetParent(parent,false);
   lid=new GameObject("Hinge").transform;lid.SetParent(deck,false);
   for(int i=0;i<12;i++)if(parts[i]){
    var o=new GameObject("Shell "+i);o.transform.SetParent(i>=6?lid:deck,false);
    o.AddComponent<MeshFilter>().sharedMesh=parts[i];
    var renderer=o.AddComponent<MeshRenderer>();renderer.sharedMaterial=paint[i%6];
    renderer.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
   }
   glow=new GameObject("Display bounce").AddComponent<Light>();
   glow.transform.SetParent(deck,false);glow.transform.localPosition=new Vector3(0,.42f,.18f);
   glow.type=LightType.Point;glow.color=new Color(.41f,.73f,1);glow.intensity=0;
   keys=deck.gameObject.AddComponent<AudioSource>();keys.playOnAwake=false;keys.spatialBlend=0;
   deck.gameObject.SetActive(false);
  }
  static void Load(){
   using var r=new BinaryReader(new MemoryStream(Resources.Load<TextAsset>("WorkBook").bytes));
   curves=new Vector4[40];
   for(int i=0;i<40;i++)curves[i]=new Vector4(r.ReadSingle(),r.ReadSingle(),r.ReadSingle(),r.ReadSingle());
   paint=new[]{PetBody.MakeMaterial(new Color(.99f,.965f,.91f)),PetBody.MakeMaterial(new Color(.35f,.57f,.8f)),
    PetBody.MakeMaterial(new Color(.12f,.38f,.73f)),PetBody.MakeMaterial(new Color(.27f,.83f,1)),
    PetBody.MakeMaterial(new Color(1,.52f,.14f)),PetBody.MakeMaterial(new Color(.68f,.85f,1))};
   parts=new Mesh[12];
   for(int i=0;i<12;i++){
    int n=r.ReadInt32();if(n==0)continue;
    var v=new Vector3[n];var normal=new Vector3[n];var tri=new int[n];
    for(int j=0;j<n;j++){
     v[j]=new Vector3(r.ReadSingle(),r.ReadSingle(),r.ReadSingle());
     normal[j]=new Vector3(r.ReadSingle(),r.ReadSingle(),r.ReadSingle());tri[j]=j;
    }
    var mesh=new Mesh{vertices=v,normals=normal,triangles=tri};mesh.RecalculateBounds();mesh.UploadMeshData(true);parts[i]=mesh;
   }
   // A short two-impact plastic key click. No external sound assets.
   var random=new System.Random(707);var samples=new float[2112];
   for(int i=0;i<samples.Length;i++){
    double t=i/48000d,u=t>.017?t-.017:t;
    samples[i]=(float)((t>.017?.39:1)*Math.Exp(-u*290)*(.42*Math.Sin(u*5200)+.25*Math.Sin(u*11000)+.46*(random.NextDouble()-.5)));
   }
   click=AudioClip.Create("Notebook key",samples.Length,1,48000,false);click.SetData(samples,0);
  }
  internal static Vector4 Sample(float t){
   float f=Mathf.Clamp01(t)*39;int a=(int)f;
   return Vector4.Lerp(curves[a],curves[Math.Min(a+1,39)],f-a);
  }
  internal void Set(DeskPose p,bool sound){
   float show=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.29f,.91f,p.amount));
   if(show<=0){Hide();return;}
   if(!deck.gameObject.activeSelf)deck.gameObject.SetActive(true);
   float side=1-p.place;
   deck.localPosition=new Vector3(.62f*side,.281f+.79f*side+.16f*Mathf.Sin(p.place*Mathf.PI),-.91f+.69f*side);
   deck.localRotation=Quaternion.Euler(-3*side,side*34,side*24);
   deck.localScale=Vector3.one*(.76f*show);
   lid.localRotation=Quaternion.Euler(-108*p.hinge,0,0);
   glow.range=1.55f*deck.lossyScale.x;glow.intensity=.19f*p.hinge;
   int beat=(int)(p.time*6.4f);
   if(beat!=lastKey&&p.tap>.55f&&sound&&beat%9!=8){
    keys.pitch=.93f+.045f*(beat%5);keys.PlayOneShot(click,.14f*p.tap);
   }
   lastKey=beat;
  }
  internal void Hide(){if(deck&&deck.gameObject.activeSelf)deck.gameObject.SetActive(false);}
 }

 public sealed partial class PetBody {
  internal void WorkIK(DeskPose p,WorkDesk book){
   if(!book.deck)return;
   bool screenLeft=BoardLeft(-1);
   // While leaving the pocket the near hinge follows the actual hand,
   // including the part of the reach which short arms cannot cover.
   Arm(!screenLeft,1);Arm(screenLeft,-1);
   void Arm(bool left,float side){
    var a=animator.GetBoneTransform(left?HumanBodyBones.LeftUpperArm:HumanBodyBones.RightUpperArm);
    var b=animator.GetBoneTransform(left?HumanBodyBones.LeftLowerArm:HumanBodyBones.RightLowerArm);
    var hand=animator.GetBoneTransform(left?HumanBodyBones.LeftHand:HumanBodyBones.RightHand);
    var rig=left?leftHandRig:rightHandRig;
    if(!a||!b||!hand)return;
    float pick=side>0?1:Mathf.SmoothStep(0,1,p.place*1.8f);
    float weight=p.amount*pick;
    float up=.5f+.5f*Mathf.Sin(p.time*20+side*1.57f);
    float press=p.tap*up;
    float track=side>0?p.scroll:0;
    float typing=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.23f,.92f,p.hinge));
    var grip=book.deck.TransformPoint(new Vector3(side*.21f,.14f,.17f));
    float held=1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(.35f,.87f,p.place));
    var fetch=Vector3.Lerp(new Vector3(side*.47f,.41f,-.56f),Root.InverseTransformPoint(grip),held);
    var keyboard=new Vector3(side*(.295f+.053f*Mathf.Sin(p.time*3.6f+side)*p.tap)-track*.20f,
     .381f+.080f*press+.014f*Mathf.Cos(p.time*3.3f+side),-.48f+.035f*Mathf.Sin(p.time*4.5f)*p.tap+.13f*track);
    var target=Vector3.Lerp(fetch,keyboard,typing);
    if(side>0){
     var tip=Root.InverseTransformPoint(book.lid.TransformPoint(new Vector3(.43f,.11f,.68f)));
     target=Vector3.Lerp(target,tip,Mathf.SmoothStep(0,1,p.place)*Mathf.SmoothStep(0,1,1-typing));
     target=Vector3.Lerp(target,new Vector3(.24f,.96f,-.38f),p.chin);
     target=Vector3.Lerp(target,new Vector3(.63f,1.20f+.05f*Mathf.Sin(p.time*12),-.18f),p.scratch);
    }
    target=Vector3.Lerp(target,new Vector3(side*.69f,1.41f,-.17f),p.stretch);
    ReachHand(a,b,hand,Root.TransformPoint(target),Root.up,Root.right*side,weight);
    if(side>0&&held>0)book.deck.position+=(hand.position-grip)*held;
    if(rig==null)return;
    float curl=side>0?Mathf.Max(p.chin,p.scratch):0;
    Vector3 along=Root.TransformDirection(Vector3.Lerp(new Vector3(-side*.31f,-.34f,-1),new Vector3(-side*.4f,.9f,-.42f),curl+p.stretch));
    Vector3 palm=Vector3.ProjectOnPlane(-Root.up+Root.forward*.15f,along).normalized;
    if(palm.sqrMagnitude>.1f){
     var goal=Quaternion.LookRotation(palm,along)*Quaternion.Inverse(rig.frame);
     var neutral=b.rotation*rest[left?HumanBodyBones.LeftHand:HumanBodyBones.RightHand];
     hand.rotation=Quaternion.Slerp(hand.rotation,Quaternion.RotateTowards(neutral,goal,96),weight);
    }
    rig.active=true;
    for(int k=0;k<15;k++)if(rig.joint[k]){
     float dip=k>=3&&k<12?Mathf.Max(0,Mathf.Sin(p.time*20+side*1.57f+k/3*1.8f))*p.tap:0;
     float deg=(k<3?12:14+11*dip+19*curl-10*p.stretch);
     rig.joint[k].localRotation=Quaternion.Slerp(rig.joint[k].localRotation,rig.neutral[k]*Quaternion.AngleAxis(deg,rig.bend[k]),weight);
    }
   }
  }
 }
}
