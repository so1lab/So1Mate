using UnityEngine;
using UniVRM10;
using System.Collections.Generic;
namespace Mori {
 public sealed class PetBody {
  public Transform Root;
  public Transform Model => model;
  Transform model,hips,parcel,liftPivot,facing;
  public CompanionTail Tail {get;private set;}
  readonly ExpressionPlayback expressionPlayback;
  internal CompanionExpressions Expressions {get;private set;}
  Vector3 backGrip;
  public Vector3 BackGripWorld => Root.TransformPoint(backGrip); Vrm10Instance vrm; Animator animator;
  public Vector3 HeadWorld => animator.GetBoneTransform(HumanBodyBones.Head)?.position??Root.TransformPoint(Vector3.up*2.4f);
  internal Quaternion HeadLocalRotation=>animator.GetBoneTransform(HumanBodyBones.Head)?.localRotation??Quaternion.identity;
  internal bool LooksLikeHandsOnHips()=>seatedArms.LooksLikeHandsOnHips(model);
  readonly Dictionary<HumanBodyBones,Quaternion> rest=new Dictionary<HumanBodyBones,Quaternion>();
  Vector3 hipOrigin;
  string previousState;
  float stateStarted, gaitPhase, gaitWeight, landingUntil;
  bool previousFrameWasFalling;
  float seatWeight,seatDrop;
  internal float SeatedFootOffset {get;private set;}
  internal float SoleLift {get;private set;}
  CapsuleCollider hit;
  SeatedArms seatedArms;
  float tailYaw, tailVelocity, expressionSmile, leftSide;
  static float Ease(float value) => Mathf.SmoothStep(0,1,Mathf.Clamp01(value));
  public static Material MakeMaterial(Color c){var m=new Material(Shader.Find("Mori/SoftToy"));m.color=c;return m;}
  internal PetBody(ExpressionPlayback expressionPlayback,GameObject imported=null){
   this.expressionPlayback=expressionPlayback;
   var prefab=imported??Resources.Load<GameObject>("Companion");
   if(prefab==null)throw new System.Exception("Companion VRM prefab is missing");
   Root=new GameObject("Companion").transform;
   model=(imported??Object.Instantiate(prefab)).transform;
   model.SetParent(Root,false);
   try { Bind(imported!=null); }
   catch { Object.Destroy(Root.gameObject);throw; }
  }
  void Bind(bool imported){
   vrm=model.GetComponent<Vrm10Instance>();animator=model.GetComponent<Animator>();
   if(vrm==null||animator==null||!animator.isHuman)throw new System.InvalidOperationException("请选择绑定 Humanoid 的 VRM 角色。");
   var bounds=new Bounds();bool first=true;
   foreach(var r in model.GetComponentsInChildren<Renderer>()){if(first){bounds=r.bounds;first=false;}else bounds.Encapsulate(r.bounds);}
   if(first||bounds.size.y<.01f)throw new System.InvalidOperationException("模型没有有效的可见网格。");
   float scale=2.85f/bounds.size.y;model.localScale=Vector3.one*scale;
   model.localPosition=new Vector3(0,-bounds.min.y*scale,0);
   Tail=CompanionTail.Bind(vrm);
   // UniVRM assigns its control rig to the Animator when the runtime is created.
   // Read the rest pose from the same skeleton the procedural poses will drive.
   var runtime=vrm.Runtime;
   for(int i=0;i<(int)HumanBodyBones.LastBone;i++){var b=(HumanBodyBones)i;var t=animator.GetBoneTransform(b);if(t!=null)rest[b]=t.localRotation;}
   hips=animator.GetBoneTransform(HumanBodyBones.Hips);
   var leftShoulder=animator.GetBoneTransform(HumanBodyBones.LeftUpperArm);
   var rightShoulder=animator.GetBoneTransform(HumanBodyBones.RightUpperArm);
   if(hips==null||leftShoulder==null||rightShoulder==null||animator.GetBoneTransform(HumanBodyBones.LeftFoot)==null||animator.GetBoneTransform(HumanBodyBones.RightFoot)==null)
    throw new System.InvalidOperationException("模型缺少桌宠所需的人形骨骼。");
   hipOrigin=hips.localPosition;
   leftSide=Mathf.Sign(model.InverseTransformDirection(leftShoulder.position-rightShoulder.position).x);
   Debug.Log("Arm outward directions resolved: left "+leftSide+", right "+(-leftSide));

   Expressions=new CompanionExpressions(vrm);
   if(imported&&Tail!=null)runtime.SpringBone.ReconstructSpringBone();
   Debug.Log("Tail pivot ready: "+(Tail!=null));
   liftPivot=new GameObject("Lift around the upper back").transform;
   liftPivot.SetParent(Root,false);
   facing=CompanionRig.CreateFacingPivot(model,liftPivot);

   float floor=Mathf.Min(animator.GetBoneTransform(HumanBodyBones.LeftFoot).position.y,animator.GetBoneTransform(HumanBodyBones.RightFoot).position.y)-.07f;model.localPosition-=Vector3.up*floor;
   SoleLift=MeasureSoleLift();
   var shoulderCenter=(leftShoulder.position+rightShoulder.position)*.5f;
   var upperBack=Vector3.Lerp(hips.position,shoulderCenter,.80f);
   backGrip=Root.InverseTransformPoint(upperBack-model.forward*.17f);

   CompanionRig.ApplyDesktopMaterials(model,ownsMaterials:imported);
   seatedArms=new SeatedArms(vrm.Humanoid);
   seatDrop=Mathf.Clamp(Root.InverseTransformPoint(hips.position).y-.18f,.75f,1.65f);
   var knee=animator.GetBoneTransform(HumanBodyBones.LeftLowerLeg);
   var ankle=animator.GetBoneTransform(HumanBodyBones.LeftFoot);
   SeatedFootOffset=knee==null?.75f:Vector3.Distance(Root.InverseTransformPoint(knee.position),Root.InverseTransformPoint(ankle.position))+.16f;
   hit=Root.gameObject.AddComponent<CapsuleCollider>();hit.center=new Vector3(0,1.4f,0);hit.height=2.85f;hit.radius=.48f;
   parcel=GameObject.CreatePrimitive(PrimitiveType.Cube).transform;parcel.name="Carried document";parcel.SetParent(Root,false);parcel.localPosition=new Vector3(0,1.05f,-.55f);parcel.localScale=new Vector3(.64f,.44f,.10f);parcel.GetComponent<Renderer>().sharedMaterial=MakeMaterial(new Color(.92f,.60f,.29f));Object.Destroy(parcel.GetComponent<Collider>());parcel.gameObject.SetActive(false);
   Debug.Log("AVATAR READY: "+rest.Count+" humanoid bones; "+model.GetComponentsInChildren<SkinnedMeshRenderer>().Length+" skinned meshes");
  }
  float MeasureSoleLift(){
   var left=Root.InverseTransformPoint(animator.GetBoneTransform(HumanBodyBones.LeftFoot).position);
   var right=Root.InverseTransformPoint(animator.GetBoneTransform(HumanBodyBones.RightFoot).position);
   const float radius=.36f;
   float lowest=0;
   var mesh=new Mesh();
   var vertices=new List<Vector3>();
   try{
    foreach(var renderer in model.GetComponentsInChildren<SkinnedMeshRenderer>()){
     if(renderer.sharedMesh==null)continue;
     renderer.BakeMesh(mesh);
     mesh.GetVertices(vertices);
     var toRoot=Root.worldToLocalMatrix*renderer.localToWorldMatrix;
     foreach(var vertex in vertices){
      var point=toRoot.MultiplyPoint3x4(vertex);
      if(point.y>=lowest)continue;
      float lx=point.x-left.x,lz=point.z-left.z,rx=point.x-right.x,rz=point.z-right.z;
      if(lx*lx+lz*lz<radius*radius||rx*rx+rz*rz<radius*radius)lowest=point.y;
     }
    }
   }finally{Object.Destroy(mesh);}
   return Mathf.Clamp(-lowest,0,.12f);
  }

  public void SetFacing(float degrees)=>facing.localRotation=Quaternion.Euler(0,180+degrees,0);
  internal bool SetDesktopSize(float scale){
   if(Mathf.Approximately(Root.localScale.x,scale))return false;
   Root.localScale=Vector3.one*scale;
   if(Tail!=null)vrm.Runtime.SpringBone.ReconstructSpringBone();
   return true;
  }
  void Pose(HumanBodyBones b,float x,float y,float z){if(!rest.ContainsKey(b))return;var t=animator.GetBoneTransform(b);t.localRotation=Quaternion.Slerp(t.localRotation,rest[b]*Quaternion.Euler(x,y,z),1-Mathf.Exp(-Time.deltaTime*12));}
  void Aim(HumanBodyBones bone,HumanBodyBones child,Vector3 direction){
   var a=animator.GetBoneTransform(bone);var b=animator.GetBoneTransform(child);if(a==null||b==null)return;
   if(!rest.TryGetValue(bone,out var bindRotation))return;
   Vector3 bindDirection=bindRotation*b.localPosition.normalized;
   Vector3 targetDirection=a.parent.InverseTransformDirection(model.TransformDirection(direction)).normalized;
   var target=Quaternion.FromToRotation(bindDirection,targetDirection)*bindRotation;
   a.localRotation=Quaternion.Slerp(a.localRotation,target,1-Mathf.Exp(-Time.deltaTime*14));
  }
  void AimSeatedPalm(HumanBodyBones hand,HumanBodyBones index,HumanBodyBones little,float side,float weight){
   var wrist=animator.GetBoneTransform(hand);
   if(wrist==null||!rest.TryGetValue(hand,out var target))return;
   if(weight>.001f){
    var first=animator.GetBoneTransform(index);
    var last=animator.GetBoneTransform(little);
    if(first!=null&&last!=null){
     var inverse=Quaternion.Inverse(wrist.rotation);
     var along=wrist.parent.rotation*target*(inverse*((first.position+last.position)*.5f-wrist.position)).normalized;
     var across=wrist.parent.rotation*target*(inverse*(first.position-last.position)).normalized;
     var palm=Vector3.Cross(along,across)*side;
     var up=Vector3.ProjectOnPlane(Vector3.up,along);
     if(palm.sqrMagnitude>.01f&&up.sqrMagnitude>.01f){
      float turn=Mathf.Clamp(Vector3.SignedAngle(palm,up,along),-80,80)*weight;
      target=Quaternion.AngleAxis(turn,wrist.parent.InverseTransformDirection(along))*target;
     }
    }
   }
   wrist.localRotation=Quaternion.Slerp(wrist.localRotation,target,1-Mathf.Exp(-Time.deltaTime*14));
  }

  public bool HasHangingPose(){
   float gripHeight=BackGripWorld.y;
   return (Tail==null||Tail.Tip.position.y<Tail.Pivot.position.y)
    &&Vector3.Dot(model.forward,Vector3.down)>.75f
    &&animator.GetBoneTransform(HumanBodyBones.Head).position.y<gripHeight
    &&animator.GetBoneTransform(HumanBodyBones.LeftHand).position.y<gripHeight
    &&animator.GetBoneTransform(HumanBodyBones.RightHand).position.y<gripHeight
    &&animator.GetBoneTransform(HumanBodyBones.LeftFoot).position.y<gripHeight
    &&animator.GetBoneTransform(HumanBodyBones.RightFoot).position.y<gripHeight;
  }

  internal float KneeFlex(){
   var thigh=animator.GetBoneTransform(HumanBodyBones.LeftUpperLeg).position;
   var knee=animator.GetBoneTransform(HumanBodyBones.LeftLowerLeg).position;
   var foot=animator.GetBoneTransform(HumanBodyBones.LeftFoot).position;
   return Vector3.Angle(knee-thigh,foot-knee);
  }

  internal bool WavingHandRaised(){
   var hand=animator.GetBoneTransform(HumanBodyBones.LeftHand);
   var elbow=animator.GetBoneTransform(HumanBodyBones.LeftLowerArm);
   return hand&&elbow&&hand.position.y>elbow.position.y;
  }
  internal bool LooksSeated(){
   var thigh=animator.GetBoneTransform(HumanBodyBones.LeftUpperLeg).position;
   var knee=animator.GetBoneTransform(HumanBodyBones.LeftLowerLeg).position;
   var foot=animator.GetBoneTransform(HumanBodyBones.LeftFoot).position;
   return Vector3.Dot((knee-thigh).normalized,model.forward)>.65f&&KneeFlex()>55&&
    foot.y<knee.y&&Mathf.Abs(Root.InverseTransformPoint(hips.position).y)<.45f;
  }

  internal void Animate(float t,string state,Vector2 gaze,float direction,bool carrying,float speed,float dragSway=0,bool watchCard=false,float nod=0,float perchProgress=0,float fallClearance=-1,float focusTuck=0,float focusSide=0,float focusRecover=0,(SeatedGesture kind,float progress) seatedGesture=default,float dialogueAttention=0,float gazeYaw=12,float headTilt=0,(float left,float right) handsOnHips=default,float upperBodyTurn=0,So1MateApp.ContactPose contact=default){
   bool running=state=="Run";
   bool walk=state=="Walk"||state=="Deliver"||running,sleep=state=="Sleep",drag=state=="Dragged",wave=state=="Wave"||state=="Celebrate",sit=state=="Perch";
   if(previousState!=state){previousState=state;stateStarted=t;}
   bool hover=state=="Hover";
   float elapsed=t-stateStarted;
   nod+=contact.dip;
   // A brief shift in the dangling limbs on a sustained hold. The grip and tail limits stay fixed.
   float shift=drag?Mathf.Sin(Mathf.PI*Mathf.Clamp01((elapsed-2.1f)/1.05f))*
    Mathf.Sin((elapsed-2.1f)*9):0;
   float dangle=drag?Mathf.Sin(elapsed*5):hover?Mathf.Sin(elapsed*2.5f)*.42f:0;
   float dt=Time.deltaTime;
   float seatTarget=sit?Ease((perchProgress-.31f)/.69f):0;
   seatWeight=Mathf.MoveTowards(seatWeight,seatTarget,dt*(drag?14:7));
   float seat=seatWeight;
   float seatTransfer=sit?Ease(perchProgress/.25f)*(1-Ease((perchProgress-.67f)/.33f)):0;
   float swing=seat*Mathf.Sin(elapsed*5.2f)*Mathf.Lerp(1,.28f,Ease((elapsed-.50f)/.8f));
   hit.center=new Vector3(0,1.4f-seat*seatDrop*.72f,0);
   hit.height=Mathf.Lerp(2.85f,2.12f,seat);
   float motion=walk?Mathf.Clamp01(speed/54f):0;
   gaitWeight=Mathf.MoveTowards(gaitWeight,motion,dt*5);
   gaitPhase=(gaitPhase+speed*dt*2*Mathf.PI/(running?77f:57f))%(2*Mathf.PI);
   float stride=Mathf.Sin(gaitPhase)*gaitWeight;
   float transfer=Mathf.Cos(gaitPhase)*gaitWeight;
   float leftSwing=Mathf.Max(0,transfer);
   float rightSwing=Mathf.Max(0,-transfer);
   float breath=Mathf.Sin(t*2)*.004f;
   float waveWeight=wave?Ease(elapsed/.38f)*(1-Ease((elapsed-1.55f)/.38f)):0;
   bool falling=state=="Fall";
   if(previousFrameWasFalling&&!falling&&!drag)landingUntil=t+.42f;
   previousFrameWasFalling=falling;
   float contactProgress=1-Mathf.Clamp01((landingUntil-t)/.42f);
   float land=drag||falling?0:Ease(contactProgress/.28f)*(1-Ease((contactProgress-.28f)/.72f));
   float air=falling?Ease(elapsed/.20f):0;
   float brace=air*(fallClearance<0?0:1-Ease((fallClearance-12)/82));
   float balance=Mathf.Clamp01(Mathf.Max(air*(1-brace*.35f),seatTransfer)+land*.35f);
   float catchBreath=drag?Mathf.Sin(Mathf.PI*Mathf.Clamp01((elapsed-.03f)/.28f)):0;
   Root.localRotation=Quaternion.Slerp(Root.localRotation,Quaternion.Euler(0,Mathf.Lerp(Mathf.Lerp(-7,-focusSide*32,focusTuck),-direction*50,gaitWeight)+stride*3,hover?dangle*2:0),1-Mathf.Exp(-dt*7));
   // Keep the upper-back pivot fixed while the whole character hangs below it.
   float liftWeight=drag?Ease((elapsed-.035f)/.20f):0;
   var hangPose=Quaternion.Euler(-87+dangle*3+catchBreath*8,61-dragSway*9,-dragSway*7+dangle*2);
   var hanging=Quaternion.Slerp(Quaternion.identity,hangPose,liftWeight);
   liftPivot.localRotation=Quaternion.Slerp(liftPivot.localRotation,hanging,1-Mathf.Exp(-dt*(falling?19:15)));
   liftPivot.localPosition=backGrip-liftPivot.localRotation*backGrip;
   float hipHeight=breath+Mathf.Abs(stride)*(running?.065f:.009f);
   var contactOffset=hips.parent.InverseTransformVector(Root.TransformVector(Vector3.down*(seatDrop*seat+.23f*land+.27f*focusTuck)));
   var hipTarget=hipOrigin+new Vector3(transfer*.015f,hipHeight,0)+contactOffset;
   hips.localPosition=Vector3.Lerp(hips.localPosition,hipTarget,1-Mathf.Exp(-dt*22));
   Pose(HumanBodyBones.Spine,drag?0:sleep?8:land*23+brace*9+seatTransfer*13+breath*120+seat*5+focusTuck*13+(running?11:0),-stride*5+seat*3+upperBodyTurn,drag?dangle:-transfer*3+seat*2.5f+focusRecover*5);
   float listening=Mathf.Max(0,-dialogueAttention),thinking=Mathf.Max(0,dialogueAttention);
   gaze.x=Mathf.Lerp(gaze.x,.15f,listening);
   var gesture=sit&&!carrying?seatedGesture.kind:SeatedGesture.None;
   float progress=seatedGesture.progress;
   float shake=gesture==SeatedGesture.Shake?Mathf.Sin(progress*4*Mathf.PI)*Ease(progress/.17f)*(1-Ease((progress-.64f)/.36f)):0;
   float thought=gesture==SeatedGesture.Think?Ease(progress/.27f)*(1-Ease((progress-.62f)/.38f)):0;
   Pose(HumanBodyBones.Head,sleep?15:drag?-4:watchCard?10+nod:brace*16+seatTransfer*13-gaze.y*7+nod+listening*3-thinking*6-thought*4,
    drag||watchCard?0:-gaze.x*gazeYaw+seat*4+thinking*12+shake*23+thought*5,
    sleep?10:Mathf.Sin(t*.8f)*1.5f+seat*5-focusSide*focusTuck*6+listening*4-thinking*3+thought*11+shake*2+headTilt);
   float rightSide=-leftSide;
   // Give the sleeves clearance and keep the hands in front of the outfit.
   var leftUpper=new Vector3(leftSide*(drag?.72f:.61f+focusRecover*.12f),-1,.12f-stride*.25f);
   var rightUpper=new Vector3(rightSide*(drag?.72f:.61f-focusRecover*.12f),-1,.12f+stride*.25f);
   var leftForearm=new Vector3(leftSide*.24f,-1,.48f);
   var rightForearm=new Vector3(rightSide*.24f,-1,.48f);
   Vector3 gravity=model.InverseTransformDirection(Vector3.down);
   if(running){
    leftUpper=new Vector3(leftSide*.38f,-.78f,.25f-stride*.57f);
    rightUpper=new Vector3(rightSide*.38f,-.78f,.25f+stride*.57f);
    leftForearm=new Vector3(leftSide*.19f,.19f,.92f);
    rightForearm=new Vector3(rightSide*.19f,.19f,.92f);
   }
   if(drag){
    float follow=Ease((elapsed-.075f)/.19f);
    leftUpper=Vector3.Lerp(leftUpper,gravity+new Vector3(leftSide*(.27f+catchBreath*.28f),0,.02f),follow);
    rightUpper=Vector3.Lerp(rightUpper,gravity+new Vector3(rightSide*(.25f+catchBreath*.15f),0,-.04f),follow);
    leftForearm=Vector3.Lerp(leftForearm,gravity+new Vector3(leftSide*.19f,.06f,dangle*.09f+shift*.19f),follow);
    rightForearm=Vector3.Lerp(rightForearm,gravity+new Vector3(rightSide*.16f,.03f,-dangle*.1f-shift*.19f),follow);
   }
   leftUpper=Vector3.Lerp(leftUpper,new Vector3(leftSide*.91f,-.36f,.32f),balance);
   rightUpper=Vector3.Lerp(rightUpper,new Vector3(rightSide*.91f,-.40f,.27f),balance);
   leftForearm=Vector3.Lerp(leftForearm,new Vector3(leftSide*.61f,-.32f,.66f),balance);
   rightForearm=Vector3.Lerp(rightForearm,new Vector3(rightSide*.55f,-.34f,.63f),balance);
   leftUpper=Vector3.Lerp(leftUpper,new Vector3(leftSide*.31f,-.72f,.38f),seat*.88f);
   rightUpper=Vector3.Lerp(rightUpper,new Vector3(rightSide*.31f,-.72f,.38f),seat*.88f);
   leftForearm=Vector3.Lerp(leftForearm,new Vector3(leftSide*.12f,-.30f,.85f),seat);
   rightForearm=Vector3.Lerp(rightForearm,new Vector3(rightSide*.12f,-.30f,.85f),seat);
   leftUpper=Vector3.Lerp(leftUpper,new Vector3(leftSide*.35f,-1,.34f),focusTuck);
   rightUpper=Vector3.Lerp(rightUpper,new Vector3(rightSide*.35f,-1,.34f),focusTuck);
   leftForearm=Vector3.Lerp(leftForearm,new Vector3(-leftSide*.28f,-.67f,.66f),focusTuck);
   rightForearm=Vector3.Lerp(rightForearm,new Vector3(-rightSide*.28f,-.67f,.66f),focusTuck);
   if(carrying){
    leftUpper=new Vector3(leftSide*.40f,-.75f,.48f);
    rightUpper=new Vector3(rightSide*.40f,-.75f,.48f);
    leftForearm=new Vector3(rightSide*.36f,-.22f,1);
    rightForearm=new Vector3(leftSide*.36f,-.22f,1);
   }
   leftUpper=Vector3.Lerp(leftUpper,new Vector3(leftSide*.8f,-.40f,.35f),waveWeight);
   leftForearm=Vector3.Lerp(leftForearm,new Vector3(leftSide*(.50f+Mathf.Sin(elapsed*10)*.19f),.82f,.45f),waveWeight);
   bool gentleWave=gesture==SeatedGesture.GentleWave;
   float waveTime=progress*1.55f;
   float armWave=gesture is SeatedGesture.Wave or SeatedGesture.GentleWave?
    Ease(waveTime/.34f)*(1-Ease((waveTime-1.03f)/.5f))*(gentleWave?.64f:1):0;
   leftUpper=Vector3.Lerp(leftUpper,new Vector3(leftSide*.9f,-.34f,.42f),armWave);
   leftForearm=Vector3.Lerp(leftForearm,new Vector3(leftSide*(.51f+Mathf.Sin(waveTime*(gentleWave?7:13))*.29f),.84f,.36f),armWave);
   float shrug=gesture==SeatedGesture.Shrug?Ease(progress/.29f)*(1-Ease((progress-.55f)/.45f)):0;
   leftUpper=Vector3.Lerp(leftUpper,new Vector3(leftSide*.74f,-.70f,.42f),shrug);
   rightUpper=Vector3.Lerp(rightUpper,new Vector3(rightSide*.69f,-.72f,.40f),shrug);
   leftForearm=Vector3.Lerp(leftForearm,new Vector3(leftSide*.76f,.31f,.74f),shrug);
   rightForearm=Vector3.Lerp(rightForearm,new Vector3(rightSide*.70f,.24f,.79f),shrug);
   Aim(HumanBodyBones.LeftUpperArm,HumanBodyBones.LeftLowerArm,leftUpper);
   Aim(HumanBodyBones.RightUpperArm,HumanBodyBones.RightLowerArm,rightUpper);
   Aim(HumanBodyBones.LeftLowerArm,HumanBodyBones.LeftHand,leftForearm);
   Aim(HumanBodyBones.RightLowerArm,HumanBodyBones.RightHand,rightForearm);
   if(drag){
    // Keep the legs angled away from the torso rather than folding them directly below the waist.
    var legHang=Vector3.Slerp(Vector3.down,gravity,.62f);
    Aim(HumanBodyBones.LeftUpperLeg,HumanBodyBones.LeftLowerLeg,legHang+new Vector3(leftSide*.17f,0,dangle*.09f+shift*.13f));
    Aim(HumanBodyBones.RightUpperLeg,HumanBodyBones.RightLowerLeg,legHang+new Vector3(rightSide*.17f,0,-dangle*.09f-shift*.13f));
    Aim(HumanBodyBones.LeftLowerLeg,HumanBodyBones.LeftFoot,legHang+new Vector3(leftSide*.14f,.12f,0));
    Aim(HumanBodyBones.RightLowerLeg,HumanBodyBones.RightFoot,legHang+new Vector3(rightSide*.14f,.10f,0));
    Pose(HumanBodyBones.LeftFoot,10+dangle*4,0,0);
    Pose(HumanBodyBones.RightFoot,14-dangle*4,0,0);
   }else if(seat>.001f||seatTransfer>.001f||air>.001f||land>.001f){
    float liftKnees=Mathf.Clamp01(seat+seatTransfer*.53f);
    float bent=Mathf.Clamp01(land+brace*.38f);
    var thigh=new Vector3(0,-1,.22f+bent*.8f);
    var shin=new Vector3(0,-1,-.12f-bent*.78f);
    Aim(HumanBodyBones.LeftUpperLeg,HumanBodyBones.LeftLowerLeg,
     Vector3.Lerp(thigh,new Vector3(leftSide*.16f,-.14f,1),liftKnees));
    Aim(HumanBodyBones.RightUpperLeg,HumanBodyBones.RightLowerLeg,
     Vector3.Lerp(thigh,new Vector3(rightSide*.17f,-.18f,1),liftKnees));
    Aim(HumanBodyBones.LeftLowerLeg,HumanBodyBones.LeftFoot,Vector3.Lerp(shin,new Vector3(0,-1,swing*.16f),seat));
    Aim(HumanBodyBones.RightLowerLeg,HumanBodyBones.RightFoot,Vector3.Lerp(shin,new Vector3(0,-1,-swing*.16f),seat));
    Pose(HumanBodyBones.LeftFoot,swing*8f+air*6f,0,0);
    Pose(HumanBodyBones.RightFoot,-swing*8f+air*6f,0,0);
   }else{
    Pose(HumanBodyBones.LeftUpperLeg,hover?dangle*10-7:stride*(running?37:19)-19*focusTuck,0,0);
    Pose(HumanBodyBones.RightUpperLeg,hover?-dangle*10-7:-stride*(running?37:19)-19*focusTuck,0,0);
    Pose(HumanBodyBones.LeftLowerLeg,hover?11+dangle*8:leftSwing*(running?58:29)+25*focusTuck,0,0);
    Pose(HumanBodyBones.RightLowerLeg,hover?19-dangle*8:rightSwing*(running?58:29)+25*focusTuck,0,0);
    Pose(HumanBodyBones.LeftFoot,-leftSwing*8,0,0);
    Pose(HumanBodyBones.RightFoot,-rightSwing*8,0,0);
   }
   if(sit&&!carrying)seatedArms.RestOnLegs(model,seat*.93f,true,
    (1-Mathf.Max(armWave,shrug))*(1-handsOnHips.left),(1-shrug)*(1-handsOnHips.right));
   if(!drag&&!carrying)seatedArms.HandsOnHips(model,handsOnHips.left,handsOnHips.right);
   AimSeatedPalm(HumanBodyBones.LeftHand,HumanBodyBones.LeftIndexProximal,HumanBodyBones.LeftLittleProximal,-1,shrug);
   AimSeatedPalm(HumanBodyBones.RightHand,HumanBodyBones.RightIndexProximal,HumanBodyBones.RightLittleProximal,1,shrug);
   if(Tail!=null){
    float sway=Mathf.Sin(t*2.2f)*(sleep?5:14);
    float targetYaw=sway+stride*24+waveWeight*Mathf.Sin(elapsed*7)*18;
    tailYaw=Mathf.SmoothDamp(tailYaw,targetYaw,ref tailVelocity,.13f);
    var target=Quaternion.Euler(-8+Mathf.Sin(t*2.2f-.9f)*5-land*14+air*13-seat*11,tailYaw+seatTransfer*17,-tailYaw*.22f);
    if(focusTuck>0)target=Quaternion.Slerp(target,Tail.Aim((model.forward*-1+model.right*focusSide*.52f+Vector3.up*.25f).normalized),focusTuck*.82f);
    if(drag){
     var head=animator.GetBoneTransform(HumanBodyBones.Head);
     var away=Vector3.ProjectOnPlane(hips.position-head.position,Vector3.up).normalized;
     // A shallow outward hang clears the boots while keeping the tail below its base.
     var down=Vector3.down*.42f+away*1.05f+Vector3.back*.12f+Root.right*(dragSway*.10f+dangle*.04f);
     target=Quaternion.Slerp(target,Tail.Aim(down),liftWeight);
    }
    Tail.Pivot.localRotation=Quaternion.Slerp(Tail.Pivot.localRotation,target,1-Mathf.Exp(-dt*13));
   }
   float phase=t%4.3f;float blink=sleep?1:phase<.16f?Mathf.Sin(phase/.16f*Mathf.PI):0;
   expressionSmile=Mathf.Lerp(expressionSmile,Mathf.Lerp(carrying?.25f:.12f,.65f,waveWeight),1-Mathf.Exp(-dt*8));
   Expressions.ApplyIdle(expressionPlayback,Mathf.Max(blink,contact.blink),Mathf.Clamp01(expressionSmile+contact.smile),
    sleep?.6f:seat*.22f,Mathf.Max(catchBreath*.6f,air*.38f),contact.face,contact.weight);
   parcel.localScale=watchCard?new Vector3(.46f,.31f,.055f):new Vector3(.64f,.44f,.10f);
   parcel.localRotation=watchCard?Quaternion.Euler(-10,0,3):Quaternion.identity;
   parcel.gameObject.SetActive(carrying);
  }
 }
}




