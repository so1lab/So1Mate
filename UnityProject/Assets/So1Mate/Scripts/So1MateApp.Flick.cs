using UnityEngine;

namespace Mori {
 public sealed partial class So1MateApp {
  enum FlickPhase { None, Air, Down, Rise, Return }
  string flickTicket;
  FlickPhase flickPhase;
  bool Flicking=>flickPhase!=FlickPhase.None;
  bool FlickJog=>flickPhase==FlickPhase.Return;
  float flickStart,flickSign,flickTime,flickRun,loadTime,loadLast=-10,flickUntil;
  Vector2 flickOrigin,loadPoint,loadPalm;
  float flickDepth,flickLift,flickPace,flickHorizon,flickCameraDistance;
  bool flickCameraApplied;
  Vector3 flickSavedCamera;
  FlickPhase flickLogged;
  const float ThrowDepth=5.9f,ImpactTime=.78f;
  float flickSize,flickRise,flickRate;
  string flickMood,flickFace;
  Vector2 flickGround,flickPoint;
  void ApplyImpact(string ticket,CoreDecision r){
   if(flickTicket!=ticket||flickPhase!=FlickPhase.Air||r==null||r.kind!="recorded"||
      !(r.duration>=.3f&&r.duration<=3&&r.strength>=.65f&&r.strength<=1.3f))return;
   switch(r.intent){
    case "startled":case "sulk":case "tired":case "playful":case "protest":break;
    default:return;
   }
   flickMood=r.intent;flickRise=ImpactTime+r.duration;flickRate=r.strength;flickRun=1.94f/flickRate;
   flickFace=flickMood=="playful"?null:ContactFace(flickMood=="startled"?"impact":flickMood=="protest"?"annoyed":flickMood=="sulk"?"pout":"puzzled");
  }
  void ProjectFlick(float fraction,float lift){
   flickDepth=ThrowDepth*fraction;flickLift=lift;
   // Keep the lens fixed through flight. Ease to parallel projection near the desktop plane.
   flickCameraDistance=1/Mathf.Lerp(.006f,1/5.55f,Mathf.SmoothStep(0,1,fraction/.085f));
   flickSize=flickCameraDistance/(flickCameraDistance+flickDepth);
   float side=flickSign*Mathf.Clamp((flickSign>0?W-flickOrigin.x:flickOrigin.x)-FaceRadius,0,55);
   flickPoint=flickOrigin+Vector2.right*(side*fraction)-Vector2.up*lift;
   feet=Vector2.Lerp(flickOrigin-Vector2.up*flickHorizon,flickPoint,flickSize);
   flickGround=feet+Vector2.up*(lift*flickSize);
  }
  Vector3 FlickWorld()=>World(flickPoint)+Vector3.forward*flickDepth;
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
  float flickGuardUntil,flickNoticeUntil;
  string flickNotice;
  void CancelFlickAim(string reason,float now){
   if(flickLatch.Active||loadSamples>0){
    flickNotice="弹指取消 · "+reason;flickNoticeUntil=now+1.55f;
    flickGuardUntil=now+.22f;
    handArmed=false;handPinch=aimTime=0;
   }
   ClearFlickAim();
  }
  void ExpireAim(float now){
   if(!loadVisible)return;
   if(flickLatch.Active){
    var why=flickLatch.Expiry(now);
    if(why!=null)CancelFlickAim(why,now);
   }else if(now-loadLast>FlickReleaseWindow)CancelFlickAim("蓄力中断",now);
  }
  // The mirror draws a rectangle and 7 px fingertip disks at 640 x 480.
  // Test the same shapes in mirror coordinates, including their corners.
  bool HandTarget(Vector2 point,float radius){
   var face=HandFace();float r=FaceRadius*FlickRadius;
   float dx=Mathf.Max(0,Mathf.Abs(point.x-face.x)-r)*512f/W;
   float dy=Mathf.Max(0,Mathf.Max(face.y-r-point.y,point.y-feet.y-4))*403.2f/Ground();
   return dx*dx+dy*dy<=radius*radius;
  }
  // Local screen units, positive Y down. Pull the pointer onto the nearest
  // edge, never toward the face center. A slightly larger exit band avoids
  // losing a partly charged flick to a couple of noisy frames.
  bool SnapPalm(Vector2 filtered,Vector2 raw,bool holding,out Vector2 point){
   Vector2 face=HandFace();
   float r=FaceRadius*FlickRadius;
   var edge=new Vector2(Mathf.Clamp(filtered.x,face.x-r,face.x+r),Mathf.Clamp(filtered.y,face.y-r,feet.y+4));
   float limit=Mathf.Clamp(r*.46f,14,29)*(holding?1.38f:1);
   bool near=(filtered-edge).sqrMagnitude<=limit*limit;
   // Don't build charge on a stale filtered position while moving away.
   bool hit=near&&(raw-filtered).sqrMagnitude<=(limit+18)*(limit+18);
   point=hit?edge:filtered;
   return hit;
  }
  bool AimFlick(HandFrame f,Vector2 palm,float now,float dt){
   if(Flicking)return true;
   flickLatch.Touch=FlickTouch;
   flickLatch.Release=FlickRelease;
   ExpireAim(now);
   bool blocked=now<flickUntil||perched||placedHigh||FlickPause!=null||
      (mind.State!="Idle"&&mind.State!="Look")||activeDesktopRest!=null||!Settings.handEnabled;
   if(blocked&&loadVisible){CancelFlickAim("角色暂时无法互动",now);return true;}
   if(now<flickGuardUntil)return true;
   // A quick release can begin before the progress bar fills. Require
   // consecutive on-target contacts and a clearly independent middle finger.
   if(!flickLatch.Active&&!f.cocked&&loadSamples>=2&&loadTime>=.065f&&
      now-loadLast<=.105f&&loadMiddle<.32f&&loadIndex>.46f&&
      f.middleGap-loadMiddle>.17f&&f.gap>.42f&&!f.spread&&!f.ambiguous)
    flickLatch.Arm(loadLast,loadMiddle,loadIndex,true);
   if(flickLatch.Active){
    handArmed=false;handPinch=aimTime=0;
    var signal=flickLatch.Step(now,f.middleGap,f.gap,f.ambiguous);
    if(signal==FlickLatch.Result.Cancel||Vector2.Distance(loadPalm,palm)>Mathf.Clamp(FaceRadius*2.75f,90,165)){
     CancelFlickAim(signal==FlickLatch.Result.Cancel?flickLatch.Reason:"掌心移出锁定范围",now);return true;
    }
    if(signal==FlickLatch.Result.Fire)LaunchFlick();
    return true;
   }
   // Reserve a short gap in a partial charge. Never convert it to a grab.
   if(loadVisible&&!f.cocked&&now-loadLast<=FlickReleaseWindow){
    handArmed=false;handPinch=aimTime=0;return true;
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
    if(!loadVisible)loadTime=0;
    flickNoticeUntil=0;
    if(!SnapPalm(handPalm,palm,loadTime>0,out loadPoint)){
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
   if(f.spread||Vector2.Distance(loadPalm,palm)>W*.085f)CancelFlickAim("手掌移开",now);
   return true;
  }
  bool arcadeImpact;
  void LaunchFlick(string gameImpact=null){
    arcadeImpact=gameImpact!=null;
    flickSign=loadPoint.x<feet.x?1:-1;
    ClearFlickAim();
    StopContact();StopFinger();motions.Stop("被弹开");handArmed=false;
    flickOrigin=feet;flickOrigin.y=Ground();
    flickMood="neutral";flickFace=null;flickRate=1;flickRise=1.46f;flickRun=1.94f;flickTime=0;flickHorizon=Mathf.Min(315,Ground()*.44f);
    if(arcadeImpact){flickSign=arcade.rect.center.x<feet.x?1:-1;flickMood=gameImpact;flickFace=ContactFace("impact");}
    flickLogged=FlickPhase.None;flickPace=0;
    Camera.onPreCull+=RenderFlick;Camera.onPostRender+=RestoreFlick;
    flickTicket=System.Guid.NewGuid().ToString("N");
    flickStart=Time.time;ProjectFlick(0,0);
    SetFlick(FlickPhase.Air,arcadeImpact?"扫雷踩中了，被炸飞了！":"被弹飞了！");
  }
  void SetFlick(FlickPhase phase,string reason){
   if(flickPhase==phase)return;
   if(!arcadeImpact)BodyFeedback(flickTicket,"flick",phase.ToString());
   else Debug.Log("ARCADE flight "+phase);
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
   if(!arcadeImpact&&complete&&SafeDaily&&!placedHigh)StartDaily(11,null,null,dir);
   if(!arcadeImpact)BodyFeedback(flickTicket,"flick",complete?"returned":"cancelled");
   else Debug.Log("ARCADE returned="+complete);
   arcadeImpact=false;flickTicket=null;
   if(desktop.IsolatedContact)Debug.Log("FLICK end complete="+complete+" "+feet);
  }
  void TickFlick(){
   if(!Flicking)return;
   if(mind.State!="Flick"||dragging||Settings.focus||(!arcadeImpact&&!Settings.handEnabled)||controlsVisible||avatarLoading||
      holdDialoguePose||desktopEditing||desktopExpanded||DesktopWaiting||TaskBusy||stage!=null||
      room!=null||nearScene!=null||encore!=null||dialogueWalk!=null||motions.ManualBusy||
      desktop.EscapeDown()||Input.GetKeyDown(KeyCode.Escape)){EndFlick(false);return;}
   flickTime=Time.time-flickStart;
   float t=flickTime;
   float jog=flickRise+.76f;
   if(t<ImpactTime){
    float u=Mathf.InverseLerp(.09f,ImpactTime,t);
    ProjectFlick(u*(1.52f-.52f*u),4*u*(1-u)*Mathf.Min(168,Ground()*.28f));
   }else if(t<jog){
    float impact=Mathf.Clamp01((t-ImpactTime)/.215f);
    ProjectFlick(1,4*impact*(1-impact)*10);
    if(t<flickRise)SetFlick(FlickPhase.Down,"跌坐在地，缓一下。");
    else SetFlick(FlickPhase.Rise,"撑着地爬起来。");
   }else{
    SetFlick(FlickPhase.Return,"小跑回来。");dir=0;
    float u=t-jog;
    if(u>=flickRun){EndFlick(true);return;}
    const float ramp=.3f;
    float rem=flickRun-u;
    float x=u<ramp?u*u/(2*ramp):rem<ramp?flickRun-ramp-rem*rem/(2*ramp):u-ramp/2;
    flickPace=Mathf.Clamp01(Mathf.Min(u,rem)/ramp);
    ProjectFlick(1-x/(flickRun-ramp),0);
   }
  }
  float TurnAway=>Mathf.SmoothStep(0,1,(flickTime-1.03f)/.3f)*(1-Mathf.SmoothStep(0,1,(flickTime-flickRise+.42f)/.37f));
  Vector2 FlickGaze(){
   float away=flickMood=="protest"?TurnAway:0;
   return new Vector2(flickSign*(away*1.2f-.28f),flickTime<.9f?-.45f:flickMood=="tired"?-.55f:.32f);
  }
  void FlickPose(ref PetBody.ScreenPose body,ref ContactPose contact,ref float nod){
   float t=flickTime,r=flickRise;
   float Ramp(float a,float b)=>Mathf.SmoothStep(0,1,Mathf.InverseLerp(a,b,t));
   float brace=Ramp(0,.08f)*(1-Ramp(.08f,.18f));
   float air=Ramp(.07f,.24f)*(1-Ramp(.48f,.8f));
   float down=Ramp(.52f,.83f)*(1-Ramp(r+.1f,r+.6f));
   float push=Ramp(r,r+.29f)*(1-Ramp(r+.33f,r+.74f));
   float hit=Ramp(.73f,.84f)*(1-Ramp(.84f,1.08f));
   float away=flickMood=="protest"?TurnAway:0;
   body.flickAir=air;body.flickDown=down;body.flickPush=push;
   body.flickYaw=flickSign*(27*air+32*down+19*away+11*push);
   body.bend=7*brace-24*air-8*down+12*push+14*hit;
   body.twist=-flickSign*(5*air+7*down-6*push);
   contact.lean=-flickSign*(7*air+5*down-4*push+6*away);
   nod+=9*down+8*push+11*hit+(flickMood=="tired"?13: flickMood=="sulk"?-12:0)*TurnAway;
   contact.blink=Mathf.Max(Ramp(0,.075f)*(1-Ramp(.12f,.24f)),Ramp(.67f,.78f)*(1-Ramp(.91f,1.1f)));
   float hold=(flickMood=="startled"?Ramp(.18f,.32f)*(1-hit):Ramp(.94f,1.21f))*(1-Ramp(r+.21f,r+.65f));
   contact.face=flickFace;contact.weight=flickFace==null?0:hold*(flickMood=="protest"?1:.81f);
   if(flickMood=="playful")contact.smile=hold;
  }
  SpriteRenderer footprint;
  float shadowOpacity;
  void DisposeContactShadow(){
   if(!footprint)return;
   Destroy(footprint.sprite.texture);Destroy(footprint.sprite);Destroy(footprint.gameObject);
  }
  void TickContactShadow(){
   int mode=Settings.display.shadowMode;
   bool show=mode!=1&&!perched&&!placedHigh&&!Settings.focus&&room==null&&nearScene==null&&
    (mode==2||Flicking||dragging||mind.State=="Fall"||mind.State=="Land"||mind.State=="Walk"||requestedFocusJog);
   shadowOpacity=Mathf.MoveTowards(shadowOpacity,show?1:0,Time.deltaTime*(show?10:4));
   if(shadowOpacity<=0){if(footprint)footprint.enabled=false;return;}
   if(!footprint){
    var map=new Texture2D(128,48,TextureFormat.RGBA32,false){wrapMode=TextureWrapMode.Clamp};
    for(int y=0;y<48;y++)for(int x=0;x<128;x++){
     float u=(x-63.5f)/64,v=(y-23.5f)/24,d=u*u+v*v;
     map.SetPixel(x,y,new Color(1,1,1,Mathf.Max(0,Mathf.Exp(-3.8f*d)-.023f)));
    }
    map.Apply(false,true);
    footprint=new GameObject("Contact penumbra").AddComponent<SpriteRenderer>();
    footprint.sprite=Sprite.Create(map,new Rect(0,0,128,48),new Vector2(.5f,.5f),95,0,SpriteMeshType.FullRect);
    footprint.sortingOrder=-100;
   }
   footprint.enabled=true;
   float size=Flicking?flickSize:1;
   float altitude=Mathf.Clamp01((Flicking?flickLift:Ground()-feet.y)/165);
   float spread=Flicking?Mathf.Clamp01(1-Mathf.Abs(flickTime-.84f)/.19f):0;
   float seat=Flicking?Mathf.SmoothStep(0,1,(flickTime-.56f)/.25f)*(1-Mathf.SmoothStep(0,1,(flickTime-flickRise)/.55f)):0;
   var pos=(Flicking?flickGround:new Vector2(feet.x,Ground()))-Vector2.up*(4*size);
   // Project the receiver behind the mesh without changing its apparent ground point.
   float z=(Flicking?flickDepth:0)+1.8f,ratio=Flicking?1+z/flickCameraDistance:1;
   var horizon=flickOrigin-Vector2.up*flickHorizon;
   footprint.transform.position=World(horizon+(pos-horizon)*ratio)+Vector3.forward*z;
   float width=FaceRadius*(3.1f+1.24f*seat+.65f*spread+1.5f*altitude);
   footprint.transform.localScale=new Vector3(width/128,width/255,1)*(ratio*size);
   footprint.color=new Color(.075f,.085f,.15f,shadowOpacity*(.34f+.08f*spread-.24f*altitude));
  }
 }
}
