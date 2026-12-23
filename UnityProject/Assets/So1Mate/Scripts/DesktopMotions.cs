using System;
using System.IO;
using UniGLTF;
using UniVRM10;
using UnityEngine;

namespace Mori {
 public sealed class DesktopMotions {
  public static readonly string[] Labels={"待机","普通走","蹲一会","比划","挥手","小跳","换重心","弯腰捡","悄悄走","后退步","坐地上","受惊",
   "躺一下","坐着看","双手忙","摆弄","做记录","轻点","跳支舞"};
  static readonly string[] Files={"Idle_Loop","Walk_Loop","Crouch_Idle_Loop","Idle_Talking_Loop","KayKit_Waving","KayKit_Jump_Full_Short","KayKit_Idle_B","KayKit_PickUp","KayKit_Sneaking","KayKit_Walking_Backwards","KayKit_Sit_Floor_Down","KayKit_Hit_A",
   "KayKit_Lie_Down","KayKit_Sit_Floor_Idle","KayKit_Work_A","KayKit_Work_B","KayKit_Work_C","KayKit_Interact","Dance_Loop"};
  public static string BuiltInId(int index)=>Files[index];
  public static int BuiltInIndex(string id)=>Array.IndexOf(Files,id);
  readonly Transform root, normal;
  readonly string modelPath;
  AvatarFinish restingFinish,movingFinish;
  bool enhanced,subsample;
  internal void SetFinish(DisplayProfile settings){
   if(modelPath!=null)return;
   enhanced=settings!=null&&settings.enhancedAvatar;
   subsample=enhanced&&settings.msaa>0&&AvatarFinish.SupportsSampleShading;
   if(enhanced&&restingFinish==null)restingFinish=new AvatarFinish(normal);
   restingFinish?.Apply(enhanced,subsample);
   if(enhanced&&movingFinish==null&&avatar!=null)movingFinish=new AvatarFinish(avatar.transform);
   movingFinish?.Apply(enhanced,subsample);
  }
  readonly ExpressionPlayback expressionPlayback;
  readonly MotionTransition transition;
  readonly MotionTransition.Rig normalRig;
  MotionTransition.Rig motionRig;
  const float EnterSeconds=.22f, ExitSeconds=.25f;
  Vrm10Instance avatar;
  Vrm10Runtime runtime;
  CompanionExpressions expressions;
  GameObject source;
  Transform facing;
  MotionAuditSampler auditSampler;
  DesktopHem hem;
  DesktopKinetics kinetics;
  internal void ListenOnSide()=>kinetics?.ListenOnSide();
  internal bool RestingOnSide=>kinetics!=null&&kinetics.OnSide;
  internal void RestOnElbows(bool playful)=>kinetics?.RestOnElbows(playful);
  internal void Drift()=>kinetics?.Drift();
  internal bool Musing=>kinetics!=null&&kinetics.Musing;
  internal bool Paddling=>kinetics!=null&&kinetics.Paddling;
  FittedMotion fitted;
  readonly BodyFit fit;
  MotionTailDriver tailDriver;
  SeatedPosture seatedPosture;
  TailFloorClearance tailFloor;

  float endsAt,nextPreviewLoop,previewCycleSeconds,previewBlendSeconds;
  System.Func<bool> finishPreviewWhenCurrent;
  float finishPreviewAt=float.PositiveInfinity;
  int generation;
  Action<string> finished;
  bool automatic,loopingPreview;
  internal AnimationState Playback {get;private set;}
  // Keep the authored seated idle alive, then use the clip's own exit transition.
  float seatSpeed,seatTime;
  internal bool InSeatLoop {get;private set;}
  internal void PauseSeat(){
   if(!InSeatLoop||Playback==null)return;
   seatTime+=Time.deltaTime;
   endsAt=Time.time+Playback.length;
   seatedPosture.Attend(false,null);
  }
  internal void KeepSeat(bool on,string reaction=null){
   if(seatedPosture==null||Playback==null)return;
   if(!on){
    if(InSeatLoop){
     Playback.speed=seatSpeed;
     endsAt=Time.time+Playback.length*(1-Playback.normalizedTime)/Mathf.Max(.01f,Playback.speed);
    }
    InSeatLoop=false;
    seatedPosture.Attend(false,null);
    return;
   }
   if(Playback.normalizedTime>=.34f&&Playback.normalizedTime<.70f){
    if(!InSeatLoop){
     seatSpeed=Playback.speed;seatTime=Time.time;Playback.speed=0;InSeatLoop=true;
    }
    // Sample a continuous part of the idle without cutting across two unrelated frames.
    Playback.normalizedTime=.34f+.135f*(1-Mathf.Cos((Time.time-seatTime)*1.05f));
    endsAt=Time.time+Playback.length;
   }
   seatedPosture.Attend(true,reaction);
  }
  internal void ResumeRest(float progress){
   if(progress<=0||Playback==null)return;
   Playback.normalizedTime=progress;
   endsAt-=Playback.length*progress/Mathf.Max(.01f,Playback.speed);
  }
  public bool Busy {get;private set;}
  public bool ManualBusy=>Busy&&!automatic;
  internal bool IsTrot=>Walking&&kinetics.AuthoredRun;
  public bool Walking=>automatic&&Playback!=null;
  internal bool LoopingPreview=>Busy&&loopingPreview;

  internal DesktopMotions(Transform root,Transform normal,CompanionTail tail,ExpressionPlayback expressionPlayback,BodyFit fit,string modelPath=null){
   this.fit=fit;
   this.root=root;
   this.normal=normal;
   this.modelPath=modelPath;
   this.expressionPlayback=expressionPlayback;
   normalRig=new MotionTransition.Rig(normal.GetComponent<Vrm10Instance>().Humanoid,tail);
   transition=root.gameObject.AddComponent<MotionTransition>();
  }

  bool MotionVisible=>facing!=null&&facing.gameObject.activeSelf;
  public bool Blending=>transition.Active;
  internal bool RetargetingActive=>MotionVisible&&runtime?.ControlRig!=null&&runtime.VrmAnimation!=null;
  internal CompanionExpressions MotionFace=>MotionVisible?expressions:null;
  internal Vector3? MotionHeadAim=>MotionVisible?transition.MotionHeadAim:null;
  internal UniHumanoid.Humanoid VisibleHumanoid=>MotionVisible?avatar.Humanoid:normal.GetComponent<Vrm10Instance>().Humanoid;
  internal CompanionTail VisibleTail=>MotionVisible?motionRig.Tail:normalRig.Tail;
  MotionTransition.Pose visibleGait;
  bool savedGait;
  public void PrepareFrame(){
   // Capture the corrected skeleton before Restore removes IK for the next sample.
   savedGait=MotionVisible&&(transition.Framed||kinetics.enabled&&(kinetics.AuthoredGait||Walking));
   if(savedGait){
    visibleGait??=new MotionTransition.Pose(motionRig);
    visibleGait.Read(motionRig);
   }
   transition.RestoreTargetPose();kinetics?.Restore();fitted?.Restore();seatedPosture?.RestoreHead();}

  // Only construct the hidden animation rig. Never start a clip or claim a channel.
  internal async void PrepareDialogueRig(){
   if(Busy||avatar!=null||root==null)return;
   try{await EnsureRig(generation);}
   catch(Exception ex){Debug.LogWarning("Rig preparation deferred: "+ex.GetType().Name);}
  }
  async System.Threading.Tasks.Task EnsureRig(int request){
    if(avatar==null){
     var loaded=modelPath==null?CompanionRig.InstantiateBuiltIn().GetComponent<Vrm10Instance>():
      await Vrm10.LoadPathAsync(modelPath,canLoadVrm0X:true,awaitCaller:new ImmediateCaller());
     if(loaded==null)throw new InvalidOperationException("Missing VRM animation rig");
     if(request!=generation||root==null||avatar!=null){UnityEngine.Object.Destroy(loaded.gameObject);return;}
     if(modelPath==null)loaded.EnablePrefabControlRig();
     CompanionRig.ApplyDesktopMaterials(loaded.transform);
     if(enhanced){
      movingFinish=new AvatarFinish(loaded.transform);
      movingFinish.Apply(true,subsample);
     }
     auditSampler=loaded.gameObject.AddComponent<MotionAuditSampler>();


     var tail=CompanionTail.Bind(loaded);
     motionRig=new MotionTransition.Rig(loaded.Humanoid,tail);
     transition.BindMotionHead(motionRig,loaded.transform);
     seatedPosture=loaded.gameObject.AddComponent<SeatedPosture>();
     seatedPosture.Bind(loaded.Humanoid,loaded.transform,fit);
     if(modelPath!=null){
      fitted=loaded.gameObject.AddComponent<FittedMotion>();
      fitted.Bind(loaded.Humanoid,fit);
     }
     runtime=loaded.Runtime;
     if(runtime.ControlRig==null)throw new InvalidOperationException("VRMA playback requires a control rig");
     expressions=new CompanionExpressions(loaded,builtIn:modelPath==null);
     facing=CompanionRig.CreateFacingPivot(loaded.transform,null);
     SetFacing(facingDegrees);
     facing.SetParent(root,false);
     foreach(var part in facing.GetComponentsInChildren<Transform>(true))part.gameObject.layer=root.gameObject.layer;
     loaded.transform.localPosition=normal.localPosition;
     loaded.transform.localScale=normal.localScale;
     kinetics=loaded.gameObject.AddComponent<DesktopKinetics>();
     kinetics.Bind(root,motionRig,fit);
     loaded.gameObject.AddComponent<HairHandoff>().Bind(loaded.Humanoid.GetBoneTransform(HumanBodyBones.Head));
     hem=loaded.gameObject.AddComponent<DesktopHem>();hem.Bind();
     if(tail!=null){
      // UniVRM caches the pivot parent and world segment lengths. The desktop scale and hierarchy must be final.
      runtime.SpringBone.ReconstructSpringBone();
      tailDriver=loaded.gameObject.AddComponent<MotionTailDriver>();
      tailDriver.Bind(tail,root,loaded.Humanoid);
      tailFloor=loaded.gameObject.AddComponent<TailFloorClearance>();
      tailFloor.Bind(tail,root);
      tailFloor.enabled=false;
     }
     facing.gameObject.SetActive(false);
     avatar=loaded;
    }
  }

  public async void Play(int index,Action<string> notice,string auditDirectory=null,bool automaticWalk=false,
      string customPath=null,float speed=1,int repetitionsOverride=0,bool danceTail=false,bool loopPreview=false,Action<string> onFinish=null,bool restSequence=false,bool softSeat=false,Action onStarted=null,string label=null,string intent=null,string packKey=null,bool dialogue=false){
   var previous=finished;finished=onFinish;previous?.Invoke("interrupted");
   int request=++generation;
   Playback=null;
   finishPreviewWhenCurrent=null;
   Busy=true;
   automatic=automaticWalk;
   loopingPreview=loopPreview;
   endsAt=nextPreviewLoop=float.PositiveInfinity;
   try{
    string clipId=index>=0?Files[index]:Path.GetFileNameWithoutExtension(customPath);
    string clipPath=customPath??Path.Combine(Application.streamingAssetsPath,"So1MateMotions","VRMA_"+clipId+".vrma");
    if(avatar==null)await EnsureRig(request);
    if(request!=generation||avatar==null)return;
    using var data=new AutoGltfFileParser(clipPath).Parse();
    using var importer=new VrmAnimationImporter(data);
    var instance=await importer.LoadAsync(new ImmediateCaller());
    if(request!=generation){UnityEngine.Object.Destroy(instance.gameObject);return;}
    var lastVisible=savedGait?visibleGait:new MotionTransition.Pose(MotionVisible?motionRig:normalRig);
    ClearClip();
    if(auditDirectory!=null)
     auditSampler.Audit=new MotionPoseAudit(avatar.Humanoid,Path.Combine(auditDirectory,clipId+".csv"));
    source=instance.gameObject;
    var animation=source.GetComponent<Animation>();
    var motion=source.GetComponent<Vrm10AnimationInstance>();
    motion.BoxMan.enabled=false;
    runtime.VrmAnimation=expressions.WithPlayback(motion,expressionPlayback);

    auditSampler.Started=Time.time;
    // The hidden rig may have moved a whole screen since its previous simulation.
    bool entering=!facing.gameObject.activeSelf;
    normal.gameObject.SetActive(false);
    facing.gameObject.SetActive(true);
    if(entering)runtime.SpringBone.RestoreInitialTransform();
    // Authored loops can wrap directly. Other previews hold their last pose, then blend into the next cycle.
    bool authoredLoop=index>=0&&clipId.EndsWith("_Loop",StringComparison.Ordinal);
    bool holdAndBlend=loopPreview&&!authoredLoop;
    animation.wrapMode=automaticWalk||loopPreview&&authoredLoop?WrapMode.Loop:WrapMode.ClampForever;
    if(!animation.Play())throw new InvalidOperationException("Unable to start action clip");
    // Hold resting poses briefly before blending back to standing.
    float hold=clipId switch {"KayKit_Sit_Floor_Down"=>1.25f,"KayKit_Lie_Down"=>1.2f,_=>0};
    int repetitions=repetitionsOverride>0?repetitionsOverride:index==1?3:clipId=="Dance_Loop"?6:1;
    speed=Mathf.Clamp(speed,.4f,2);
    endsAt=automaticWalk||loopPreview?float.PositiveInfinity:Time.time+animation.clip.length*repetitions/speed+hold;
    var state=animation[animation.clip.name];
    state.speed=speed;
    state.wrapMode=automaticWalk||loopPreview&&authoredLoop||!loopPreview&&repetitions>1?WrapMode.Loop:WrapMode.ClampForever;
    Playback=state;
    kinetics.Begin(index,packKey??clipId,state,automaticWalk);
    hem.Guard=kinetics.AuthoredGait||automaticWalk||index==1||clipId=="VRMA_Focus_Jog"||restSequence||softSeat;
    fitted?.Begin(index,label,intent,automaticWalk,restSequence||softSeat||danceTail||index==18,state);
    if(softSeat)seatedPosture.Play(state);
    if(holdAndBlend){
     previewCycleSeconds=animation.clip.length/speed+hold;
     previewBlendSeconds=Mathf.Min(hold>0?.32f:EnterSeconds,previewCycleSeconds*.45f);
     nextPreviewLoop=Time.time+previewCycleSeconds;
    }
    tailDriver?.Begin(automaticWalk&&kinetics.AuthoredGait?(kinetics.AuthoredRun?"VRMA_Focus_Jog":"Walk_Loop"):clipId,state,lastVisible.HasTail?lastVisible.TailRotation:Quaternion.identity,danceTail,restSequence);
    if(tailFloor!=null){tailFloor.RestSequence=restSequence;tailFloor.enabled=true;}
    transition.Begin(lastVisible,motionRig,EnterSeconds,
     dialogue&&!automaticWalk&&!loopPreview&&!restSequence&&!softSeat&&!danceTail&&index!=18);
    if(automaticWalk)Debug.Log("Autonomous locomotion: "+clipId);
    Debug.Log("Desktop motion: "+clipId);
    onStarted?.Invoke();
   }catch(Exception error){
    if(request==generation){Stop("动作加载失败");notice("动作加载失败。");}
    Debug.LogException(error);
   }
  }

  internal float TravelFacing=>facingDegrees;
  public void SetFacing(float degrees) {
   facingDegrees=degrees;
   if(facing!=null)facing.localRotation=Quaternion.Euler(0,180+degrees,0);
  }
  internal void RefreshTailScale() {
   if(motionRig?.Tail!=null)runtime.SpringBone.ReconstructSpringBone();
  }
  float facingDegrees;

  public void UpdateWalkSpeed(float speed,float referenceSpeed=54){
   if(Walking&&!kinetics.Advance(speed))Playback.speed=Mathf.Clamp(speed/(referenceSpeed*fit.Stride),0,1.5f);
  }

  public void StopAutomatic(){if(automatic)Stop();}
  internal void FinishPreviewAfterCycle(System.Func<bool> stillRequested){
   if(!LoopingPreview||Playback==null||finishPreviewWhenCurrent!=null)return;
   finishPreviewWhenCurrent=stillRequested;
   finishPreviewAt=float.IsPositiveInfinity(nextPreviewLoop)?
    Time.time+(Playback.length-Mathf.Repeat(Playback.time,Playback.length))/Mathf.Max(.01f,Playback.speed):
    nextPreviewLoop;
  }
  public void Tick(){
   if(finishPreviewWhenCurrent!=null){
    if(!finishPreviewWhenCurrent())finishPreviewWhenCurrent=null;
    else if(Time.time>=finishPreviewAt){Stop("completed");return;}
   }
   if(Busy&&Time.time>=endsAt)Stop("completed");
   if(!LoopingPreview||Playback==null||Time.time<nextPreviewLoop)return;
   var lastVisible=new MotionTransition.Pose(motionRig);
   Playback.time=0;
   nextPreviewLoop=Time.time+previewCycleSeconds;
   tailDriver?.Restart(lastVisible.TailRotation);
   transition.Begin(lastVisible,motionRig,previewBlendSeconds);
  }
  public void Stop(string reason=null){
   if(LoopingPreview&&!string.IsNullOrEmpty(reason))Debug.Log("Loop preview stopped: "+reason);
   var callback=finished;finished=null;
   generation++;
   finishPreviewWhenCurrent=null;
   Busy=false;
   automatic=false;
   loopingPreview=false;
   InSeatLoop=false;
   Playback=null;nextPreviewLoop=float.PositiveInfinity;
   var lastVisible=savedGait?visibleGait:MotionVisible?new MotionTransition.Pose(motionRig):null;
   ClearClip();
   if(facing!=null)facing.gameObject.SetActive(false);
   normal.gameObject.SetActive(true);
   if(lastVisible!=null)transition.Begin(lastVisible,normalRig,ExitSeconds);
   callback?.Invoke(reason=="completed"?"completed":reason=="动作加载失败"?"failed":"interrupted");
  }

  void ClearClip(){
   // Transition retains this pose until the mix ends. Never reuse it in-place.
   if(savedGait)visibleGait=null;
   savedGait=false;
   transition.ReleaseFraming();
   if(runtime!=null)runtime.VrmAnimation=null;
   kinetics?.End();
   if(hem!=null)hem.Guard=false;
   fitted?.Stop();
   tailDriver?.Stop();
   seatedPosture?.Stop();
   if(tailFloor!=null)tailFloor.enabled=false;
   if(auditSampler!=null){auditSampler.Audit?.Close();auditSampler.Audit=null;}
   if(source!=null)UnityEngine.Object.Destroy(source);
   source=null;
  }
 }
}
