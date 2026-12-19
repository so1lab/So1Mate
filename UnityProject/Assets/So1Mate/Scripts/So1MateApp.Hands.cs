using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using UnityEngine;
using Process=System.Diagnostics.Process;

namespace Mori {
 public sealed partial class So1MateApp {
  [Serializable] sealed class HandFrame {
   public string state;
   public string[] devices;
   public float x,y,px,py,gap;
   public bool spread,pointing,victory,pinchBlocked;
   public float fx,fy;
   public float mx,my,middleGap;
   public bool cocked,fired,ambiguous,middlePose,flickProbe;
   public bool preview,previewError;
   public bool mirror,mirrorError,headOK,lArm,rArm;
   public bool faceAxes,bodyOK,centering;
   public float faceYaw,facePitch,bodyRoll,bodyYaw,bodyPitch;
   public float roll,lUpper,lLower,rUpper,rLower;
   public float[] lDigits,rDigits,lReach,rReach;
  }
  sealed class HandPipe {
   public Process process;
   public string latest;
   public bool listing;
   public float last;
   public bool ready;
  }
  HandPipe handPipe;
  bool previewActive,previewFault,previewBoot=Environment.GetCommandLineArgs().Contains("--hand-preview");
  float previewNext;
  [Serializable] sealed class MirrorGuide {
   public string status,hint;
   public bool awake,learning;
   public float x,y,end,rx,ry,charge;
  }
  bool PreviewMessage(string message){
   if(handPipe==null||handPipe.listing)return false;
   try{
    handPipe.process.StandardInput.WriteLine(message);
    handPipe.process.StandardInput.Flush();
    return true;
   }catch(Exception){return false;}
  }
  void SendMirrorGuide(){
   if(!previewActive||Time.unscaledTime<previewNext)return;
   previewNext=Time.unscaledTime+.021f;
   var face=HandFace();float r=FaceRadius*FlickRadius;
   if(Flicking){
    float ratio=flickCameraDistance/(flickCameraDistance+flickDepth);
    face=feet+(face-(flickOrigin-Vector2.up*flickLift))*ratio;r*=ratio;
   }
   bool awake=gestureAwake||!Settings.handRequireV;
   var guide=new MirrorGuide{status=handStatus,awake=awake,x=.1f+.8f*face.x/W,
    y=.08f+.84f*face.y/Ground(),end=.08f+.84f*(feet.y+4)/Ground(),rx=.8f*r/W,ry=.84f*r/Ground(),
    charge=loadVisible?Mathf.Clamp01(loadTime/ChargeTime):handGrip?0:Mathf.Clamp01(handPinch/GrabHold)};
   guide.hint=Flicking?"动作结束后可以再次互动":handGrip?"食指和拇指分开即可放下":
    flickLatch.Active?"保持手掌稳定，快速弹开中指":loadVisible?"紫色中指抵住拇指，移到粉框内":
    handPinch>0?"正在捏合，保持一下":handArmed?"绿色食指与黄色拇指捏合，中指可以跟着弯":
    PointVisible?"横向摸头或轻点脸颊":Time.unscaledTime<qualityUntil?qualityHint:
    "粉框是角色位置  ·  食指捏合抓取，中指抵住拇指再弹开";
   if(awake&&loadVisible&&!Flicking&&!handGrip){
    if(perched||placedHigh||activeDesktopRest!=null||mind.State is not ("Idle" or "Look"))guide.status="弹指需要角色站在地面上";
    else if(FlickPause!=null)guide.status="暂时不能弹走 · "+FlickPause;
    else if(loadVisible&&loadTime==0){
     var delta=loadPoint-HandFace();
     guide.status="已扣住中指 · 请对准角色";
     guide.hint="紫色指尖向"+(Mathf.Abs(delta.x)>FaceRadius*FlickRadius?(delta.x>0?"左":"右"):(delta.y>0?"上":"下"))+"移，碰到粉框后稍停";
    }
   }
   if(Learning){
    guide.awake=guide.learning=true;guide.status=LessonTitle;guide.hint=LessonStep;
    guide.charge=LessonProgress;
   }
   PreviewMessage("frame "+Convert.ToBase64String(Encoding.UTF8.GetBytes(JsonUtility.ToJson(guide))));
  }
  string[] handDevices=Array.Empty<string>();
  string handStatus="摄像头已关闭";
  string handLocalWarning;
  float handLocalUntil;
  bool handGrip,handFault,handArmed,handNear;
  float qualityUntil;
  string qualityHint;
  float handSeen=-10,handReleased,handPinch,handCooldown,handFrameAt;
  Vector2 handTip,handPalm,handVelocity,handCatch;
  string HandPath=>Path.Combine(Path.GetDirectoryName(ManagerPath),"Hand","So1MateHand.exe");
  void StartHands(bool list){
   if(handPipe!=null||(!list&&!Settings.handEnabled))return;
   handStatus=list?"正在查找摄像头…":"正在启动本机手势识别…";
   try{
    var pipe=new HandPipe{listing=list,last=Time.unscaledTime};
    var proc=pipe.process=new Process{StartInfo=new System.Diagnostics.ProcessStartInfo(HandPath,list?"list":
     Convert.ToBase64String(Encoding.UTF8.GetBytes(Settings.handCamera))){
     UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,RedirectStandardOutput=true,RedirectStandardError=true,
     WorkingDirectory=Path.GetDirectoryName(HandPath)}};
    proc.OutputDataReceived+=(sender,e)=>{if(e.Data!=null&&e.Data.Length<16384)Interlocked.Exchange(ref pipe.latest,e.Data);};
    proc.ErrorDataReceived+=(sender,e)=>{};
    proc.StartInfo.EnvironmentVariables["MPLCONFIGDIR"]=Path.Combine(profileDirectory,"hand-cache");
    handPipe=pipe;
    proc.Start();proc.BeginOutputReadLine();proc.BeginErrorReadLine();
   }catch(Exception){HandError("手势组件不可用，请检查程序的 Hand 目录。");}
  }
  void StopHands(){
   if(imitating)SetImitation(false);
   if(Learning)EndLesson("摄像头暂停，未更改原校准");
   previewActive=previewFault=false;
   var p=handPipe?.process;handPipe=null;
   if(p!=null){
    try{p.StandardInput.Close();}catch{}
    try{if(!p.HasExited)p.Kill();}catch{}
    p.Dispose();
   }
   LockGestures();handStatus="摄像头已关闭";
  }
  void HandError(string detail){StopHands();handFault=true;handStatus=detail;}
  string ConfigureHands(ControlRequest req){
   if(req.action=="hand_preview"){
    if(!req.flag&&imitating)SetImitation(false);
    if(!Settings.handEnabled||handPipe==null||handPipe.listing)return "请先开启摄像头手势。";
    if(!PreviewMessage(req.flag?"show":"hide"))return "预览未连接，请重试。";
    return req.flag?"正在打开镜像预览…":"已关闭预览，手势识别仍在运行。";
   }
   if(req.action=="hand_guard"){
    LockGestures();Settings.handRequireV=req.flag;memory.Save();
    return req.flag?"已开启防误触，请在胸前比 V 半秒。":"已切换为直接识别。";
   }
   if(req.action=="hand_devices"){
    if(Settings.handEnabled)return "请先关闭手势，再刷新摄像头。";
    StartHands(true);return handStatus;
   }
   if(req.flag&&(string.IsNullOrWhiteSpace(req.text)||!handDevices.Contains(req.text)&&Settings.handCamera!=req.text))
    throw new ArgumentException("请刷新并选择摄像头。");
   StopHands();handFault=false;
   if(req.flag)Settings.handCamera=req.text;
   Settings.handEnabled=req.flag;memory.Save();
   return req.flag?"已允许本机摄像头手势。":"摄像头已关闭。";
  }
  void ResetHands(){
   qualityUntil=0;
   ClearFlickAim();
   aimTime=0;
   StopFinger();fingerWeight=0;
   if(contactBeat?.source.kind is "stroke" or "poke")StopContact();
   if(handGrip&&dragging)EndDrag(true);
   handGrip=handArmed=handNear=false;
   handSeen=-10;handPinch=handReleased=0;handCooldown=Time.unscaledTime+.48f;
  }
  bool gestureAwake;
  float wakeStart=-1,wakeLast=-10,intentAt,aimTime,aimLast=-10;
  Vector2 wakeAnchor;
  void LockGestures(){
   gestureAwake=false;wakeStart=-1;wakeLast=-10;
   ResetHands();
  }
  bool AcceptGesture(HandFrame sample,float now){
   if(!Settings.handRequireV)return true;
   if(gestureAwake){
    if(now-wakeLast>.72f||(!handGrip&&now-intentAt>3.2f))LockGestures();
    else{
     wakeLast=now;
     if(sample.pointing||sample.cocked||handGrip||handNear)intentAt=now;
     return true;
    }
   }
   if(!sample.victory||sample.py<.42f||sample.py>.94f||sample.px<.08f||sample.px>.92f||
      controlsVisible||room!=null||nearScene!=null||encore!=null||dragging){
    wakeStart=-1;return false;
   }
   var palm=new Vector2(sample.px,sample.py);
   if(wakeStart<0||now-wakeLast>.20f||Vector2.Distance(wakeAnchor,palm)>.065f){
    wakeStart=now;wakeAnchor=palm;
   }
   wakeLast=now;
   if(now-wakeStart<.5f)return false;
   gestureAwake=true;intentAt=now;wakeStart=-1;
   return true;
  }
  void TickHands(){
   float now=Time.unscaledTime;
   bool paused=Settings.focus||desktopSession is "locked" or "suspended"||!overlay;
   if(handPipe?.listing!=true&&(!Settings.handEnabled||paused)){
    if(handPipe!=null)StopHands();
    if(Settings.handEnabled)handStatus="已暂停 · 专注或锁屏期间不使用摄像头";
    return;
   }
   if(handPipe==null&&!handFault)StartHands(false);
   var pipe=handPipe;if(pipe==null)return;
   string line=Interlocked.Exchange(ref pipe.latest,null);
   if(handGrip&&!dragging)ResetHands();
   if(line!=null){
    HandFrame sample;
    try{sample=JsonUtility.FromJson<HandFrame>(line);}catch{sample=null;}
    if(sample==null||sample.state=="error"){HandError("识别模块启动失败，请关闭后重新开启。");return;}
    if(pipe.listing){
     handDevices=sample.devices??Array.Empty<string>();StopHands();
     handStatus=handDevices.Length>0?"已找到 "+handDevices.Length+" 个摄像头 · 请选择后开启":"未找到摄像头";return;
    }
    if(sample.state!="hand"&&sample.state!="none"){
     HandError("摄像头不可用，请检查系统权限、占用或重新选择设备。");return;
    }
    previewActive=sample.preview;previewFault=sample.previewError;
    if(previewBoot){previewBoot=false;PreviewMessage("show");}
    pipe.last=now;pipe.ready=true;
    if(imitating)ReceiveImitation(sample,now);
    else if(Learning)LearnFrame(sample,now);
    else if(sample.state=="hand"&&now>=lessonResume&&AcceptGesture(sample,now)){
     if(Settings.handFlickTouch>0&&(sample.middlePose||sample.cocked||sample.flickProbe))
      sample.cocked=sample.middleGap<=FlickTouch;
     TrackHand(sample,now);
    }
   }
   if(now-pipe.last>(pipe.ready?3:18)){HandError("摄像头没有响应，请关闭后重试。");return;}
   if(pipe.listing||!pipe.ready)return;
   if(imitating){
    if(desktop.EscapeDown()||Input.GetKeyDown(KeyCode.Escape))SetImitation(false);
    else if(!mirrorReady&&now-mirrorStarted>5)FailImitation();
    return;
   }
   if(now<mirrorErrorUntil){handStatus="模仿启动失败 · 请检查预览和姿态模型，已恢复手势";return;}
   if(Learning){
    if(now>lessonDeadline||desktop.EscapeDown()||Input.GetKeyDown(KeyCode.Escape))
     EndLesson("校准已结束，保留原设置");
    handStatus=LessonText;return;
   }
   if(Settings.handRequireV){
    if(gestureAwake&&(now-wakeLast>.72f||desktop.EscapeDown()||Input.GetKeyDown(KeyCode.Escape)))LockGestures();
    if(!gestureAwake){
     handStatus=wakeStart>=0&&now-wakeLast<.14f?"保持 V 手势…":"摄像头工作中 · 防误触待机，在胸前比 V 半秒";
     return;
    }
   }
   if(handGrip){
    if(now-handSeen>.43f||controlsVisible||room!=null||nearScene!=null||encore!=null||desktop.EscapeDown()||Input.GetKeyDown(KeyCode.Escape)){
     ResetHands();
    }else{
     var aim=Vector2.SmoothDamp(handCatch,handTip,ref handVelocity,.07f,1750);
     handCatch=aim;UpdateDrag(aim);
    }
   }
   if(AimExpired(now))ClearFlickAim();
   if(Flicking){handStatus=mind.Reason;return;}
   if(loadVisible){handStatus=flickLatch.Active?"蓄力已锁定 · 快速弹开中指":"弹指 · 把紫色光圈移到角色身上稍停";return;}
   if(now-handSeen>.18f){handPinch=handReleased=aimTime=0;handArmed=false;}
   handStatus=handGrip?"已抓住 · 分开两指放下":now-handSeen>.18f?"摄像头工作中 · 等待手掌":
    PointVisible?(FingerPause==null?"食指追踪中 · 横向摸头，轻点脸颊":"已识别食指 · "+FingerPause):handArmed?"已瞄准 · 捏合两指抓取":"手部追踪中";
  }
  const float GrabHold=.105f;
  float openIndex;
  bool ClosingGrip(HandFrame f,float now){
   return handArmed&&handNear&&!f.pinchBlocked&&!f.spread&&!f.pointing&&!f.victory&&
    now-aimLast<=.42f&&openIndex-f.gap>=.20f&&f.gap<.36f;
  }
  void TrackHand(HandFrame f,float now){
   if(!(f.x>=-.15f&&f.x<=1.15f&&f.y>=-.15f&&f.y<=1.15f&&f.gap>=0&&f.gap<5))return;
   Vector2 Map(float x,float y)=>new Vector2(Mathf.InverseLerp(.1f,.9f,x)*W,Mathf.InverseLerp(.08f,.92f,y)*Ground());
   Vector2 tip=Map(f.x,f.y),palm=Map(f.px,f.py);
   bool fresh=now-handSeen>.22f;
   if((!fresh||handGrip)&&Vector2.Distance(handPalm,palm)>W*.32f)return;
   float dt=Mathf.Clamp(now-handFrameAt,.005f,.09f);handFrameAt=now;handSeen=now;
   if(fresh){ClearFlickAim();StopFinger();handArmed=false;aimTime=handPinch=handReleased=0;}
   handTip=fresh?tip:Vector2.Lerp(handTip,tip,1-Mathf.Exp(-dt*22));
   handPalm=fresh?palm:Vector2.Lerp(handPalm,palm,1-Mathf.Exp(-dt*14));
   handNear=!f.spread&&HandTarget(handTip,handArmed&&!fresh?15:7);
   if(handGrip){
    handReleased=f.gap>GrabOpen?handReleased+dt:0;
    if(handReleased>.11f)ResetHands();
    return;
   }
   if(now<handCooldown||dragging||controlsVisible||desktopExpanded||avatarLoading||TaskBusy||taskSequence!=null||
      planOpen||room!=null||nearScene!=null||encore!=null||holdDialoguePose||mind.State=="Fall"||now<landingUntil||
      motions.ManualBusy||ComplaintPoseActive||dialogueWalk!=null||stage!=null){
    ClearFlickAim();StopFinger();aimTime=handPinch=0;handArmed=false;return;
   }
   if(AimFlick(f,Map(f.mx,f.my),palm,now,dt))return;
   if(f.pinchBlocked&&f.gap<.36f&&handNear){
    handPinch=0;qualityHint="请让食指和拇指指尖接触，避免前后错开";qualityUntil=now+.3f;
    handArmed=false;aimTime=0;return;
   }
   if(!handNear||f.victory||f.pointing||now-aimLast>.42f){handArmed=false;aimTime=0;}
   if(handNear&&!f.victory&&!f.pointing&&!f.pinchBlocked&&f.gap>GrabOpen-.02f){
    if(now-aimLast>.13f)aimTime=0;
    aimLast=now;aimTime+=Mathf.Min(dt,.045f);
    openIndex=f.gap;
    handArmed=aimTime>=.12f;
   }
   FingerInput(f,Map(f.fx,f.fy),now,dt);
   if(f.pointing||f.victory){handPinch=0;return;}
   handPinch=ClosingGrip(f,now)&&f.gap<(handPinch>0 ? Mathf.Min(.36f,GrabClose+.05f) : GrabClose)?handPinch+Mathf.Min(dt,.045f):0;
   if(handPinch>=GrabHold){
    handGrip=true;handVelocity=Vector2.zero;handCatch=BackGripOnScreen();
    BeginDrag(handCatch);UpdateDrag(handCatch+Vector2.down*6);
    handReleased=0;return;
   }
  }
  Vector2 finger,fingerGaze,strokeStart;
  float fingerAt=-10,fingerStart,fingerWeight,strokeAt,faceDwell,pokeReadyAt,nextFingerTouch;
  bool fingerPoint,strokeActive,pokeArmed;
  bool PointVisible=>fingerPoint&&fingerAt-fingerStart>=.14f&&Time.unscaledTime-fingerAt<.12f&&!handGrip;
  Vector2 HandFace(){
   var p=camera3d.WorldToScreenPoint(pet.FaceCenterWorld);
   return new Vector2(p.x/Scale,(Screen.height-p.y)/Scale);
  }
  float FaceRadius=>Mathf.Clamp(pet.FaceRadiusWorld*95,16,85);
  void StopFinger(){
   fingerPoint=strokeActive=pokeArmed=false;faceDwell=0;fingerAt=-10;
  }
  void FingerInput(HandFrame f,Vector2 pos,float now,float dt){
   if(!f.pointing||f.spread||f.gap<.47f||!(f.fx>=-.05f&&f.fx<=1.05f&&f.fy>=-.05f&&f.fy<=1.05f)){
    if(now-fingerAt>.10f)StopFinger();
    return;
   }
   bool start=now-fingerAt>.15f;
   float delta=Vector2.Distance(pos,finger);
   if(!start&&delta>W*.30f)return;
   if(start){
    StopFinger();finger=pos;fingerStart=now;
   }
   var prior=finger;
   float rate=Mathf.Lerp(12,38,Mathf.InverseLerp(2,42,delta));
   if(delta>1.3f)finger=Vector2.Lerp(finger,pos,1-Mathf.Exp(-dt*rate));
   fingerAt=now;fingerPoint=true;
   if(now-fingerStart<.18f||!CanFingerContact||now<nextFingerTouch){
    strokeActive=pokeArmed=false;faceDwell=0;return;
   }
   float radius=FaceRadius;
   var q=(finger-HandFace())/radius;
   bool crown=Mathf.Abs(q.x)<1.04f&&q.y> -1.42f&&q.y<-.62f;
   if(crown){
    faceDwell=0;pokeArmed=false;
    if(!strokeActive||now-strokeAt>1.05f){
     strokeStart=finger;strokeAt=now;strokeActive=true;return;
    }
    var movement=finger-strokeStart;
    if(now-strokeAt>=.26f&&Mathf.Abs(movement.x)>radius*.93f&&Mathf.Abs(movement.y)<radius*.36f){
     FingerTouch("stroke",now,1.55f);
    }
    return;
   }
   strokeActive=false;
   if(q.sqrMagnitude>1.38f){
    pokeArmed=true;pokeReadyAt=now;faceDwell=0;return;
   }
   if(!pokeArmed||now-pokeReadyAt>1.05f||Mathf.Abs(q.x)>.87f||q.y<-.33f||q.y>.75f||
      (finger-prior).magnitude/dt>radius*4.5f){faceDwell=0;return;}
   faceDwell+=dt;
   if(faceDwell>=.15f)FingerTouch("poke",now,.82f);
  }
  void FingerTouch(string kind,float now,float delay){
   strokeActive=pokeArmed=false;faceDwell=0;nextFingerTouch=now+delay;
   var e=Observe(kind);
   e.selection="finger";
   SendContact(e);
  }
  void FingerAttention(ref Vector2 gaze){
   bool attend=PointVisible&&CanFingerContact;
   if(attend){
    Vector2 offset=finger-HandFace();
    var target=new Vector2(Mathf.Clamp(offset.x/180,-1,1),Mathf.Clamp(-offset.y/138,-1,1));
    fingerGaze=Vector2.Lerp(fingerGaze,target,1-Mathf.Exp(-Time.unscaledDeltaTime*10));
   }
   fingerWeight=Mathf.MoveTowards(fingerWeight,attend?1:0,Time.unscaledDeltaTime*(attend?6:3.8f));
   if(fingerWeight>0&&CanFingerContact)gaze=Vector2.Lerp(gaze,fingerGaze,fingerWeight);
  }
  float[] HandTest(){
   var back=BackGripOnScreen();var face=HandFace();
   Vector3 left=pet.GuideJoint(true,-1)-pet.GuideJoint(false,-1);
   Vector3 right=pet.GuideJoint(true,1)-pet.GuideJoint(false,1);
   return new float[]{W,Ground(),back.x,back.y,feet.x,feet.y,handGrip?1:0,0f,pet.LooksSeated()?1:0,
    face.x,face.y,FaceRadius,fingerWeight,fingerGaze.x,fingerGaze.y,pet.HeadLocalRotation.y,pet.HeadLocalRotation.z,
    left.x,left.y,right.x,right.y,pet.DigitCount,pet.CurlSample(true,0),pet.CurlSample(true,1),pet.CurlSample(true,2),pet.CurlSample(true,3),pet.CurlSample(true,4),pet.CurlSample(false,0),pet.CurlSample(false,1),pet.CurlSample(false,2),pet.CurlSample(false,3),pet.CurlSample(false,4),pet.HeadLocalRotation.x,pet.HeadLocalRotation.y,pet.SpineLocalRotation.x,pet.SpineLocalRotation.y,pet.SpineLocalRotation.z};
  }
  Vector2 hintCenter,hintVelocity;
  bool hintVisible;
  void SmoothHandHint(){
   bool intent=loadVisible||PointVisible||handNear||handArmed;
   bool show=intent&&!Flicking&&(!Settings.handRequireV||gestureAwake)&&Settings.handEnabled&&
    Time.unscaledTime-handSeen<=.18f&&!handGrip&&!controlsVisible;
   if(!show){hintVisible=false;return;}
   var target=loadVisible?loadPoint:PointVisible?finger:handTip;
   float distance=Vector2.Distance(target,hintCenter);
   if(!hintVisible||distance>W*.32f){
    hintCenter=target;hintVelocity=Vector2.zero;
   }else{
    float response=Mathf.Lerp(.066f,.025f,Mathf.InverseLerp(2,40,distance));
    hintCenter=Vector2.SmoothDamp(hintCenter,target,ref hintVelocity,response,Mathf.Infinity,Time.unscaledDeltaTime);
   }
   hintVisible=true;
  }
  void DrawHandHint(){
   if(!hintVisible||room!=null||nearScene!=null||encore!=null)return;
   var center=hintCenter;
   float progress=loadVisible?loadTime/ChargeTime:handPinch/GrabHold;
   Color original=GUI.color;
   for(int i=0;i<24;i++){
    float a=i*Mathf.PI/12;
    GUI.color=PointVisible?new Color(.32f,1,.77f,.92f):i<progress*24?Color.white:handArmed?new Color(1,.49f,.32f,.96f):new Color(.27f,.82f,1,.87f);
    if(loadVisible)GUI.color=progress>=1?new Color(1,.78f,.17f,1):i<progress*24?Color.white:new Color(.72f,.42f,1,1);
    GUI.DrawTexture(new Rect(center.x+Mathf.Sin(a)*10-1,center.y-Mathf.Cos(a)*10-1,2.4f,2.4f),Texture2D.whiteTexture);
   }
   GUI.color=original;
  }
 }
}
