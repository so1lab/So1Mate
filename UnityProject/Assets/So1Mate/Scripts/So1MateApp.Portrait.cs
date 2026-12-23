using System;
using System.Linq;
using UniGLTF;
using UniVRM10;
using UnityEngine;

namespace Mori {
 public sealed partial class So1MateApp {
  const int PortraitLayer=30;
  const int PortraitWidth=216,PortraitHeight=222;
  static readonly Vector3 PortraitOrigin=new Vector3(0,0,48);
  static readonly Color32 PortraitBackground=new Color32(232,246,235,255);
  readonly ExpressionPlayback portraitExpression=new ExpressionPlayback();
  PetBody portraitBody;
  DesktopMotions portraitMotions;
  string portraitTrial,portraitTrialRevision,portraitTrialError;
  bool portraitTrialPlayed;
  Camera portraitCamera;
  Light portraitStageLight;
  RenderTexture portraitTarget;
  Texture2D portraitImage;
  string portraitId,portraitLoadingId,portraitFailedId,portraitRequestedId;
  float portraitUseUntil,portraitReadyAt,portraitRetryAt;

  static void FrameFace(PetBody body,out Vector3 center,out float size){
   var rig=body.Model.GetComponent<Animator>();
   var left=rig.GetBoneTransform(HumanBodyBones.LeftEye);
   var right=rig.GetBoneTransform(HumanBodyBones.RightEye);
   float scale=body.Root.localScale.x;
   center=body.HeadWorld+Vector3.up*(.18f*scale);
   size=.53f*scale;
   if(left==null||right==null)return;
   center=(left.position+right.position)*.5f-Vector3.up*(.03f*scale);
   size=Mathf.Clamp(Vector3.Distance(left.position,right.position)*2.1f,.28f*scale,.74f*scale);
  }

  AvatarPreviewFrame PreviewAvatar(ControlRequest request){
   if(memory.Avatar(request.id)==null)return new AvatarPreviewFrame{notice="这个模型已不可用。"};
   portraitRequestedId=request.id;
   portraitUseUntil=Time.unscaledTime+4;
   if(portraitId!=request.id||portraitBody==null){
    if(portraitFailedId==request.id&&Time.unscaledTime<portraitRetryAt)
     return new AvatarPreviewFrame{notice="预览暂时无法加载，正在重试。"};
    if(portraitLoadingId==null)LoadPortrait(request.id);
    return new AvatarPreviewFrame{notice="正在加载 3D 预览…"};
   }
   if(!portraitBody.Root.gameObject.activeSelf){
    portraitBody.Root.gameObject.SetActive(true);
    portraitReadyAt=Time.unscaledTime+.22f;
   }
   if(Time.unscaledTime<portraitReadyAt)return new AvatarPreviewFrame{notice="正在准备 3D 预览…"};

   portraitBody.Root.localScale=Vector3.one*Bound(request.value,.33f,.78f);
   portraitBody.SetFacing(Bound(request.third,-45,45));
   portraitStageLight.intensity=DisplayLight(request.second);
   var face=portraitBody.Expressions.Find(request.expression);
   if(face==null)portraitExpression.Clear();
   else portraitExpression.Show(face.id,request.expressionWeight>0?Bound(request.expressionWeight,.01f,1):.95f,1,false);
   UpdatePortraitTrial(request);
   AnimatePortrait();
   portraitBody.Model.GetComponent<Vrm10Instance>().Runtime.Process();
   if(request.faceAnalysis){
    FrameFace(portraitBody,out var center,out var size);
    portraitCamera.transform.position=new Vector3(center.x,center.y,PortraitOrigin.z-6);
    portraitCamera.orthographicSize=size;
   }else if(request.closeUp){
    float scale=portraitBody.Root.localScale.x;
    Vector3 head=portraitBody.HeadWorld;
    portraitCamera.transform.position=new Vector3(head.x,head.y+.22f*scale,PortraitOrigin.z-6);
    portraitCamera.orthographicSize=.66f*scale;
   }else{
    portraitCamera.transform.position=PortraitOrigin+new Vector3(0,1.16f,-6);
    portraitCamera.orthographicSize=1.21f;
   }
   var previous=RenderTexture.active;
   try {
    portraitCamera.Render();
    RenderTexture.active=portraitTarget;
    portraitImage.ReadPixels(new Rect(0,0,PortraitWidth,PortraitHeight),0,0,false);
    var report=request.faceAnalysis?FaceStatus(request.id):null;
    return new AvatarPreviewFrame{bodyFit=portraitBody.Fit.View(),analysis=report,image=Convert.ToBase64String(portraitImage.EncodeToJPG(90)),
     humanoid=true,tail=portraitBody.Tail!=null,trial=portraitTrialPlayed&&request.extra==portraitTrial?portraitTrial:null,notice=portraitTrialError,
     approvedActions=request.enabled?memory.Value.actions.Where(item=>MotionApproved(memory.Avatar(request.id),item.id)).Select(item=>item.id).ToArray():null,
     expressions=request.flag||report!=null&&report.revision!=request.faceRevision?portraitBody.Expressions.Profiles:null};
   } finally {RenderTexture.active=previous;}
  }

  async void LoadPortrait(string avatarId){
   portraitLoadingId=avatarId;
   DisposePortraitBody();
   Vrm10Instance loaded=null;
   try {
    if(avatarId!="builtin"){
     loaded=await Vrm10.LoadPathAsync(memory.AssetPath(avatarId,".vrm"),canLoadVrm0X:true,awaitCaller:new RuntimeOnlyAwaitCaller());
     if(loaded==null)throw new InvalidOperationException("预览 VRM 无法读取。");
     if(this==null||portraitRequestedId!=avatarId||Time.unscaledTime>portraitUseUntil){Destroy(loaded.gameObject);return;}
    }
    portraitBody=new PetBody(portraitExpression,loaded?.gameObject);
    portraitId=avatarId;
    portraitBody.Fit.Original=memory.Avatar(avatarId)?.originalMotion==true;
    memory.LoadSkills(avatarId,portraitBody.Expressions);
    PrepareFaces(avatarId,portraitBody.Expressions.Profiles);
    portraitBody.Root.position=PortraitOrigin;
    foreach(var part in portraitBody.Root.GetComponentsInChildren<Transform>(true))part.gameObject.layer=PortraitLayer;
    foreach(var hit in portraitBody.Root.GetComponentsInChildren<Collider>(true))hit.enabled=false;
    foreach(var renderer in portraitBody.Root.GetComponentsInChildren<SkinnedMeshRenderer>(true))renderer.updateWhenOffscreen=true;
    portraitBody.Model.GetComponent<Vrm10Instance>().UpdateType=Vrm10Instance.UpdateTypes.None;
    portraitBody.Root.localScale=Vector3.one*Bound(memory.Avatar(avatarId).size,.33f,.78f);
    portraitMotions=new DesktopMotions(portraitBody.Root,portraitBody.Model,portraitBody.Tail,portraitExpression,portraitBody.Fit,avatarId=="builtin"?null:memory.AssetPath(avatarId,".vrm"));
    portraitMotions.SetFinish(Settings.display);
    CreatePortraitStage();
    portraitReadyAt=Time.unscaledTime+.22f;
   } catch(Exception error) {
    if(portraitBody!=null)DisposePortraitBody();
    else if(loaded!=null)Destroy(loaded.gameObject);
    portraitFailedId=avatarId;portraitRetryAt=Time.unscaledTime+8;
    Debug.LogWarning("3D portrait: "+error.GetType().Name);
   } finally {portraitLoadingId=null;}
  }

  void CreatePortraitStage(){
   if(portraitCamera!=null)return;
   int mask=1<<PortraitLayer;
   camera3d.cullingMask&=~mask;portraitLight.cullingMask&=~mask;
   portraitTarget=new RenderTexture(PortraitWidth,PortraitHeight,24,RenderTextureFormat.ARGB32){antiAliasing=4};
   portraitTarget.Create();
   portraitImage=new Texture2D(PortraitWidth,PortraitHeight,TextureFormat.RGB24,false);
   portraitCamera=new GameObject("Management portrait camera").AddComponent<Camera>();
   portraitCamera.enabled=false;portraitCamera.cullingMask=mask;portraitCamera.targetTexture=portraitTarget;
   portraitCamera.orthographic=true;portraitCamera.farClipPlane=12;
   portraitCamera.clearFlags=CameraClearFlags.SolidColor;portraitCamera.backgroundColor=PortraitBackground;
   portraitCamera.allowHDR=false;
   portraitStageLight=new GameObject("Management portrait light").AddComponent<Light>();
   portraitStageLight.type=LightType.Directional;portraitStageLight.cullingMask=mask;
   portraitStageLight.transform.rotation=portraitLight.transform.rotation;
  }

  void AnimatePortrait()=>portraitBody.Animate(Time.time,"Idle",Vector2.zero,1,false,0,
   standing:new PetBody.StandingFrame{pockets=!portraitMotions.Busy&&!portraitMotions.Blending});

  void TickPortrait(){
   if(portraitBody==null)return;
   if(Time.unscaledTime>portraitUseUntil){
    if(Time.unscaledTime>portraitUseUntil+18)DisposePortraitBody();
    else if(portraitBody.Root.gameObject.activeSelf)portraitBody.Root.gameObject.SetActive(false);
    return;
   }
   if(portraitBody.Root.gameObject.activeSelf){
    portraitMotions.Tick();
    portraitMotions.PrepareFrame();
    if(portraitMotions.Playback!=null)portraitTrialPlayed=true;
    if(!portraitMotions.Busy)AnimatePortrait();
   }
  }

  void DisposePortraitBody(){
   if(portraitBody==null)return;
   var materialRoot=portraitId=="builtin"?portraitBody.Root:null;
   if(materialRoot!=null)foreach(var material in materialRoot.GetComponentsInChildren<Renderer>(true).SelectMany(r=>r.sharedMaterials).Distinct())
    if(material!=null)Destroy(material);
   portraitMotions?.Stop();portraitMotions=null;portraitTrial=null;portraitTrialPlayed=false;portraitTrialError=null;
   Destroy(portraitBody.Root.gameObject);
   portraitBody=null;portraitId=null;portraitExpression.Clear();
  }
 }
}
