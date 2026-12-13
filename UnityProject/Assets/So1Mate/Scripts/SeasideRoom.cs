using System;
using System.Collections.Generic;
using UnityEngine;
using Object=UnityEngine.Object;

namespace Mori {
 // Miniature dimensions are in local room units. Furniture is batched, moving parts use the same material.
 internal sealed class SeasideRoom : IDisposable {
  internal readonly Transform Root=new GameObject("潮汐小屋").transform;
  readonly List<Mesh> meshes=new List<Mesh>();
  readonly List<Vector3> points=new List<Vector3>(),normals=new List<Vector3>();
  readonly List<Color32> colors=new List<Color32>();
  readonly List<int> triangles=new List<int>();
  readonly Material paint;
  readonly Transform shell,door,leaf,handle,fish;
  internal static readonly Vector3 Threshold=new Vector3(-.4f,.015f,2.86f);
  static readonly Vector3 Hinge=new Vector3(-.94f,0,-.22f);
  internal Vector3 Grip=>handle.TransformPoint(new Vector3(-.065f,0,-.13f));
  internal Vector3 InnerPanel=>leaf.TransformPoint(new Vector3(.115f,1.13f,-.18f));
  internal Vector3 LatchTravel(float angle){
   var grip=handle.localPosition+new Vector3(-.065f,0,-.13f);
   return Hinge+Quaternion.Euler(0,angle,0)*(grip-Hinge)-grip;
  }
  internal float Opening {get;private set;}
  readonly Transform[] bubbles=new Transform[4];
  const int Milk=0xfff2d9,Oak=0xd99163,Honey=0xffc994,Ocean=0x4773ad,Blue=0x7bc2ee,
   Gold=0xffbd51,Ink=0x364663,Peach=0xff8375,Mint=0x63cebc,White=0xfffdf1;
  internal SeasideRoom(Shader shader){
   paint=new Material(shader);
   try{
    BuildShell();Bed();Desk();Tank();
    shell=Batch("Hull");
    DoorFrame();door=Batch("Archway");
    DoorPanel();leaf=Batch("Hinged door");
    leaf.SetParent(door,false);
    Disc(0,0,0,.28f,.08f,Oak,1);
    Disc(0,0,-.05f,.23f,.092f,Gold,1);
    Box(-.09f,0,-.13f,.38f,.104f,.11f,0xffd46f,.048f);
    Orb(-.25f,0,-.13f,.125f,.125f,.12f,Gold);
    handle=Batch("Latch");handle.SetParent(leaf,false);
    handle.localPosition=new Vector3(.695f,1.29f,-.30f);
    FishShape(0,0,0,.88f,Gold);
   Orb(.118f,.026f,.075f,.041f,.049f,.031f,Ink);
   Orb(-.044f,0,.072f,.14f,.084f,.044f,Milk,-20);
    fish=Batch("Goldfish");
    for(int i=0;i<bubbles.Length;i++){
     Orb(0,0,0,.048f,.05f,.048f,White,glow:true);
     bubbles[i]=Batch("Foam");
    }
   }catch{Dispose();throw;}
  }
  internal void Pose(float t,float dusk,float reveal,Vector3 actor,float angle=0,float press=0,float size=1){
   bool fold=reveal<=0;
   shell.gameObject.SetActive(!fold);fish.gameObject.SetActive(!fold);
   door.localPosition=Threshold;
   door.localScale=Vector3.one*Mathf.Max(size,.001f);
   door.gameObject.SetActive(size>.001f);
   Opening=angle;
   leaf.localRotation=Quaternion.Euler(0,angle,0);
   leaf.localPosition=Hinge-leaf.localRotation*Hinge;
   handle.localRotation=Quaternion.Euler(0,0,press*30);
   paint.SetFloat("_Open",Mathf.Clamp01(angle/60));
   paint.SetFloat("_Spread",reveal);
   paint.SetVector("_Threshold",Threshold);
   fish.localPosition=new Vector3(3.02f+.27f*Mathf.Sin(t*1.72f),1.42f+.08f*Mathf.Sin(3*t),-2.31f);
   fish.localRotation=Quaternion.Euler(0,90-90*Mathf.Clamp(5*Mathf.Cos(t*1.72f),-1,1),8*Mathf.Sin(4*t));
   for(int i=0;i<bubbles.Length;i++){
    var b=bubbles[i];b.gameObject.SetActive(!fold);
    float u=Mathf.Repeat(t*.54f+i*.25f,1);
    b.localPosition=new Vector3(3.49f+.05f*Mathf.Cos(6*u),1.13f+u*.59f,-2.3f);
    b.localScale=Vector3.one*Mathf.Sin(u*Mathf.PI);
   }
   paint.SetMatrix("_ToRoom",Root.worldToLocalMatrix);
   paint.SetFloat("_Clock",t);paint.SetFloat("_Fold",1-reveal);paint.SetFloat("_Dusk",dusk);
   paint.SetVector("_Pet",new Vector4(actor.x,0,actor.z,1));
  }
  public void Dispose(){
   Root.gameObject.SetActive(false);
   Object.Destroy(Root.gameObject);
   foreach(var m in meshes)Object.Destroy(m);
   Object.Destroy(paint);
  }
  Transform Batch(string name){
   var mesh=new Mesh{name=name,indexFormat=UnityEngine.Rendering.IndexFormat.UInt32};
   meshes.Add(mesh);
   mesh.SetVertices(points);mesh.SetNormals(normals);mesh.SetColors(colors);mesh.SetTriangles(triangles,0);
   mesh.UploadMeshData(true);
   var t=new GameObject(name,typeof(MeshFilter),typeof(MeshRenderer)).transform;
   t.SetParent(Root,false);t.GetComponent<MeshFilter>().sharedMesh=mesh;
   var renderer=t.GetComponent<MeshRenderer>();
   renderer.sharedMaterial=paint;
   if(name=="Archway"||name=="Hinged door"||name=="Latch"){
    var data=new MaterialPropertyBlock();
    data.SetFloat("_Fixture",1);
    renderer.SetPropertyBlock(data);
   }
   points.Clear();normals.Clear();colors.Clear();triangles.Clear();
   return t;
  }
  // Rounded cuboids, ellipsoids and turned pieces. No runtime primitive colliders.
  void Shape(Vector3 center,Vector3 size,int rgb,Quaternion rot,float radius,bool glow,int kind){
   var tint=new Color32((byte)(rgb>>16),(byte)(rgb>>8),(byte)rgb,(byte)(glow?0:255));
   void Add(Vector3 p,Vector3 n,int row,int col,int width){
    int i=points.Count;
    points.Add(center+rot*p);normals.Add(rot*n);colors.Add(tint);
    if(col==0||row==0)return;
    triangles.Add(i-width-1);triangles.Add(i-width);triangles.Add(i);
    triangles.Add(i-width-1);triangles.Add(i);triangles.Add(i-1);
   }
   var h=size*.5f;
   if(kind==0){
    float r=Mathf.Min(radius,Mathf.Min(h.x,Mathf.Min(h.y,h.z))*.99f);
    Vector3 core=h-Vector3.one*r;
    for(int f=0;f<6;f++){
     int a=f%3,b=(a+1)%3,c=(a+2)%3;
     for(int j=0;j<4;j++)for(int k=0;k<4;k++){
      Vector3 p=default;p[a]=(f<3?1:-1)*h[a];
      p[b]=k==0?-h[b]:k==1?-core[b]:k==2?core[b]:h[b];
      p[c]=j==0?-h[c]:j==1?-core[c]:j==2?core[c]:h[c];
      var q=Vector3.Min(core,Vector3.Max(-core,p));
      var n=(p-q).normalized;Add(q+n*r,n,j,k,4);
     }
    }
   }else{
    int segments=kind==2?36:16,rows=kind==2?5:10;
    for(int j=0;j<=rows;j++)for(int k=0;k<=segments;k++){
     float a=k*2*Mathf.PI/segments,e=(j/(float)rows-.5f)*Mathf.PI;
     var radial=new Vector3(Mathf.Cos(a),0,Mathf.Sin(a));
     var n=radial*Mathf.Cos(e)+Vector3.up*Mathf.Sin(e);
     var p=Vector3.Scale(h,n);
     if(kind==2){
      float d=j<3?-1:1;
      n=j==0||j==5?Vector3.up*d:j==1||j==4?(radial+Vector3.up*d).normalized:radial;
      float trim=Mathf.Min(.025f,Mathf.Min(h.x,h.y)*.24f);
      p=radial*(j==0||j==5?0:j==1||j==4?h.x-trim:h.x)+Vector3.up*d*(j==2||j==3?h.y-trim:h.y);
     }else n=new Vector3(n.x/h.x,n.y/h.y,n.z/h.z).normalized;
     Add(p,n,j,k,segments+1);
    }
   }
  }
  void Box(float x,float y,float z,float w,float h,float d,int color,float r=.055f,float roll=0,bool glow=false,float yaw=0)=>
   Shape(new Vector3(x,y,z),new Vector3(w,h,d),color,Quaternion.Euler(0,yaw,roll),r,glow,0);
  void Orb(float x,float y,float z,float w,float h,float d,int color,float roll=0,bool glow=false)=>
   Shape(new Vector3(x,y,z),new Vector3(w,h,d),color,Quaternion.Euler(0,0,roll),0,glow,1);
  void Disc(float x,float y,float z,float diameter,float h,int color,int plane=0,bool glow=false)=>
   Shape(new Vector3(x,y,z),new Vector3(diameter,h,diameter),color,Quaternion.Euler(plane==1?90:0,0,plane==2?90:0),0,glow,2);
  void Line(Vector3 a,Vector3 b,float w,int c)=>Shape((a+b)*.5f,new Vector3(w,(a-b).magnitude+w*.45f,w),c,Quaternion.FromToRotation(Vector3.up,b-a),0,false,2);
  void Star(float x,float y,float z,float r,int c){
   for(int j=0;j<5;j++){
    float a=2*Mathf.PI*j/5;
    Orb(x-r*.32f*Mathf.Sin(a),y+r*.32f*Mathf.Cos(a),z,.52f*r,.99f*r,.32f*r,c,j*72,true);
   }
  }
  void FishShape(float x,float y,float z,float s,int color){
   Orb(x,y,z,.53f*s,.31f*s,.19f*s,color);
   Orb(x-.27f*s,y+.05f*s,z,.24f*s,.115f*s,.09f*s,color,-36);
   Orb(x-.27f*s,y-.05f*s,z,.24f*s,.115f*s,.09f*s,color,36);
   Orb(x+.134f*s,y+.03f*s,z-.085f*s,.047f*s,.056f*s,.035f*s,Ink);
   Orb(x-.05f*s,y,z-.082f*s,.16f*s,.095f*s,.05f*s,Milk,20);
  }
  void Pot(float x,float y,float z,float s){
   Disc(x,y+.18f*s,z,.45f*s,.36f*s,Milk);
   Disc(x,y+.352f*s,z,.49f*s,.08f*s,Peach);
   for(int j=-2;j<=2;j++)Orb(x+.11f*s*j,y+(.61f-Mathf.Abs(j)*.06f)*s,z+.1f*s*Mathf.Sin(j*4),
    .17f*s,.57f*s,.18f*s,j%2==0?0x51ae9d:0x9ad680,-j*34);
  }
  void BuildShell(){
   Box(0,-.34f,0,8.62f,.56f,6.57f,Ocean,.2f);
   Box(0,-.16f,0,8.65f,.24f,6.6f,Honey,.095f);
   for(int j=0;j<12;j++)Box(0,-.055f,-2.97f+j*.54f,8.48f,.11f,.536f,j%3==1?0xffd6a6:0xffdfb7,.016f);
   Box(0,2.40f,3.14f,8.55f,4.98f,.28f,0x9ed9e7,.12f);
   Box(-4.14f,2.40f,0,.28f,4.98f,6.48f,0xc3e6ed,.12f);
   for(int j=0;j<16;j++)Box(-3.75f+j*.5f,.6f,2.96f,.49f,1.2f,.12f,Milk,.02f);
   for(int j=0;j<12;j++)Box(-3.96f,.6f,-2.75f+j*.5f,.12f,1.2f,.49f,Milk,.02f);
   Box(0,1.24f,2.93f,8.2f,.12f,.17f,Honey);
   Box(-3.93f,1.24f,0,.17f,.12f,6.3f,Honey);
   Box(0,4.88f,3.11f,8.63f,.21f,.42f,Milk,.1f);
   Box(-4.11f,4.88f,0,.42f,.21f,6.56f,Milk,.1f);
   Box(-4.1f,2.39f,-3.12f,.36f,4.99f,.28f,Milk,.11f);
   Box(4.13f,2.39f,3.1f,.31f,4.99f,.36f,Milk,.11f);
   // Porthole with a sliver of moon, waves and brass rivets.
   Disc(-3.93f,3.08f,-.16f,2.54f,.18f,Ocean,2);
   Disc(-3.81f,3.08f,-.16f,2.41f,.16f,Milk,2);
   Disc(-3.716f,3.08f,-.16f,2.03f,.05f,0x4a74b5,2,true);
   Disc(-3.68f,3.39f,.06f,.81f,.06f,0xffe493,2,true);
   Disc(-3.64f,3.5f,.18f,.69f,.05f,0x4a74b5,2,true);
   for(int i=0;i<12;i++){
    float a=i*Mathf.PI/6;
    Orb(-3.71f,3.08f+1.11f*Mathf.Cos(a),-.16f+1.11f*Mathf.Sin(a),.1f,.103f,.103f,Gold);
    if(i%3!=0)Orb(-3.64f,3.08f+.77f*Mathf.Cos(a),-.16f+.77f*Mathf.Sin(a),.05f,.06f,.06f,White,0,true);
   }
   for(int i=0;i<3;i++)Orb(-3.65f,2.58f+.055f*(i%2),-.68f+i*.52f,.13f,.28f,.69f,i%2==0?Blue:Mint);
   Box(-3.73f,1.84f,-.16f,.65f,.12f,2.63f,Honey);
   Pot(-3.6f,1.9f,-1.12f,.74f);
   // Festoon cable and warm globes
   Vector3 prev=default;
   for(int j=0;j<=24;j++){
    var pt=new Vector3(-3.91f+j*.325f,4.72f-.46f*Mathf.Abs(Mathf.Sin(Mathf.PI*j/12)),2.67f);
    if(j>0)Line(prev,pt,.026f,Ink);
    if(j%2==1){
     Disc(pt.x,pt.y-.05f,pt.z,.081f,.115f,Oak);
     Orb(pt.x,pt.y-.17f,pt.z,.177f,.202f,.177f,j%4==1?0xffdf82:0xfff4c0,0,true);
    }
    prev=pt;
   }
   // A dangling vine breaks up the straight edge of the shelf.
   var stem=new Vector3(3.43f,3.36f,2.52f);
   for(int j=0;j<9;j++){
    var p=new Vector3(3.77f+.049f*Mathf.Sin(j),3.25f-j*.107f,2.36f);
    Line(stem,p,.029f,0x358e84);
    float side=j%2==0?-1:1;
    Orb(p.x+.098f*side,p.y-.058f,p.z,.13f,.26f,.091f,side>0?0x81d6a5:0x35b795,side*48);
    stem=p;
   }
   // Scalloped woven rug
   for(int j=0;j<32;j++){
    var a=j*Mathf.PI/16;
    Disc(.12f+Mathf.Cos(a)*1.8f,.025f,-.87f+Mathf.Sin(a)*1.8f,.41f,.045f,Milk);
   }
   Disc(.12f,.038f,-.87f,3.74f,.066f,Milk);
   Disc(.12f,.069f,-.87f,3.46f,.032f,0xf6a291);
   Disc(.12f,.085f,-.87f,3.26f,.025f,Milk);
   Disc(.12f,.098f,-.87f,3.07f,.024f,0xffc2a1);
   for(int i=0;i<12;i++)Disc(.12f+1.32f*Mathf.Cos(i*Mathf.PI/6),.115f,-.87f+1.32f*Mathf.Sin(i*Mathf.PI/6),.10f,.012f,Milk);
  }
  void DoorFrame(){
   Box(0,.08f,0,2.36f,.16f,.54f,Oak);
   Disc(0,2.39f,0,2.2f,.3f,Milk,1);Box(0,1.26f,0,2.2f,2.4f,.3f,Milk);
   Disc(0,2.39f,-.15f,1.88f,.035f,0x385184,1,true);
   Box(0,1.28f,-.15f,1.88f,2.27f,.035f,0x385184,.012f,0,true);
   for(int j=0;j<16;j++){
    float a=j*2.39996f;
    float x=Mathf.Sin(a)*(.33f+.36f*Mathf.Abs(Mathf.Sin(2*a)));
    float y=.42f+j*.171f;
    Orb(x,y,-.179f,.04f,.049f,.012f,j%2==0?Gold:White,0,true);
   }
   Star(-.43f,2.38f,-.18f,.124f,Gold);
   Star(.35f,2.56f,-.18f,.16f,White);
   for(int j=0;j<3;j++)Disc(-.959f,.54f+j*.82f,-.215f,.103f,.27f,Gold);
   Box(0,.087f,-.63f,1.84f,.065f,.82f,0xf5937d);
   Box(0,.125f,-.63f,1.63f,.012f,.63f,0xffb590);
   for(int j=-2;j<=2;j++)Disc(j*.28f,.14f,-.63f,.071f,.013f,Milk);
  }
  void DoorPanel(){
   Disc(0,2.39f,-.228f,1.91f,.089f,Ocean,1);Box(0,1.28f,-.228f,1.91f,2.28f,.089f,Ocean);
   Disc(0,2.39f,-.26f,1.76f,.052f,0x58babb,1);Box(0,1.29f,-.26f,1.76f,2.25f,.052f,0x58babb);
   for(int j=-2;j<=2;j++)Box(.34f*j,1.09f,-.279f,.327f,1.73f,.042f,0x70ccc5,.015f);
   Disc(0,2.38f,-.28f,1.12f,.095f,Gold,1);
   Disc(0,2.38f,-.34f,.96f,.07f,Milk,1);
   Disc(0,2.38f,-.383f,.79f,.04f,Ocean,1);
   FishShape(.035f,2.38f,-.43f,.88f,White);
   for(int i=0;i<8;i++){
    float a=i*Mathf.PI*.25f;
    Orb(.518f*Mathf.Sin(a),2.38f+.518f*Mathf.Cos(a),-.337f,.054f,.054f,.062f,Milk);
   }
   Box(0,.51f,-.307f,.79f,.125f,.063f,Oak);
   Box(0,.51f,-.345f,.72f,.074f,.044f,Gold);
  }
  void Bed(){
   Box(-2.61f,.42f,.52f,2.25f,.68f,3.99f,Oak,.14f);
   Box(-2.61f,.93f,2.46f,2.39f,1.78f,.23f,Honey,.1f);
   Box(-2.61f,.78f,.46f,2.33f,.43f,3.97f,Milk,.2f);
   Box(-2.62f,1.15f,1.87f,1.94f,.44f,.85f,White,.22f,4);
   Box(-2.61f,.96f,-.3f,2.4f,.37f,2.57f,Blue,.18f);
   Box(-2.61f,1.1f,.85f,2.44f,.26f,.43f,0xc3e8ff,.12f);
   for(int j=0;j<4;j++){
    Box(-2.61f,1.151f,.39f-j*.46f,2.17f,.015f,.052f,0xd6f4fe);

   }
   for(int i=-1;i<=1;i+=2){
    Box(-2.61f+i*.52f,.41f,-1.49f,.96f,.47f,.075f,Honey,.036f);
    Orb(-2.61f+i*.52f,.42f,-1.56f,.11f,.11f,.096f,Milk);
   }
   // Whale cushion
   Orb(-2.48f,1.53f,1.35f,1.09f,.79f,.8f,Ocean);
   Orb(-2.44f,1.39f,1.24f,.94f,.53f,.7f,Milk);
   Orb(-1.91f,1.57f,1.41f,.51f,.23f,.22f,Ocean,40);
   Orb(-1.85f,1.43f,1.41f,.42f,.19f,.22f,Ocean,-19);
   for(int j=-1;j<=1;j+=2){
    Orb(-2.51f+j*.21f,1.59f,.974f,.065f,.09f,.064f,Ink);
    Orb(-2.51f+j*.29f,1.52f,.983f,.102f,.05f,.061f,Peach);
   }
   Star(-2.61f,3.41f,2.73f,.6f,Gold);
   Star(-3.15f,2.94f,2.71f,.21f,Peach);
   Star(-2.04f,3.69f,2.67f,.2f,Milk);
   Pot(-3.2f,.015f,-2.34f,1.63f);
  }
  void Desk(){
   for(int a=-1;a<=1;a+=2)for(int b=-1;b<=1;b+=2)Box(2.46f+a*1.13f,.62f,2.06f+b*.5f,.15f,1.22f,.16f,Oak);
   Box(2.57f,1.23f,2.06f,2.60f,.2f,1.51f,Honey,.09f);
   Box(3.28f,.68f,2.05f,.86f,.96f,1.04f,Milk);
   for(int j=0;j<2;j++){
    Box(3.28f,.5f+.42f*j,1.5f,.77f,.37f,.07f,j==1?Peach:Mint);
    Orb(3.28f,.5f+.42f*j,1.45f,.097f,.094f,.09f,Gold);
   }
   Box(2.04f,1.383f,1.93f,1.43f,.103f,.89f,Ink);
   Box(2.04f,1.88f,2.32f,1.49f,.99f,.117f,Ink,.058f);
   Box(2.04f,1.9f,2.25f,1.34f,.81f,.044f,0x579ee1,.022f,0,true);
   FishShape(2.07f,1.91f,2.18f,1.09f,Milk);
   for(int j=0;j<3;j++)Box(2.04f,1.438f,1.84f+j*.132f,1.16f,.017f,.085f,0xa0c7ed);
   Disc(3.37f,1.4f,2.16f,.45f,.14f,Peach);
   Line(new Vector3(3.37f,1.46f,2.16f),new Vector3(3.43f,2.19f,2.16f),.066f,Gold);
   Orb(3.39f,2.04f,2.16f,.5f,.4f,.5f,0xffea8c,0,true);
   Orb(3.39f,2.2f,2.16f,.86f,.53f,.86f,Peach);
   Disc(3.39f,2.11f,2.16f,.83f,.09f,Milk);
   Box(2.46f,2.96f,2.71f,2.73f,.13f,.54f,Honey);
   int[] spines={Peach,Milk,Blue,Ocean,Gold,Mint};
   for(int j=0;j<6;j++){
    float h=.52f+.07f*(j%3);
    Box(1.42f+j*.18f,3.02f+h*.5f,2.66f,.173f,h,.34f,spines[j],.02f);
    Box(1.42f+j*.18f,3.17f,2.48f,.14f,.047f,.02f,Milk);
   }
   Pot(3.23f,3.03f,2.67f,.95f);
  }
  void Tank(){
   Box(3.05f,.5f,-1.8f,1.59f,.95f,1.04f,Oak,.095f);
   Box(3.05f,.51f,-2.31f,1.41f,.71f,.08f,Honey);
   for(int j=-1;j<=1;j+=2)Orb(3.05f+.11f*j,.54f,-2.38f,.083f,.11f,.08f,Milk);
   Box(3.05f,1,-1.8f,1.75f,.14f,1.19f,Milk);
   Box(3.05f,1.45f,-1.8f,1.59f,.88f,.94f,0x3cc5da,.09f,0,true);
   Box(3.05f,1.86f,-1.8f,1.61f,.1f,.96f,0xacf5ff,.04f,0,true);
   for(int j=0;j<12;j++)Orb(2.38f+.12f*j,1.12f,-2.27f,.16f,.14f+.07f*Mathf.Sin(j),.09f,j%2==0?Milk:Gold);
   for(int j=-1;j<=1;j++)Orb(2.49f+j*.082f,1.31f,-2.29f,.098f,.37f,.071f,Mint,-j*24);
   Box(3.05f,1.97f,-1.8f,1.73f,.14f,1.12f,Ocean);
   Box(3.05f,1.91f,-2.35f,1.46f,.052f,.042f,White,.02f,0,true);
  }
 }
}
