using UnityEngine;
using UniVRM10;
using System.Collections.Generic;
namespace Mori {
 public sealed partial class PetBody {
  public Transform Root;
  internal BodyFit Fit {get;private set;}
  public Transform Model => model;
  Transform model,hips,parcel,liftPivot,facing;
  public CompanionTail Tail {get;private set;}
  LiftTailDriver liftTail;
  readonly ExpressionPlayback expressionPlayback;
  internal CompanionExpressions Expressions {get;private set;}
  Vector3 backGrip;
  public Vector3 BackGripWorld => Root.TransformPoint(backGrip); Vrm10Instance vrm; Animator animator;
  public Vector3 HeadWorld => animator.GetBoneTransform(HumanBodyBones.Head)?.position??Root.TransformPoint(Vector3.up*2.4f);
  internal Quaternion SpineLocalRotation=>animator.GetBoneTransform(HumanBodyBones.Spine)?.localRotation??Quaternion.identity;
  internal Quaternion HeadLocalRotation=>animator.GetBoneTransform(HumanBodyBones.Head)?.localRotation??Quaternion.identity;
  internal bool LooksLikeHandsOnHips()=>seatedArms.LooksLikeHandsOnHips(model);
  readonly Dictionary<HumanBodyBones,Quaternion> rest=new Dictionary<HumanBodyBones,Quaternion>();
  Vector3 hipOrigin;
  string previousState;
  float stateStarted, gaitPhase, gaitWeight, landingUntil;
  bool previousFrameWasFalling;
  float seatWeight,seatDrop;
  float standingHead;
  internal float FaceRadiusWorld=>Mathf.Clamp((2.85f-standingHead)*.73f,.24f,.78f)*Root.lossyScale.y;
  internal Vector3 FaceCenterWorld{
   get{
    var l=animator.GetBoneTransform(HumanBodyBones.LeftEye);
    var r=animator.GetBoneTransform(HumanBodyBones.RightEye);
    return l&&r?(l.position+r.position)*.5f:HeadWorld+Vector3.up*(FaceRadiusWorld*.46f);
   }
  }
  Vector3 screenShoulders;
  ApproachLeg approachLeft,approachRight;
  internal struct ScreenPose {
   internal Vector3 mirrorLeft,mirrorRight; internal float[] leftDigits,rightDigits;
   internal float mirrorTilt,mirrorPitch,mirrorYaw;
   internal Vector3 mirrorTorso; internal ArmGoal goalL,goalR;
   internal bool mirrorHead;
   internal float step,lift,weightShift,knee,bend,twist,braceLeft,braceRight,lean,mouth;
   internal float footPlant,leftTravel,rightTravel,turn;
   internal float wall,wallSide,toWall;
   internal float flickAir,flickDown,flickPush,flickYaw,workSit;
   internal float playSide,pointWeight,press,ponder,cheer,gameWeight,gamePalm;
   internal Vector3 gameHand;
   internal Vector2 aim;
   internal Vector2 eyes;
   internal Vector3 forward;
  }
  internal float CloseFrameY(bool seated)=>standingHead+Mathf.Clamp((2.85f-standingHead)*.115f,-.05f,.16f)-(seated?seatDrop:0);
  internal float SeatedFootOffset {get;private set;}
  internal float SoleLift {get;private set;}
  CapsuleCollider hit;
  SeatedArms legacyArms,controlArms;
  SeatedArms seatedArms=>Fit.Weight>0?controlArms:legacyArms;
  float tailYaw, tailVelocity, expressionSmile, leftSide;
  static float Ease(float value) => Mathf.SmoothStep(0,1,Mathf.Clamp01(value));
  public static Material MakeMaterial(Color c){var m=new Material(Shader.Find("Mori/SoftToy"));m.color=c;return m;}
  internal PetBody(ExpressionPlayback expressionPlayback,GameObject imported=null){
   this.expressionPlayback=expressionPlayback;
   model=(imported??CompanionRig.InstantiateBuiltIn()).transform;
   Root=new GameObject("Companion").transform;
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
   if(Tail!=null){
    // Loaded VRMs can already have spring motion by the time they are adopted.
    // The prefab is still at rest and has no RuntimeGltfInstance.
    if(imported&&vrm.TryGetComponent<UniGLTF.RuntimeGltfInstance>(out _))
     vrm.Runtime.SpringBone.RestoreInitialTransform();
    liftTail=model.gameObject.AddComponent<LiftTailDriver>();
    liftTail.Bind(Tail);
   }
   // UniVRM assigns its control rig to the Animator when the runtime is created.
   // Read the rest pose from the same skeleton the procedural poses will drive.
   var runtime=vrm.Runtime;
   for(int i=0;i<(int)HumanBodyBones.LastBone;i++){var b=(HumanBodyBones)i;var t=animator.GetBoneTransform(b);if(t!=null)rest[b]=t.localRotation;} BindDigits();
   hips=animator.GetBoneTransform(HumanBodyBones.Hips);
   var leftShoulder=animator.GetBoneTransform(HumanBodyBones.LeftUpperArm);
   var rightShoulder=animator.GetBoneTransform(HumanBodyBones.RightUpperArm);
   if(hips==null||leftShoulder==null||rightShoulder==null||animator.GetBoneTransform(HumanBodyBones.LeftFoot)==null||animator.GetBoneTransform(HumanBodyBones.RightFoot)==null)
    throw new System.InvalidOperationException("模型缺少桌宠所需的人形骨骼。");
   hipOrigin=hips.localPosition;
   BindHoodie();
   leftSide=Mathf.Sign(model.InverseTransformDirection(leftShoulder.position-rightShoulder.position).x);
   Debug.Log("Arm outward directions resolved: left "+leftSide+", right "+(-leftSide));

   Expressions=new CompanionExpressions(vrm,builtIn:!imported);
   if(imported&&Tail!=null)runtime.SpringBone.ReconstructSpringBone();
   Debug.Log("Tail pivot ready: "+(Tail!=null));
   liftPivot=new GameObject("Lift around the upper back").transform;
   liftPivot.SetParent(Root,false);
   facing=CompanionRig.CreateFacingPivot(model,liftPivot);

   float floor=Mathf.Min(animator.GetBoneTransform(HumanBodyBones.LeftFoot).position.y,animator.GetBoneTransform(HumanBodyBones.RightFoot).position.y)-.07f;model.localPosition-=Vector3.up*floor;
   Fit=new BodyFit(animator,Root,imported);
   SoleLift=MeasureSoleLift();Fit.Finish();
   standingHead=Root.InverseTransformPoint(HeadWorld).y;
   approachLeft=new ApproachLeg(animator,Root,true);
   approachRight=new ApproachLeg(animator,Root,false);
   standLeft=new ApproachLeg(animator,facing,true);standRight=new ApproachLeg(animator,facing,false);
   var shoulderCenter=(leftShoulder.position+rightShoulder.position)*.5f;
   screenShoulders=Root.InverseTransformPoint(shoulderCenter);
   var upperBack=Vector3.Lerp(hips.position,shoulderCenter,.80f);
   backGrip=Root.InverseTransformPoint(upperBack-model.forward*.17f);

   CompanionRig.ApplyDesktopMaterials(model);
   hem=model.gameObject.AddComponent<DesktopHem>();hem.Bind();
   model.gameObject.AddComponent<HairHandoff>().Bind(vrm.Humanoid.GetBoneTransform(HumanBodyBones.Head));
   legacyArms=new SeatedArms(vrm.Humanoid,Fit);
   // Procedural gestures run before UniVRM writes the displayed skeleton.
   // Solve on the animator's control bones so the next Process preserves the target.
   controlArms=new SeatedArms(animator.GetBoneTransform,Fit);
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
      Fit.Sample(point);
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
  internal Vector2 GuideArm;
  internal Vector3 GuideJoint(bool hand,float side){
   var l=animator.GetBoneTransform(HumanBodyBones.LeftUpperArm);
   var r=animator.GetBoneTransform(HumanBodyBones.RightUpperArm);
   if(!l||!r)return HeadWorld;
   bool left=(l.position.x-r.position.x)*side>0;
   var joint=hand?animator.GetBoneTransform(left?HumanBodyBones.LeftHand:HumanBodyBones.RightHand):null;
   return joint?joint.position:(left?l:r).position;
  }
  void MirrorArmPose(Vector3 pose,float side,ref Vector3 upper,ref Vector3 lower){
   if(pose.z<=0)return;
   // Keep the elbow outside the torso and the forearm in front of the face.
   float a=Mathf.Clamp(pose.x,-65,72)*Mathf.Deg2Rad;
   float b=Mathf.Clamp(pose.y,pose.x-40,Mathf.Min(130,pose.x+150))*Mathf.Deg2Rad;
   var u=new Vector3(side*Mathf.Cos(a),Mathf.Sin(a),.14f);
   var v=new Vector3(side*Mathf.Cos(b),Mathf.Sin(b),.4f+Mathf.Max(0,-Mathf.Cos(b))*.55f);
   upper=Vector3.Slerp(upper,u,pose.z);
   lower=Vector3.Slerp(lower,v,pose.z);
  }
  void Aim(HumanBodyBones bone,HumanBodyBones child,Vector3 direction,float response=14){
   var a=animator.GetBoneTransform(bone);var b=animator.GetBoneTransform(child);if(a==null||b==null)return;
   if(!rest.TryGetValue(bone,out var bindRotation))return;
   Vector3 bindDirection=bindRotation*b.localPosition.normalized;
   Vector3 targetDirection=a.parent.InverseTransformDirection(model.TransformDirection(direction)).normalized;
   var target=Quaternion.FromToRotation(bindDirection,targetDirection)*bindRotation;
   a.localRotation=Quaternion.Slerp(a.localRotation,target,1-Mathf.Exp(-Time.deltaTime*response));
  }
  // Foot targets are expressed in leg lengths so a small avatar can take a full stride.
  // The stance foot stays on the floor while the other follows a heel-to-toe arc.
  internal sealed class ApproachLeg {
   readonly Transform thigh,knee;
   internal readonly Transform ankle;
   readonly Vector3 neutral;
   readonly Quaternion sole;
   readonly float upper,lower;
   internal float Span=>upper+lower;
   internal Quaternion RestFoot=>sole;

   internal ApproachLeg(Animator rig,Transform root,bool left):this(rig.GetBoneTransform,root,left){}
   internal ApproachLeg(System.Func<HumanBodyBones,Transform> bone,Transform root,bool left){
    thigh=bone(left?HumanBodyBones.LeftUpperLeg:HumanBodyBones.RightUpperLeg);
    knee=bone(left?HumanBodyBones.LeftLowerLeg:HumanBodyBones.RightLowerLeg);
    ankle=bone(left?HumanBodyBones.LeftFoot:HumanBodyBones.RightFoot);
    neutral=root.InverseTransformPoint(ankle.position);
    sole=Quaternion.Inverse(root.rotation)*ankle.rotation;
    upper=Vector3.Distance(thigh.position,knee.position)/root.lossyScale.y;
    lower=Vector3.Distance(knee.position,ankle.position)/root.lossyScale.y;
   }
   internal Vector3 Goal(Transform root,Vector3 forward,float travel,float lift){
    return root.TransformPoint(neutral)+(forward*travel+Vector3.up*(lift*.355f))*(Span*root.lossyScale.y);
   }
   internal float Drop(Vector3 goal,float scale){
    var delta=thigh.position-goal;
    float reach=Span*scale*.997f;
    float h=Mathf.Sqrt(Mathf.Max(0,reach*reach-delta.x*delta.x-delta.z*delta.z));
    return Mathf.Clamp(delta.y-h,0,reach*.21f);
   }
   internal void Solve(Transform root,Vector3 goal,Vector3 forward,float pitch,float weight){
    var offset=goal-thigh.position;
    float a=upper*root.lossyScale.y,b=lower*root.lossyScale.y;
    if(a<.0001f||b<.0001f||offset.sqrMagnitude<1e-7f)return;
    var axis=offset.normalized;
    var pole=Vector3.ProjectOnPlane(forward,axis).normalized;
    float d=Mathf.Clamp(offset.magnitude,Mathf.Abs(a-b)+.0001f,(a+b)*.999f);
    float along=(a*a-b*b+d*d)/(2*d);
    var bend=axis*along+pole*Mathf.Sqrt(Mathf.Max(0,a*a-along*along));
    var hipPose=thigh.localRotation;
    var kneePose=knee.localRotation;
    var footPose=ankle.localRotation;
    thigh.rotation=Quaternion.FromToRotation(knee.position-thigh.position,bend)*thigh.rotation;
    knee.rotation=Quaternion.FromToRotation(ankle.position-knee.position,axis*d-bend)*knee.rotation;
    ankle.rotation=Quaternion.AngleAxis(pitch,Vector3.Cross(Vector3.up,forward))*root.rotation*sole;
    thigh.localRotation=Quaternion.Slerp(hipPose,thigh.localRotation,weight);
    knee.localRotation=Quaternion.Slerp(kneePose,knee.localRotation,weight);
    ankle.localRotation=Quaternion.Slerp(footPose,ankle.localRotation,weight);
   }
  }
  internal Vector3 ApproachAnkle(bool left)=>(left?approachLeft:approachRight).ankle.position;
  internal float StepLength=>Mathf.Min(approachLeft.Span,approachRight.Span)*Root.lossyScale.y*.84f;
  void PlantApproachFeet(ScreenPose frame){
   float l=Mathf.Max(0,frame.lift),r=Mathf.Max(0,-frame.lift);
   Vector3 left=approachLeft.Goal(Root,frame.forward,frame.leftTravel,l);
   Vector3 right=approachRight.Goal(Root,frame.forward,frame.rightTravel,r);
   float drop=Mathf.Max(approachLeft.Drop(left,Root.lossyScale.y),approachRight.Drop(right,Root.lossyScale.y));
   hips.position-=Vector3.up*(drop*frame.footPlant);
   approachLeft.Solve(Root,left,frame.forward,l*(7-frame.step*18),frame.footPlant);
   approachRight.Solve(Root,right,frame.forward,r*(7+frame.step*18),frame.footPlant);
  }

  // A fixed plane in front of the character, independent of the moving chest.
  // Solve each elbow toward the outside of the jacket, respecting this avatar's reach.
  void BraceScreen(bool left,float weight,float seat){
   var a=animator.GetBoneTransform(left?HumanBodyBones.LeftUpperArm:HumanBodyBones.RightUpperArm);
   var b=animator.GetBoneTransform(left?HumanBodyBones.LeftLowerArm:HumanBodyBones.RightLowerArm);
   var hand=animator.GetBoneTransform(left?HumanBodyBones.LeftHand:HumanBodyBones.RightHand);
   if(a==null||b==null||hand==null)return;
   float upper=Vector3.Distance(a.position,b.position),lower=Vector3.Distance(b.position,hand.position);
   if(upper<.0001f||lower<.0001f)return;
   float reach=upper+lower,side=left?-leftSide:leftSide;
   var outside=Vector3.right*side;
   var center=Root.position+Vector3.up*((screenShoulders.y-seatDrop*seat)*Root.localScale.y);
   var target=center+reach*(outside*(left?.61f:.65f)+Vector3.back*.79f+Vector3.up*(left?.055f:-.01f));
   ReachHand(a,b,hand,target,Vector3.up,outside,weight);
   var index=animator.GetBoneTransform(left?HumanBodyBones.LeftIndexProximal:HumanBodyBones.RightIndexProximal);
   var little=animator.GetBoneTransform(left?HumanBodyBones.LeftLittleProximal:HumanBodyBones.RightLittleProximal);
   if(index==null||little==null)return;
   var fingers=(index.position+little.position)*.5f-hand.position;
   var palm=Vector3.Cross(fingers.normalized,(index.position-little.position).normalized)*(left?-1:1);
   if(palm.sqrMagnitude<.01f)return;
   var palmFrame=Quaternion.LookRotation(palm,fingers);
   var desired=Quaternion.LookRotation(Vector3.back+outside*.09f-Vector3.up*.16f,Vector3.up+outside*.19f);
   var goal=desired*Quaternion.Inverse(palmFrame)*hand.rotation;
   var relaxed=hand.parent.rotation*rest[left?HumanBodyBones.LeftHand:HumanBodyBones.RightHand];
   hand.rotation=Quaternion.Slerp(relaxed,Quaternion.RotateTowards(relaxed,goal,80),weight);
  }

  internal float TouchDoor(Vector3 handle,float weight,bool inside){
   // Choose the arm facing the viewer on this rig. Put the grip in the palm, not at the wrist.
   var l=animator.GetBoneTransform(HumanBodyBones.LeftUpperArm);
   var r=animator.GetBoneTransform(HumanBodyBones.RightUpperArm);
   var outside=inside?-Root.right:Root.right;
   bool left=Vector3.Dot(l.position-r.position,outside)>0;
   var a=left?l:r;
   var b=animator.GetBoneTransform(left?HumanBodyBones.LeftLowerArm:HumanBodyBones.RightLowerArm);
   var hand=animator.GetBoneTransform(left?HumanBodyBones.LeftHand:HumanBodyBones.RightHand);
   if(b==null||hand==null)return -1;
   // Short arms take a final half-step into reach instead of stretching the skeleton.
   float reach=Vector3.Distance(a.position,b.position)+Vector3.Distance(b.position,hand.position);
   Vector3 d=handle-a.position;
   float vertical=Vector3.Dot(d,Root.up);
   var planar=d-Root.up*vertical;
   float length=reach*.953f+Root.localScale.y*.095f;
   float extra=planar.magnitude-Mathf.Sqrt(Mathf.Max(0,length*length-vertical*vertical));
   Root.position+=planar.normalized*(Mathf.Clamp(extra,0,.22f*Root.localScale.y)*weight);
   Vector3 axis=(handle-a.position).normalized;
   var grip=handle-axis*(Root.localScale.y*.095f);
   ReachHand(a,b,hand,grip,Root.up,outside,weight);
   var index=animator.GetBoneTransform(left?HumanBodyBones.LeftIndexProximal:HumanBodyBones.RightIndexProximal);
   if(index!=null){
    var want=Quaternion.FromToRotation(index.position-hand.position,axis)*hand.rotation;
    hand.rotation=Quaternion.RotateTowards(hand.rotation,want,weight*65);
   }
   return Vector3.Distance(hand.position,grip)/Root.localScale.y;
  }

  internal static void ReachHand(Transform a,Transform b,Transform hand,Vector3 target,Vector3 up,Vector3 outside,float weight){
   float upper=Vector3.Distance(a.position,b.position),lower=Vector3.Distance(b.position,hand.position);
   if(upper<.0001f||lower<.0001f)return;
   float reach=upper+lower;
   var axis=(target-a.position).normalized;
   var pole=Vector3.ProjectOnPlane(outside*.84f-up,axis).normalized;
   if(axis.sqrMagnitude<.1f||pole.sqrMagnitude<.1f)return;
   float d=Mathf.Clamp(Vector3.Distance(a.position,target),Mathf.Abs(upper-lower)+.005f*reach,reach*.975f);
   float along=(upper*upper-lower*lower+d*d)/(2*d);
   var elbow=a.position+axis*along+pole*Mathf.Sqrt(Mathf.Max(0,upper*upper-along*along));
   // Apply the same reach weight to shoulder, elbow and wrist.
   var upperPose=a.localRotation;
   var lowerPose=b.localRotation;
   a.rotation=Quaternion.FromToRotation(b.position-a.position,elbow-a.position)*a.rotation;
   b.rotation=Quaternion.FromToRotation(hand.position-b.position,a.position+axis*d-b.position)*b.rotation;
   b.localRotation=Quaternion.Slerp(lowerPose,b.localRotation,weight);
   a.localRotation=Quaternion.Slerp(upperPose,a.localRotation,weight);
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

  DesktopHem hem;
  float phraseWeight,phraseFollow;
  internal void Animate(float t,string state,Vector2 gaze,float direction,bool carrying,float speed,float dragSway=0,bool watchCard=false,float nod=0,float perchProgress=0,float fallClearance=-1,float focusTuck=0,float focusSide=0,float focusRecover=0,(SeatedGesture kind,float progress) seatedGesture=default,float dialogueAttention=0,float gazeYaw=12,float headTilt=0,(float left,float right) handsOnHips=default,float upperBodyTurn=0,So1MateApp.ContactPose contact=default,ScreenPose screen=default,bool dozing=false,float seatSwing=1,StandingFrame standing=default){
   float leanIn=screen.lean;
   bool running=state=="Run";
   bool walk=state=="Walk"||state=="Deliver"||running,sleep=dozing||state=="Sleep",drag=state=="Dragged",wave=state=="Wave"||state=="Celebrate",sit=state=="Perch";
   if(previousState!=state){previousState=state;stateStarted=t;}
   bool hover=state=="Hover";
   float elapsed=t-stateStarted;
   nod+=contact.dip;
   // A brief shift in the dangling limbs on a sustained hold. The grip and tail limits stay fixed.
   float shift=drag?Mathf.Sin(Mathf.PI*Mathf.Clamp01((elapsed-2.1f)/1.05f))*
    Mathf.Sin((elapsed-2.1f)*9):0;
   // A short protective startle then a damped pendulum. A second pull re-excites it.
   float startle=drag?BeatCurve.Hold(elapsed,0,.12f,.22f,.58f):0;
   float swayEnergy=Mathf.Clamp01(Mathf.Exp(-elapsed*1.6f)+Mathf.Abs(dragSway)*.86f);
   shift*=swayEnergy;
   float dangle=drag?Mathf.Sin(elapsed*6.3f)*swayEnergy:hover?Mathf.Sin(elapsed*2.5f)*.42f:0;
   float dt=Time.deltaTime;
   float idle=standing.weight;
   if(idle>0){
    gaze=Vector2.Lerp(gaze,standing.look,idle*standing.attention);
    screen.eyes+=standing.eyes*idle;
    headTilt+=standing.tilt*idle;nod+=standing.pitch*idle;
    screen.bend+=standing.lean*idle;screen.turn+=standing.turn*idle;screen.twist+=standing.roll*idle;
   }
   float seatTarget=sit?Ease((perchProgress-.31f)/.69f):0;
   seatWeight=Mathf.MoveTowards(seatWeight,seatTarget,dt*(drag?14:7));
   float seat=seatWeight;
   hem.Guard=seat>.01f||walk;
   seat=Mathf.Max(seat,Mathf.Max(screen.flickDown,screen.workSit));
   if(screen.workSit>0)hem.Guard=true;
   float seatTransfer=sit?Ease(perchProgress/.25f)*(1-Ease((perchProgress-.67f)/.33f)):0;
   seatSwing*=1-screen.workSit;
   if(daily?.id is -21 or -30 or -31)seatSwing*=1-daily.weight;
   if(daily?.id==8)seatSwing*=1-daily.weight*.86f;
   // Momentum after sitting, then pairs of gentle kicks separated by quiet stretches.
   float cycle=elapsed*4.42f+.24f*Mathf.Sin(elapsed*1.37f);
   float burst=Mathf.Pow(.5f+.5f*Mathf.Cos(elapsed*1.05f-1.1f),2);
   float activity=seat*seatSwing*(.12f+.72f*burst+.29f*(1-Ease(elapsed/1.4f)))*(1-.65f*Mathf.Abs(dialogueAttention));
   float swing=activity*Mathf.Sin(cycle);
   float otherSwing=-activity*.88f*Mathf.Sin(cycle-.24f);
   float ankle=activity*Mathf.Sin(cycle-.55f);
   hit.center=new Vector3(0,1.4f-seat*seatDrop*.72f,0);
   hit.height=Mathf.Lerp(2.85f,2.12f,seat);
   float motion=walk?Mathf.Clamp01(speed/54f):0;
   gaitWeight=Mathf.MoveTowards(gaitWeight,motion,dt*5);
   gaitPhase=(gaitPhase+speed*dt*2*Mathf.PI/((running?77f:57f)*Fit.Stride))%(2*Mathf.PI);
   float stride=Mathf.Sin(gaitPhase)*gaitWeight;
   float transfer=Mathf.Cos(gaitPhase)*gaitWeight;
   bool approaching=state=="Approach";
   if(approaching){
    stride=screen.step;
    transfer=screen.lift;
   }
   float leftSwing=Mathf.Max(0,transfer);
   float rightSwing=Mathf.Max(0,-transfer);
   float breath=Mathf.Sin(t*2)*.004f*(1-.8f*idle);
   float waveWeight=wave?Ease(elapsed/.38f)*(1-Ease((elapsed-1.55f)/.38f)):0;
   bool falling=state=="Fall";
   if(previousFrameWasFalling&&!falling&&!drag)landingUntil=t+.42f;
   previousFrameWasFalling=falling;
   float contactProgress=1-Mathf.Clamp01((landingUntil-t)/.42f);
   float land=drag||falling?0:Ease(contactProgress/.28f)*(1-Ease((contactProgress-.28f)/.72f));
   land=Mathf.Max(land,screen.flickPush);
   float air=falling?Ease(elapsed/.20f):0;
   air=Mathf.Max(air,screen.flickAir);
   float brace=air*(fallClearance<0?0:1-Ease((fallClearance-12)/82));
   float balance=Mathf.Clamp01(Mathf.Max(air*(1-brace*.35f),seatTransfer)+land*.35f);
   float catchBreath=drag?Mathf.Sin(Mathf.PI*Mathf.Clamp01((elapsed-.03f)/.28f)):0;
   Root.localRotation=Quaternion.Slerp(Root.localRotation,Quaternion.Euler(13*screen.flickAir,approaching?direction+stride*5:Mathf.Lerp(Mathf.Lerp(-7,-focusSide*32,focusTuck),-direction*50,gaitWeight)+stride*3+screen.flickYaw,hover?dangle*2:0),1-Mathf.Exp(-dt*7));
   // Keep the upper-back pivot fixed while the whole character hangs below it.
   float liftWeight=drag?Ease((elapsed-.035f)/.30f):0;
   var hangPose=Quaternion.Euler(-87+dangle*3+catchBreath*8,61-dragSway*9,-dragSway*7+dangle*2);
   var hanging=Quaternion.Slerp(Quaternion.identity,hangPose,liftWeight);
   liftPivot.localRotation=Quaternion.Slerp(liftPivot.localRotation,hanging,1-Mathf.Exp(-dt*(falling?19:15)));
   liftPivot.localPosition=backGrip-liftPivot.localRotation*backGrip;
   float hipHeight=breath+Mathf.Abs(stride)*(running?.065f:.009f);
   var contactOffset=hips.parent.InverseTransformVector(Root.TransformVector(Vector3.down*(seatDrop*seat+.23f*land+.27f*focusTuck)));
   if(approaching||leanIn>0){
    var supportShift=new Vector3(screen.weightShift,Mathf.Abs(screen.lift)*.012f-screen.knee,0);
    contactOffset+=hips.parent.InverseTransformVector(supportShift*Root.localScale.y);
   }
   if(idle>0)contactOffset+=hips.parent.InverseTransformVector(Root.TransformVector(Vector3.right*(standing.shift*idle*standLeft.Span)));
   var hipTarget=hipOrigin+new Vector3(transfer*.015f,hipHeight,0)+contactOffset;
   if(daily?.id==-32)hipTarget+=DanceOffset(daily);
   if(daily?.id is -23 or -28 or -29)hipTarget+=EverydayOffset(daily);
   hips.localPosition=Vector3.Lerp(hips.localPosition,hipTarget,1-Mathf.Exp(-dt*22));
   // A slow phrase envelope, not one nod per syllable. Authored gestures have priority.
   var mouth=expressionPlayback.Mouth;
   bool roomForSpeech=(state=="Idle"||sit)&&!carrying&&daily==null&&!dozing&&!screen.mirrorHead&&
    !watchCard&&seatedGesture.kind==SeatedGesture.None&&Mathf.Abs(nod)<.1f&&Mathf.Abs(screen.bend)<.5f&&leanIn==0;
   float voice=roomForSpeech&&mouth.Active?mouth.Articulation:0;
   phraseWeight=Mathf.Lerp(phraseWeight,voice,1-Mathf.Exp(-dt*(voice>phraseWeight?8:3)));
   phraseFollow=Mathf.Lerp(phraseFollow,phraseWeight,1-Mathf.Exp(-dt*5));
   if(roomForSpeech){
    screen.bend+=2.8f*phraseFollow;
    screen.twist+=1.6f*phraseFollow*Mathf.Sin(t*1.9f);
    nod+=4.5f*(phraseWeight-phraseFollow);
   }
   DistributeMirror(ref screen);
   screen.bend+=screen.mirrorTorso.x;
   screen.turn+=screen.mirrorTorso.y;
   if(sit&&seatedGesture.kind==SeatedGesture.None&&daily==null&&!screen.mirrorHead){
    screen.twist+=1.8f*activity*Mathf.Sin(cycle*.5f);
    headTilt+=2.6f*seat*Mathf.Sin(elapsed*1.57f-.3f);
   }
   screen.twist+=screen.mirrorTorso.z*Mathf.Sign(model.forward.z);
   Pose(HumanBodyBones.Spine,drag?0:sleep?8:land*23+brace*9+seatTransfer*13+breath*120+screen.bend+seat*5+focusTuck*13+(running?11:0),-stride*(approaching?10:5)+seat*3+upperBodyTurn+screen.turn,drag?dangle:-transfer*3+seat*2.5f+focusRecover*5+screen.twist);
   float listening=Mathf.Max(0,-dialogueAttention),thinking=Mathf.Max(0,dialogueAttention);
   gaze.x=Mathf.Lerp(gaze.x,.15f,listening);
   var gesture=(sit||seatedGesture.kind is SeatedGesture.Shrug or SeatedGesture.Shake)&&!carrying?seatedGesture.kind:SeatedGesture.None;
   float progress=seatedGesture.progress;
   float shake=gesture==SeatedGesture.Shake?Mathf.Sin(progress*4*Mathf.PI)*Ease(progress/.17f)*(1-Ease((progress-.64f)/.36f)):0;
   float thought=gesture==SeatedGesture.Think?Ease(progress/.27f)*(1-Ease((progress-.62f)/.38f)):0;
   float spokenUp=CompanionExpressions.SpokenUpWeight(screen.eyes);
   // Follow the delayed head target so that the eyes still move first.
   float upwardPitch=spokenUp*Mathf.Clamp01(gaze.y)*(5+seat*2);

   if(screen.mirrorHead)Pose(HumanBodyBones.Head,screen.mirrorPitch,screen.mirrorYaw,screen.mirrorTilt*Mathf.Sign(model.forward.z));
   else Pose(HumanBodyBones.Head,sleep?15:drag?-4:watchCard?10+nod:brace*16+seatTransfer*13-gaze.y*7-upwardPitch+nod+listening*3-thinking*6-thought*4,
    drag||watchCard?0:-gaze.x*gazeYaw+seat*4+thinking*12+shake*23+thought*5,
    sleep?10:Mathf.Sin(t*.8f)*1.5f+seat*5-focusSide*focusTuck*6+listening*4-thinking*3+thought*11+shake*2+headTilt);
   float rightSide=-leftSide;
   float fit=Fit.Weight,spread=Fit.ArmOut;
   float forward=Mathf.Lerp(.12f,.045f,fit),bend=Mathf.Lerp(.48f,.21f,fit);
   float wristOut=Mathf.Lerp(.24f,Mathf.Clamp(spread-.19f,-.07f,.12f),fit);
   var leftUpper=new Vector3(leftSide*(drag?.72f:spread+focusRecover*.12f),-1,forward-stride*.25f);
   var rightUpper=new Vector3(rightSide*(drag?.72f:spread-focusRecover*.12f),-1,forward+stride*.25f);
   var leftForearm=new Vector3(leftSide*wristOut,-1,bend);
   var rightForearm=new Vector3(rightSide*wristOut,-1,bend);
   if(idle>0){
    EaseSleeves(standing,leftSide,ref leftUpper,ref leftForearm);
    EaseSleeves(standing,rightSide,ref rightUpper,ref rightForearm);
   }
   Vector3 gravity=model.InverseTransformDirection(Vector3.down);
   if(running){
    leftUpper=new Vector3(leftSide*.38f,-.78f,.25f-stride*.57f);
    rightUpper=new Vector3(rightSide*.38f,-.78f,.25f+stride*.57f);
    leftForearm=new Vector3(leftSide*.19f,.19f,.92f);
    rightForearm=new Vector3(rightSide*.19f,.19f,.92f);
   }
   if(drag){
    float follow=Ease((elapsed-.075f)/.28f);
    leftUpper=Vector3.Lerp(leftUpper,gravity+new Vector3(leftSide*(.27f+catchBreath*.28f),0,.02f),follow);
    rightUpper=Vector3.Lerp(rightUpper,gravity+new Vector3(rightSide*(.25f+catchBreath*.15f),0,-.04f),follow);
    leftForearm=Vector3.Lerp(leftForearm,gravity+new Vector3(leftSide*.19f,.06f,dangle*.09f+shift*.19f),follow);
    rightForearm=Vector3.Lerp(rightForearm,gravity+new Vector3(rightSide*.16f,.03f,-dangle*.1f-shift*.19f),follow);
   }
   if(drag){
    float inertia=dragSway*.34f;
    var across=model.InverseTransformDirection(Vector3.right);
    leftUpper=Vector3.Lerp(leftUpper,new Vector3(leftSide,-.21f,.42f),startle)-across*inertia;
    rightUpper=Vector3.Lerp(rightUpper,new Vector3(rightSide,-.35f,.48f),startle)-across*inertia;
    leftForearm=Vector3.Lerp(leftForearm,new Vector3(leftSide*.87f,.26f,.44f),startle)-across*inertia;
    rightForearm=Vector3.Lerp(rightForearm,new Vector3(rightSide*.88f,.09f,.5f),startle)-across*inertia;
   }
   leftUpper=Vector3.Lerp(leftUpper,new Vector3(leftSide*.91f,-.36f,.32f),balance);
   rightUpper=Vector3.Lerp(rightUpper,new Vector3(rightSide*.91f,-.40f,.27f),balance);
   leftForearm=Vector3.Lerp(leftForearm,new Vector3(leftSide*.61f,-.32f,.66f),balance);
   rightForearm=Vector3.Lerp(rightForearm,new Vector3(rightSide*.55f,-.34f,.63f),balance);
   leftUpper=Vector3.Lerp(leftUpper,new Vector3(leftSide*.31f,-.72f,.38f),seat*.88f);
   rightUpper=Vector3.Lerp(rightUpper,new Vector3(rightSide*.31f,-.72f,.38f),seat*.88f);
   leftForearm=Vector3.Lerp(leftForearm,new Vector3(leftSide*.12f,-.30f,.85f),seat);
   rightForearm=Vector3.Lerp(rightForearm,new Vector3(rightSide*.12f,-.30f,.85f),seat);
   float support=Mathf.Clamp01(screen.flickDown+screen.flickPush*.72f);
   leftUpper=Vector3.Lerp(leftUpper,new Vector3(leftSide*.56f,-.95f,-.24f),support);
   rightUpper=Vector3.Lerp(rightUpper,new Vector3(rightSide*.45f,-.95f,-.38f),support);
   leftForearm=Vector3.Lerp(leftForearm,new Vector3(leftSide*.12f,-.86f,-.5f),support);
   rightForearm=Vector3.Lerp(rightForearm,new Vector3(rightSide*.16f,-.87f,-.48f),support);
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
   if(approaching){
    // Opposite arm swings forward as the lead knee comes up.
    leftUpper=new Vector3(leftSide*.51f,-.9f,.11f-stride*.82f);
    rightUpper=new Vector3(rightSide*.51f,-.9f,.11f+stride*.82f);
    leftForearm=new Vector3(leftSide*.18f,-.70f-stride*.34f,.64f-stride*.74f);
    rightForearm=new Vector3(rightSide*.18f,-.70f+stride*.34f,.64f+stride*.74f);
   }
   if(fit>0&&!carrying){
    float waveEase=fit*Mathf.Max(armWave,waveWeight);
    leftUpper=Vector3.Lerp(leftUpper,new Vector3(leftSide*.62f,-.69f,.35f),waveEase*.76f);
    leftForearm.x*=1-.35f*waveEase;
    float compact=fit*shrug;
    leftUpper.y-=.28f*compact;rightUpper.y-=.28f*compact;
    leftForearm.x*=1-.36f*compact;rightForearm.x*=1-.36f*compact;
    if(drag||running||approaching){
     leftUpper.x*=1-fit*.32f;rightUpper.x*=1-fit*.32f;
     leftForearm.x*=1-fit*.48f;rightForearm.x*=1-fit*.48f;
    }
   }
   if(GuideArm.sqrMagnitude>.0001f&&!drag&&!carrying){
    // Convert the screen vector into the model frame. Use the shoulder on
    // the visible side, never assume a specific VRM left/right convention.
    float weight=GuideArm.magnitude;
    var d=model.InverseTransformDirection(new Vector3(GuideArm.x,GuideArm.y,0)).normalized;
    var upper=new Vector3(Mathf.Sign(d.x)*Mathf.Max(.68f,Mathf.Abs(d.x)),Mathf.Clamp(d.y-.22f,-.83f,.65f),.16f);
    var lower=new Vector3(d.x,d.y+.13f,.32f);
    if(d.x*leftSide>0){
     leftUpper=Vector3.Lerp(leftUpper,upper,weight);leftForearm=Vector3.Lerp(leftForearm,lower,weight);
    }else{
     rightUpper=Vector3.Lerp(rightUpper,upper,weight);rightForearm=Vector3.Lerp(rightForearm,lower,weight);
    }
   }
   var pair=SolveMirror(ref screen,ref leftUpper,ref leftForearm,ref rightUpper,ref rightForearm);
   if(!pair&&(screen.mirrorLeft.z>0||screen.mirrorRight.z>0)){
    bool leftOnLeft=leftSide*model.right.x<0;
    MirrorArmPose(leftOnLeft?screen.mirrorLeft:screen.mirrorRight,leftSide,ref leftUpper,ref leftForearm);
    MirrorArmPose(leftOnLeft?screen.mirrorRight:screen.mirrorLeft,rightSide,ref rightUpper,ref rightForearm);
   }
   DailyAxes(ref leftUpper,ref leftForearm,ref rightUpper,ref rightForearm);
   TuckHands(standing.pockets&&state=="Idle"&&!carrying&&!watchCard&&!dozing&&
    daily==null&&seat<.01f&&land<.01f&&balance<.01f&&armWave<.01f&&shrug<.01f&&waveWeight<.01f&&
    handsOnHips.left+handsOnHips.right<.001f&&GuideArm.sqrMagnitude<.0001f&&focusTuck<.01f,
    ref leftUpper,ref leftForearm,ref rightUpper,ref rightForearm,screen.playSide);
   Aim(HumanBodyBones.LeftUpperArm,HumanBodyBones.LeftLowerArm,leftUpper);
   Aim(HumanBodyBones.RightUpperArm,HumanBodyBones.RightLowerArm,rightUpper);
   Aim(HumanBodyBones.LeftLowerArm,HumanBodyBones.LeftHand,leftForearm);
   Aim(HumanBodyBones.RightLowerArm,HumanBodyBones.RightHand,rightForearm);
   if(drag){
    // Keep the legs angled away from the torso rather than folding them directly below the waist.
    var legHang=Vector3.Slerp(Vector3.down,gravity,.62f);
    Aim(HumanBodyBones.LeftUpperLeg,HumanBodyBones.LeftLowerLeg,legHang+new Vector3(leftSide*(.17f+.28f*startle),0,dangle*.09f+shift*.13f));
    Aim(HumanBodyBones.RightUpperLeg,HumanBodyBones.RightLowerLeg,legHang+new Vector3(rightSide*(.17f+.24f*startle),0,-dangle*.09f-shift*.13f));
    Aim(HumanBodyBones.LeftLowerLeg,HumanBodyBones.LeftFoot,legHang+new Vector3(leftSide*.14f,.12f,0));
    Aim(HumanBodyBones.RightLowerLeg,HumanBodyBones.RightFoot,legHang+new Vector3(rightSide*.14f,.10f,0));
    Pose(HumanBodyBones.LeftFoot,10+dangle*4,0,0);
    Pose(HumanBodyBones.RightFoot,14-dangle*4,0,0);
   }else if(approaching){
    // Flex the recovery leg and let it straighten before transferring weight.
    float crouch=screen.knee*4.5f;
    Aim(HumanBodyBones.LeftUpperLeg,HumanBodyBones.LeftLowerLeg,new Vector3(leftSide*.06f,-1,stride*.48f+leftSwing*.89f+crouch),23);
    Aim(HumanBodyBones.RightUpperLeg,HumanBodyBones.RightLowerLeg,new Vector3(rightSide*.06f,-1,-stride*.48f+rightSwing*.89f+crouch),23);
    Aim(HumanBodyBones.LeftLowerLeg,HumanBodyBones.LeftFoot,new Vector3(0,-1,stride*.28f-leftSwing*1.09f-crouch),23);
    Aim(HumanBodyBones.RightLowerLeg,HumanBodyBones.RightFoot,new Vector3(0,-1,-stride*.28f-rightSwing*1.09f-crouch),23);
    Pose(HumanBodyBones.LeftFoot,-leftSwing*13,0,0);
    Pose(HumanBodyBones.RightFoot,-rightSwing*13,0,0);
   }else if(seat>.001f||seatTransfer>.001f||air>.001f||land>.001f){
    float liftKnees=Mathf.Clamp01(seat+seatTransfer*.53f);
    float bent=Mathf.Clamp01(land+brace*.38f);
    var thigh=new Vector3(0,-1,.22f+bent*.8f+screen.flickAir*.64f);
    var shin=new Vector3(0,-1,-.12f-bent*.78f-screen.flickAir*.32f);
    float lap=sit?seat:0;
    float together=lap*Mathf.Lerp(.27f,.33f,Fit.Weight);
    Aim(HumanBodyBones.LeftUpperLeg,HumanBodyBones.LeftLowerLeg,
     Vector3.Lerp(thigh,new Vector3(leftSide*(.16f-together)+lap*.10f,-.14f+.14f*screen.workSit,1),liftKnees));
    Aim(HumanBodyBones.RightUpperLeg,HumanBodyBones.RightLowerLeg,
     Vector3.Lerp(thigh,new Vector3(rightSide*(.17f-together)+lap*.10f,-.18f+.16f*screen.workSit,1),liftKnees));
    if(screen.workSit>.001f){
     Aim(HumanBodyBones.LeftLowerLeg,HumanBodyBones.LeftFoot,Vector3.Lerp(shin,new Vector3(leftSide*.27f,-.22f,1),screen.workSit));
     Aim(HumanBodyBones.RightLowerLeg,HumanBodyBones.RightFoot,Vector3.Lerp(shin,new Vector3(rightSide*.27f,-.22f,1),screen.workSit));
    }else if(screen.flickDown>.001f){
     Aim(HumanBodyBones.LeftLowerLeg,HumanBodyBones.LeftFoot,Vector3.Lerp(shin,new Vector3(leftSide*.08f,-.11f,1),screen.flickDown));
     Aim(HumanBodyBones.RightLowerLeg,HumanBodyBones.RightFoot,Vector3.Lerp(shin,new Vector3(rightSide*.23f,-.27f,1),screen.flickDown));
    }else{
     if(daily?.id==-31){
      // Aim from the bind pose. Applying a delta after smoothing would accumulate each frame.
      float test=PlayBeat.Sway(daily.phase)*daily.side*Mathf.Sign(model.right.x)*leftSide;
      swing+=test*1.92f;otherSwing-=test*1.92f;
     }
     Aim(HumanBodyBones.LeftLowerLeg,HumanBodyBones.LeftFoot,Vector3.Lerp(shin,new Vector3(0,-1,swing*.39f),seat));
     Aim(HumanBodyBones.RightLowerLeg,HumanBodyBones.RightFoot,Vector3.Lerp(shin,new Vector3(0,-1,otherSwing*.39f),seat));
    }
    Pose(HumanBodyBones.LeftFoot,ankle*11f+air*6f+screen.workSit*23,0,0);
    Pose(HumanBodyBones.RightFoot,-ankle*9f+air*6f+screen.workSit*23,0,0);
   }else{
    Pose(HumanBodyBones.LeftUpperLeg,hover?dangle*10-7:stride*(running?37:19)-19*focusTuck,0,0);
    Pose(HumanBodyBones.RightUpperLeg,hover?-dangle*10-7:-stride*(running?37:19)-19*focusTuck,0,0);
    Pose(HumanBodyBones.LeftLowerLeg,hover?11+dangle*8:leftSwing*(running?58:29)+25*focusTuck,0,0);
    Pose(HumanBodyBones.RightLowerLeg,hover?19-dangle*8:rightSwing*(running?58:29)+25*focusTuck,0,0);
    Pose(HumanBodyBones.LeftFoot,-leftSwing*8,0,0);
    Pose(HumanBodyBones.RightFoot,-rightSwing*8,0,0);
   }
   if(idle>0)SettleStance(idle);
   if(approaching&&screen.footPlant>0)PlantApproachFeet(screen);
   bool screenL=leftSide*model.right.x<0;
   if(sit&&!carrying)seatedArms.RestOnLegs(model,seat*.93f*(daily!=null&&daily.id!=29&&daily.id!=-21?1-daily.weight:1),true,
    (daily?.id==-21?1:1-Mathf.Max(armWave,shrug))*(1-handsOnHips.left)*(1-screen.braceLeft)*(1-(screenL?screen.mirrorLeft:screen.mirrorRight).z),(daily?.id==-21?1-daily.weight:1-shrug)*(1-handsOnHips.right)*(1-screen.braceRight)*(1-(screenL?screen.mirrorRight:screen.mirrorLeft).z));
   if(!drag&&!carrying)seatedArms.HandsOnHips(model,handsOnHips.left,handsOnHips.right);
   if(!ApplyHand(leftHandRig,screenL?screen.leftDigits:screen.rightDigits,screenL?mirrorPalmL:mirrorPalmR))AimSeatedPalm(HumanBodyBones.LeftHand,HumanBodyBones.LeftIndexProximal,HumanBodyBones.LeftLittleProximal,-1,shrug);
   if(!ApplyHand(rightHandRig,screenL?screen.rightDigits:screen.leftDigits,screenL?mirrorPalmR:mirrorPalmL))AimSeatedPalm(HumanBodyBones.RightHand,HumanBodyBones.RightIndexProximal,HumanBodyBones.RightLittleProximal,1,shrug);
   if(idle>0){EaseFingers(leftHandRig,standing);EaseFingers(rightHandRig,standing);}
   TurnCuff(leftHandRig,leftSide,Tucked.x);
   TurnCuff(rightHandRig,rightSide,Tucked.y);
   DailyFinish();
   if(screen.playSide!=0)PlayBoardPose(screen);
   PeekAtEdge(screen);
   if(screen.braceLeft>0)BraceScreen(true,screen.braceLeft,seat);
   if(screen.braceRight>0)BraceScreen(false,screen.braceRight,seat);
   if(daily?.id==21)Root.rotation=Quaternion.Euler(0,Mathf.LerpAngle(daily.initialYaw,-daily.side*83,Mathf.SmoothStep(0,1,Mathf.InverseLerp(.15f,.86f,daily.phase))),0);
   if(Tail!=null){
    float sway=Mathf.Sin(t*2.2f)*(sleep?5:14);
    float targetYaw=sway+standing.tail*idle+stride*24+waveWeight*Mathf.Sin(elapsed*7)*18;
    tailYaw=Mathf.SmoothDamp(tailYaw,targetYaw,ref tailVelocity,.13f);
    var target=Quaternion.Euler(-8+Mathf.Sin(t*2.2f-.9f)*5-land*14+air*13,tailYaw+seatTransfer*17,-tailYaw*.22f);
    // On a ledge keep the fin on one side of the boots. Steer in the body
    // frame so pelvis pitch and the ordinary standing wag cannot tip it underfoot.
    if(seat>0&&!drag){
     target=Quaternion.Slerp(target,Tail.SeatAim(model,t,swing),seat);
     liftTail.SupportSeat(seat);
    }
    if(focusTuck>0)target=Quaternion.Slerp(target,Tail.Aim((model.forward*-1+model.right*focusSide*.52f+Vector3.up*.25f).normalized),focusTuck*.82f);
    if(falling)liftTail.ContinueFall();
    if(drag){
     var head=animator.GetBoneTransform(HumanBodyBones.Head);
     var away=Vector3.ProjectOnPlane(hips.position-head.position,Vector3.up).normalized;
     // Keep a little lateral clearance from the hanging boots and let the
     // tip lag a hand reversal, without turning the whole fin edge-on.
     var outwards=Vector3.ProjectOnPlane(away,Vector3.forward);
     var down=Vector3.down*(.43f+.06f*dangle)+away*.52f+outwards*.64f+
      Vector3.back*.29f-Vector3.right*(dragSway*.16f);
     liftTail.CarryBend(liftWeight,dangle,dragSway);
     target=Quaternion.Slerp(target,liftTail.CarryDirection(down),liftWeight);
    }
    Tail.Pivot.localRotation=Quaternion.Slerp(Tail.Pivot.localRotation,target,1-Mathf.Exp(-dt*13));
   }
   float phase=t%4.3f;float blink=sleep?1:phase<.16f?Mathf.Sin(phase/.16f*Mathf.PI)*(1-CompanionExpressions.SpokenEyeWeight(screen.eyes)):0;
   expressionSmile=Mathf.Lerp(expressionSmile,Mathf.Lerp(carrying?.25f:.12f,.65f,waveWeight),1-Mathf.Exp(-dt*8));
   if(idle>0)blink=standing.blink;
   // Some VRMs use overrideBlink=block even at a tiny positive happy weight.
   bool eyelids=daily?.id is 24 or 28&&contact.blink>.01f;
   Expressions.ApplyIdle(expressionPlayback,Mathf.Max(blink,contact.blink),eyelids?0:Mathf.Clamp01(expressionSmile+contact.smile+standing.smile*idle),
    eyelids?0:sleep?.6f:seat*.22f,Mathf.Max(Mathf.Max(startle*.7f,catchBreath*.6f),air*.38f),contact.face,contact.weight,screen.eyes);
   if(leanIn>0&&!expressionPlayback.Mouth.Active)Expressions.CloseSpeech(screen.mouth);
   parcel.localScale=watchCard?new Vector3(.46f,.31f,.055f):new Vector3(.64f,.44f,.10f);
   parcel.localRotation=watchCard?Quaternion.Euler(-10,0,3):Quaternion.identity;
   parcel.gameObject.SetActive(carrying);
  }
 }
}




