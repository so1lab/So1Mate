using UnityEngine;

namespace Mori {
 public sealed partial class So1MateApp {
  enum FlickPhase { None, Air, Down, Rise, Return }
  FlickPhase flickPhase;
  bool Flicking=>flickPhase!=FlickPhase.None;
  bool FlickJog=>flickPhase==FlickPhase.Return;
  float flickStart,flickSign,flickTime,flickRun,loadTime,loadLast=-10,flickUntil;
  Vector2 flickOrigin,loadPoint,loadPalm;
  float flickDepth,flickLift,flickPace,flickHorizon,flickCameraDistance;
  bool flickCameraApplied;
  Vector3 flickSavedCamera;
  FlickPhase flickLogged;
  const float ThrowDepth=3.55f;
  void ProjectFlick(float fraction,float lift){
   flickDepth=ThrowDepth*fraction;
   flickLift=lift;
   // A distant lens at either end blends back into the desktop's orthographic view.
   flickCameraDistance=1/Mathf.Lerp(.006f,.2f,Mathf.SmoothStep(0,1,fraction*3.5f));
   float size=flickCameraDistance/(flickCameraDistance+flickDepth);
   feet=new Vector2(flickOrigin.x,flickOrigin.y-flickHorizon*(1-size)-lift*size);
  }
  Vector3 FlickWorld()=>World(flickOrigin-Vector2.up*flickLift)+Vector3.forward*flickDepth;
  void RenderFlick(Camera cam){
   if(!Flicking||cam!=camera3d||flickCameraApplied||nearScene!=null||!cam.orthographic)return;
   var horizon=flickOrigin-Vector2.up*flickHorizon;
   var center=World(horizon);
   var anchor=cam.WorldToViewportPoint(center);
   flickSavedCamera=cam.transform.position;
   float n=cam.nearClipPlane,h=2*cam.orthographicSize*n/flickCameraDistance,w=h*cam.aspect;
   cam.transform.position=center-Vector3.forward*flickCameraDistance;
   cam.orthographic=false;
   cam.projectionMatrix=Matrix4x4.Frustum(-anchor.x*w,(1-anchor.x)*w,-anchor.y*h,(1-anchor.y)*h,n,cam.farClipPlane);
   flickCameraApplied=true;
   if(desktop.IsolatedContact&&flickLogged!=flickPhase){
    flickLogged=flickPhase;
    var p=cam.WorldToScreenPoint(pet.Root.position);
    Debug.Log("FLICK projection "+flickPhase+" x="+p.x/Scale+" y="+(Screen.height-p.y)/Scale+" z="+flickDepth+" scale="+flickCameraDistance/(flickCameraDistance+flickDepth));
   }
  }
  void RestoreFlick(Camera cam){
   if(!flickCameraApplied||cam!=camera3d)return;
   cam.transform.position=flickSavedCamera;cam.orthographic=true;cam.ResetProjectionMatrix();
   flickCameraApplied=false;
  }
  void RemoveFlickCamera(){
   RestoreFlick(camera3d);
   Camera.onPreCull-=RenderFlick;Camera.onPostRender-=RestoreFlick;
  }
  bool loadVisible;
  const float ChargeTime=.135f,FlickReleaseWindow=.14f,FlickRadius=1.30f;
  int loadSamples;
  float loadMiddle,loadIndex;
  readonly FlickLatch flickLatch=new FlickLatch();
  void ClearFlickAim(){flickLatch.Reset();loadSamples=0;loadTime=0;loadVisible=false;loadLast=-10;}
  bool AimExpired(float now)=>flickLatch.Active?flickLatch.Expired(now):now-loadLast>FlickReleaseWindow;
  // The mirror draws a rectangle and 7 px fingertip disks at 640 x 480.
  // Test the same shapes in mirror coordinates, including their corners.
  bool HandTarget(Vector2 point,float radius){
   var face=HandFace();float r=FaceRadius*FlickRadius;
   float dx=Mathf.Max(0,Mathf.Abs(point.x-face.x)-r)*512f/W;
   float dy=Mathf.Max(0,Mathf.Max(face.y-r-point.y,point.y-feet.y-4))*403.2f/Ground();
   return dx*dx+dy*dy<=radius*radius;
  }
  bool AimFlick(HandFrame f,Vector2 middle,Vector2 palm,float now,float dt){
   if(Flicking)return true;
   flickLatch.Touch=FlickTouch;
   flickLatch.Release=FlickRelease;
   if(AimExpired(now)||now<flickUntil||perched||placedHigh||FlickPause!=null||
      (mind.State!="Idle"&&mind.State!="Look")||activeDesktopRest!=null||!Settings.handEnabled)ClearFlickAim();
   // A quick release can begin before the progress bar fills. Require
   // consecutive on-target contacts and a clearly independent middle finger.
   if(!flickLatch.Active&&!f.cocked&&loadSamples>=2&&loadTime>=.065f&&
      now-loadLast<=.105f&&loadMiddle<.32f&&loadIndex>.46f&&
      f.middleGap-loadMiddle>.17f&&f.gap>.42f&&!f.spread&&!f.ambiguous)
    flickLatch.Arm(loadLast,loadMiddle,loadIndex,true);
   if(flickLatch.Active){
    handArmed=false;handPinch=aimTime=0;
    var signal=flickLatch.Step(now,f.middleGap,f.gap,f.ambiguous);
    if(signal==FlickLatch.Result.Cancel||Vector2.Distance(loadPalm,palm)>W*.23f){
     ClearFlickAim();return true;
    }
    if(signal==FlickLatch.Result.Fire)LaunchFlick(middle);
    return true;
   }
   // A fold of the middle finger often accompanies an index pinch.
   // Only a previously targeted open hand may close in that pose.
   if(f.ambiguous||f.gap<=.35f){
    ClearFlickAim();
    if(f.ambiguous&&!ClosingGrip(f,now)){
     handPinch=0;handArmed=false;aimTime=0;return true;
    }
    return false;
   }
   if(!loadVisible&&!f.cocked)return false;
   if(f.cocked){
    StopFinger();handArmed=false;aimTime=handPinch=0;
    if(now<flickUntil||perched||placedHigh||FlickPause!=null||activeDesktopRest!=null||
       (mind.State!="Idle"&&mind.State!="Look"))return true;
    if(!loadVisible){loadPoint=middle;loadTime=0;}
    loadPoint=Vector2.Lerp(loadPoint,middle,1-Mathf.Exp(-dt*26));
    float grace=loadTime>0?10f:7f;
    if(!HandTarget(loadPoint,grace)||!HandTarget(middle,grace+2)){
     loadTime=0;loadSamples=0;
    }else{
     if(now-loadLast>.105f){loadTime=0;loadSamples=0;}
     loadSamples++;loadMiddle=f.middleGap;loadIndex=f.gap;
     loadTime=Mathf.Min(ChargeTime,loadTime+Mathf.Min(dt,.055f));
    }
    loadVisible=true;loadLast=now;loadPalm=palm;
    if(loadTime>=ChargeTime)flickLatch.Arm(now,f.middleGap,f.gap);
    return true;
   }
   loadSamples=0;loadTime=0;
   if(f.spread||Vector2.Distance(loadPalm,palm)>W*.085f)ClearFlickAim();
   return true;
  }
  void LaunchFlick(Vector2 middle){
    float delta=middle.x-loadPoint.x;
    flickSign=Mathf.Abs(delta)>30?Mathf.Sign(delta):(loadPoint.x<feet.x?1:-1);
    ClearFlickAim();
    StopContact();StopFinger();motions.Stop("被弹开");handArmed=false;
    flickOrigin=feet;flickOrigin.y=Ground();
    flickRun=1.98f;flickHorizon=Mathf.Min(315,Ground()*.44f);
    flickLogged=FlickPhase.None;flickPace=0;
    Camera.onPreCull+=RenderFlick;Camera.onPostRender+=RestoreFlick;
    flickStart=Time.time;
    SetFlick(FlickPhase.Air,"被弹飞了！");
  }
  void SetFlick(FlickPhase phase,string reason){
   if(flickPhase==phase)return;
   flickPhase=phase;
   mind.Set("Flick",reason,10);
   if(desktop.IsolatedContact)Debug.Log("FLICK "+phase+" "+feet);
  }
  void EndFlick(bool complete){
   if(!Flicking)return;
   RemoveFlickCamera();
   flickPhase=FlickPhase.None;flickUntil=Time.unscaledTime+1.25f;handCooldown=Time.unscaledTime+.4f;
   if(complete)feet=flickOrigin;
   if(mind.State=="Flick"&&!dragging){
    goal=feet;
    if(feet.y<Ground()-3)StartFall("收住动作，落回桌面。");
    else mind.Set("Idle",complete?"爬起来跑回原处了。":"停下来。",3);
   }
   if(desktop.IsolatedContact)Debug.Log("FLICK end complete="+complete+" "+feet);
  }
  void TickFlick(){
   if(!Flicking)return;
   if(mind.State!="Flick"||dragging||Settings.focus||!Settings.handEnabled||controlsVisible||avatarLoading||
      holdDialoguePose||desktopEditing||desktopExpanded||DesktopWaiting||TaskBusy||stage!=null||
      room!=null||nearScene!=null||encore!=null||dialogueWalk!=null||motions.ManualBusy||
      desktop.EscapeDown()||Input.GetKeyDown(KeyCode.Escape)){EndFlick(false);return;}
   flickTime=Time.time-flickStart;
   float t=flickTime;
   if(t<.65f){
    float u=t/.65f;
    ProjectFlick(u*(1.22f-.22f*u),4*u*(1-u)*Mathf.Min(167,Ground()*.29f));
   }else if(t<1.96f){
    ProjectFlick(1,Mathf.Sin(Mathf.PI*Mathf.Clamp01((t-.65f)/.22f))*15);
    if(t<1.22f)SetFlick(FlickPhase.Down,"跌坐在地，缓一下。");
    else SetFlick(FlickPhase.Rise,"撑着地爬起来。");
   }else{
    SetFlick(FlickPhase.Return,"小跑回来。");dir=0;
    float u=t-1.96f;
    if(u>=flickRun){EndFlick(true);return;}
    // Constant-speed middle with matched acceleration and braking ramps.
    float rem=flickRun-u;
    float x=u<.16f?u*u/.32f:rem<.16f?flickRun-.16f-rem*rem/.32f:u-.08f;
    flickPace=Mathf.Clamp01(Mathf.Min(u,rem)/.16f);
    ProjectFlick(1-x/(flickRun-.16f),0);
   }
  }
  void FlickPose(ref PetBody.ScreenPose body,ref ContactPose contact,ref float nod){
   float t=flickTime;
   float Ramp(float a,float b)=>Mathf.SmoothStep(0,1,Mathf.InverseLerp(a,b,t));
   float air=Ramp(0,.13f)*(1-Ramp(.5f,.75f));
   float down=Ramp(.47f,.77f)*(1-Ramp(1.22f,1.76f));
   float push=Ramp(1.16f,1.52f)*(1-Ramp(1.56f,1.95f));
   body.flickAir=air;body.flickDown=down;body.flickPush=push;
   body.bend=-19*air-10*down+31*push;
   body.twist=-flickSign*(4*air+3*down);
   contact.lean=-flickSign*(5*air+4*down);nod+=12*down+8*push;
   contact.blink=Mathf.Max(Mathf.Sin(Mathf.PI*Mathf.Clamp01(t/.21f)),Ramp(.53f,.66f)*(1-Ramp(.82f,1.03f)));
   contact.face=ContactFace("pout");contact.weight=.78f*Ramp(.9f,1.13f)*(1-Ramp(1.62f,1.92f));
  }
 }
}
