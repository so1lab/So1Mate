using UnityEngine;

namespace Mori {
 // UniVRM writes the humanoid at 11000, then the visible mix and spring solve follow at 11006 / 11010.
 [DefaultExecutionOrder(11003)]
 internal sealed class MotionTailDriver : MonoBehaviour {
  enum Motion { Idle,Walk,Jog,Sneak,Backstep,Low,Talk,Wave,Shift,Reach,Sit,SitDown,Lie,Jump,Recoil,Work,Tap,Dance,ImportedDance,GroundRest,Auto }
  Motion motion;
  CompanionTail tail;
  Transform stage,hips,head,leftFoot,rightFoot,leftHand,rightHand;
  AnimationState playback;
  Transform leftThigh,rightThigh,leftKnee,rightKnee;
  float chair;
  internal float ChairSupport=>playback!=null?chair:0;
  Vector3 previousHip,previousForward,steeredDirection,restHipForward;
  float legLength,clampedLife,verticalSpeed,lateralSpeed,turnSpeed,yaw,pitch;

  internal void Bind(CompanionTail rig,Transform stageRoot,UniHumanoid.Humanoid skeleton) {
   tail=rig;stage=stageRoot;
   hips=skeleton.GetBoneTransform(HumanBodyBones.Hips);
   head=skeleton.GetBoneTransform(HumanBodyBones.Head);
   restHipForward=hips.InverseTransformDirection(transform.forward);
   leftFoot=skeleton.GetBoneTransform(HumanBodyBones.LeftFoot);rightFoot=skeleton.GetBoneTransform(HumanBodyBones.RightFoot);
   leftHand=skeleton.GetBoneTransform(HumanBodyBones.LeftHand);rightHand=skeleton.GetBoneTransform(HumanBodyBones.RightHand);
   leftThigh=skeleton.GetBoneTransform(HumanBodyBones.LeftUpperLeg);
   rightThigh=skeleton.GetBoneTransform(HumanBodyBones.RightUpperLeg);
   leftKnee=skeleton.GetBoneTransform(HumanBodyBones.LeftLowerLeg);
   rightKnee=skeleton.GetBoneTransform(HumanBodyBones.RightLowerLeg);
   legLength=Mathf.Max(.05f,transform.InverseTransformPoint(hips.position).y-
    transform.InverseTransformPoint((leftFoot.position+rightFoot.position)*.5f).y);
  }

  internal void Begin(string clip,AnimationState state,Quaternion previousTail,bool danceTail=false,bool restSequence=false) {
   motion=restSequence?Motion.GroundRest:danceTail?Motion.ImportedDance:clip switch {
    "Idle_Loop"=>Motion.Idle, "Walk_Loop"=>Motion.Walk, "VRMA_Focus_Jog"=>Motion.Jog, "Crouch_Idle_Loop"=>Motion.Low, "Idle_Talking_Loop"=>Motion.Talk,
    "KayKit_Waving"=>Motion.Wave, "KayKit_Jump_Full_Short"=>Motion.Jump, "KayKit_Idle_B"=>Motion.Shift, "KayKit_PickUp"=>Motion.Reach,
    "KayKit_Sneaking"=>Motion.Sneak, "KayKit_Walking_Backwards"=>Motion.Backstep, "KayKit_Sit_Floor_Down"=>Motion.SitDown,
    "KayKit_Hit_A"=>Motion.Recoil, "KayKit_Lie_Down"=>Motion.Lie, "KayKit_Sit_Floor_Idle"=>Motion.Sit,
    "KayKit_Work_A" or "KayKit_Work_B" or "KayKit_Work_C"=>Motion.Work, "KayKit_Interact"=>Motion.Tap, "Dance_Loop"=>Motion.Dance,
    _=>Motion.Auto
   };
   playback=state;
   Restart(previousTail);
  }

  internal void Restart(Quaternion previousTail) {
   previousHip=HipPosition();previousForward=Forward();
   verticalSpeed=lateralSpeed=turnSpeed=0;
   clampedLife=chair=0;
   var tailDirection=tail.Pivot.parent.TransformDirection(previousTail*tail.RestDirection);
   steeredDirection=transform.InverseTransformDirection(tailDirection).normalized;
   var neutral=NeutralDirection();
   yaw=Vector3.SignedAngle(Vector3.ProjectOnPlane(neutral,Vector3.up),Vector3.ProjectOnPlane(tailDirection,Vector3.up),Vector3.up);
   pitch=(Mathf.Asin(Mathf.Clamp(tailDirection.y,-1,1))-Mathf.Asin(Mathf.Clamp(neutral.y,-1,1)))*Mathf.Rad2Deg;
   yaw=Mathf.Clamp(yaw,-35,35);pitch=Mathf.Clamp(pitch,-25,32);
   tail.Pivot.localRotation=previousTail;
  }

  internal void Stop()=>playback=null;

  Vector3 HipPosition()=>transform.InverseTransformPoint(hips.position)/legLength;
  Vector3 NeutralDirection()=>tail.Pivot.parent.TransformDirection(tail.RestDirection).normalized;
  Vector3 Forward() {
   if(motion!=Motion.ImportedDance)return transform.forward;
   var projected=Vector3.ProjectOnPlane(hips.TransformDirection(restHipForward),Vector3.up);
   return projected.sqrMagnitude>.05f?projected.normalized:transform.forward;
  }

  void LateUpdate() {
   if(playback==null)return;
   float dt=Mathf.Max(.001f,Time.deltaTime);
   float time=playback.normalizedTime;
   float phase=playback.wrapMode==WrapMode.Loop?Mathf.Repeat(time,1):Mathf.Clamp01(time);
   clampedLife+=dt;
   // Keep the tail attached. On a deep sit the retargeted pelvis can carry
   // the pivot below the stage, which no rotation of the tail can correct.
   float anchorLift=stage.position.y+.035f*tail.WorldReach-tail.Pivot.position.y;
   if(anchorLift>0&&HipPosition().y<.32f&&tail.Pivot.IsChildOf(hips))
    hips.position+=Vector3.up*Mathf.Min(anchorLift,tail.WorldReach*.12f);
   var currentHip=HipPosition();
   var forward=Forward();
   float filter=1-Mathf.Exp(-dt*10);
   // The first sampled dance pose may start with an offset hip. Treat it as a position, not a kick.
   if(clampedLife<=dt){previousHip=currentHip;previousForward=forward;}
   var hipVelocity=(currentHip-previousHip)/dt;
   verticalSpeed=Mathf.Lerp(verticalSpeed,Mathf.Clamp(hipVelocity.y,-4,4),filter);
   lateralSpeed=Mathf.Lerp(lateralSpeed,Mathf.Clamp(hipVelocity.x,-4,4),filter);
   turnSpeed=Mathf.Lerp(turnSpeed,Mathf.Clamp(Vector3.SignedAngle(previousForward,forward,Vector3.up)/dt,-200,200),filter);
   previousHip=currentHip;previousForward=forward;

   float feet=Segment(rightFoot,leftFoot).z;
   float hands=Segment(rightHand,leftHand).y;
   float stride=Mathf.Clamp(feet*2.1f,-1,1);
   float gesture=Mathf.Clamp(hands*1.35f,-1,1);
   float beat=Mathf.Sin(phase*Mathf.PI*2-.7f);
   float breathing=Mathf.Sin(clampedLife*2.5f);
   var drive=motion switch {
    Motion.Idle=>new Vector2(breathing*9,-3+breathing*3),
    Motion.Walk=>new Vector2(-stride*25+beat*8,3+Mathf.Abs(stride)*5),
    Motion.Jog=>new Vector2(-stride*16+beat*6,8+Mathf.Abs(stride)*8+verticalSpeed*3),
    Motion.Sneak=>new Vector2(-stride*20+beat*5,-8+beat*4),
    Motion.Backstep=>new Vector2(-stride*22-beat*9,7+beat*4),
    Motion.Low=>new Vector2(9+beat*7,-10+breathing*3),
    Motion.Talk=>new Vector2(beat*12-gesture*10,3+beat*5),
    Motion.Wave=>new Vector2(8+beat*18-gesture*9,6+Mathf.Abs(beat)*7),
    Motion.Shift=>new Vector2(-currentHip.x*29+beat*11,-2+beat*4),
    Motion.Reach=>new Vector2(6+beat*13,8+WaveEnvelope(phase)*14),
    Motion.SitDown=>new Vector2(22*Mathf.SmoothStep(0,1,phase)+beat*7,-5+breathing*4),
    Motion.Sit=>new Vector2(17+breathing*8,-5+beat*3),
    Motion.Lie=>new Vector2(29*Mathf.SmoothStep(0,1,phase*1.8f)+breathing*4,-11+breathing*4),
    Motion.Jump=>new Vector2(beat*10,5+verticalSpeed*9+beat*11),
    Motion.Recoil=>new Vector2(-21*WaveEnvelope(phase)+beat*11,20*WaveEnvelope(phase)-4),
    Motion.Work=>new Vector2(-gesture*16+beat*10,-4+beat*4),
    Motion.Tap=>new Vector2(-gesture*11+beat*12,4+WaveEnvelope(phase)*10),
    Motion.Dance=>new Vector2(beat*23-stride*11-gesture*8,10+Mathf.Sin(phase*Mathf.PI*4)*9),
    Motion.GroundRest=>new Vector2(breathing*4,-4+breathing*2),
    Motion.ImportedDance=>new Vector2(-lateralSpeed*8-stride*18-gesture*6,-12+verticalSpeed*5+Mathf.Abs(stride)*4),
    _=>new Vector2(-stride*17-gesture*9+breathing*7,verticalSpeed*6+beat*7)
   };
   yaw=Mathf.Lerp(yaw,Mathf.Clamp(drive.x-turnSpeed*.095f,-36,36),filter);
   pitch=Mathf.Lerp(pitch,Mathf.Clamp(drive.y,-24,32),filter);
   Apply(yaw,pitch,filter,forward);
  }

  Vector3 Segment(Transform right,Transform left)=>right!=null&&left!=null?
   transform.InverseTransformVector(right.position-left.position)/legLength:Vector3.zero;
  static float WaveEnvelope(float phase)=>Mathf.Sin(Mathf.PI*Mathf.Clamp01(phase));

  // Imported clips may not carry a posture tag. Both thighs must extend
  // forward with hanging shins, excluding strides and feet tucked up in a jump.
  float ChairWeight(){
   if(head==null||motion==Motion.GroundRest||motion==Motion.ImportedDance||motion==Motion.Jump)return 0;
   float Leg(Transform thigh,Transform knee,Transform foot){
    var forward=Vector3.Dot((knee.position-thigh.position).normalized,transform.forward);
    var drop=(knee.position-foot.position).normalized.y;
    return Mathf.Min(Mathf.InverseLerp(.52f,.88f,forward),Mathf.InverseLerp(.28f,.71f,drop));
   }
   float upright=Mathf.InverseLerp(.4f,.78f,(head.position-hips.position).normalized.y);
   return upright*Mathf.Min(Leg(leftThigh,leftKnee,leftFoot),Leg(rightThigh,rightKnee,rightFoot));
  }

  void Apply(float yawDegrees,float riseDegrees,float blend,Vector3 forward) {
   Vector3 neutral=NeutralDirection();
   Vector3 horizontal=Vector3.ProjectOnPlane(neutral,Vector3.up);
   var back=Vector3.ProjectOnPlane(-forward,Vector3.up).normalized;
   float alignment=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.05f,.62f,Vector3.Dot(horizontal,back)));
   horizontal=Vector3.Slerp(back,horizontal.normalized,alignment);
   float low=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.59f,.32f,HipPosition().y));
   if((motion==Motion.GroundRest||low>0)&&head!=null){
    var body=head.position-hips.position;
    float horizontalBody=Vector3.ProjectOnPlane(body,Vector3.up).magnitude/Mathf.Max(.001f,body.magnitude);
    float restWeight=Mathf.SmoothStep(0,1,Mathf.Max(Mathf.InverseLerp(.82f,.47f,HipPosition().y),Mathf.InverseLerp(.44f,.78f,horizontalBody)));
    if(motion!=Motion.GroundRest)restWeight=low;
    var outside=Vector3.ProjectOnPlane(transform.right*.85f+back*.7f,Vector3.up).normalized;
    horizontal=Vector3.Slerp(horizontal,outside,restWeight);
   }
   horizontal=(Quaternion.AngleAxis(yawDegrees,Vector3.up)*horizontal).normalized;
   float elevation=Mathf.Asin(Mathf.Clamp(neutral.y,-1,1))*Mathf.Rad2Deg;
   elevation=Mathf.Clamp(elevation+riseDegrees,-38,motion==Motion.ImportedDance?13:28);
   elevation=Mathf.Lerp(elevation,0,low);
   // A low pelvis can leave less room than the length of the tail. Tilt its resting arc off the floor before springs run.
   float room=tail.Pivot.position.y-stage.position.y-.035f*transform.lossyScale.y;
   float minimum=Mathf.Asin(Mathf.Clamp(-room/Mathf.Max(.001f,tail.WorldReach),-1,.35f))*Mathf.Rad2Deg;
   elevation=Mathf.Max(elevation,minimum);
   float radians=elevation*Mathf.Deg2Rad;
   var direction=horizontal*Mathf.Cos(radians)+Vector3.up*Mathf.Sin(radians);
   steeredDirection=Vector3.Slerp(steeredDirection,transform.InverseTransformDirection(direction),blend);
   chair=Mathf.Lerp(chair,ChairWeight()*(1-low),blend);
   var aim=tail.AimForMotion(transform.TransformDirection(steeredDirection));
   if(chair>.001f)aim=Quaternion.Slerp(aim,tail.SeatAim(transform,clampedLife,0),chair);
   tail.Pivot.localRotation=aim;
  }
 }
}
