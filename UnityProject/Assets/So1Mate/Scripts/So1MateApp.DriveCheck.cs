using System;
using System.Collections;
using UnityEngine;
namespace Mori {
 public sealed partial class So1MateApp {
  IEnumerator StoryScene(int round){
   if(!desktop.HasStartupVirtualDesktop||Settings.avatarId!="builtin"||!Coordinated||string.IsNullOrEmpty(Environment.GetEnvironmentVariable("MORI_TEST_PROFILE")))throw new InvalidOperationException("isolated test only");
   qaP7=true;
   IEnumerator Lift(bool close){
    var pos=BackGripOnScreen();liftCheckRunning=true;
    BeginDrag(pos);UpdateDrag(pos+new Vector2(40,-76));
    yield return new WaitForSecondsRealtime(.78f);
    if(close)Debug.Log("C7 window destroyed="+desktop.CloseIsolatedLedge());
    EndDrag();liftCheckRunning=false;
    yield return new WaitForSecondsRealtime(3.7f);
   }
   if(round==1){
    DialoguePerformanceTest("qa_dialogue_seat");
    yield return new WaitForSecondsRealtime(2);
    yield return Lift(false);
   }
   if(round==2){
    if(!perched){DialoguePerformanceTest("qa_dialogue_seat");yield return new WaitForSecondsRealtime(2);}
    yield return Lift(true);
   }
   if(round==3){
    if(perched)ReturnGround();
    yield return new WaitForSecondsRealtime(1);
    mind.Set("Sleep","打盹",45);
    yield return new WaitForSecondsRealtime(1);
    yield return Lift(false);
    Debug.Log("C7 after first nap lift "+mind.State+" "+activity?.phase);
    yield return Lift(false);
   }
   Debug.Log("C7 scene "+round+" seated="+perched+" state="+mind.State+" "+JsonUtility.ToJson(ReadFrame()));
  }
  IEnumerator CheckPalmWake(){
   yield return new WaitForSecondsRealtime(3);
   if(!desktop.HasStartupVirtualDesktop||Settings.avatarId!="builtin"||pet==null){Application.Quit(3);yield break;}
   qaHands=true;Settings.handEnabled=true;Settings.handRequireV=true;lifeAfter=Time.unscaledTime+90;
   LockGestures();
   int errors=0;
   void Verify(bool ok,string test){if(!ok)errors++;Debug.Log("PALM "+test+" "+(ok?"PASS":"FAIL"));}
   var sample=new HandFrame{state="hand",x=.42f,y=.41f,px=.45f,py=.39f,gap=1,middleGap=1,victory=true};
   qaSample=sample;
   yield return new WaitForSecondsRealtime(.8f);
   Verify(!gestureAwake&&!hintVisible,"V ignored");
   sample.victory=false;sample.openPalm=sample.spread=true;
   yield return new WaitForSecondsRealtime(.15f);
   Verify(!gestureAwake&&!hintVisible,"brief palm ignored");
   qaSample=null;yield return new WaitForSecondsRealtime(.09f);
   qaSample=sample;yield return new WaitForSecondsRealtime(.25f);
   Verify(!gestureAwake,"broken hold ignored");
   yield return new WaitForSecondsRealtime(.22f);
   Verify(gestureAwake&&hintVisible&&palmCursor&&!handArmed&&!handGrip&&!Flicking,"palm lights cursor");
   sample.openPalm=sample.spread=false;sample.pointing=true;sample.fx=.47f;sample.fy=.41f;
   yield return new WaitForSecondsRealtime(.29f);
   Verify(gestureAwake&&hintVisible&&PointVisible,"pointing");
   qaSample=null;yield return new WaitForSecondsRealtime(.29f);
   Verify(gestureAwake&&!hintVisible,"brief tracking loss");
   yield return new WaitForSecondsRealtime(.55f);
   Verify(!gestureAwake&&!hintVisible,"auto lock");
   sample.pointing=false;sample.cocked=true;sample.middleGap=.16f;sample.mx=sample.px;sample.my=sample.py;qaSample=sample;
   yield return new WaitForSecondsRealtime(.45f);
   Verify(!loadVisible&&!hintVisible&&!gestureAwake,"no flick before wake");
   Settings.handRequireV=false;LockGestures();sample.cocked=false;sample.pointing=true;sample.middleGap=1;
   yield return new WaitForSecondsRealtime(.95f);
   Verify(hintVisible&&PointVisible,"direct mode");
   Verify(!Settings.handFingerTouch,"finger touch off by default");
   var center=HandFace();
   void AimAt(float x,float y){
    sample.fx=.1f+.8f*(center.x+FaceRadius*x)/W;
    sample.fy=.08f+.84f*(center.y+FaceRadius*y)/Ground();
   }
   AimAt(-.75f,-.86f);yield return new WaitForSecondsRealtime(.48f);
   Verify(!strokeActive&&!pokeArmed,"no stroke armed");
   AimAt(.75f,-.86f);yield return new WaitForSecondsRealtime(.43f);
   AimAt(1.7f,0);yield return new WaitForSecondsRealtime(.36f);
   Verify(!pokeArmed,"no poke armed");
   AimAt(.34f,0);yield return new WaitForSecondsRealtime(.48f);
   Verify(nextFingerTouch==0&&PointVisible,"no touch dispatched");
   ConfigureHands(new ControlRequest{action="hand_finger_touch",flag=true});
   AimAt(1.7f,0);yield return new WaitForSecondsRealtime(.36f);
   Verify(pokeArmed,"opt in enables poke");
   ConfigureHands(new ControlRequest{action="hand_finger_touch",flag=false});
   Verify(!pokeArmed&&!strokeActive,"disable clears pending contact");
   sample.pointing=false;sample.cocked=true;sample.mx=.1f+.8f*center.x/W;sample.my=.08f+.84f*center.y/Ground();
   Settings.handRequireV=true;LockGestures();
   sample.cocked=false;sample.spread=sample.openPalm=true;
   sample.px=sample.mx;sample.py=sample.my;sample.middleGap=1.1f;
   yield return new WaitForSecondsRealtime(.63f);
   Verify(gestureAwake,"wake before side flick");
   sample.openPalm=sample.spread=false;sample.cocked=true;sample.middleGap=.16f;
   sample.px-=.8f*(FaceRadius*FlickRadius+10)/W;
   sample.mx-=.19f;sample.x-=.13f;
   yield return new WaitForSecondsRealtime(.5f);
   Verify(flickLatch.Active&&Mathf.Abs(loadPoint.x-HandFace().x)<=FaceRadius*FlickRadius+4,"side palm edge snap");
   var locked=loadPoint;
   sample.mx+=.24f;sample.px+=.005f;
   yield return new WaitForSecondsRealtime(.12f);
   Verify(flickLatch.Active&&loadPoint==locked&&hintCenter==locked,"aim held despite fingertip motion");
   sample.cocked=false;sample.fired=true;sample.middleGap=1.1f;sample.openPalm=sample.spread=true;
   yield return new WaitForSecondsRealtime(.24f);
   Verify(Flicking,"spread release after lock");
   qaSample=null;yield return new WaitForSecondsRealtime(6);
   Verify(!Flicking&&mind.State=="Idle","flick returned");
   Verify(!SnapPalm(center+Vector2.left*(FaceRadius*FlickRadius+65),center,false,out _),"far palm rejected");
   Settings.handRequireV=false;LockGestures();
   sample.spread=sample.openPalm=sample.fired=false;sample.gap=.85f;
   sample.px=.1f+.8f*HandFace().x/W;sample.py=.08f+.84f*HandFace().y/Ground();
   qaSample=sample;yield return new WaitForSecondsRealtime(.92f);
   sample.gap=.12f;yield return new WaitForSecondsRealtime(.27f);
   Verify(handGrip&&!Flicking,"palm grab independent of flick");
   sample.gap=.95f;yield return new WaitForSecondsRealtime(.25f);
   Verify(!handGrip,"grab release");
   qaSample=null;
   // Repeated grabs using the high end of the calibrated open threshold.
   // Do not inject a convenient half-open frame between spread and pinch.
   Settings.handRequireV=true;Settings.handGrabClose=.345f;Settings.handGrabOpen=.66f;
   LockGestures();
   for(int pass=0;pass<3;pass++){
    yield return new WaitForSecondsRealtime(1.55f);
    sample.px=.1f+.8f*HandFace().x/W;sample.py=.08f+.84f*HandFace().y/Ground();
    sample.gap=.98f;sample.middleGap=1.25f;sample.spread=sample.openPalm=true;
    qaSample=sample;
    yield return new WaitForSecondsRealtime(.86f);
    Verify(handArmed&&!handGrip&&!Flicking,"spread ready "+pass);
    sample.spread=sample.openPalm=false;
    if(pass==1){
     sample.gap=.48f;yield return new WaitForSecondsRealtime(.40f);
    }
    sample.gap=.20f;
    if(pass==2){
     sample.pinchBlocked=true;yield return new WaitForSecondsRealtime(.16f);
     Verify(!handGrip,"depth veto during pinch");
     sample.pinchBlocked=false;
    }
    yield return new WaitForSecondsRealtime(.23f);
    Verify(handGrip&&!Flicking,"spread to pinch "+pass);
    sample.gap=1.0f;sample.spread=sample.openPalm=true;
    yield return new WaitForSecondsRealtime(.23f);
    Verify(!handGrip,"spread release "+pass);qaSample=null;
   }
   Settings.handRequireV=false;
   var gripReplay=System.IO.Path.Combine(Environment.GetEnvironmentVariable("MORI_TEST_PROFILE"),"grip-replay.tsv");
   if(System.IO.File.Exists(gripReplay)){
    Settings.handFlickTouch=.36156f;Settings.handFlickRelease=.77f;
    foreach(var line in System.IO.File.ReadLines(gripReplay)){
     if(string.IsNullOrWhiteSpace(line))continue;
     LockGestures();yield return new WaitForSecondsRealtime(1.6f);
     float until=Time.unscaledTime+8;
     while((Flicking||mind.State!="Idle")&&Time.unscaledTime<until)yield return null;
     var cells=line.Split('\t');var face=HandFace();
     bool grabbed=false,fired=false;
     float begin=Time.unscaledTime;
     for(int i=2;i<cells.Length&&!grabbed&&!fired;i++){
      while(Time.unscaledTime-begin<(i-2)*.04f)yield return null;
      if(cells[i]=="-")continue;
      var f=JsonUtility.FromJson<HandFrame>(cells[i]);
      f.state="hand";f.px=.1f+.8f*face.x/W+f.px/640;f.py=.08f+.84f*face.y/Ground()+f.py/480;
      f.fx=f.px;f.fy=f.py;
      ReceiveGesture(f,Time.unscaledTime);
      grabbed=handGrip;fired=Flicking;
     }
     var actual=grabbed?"grab":fired?"flick":"none";
     Debug.Log("PALM trajectory "+cells[0]+" "+actual+" elapsed="+(Time.unscaledTime-begin));
     Verify(actual==cells[1],"trajectory "+cells[0]);
     if(grabbed){ResetHands(true);yield return new WaitForSecondsRealtime(.3f);}
     while(Flicking)yield return null;
    }
   }
   var replay=System.IO.Path.Combine(Environment.GetEnvironmentVariable("MORI_TEST_PROFILE"),"flick-replay.tsv");
   if(System.IO.File.Exists(replay)){
    Settings.handFlickTouch=.36156f;Settings.handFlickRelease=.77f;
    foreach(string line in System.IO.File.ReadLines(replay)){
     if(string.IsNullOrWhiteSpace(line))continue;
     float until=Time.unscaledTime+10;
     while((Flicking||Time.unscaledTime<flickUntil||mind.State!="Idle"||FlickPause!=null)&&Time.unscaledTime<until)yield return null;
     LockGestures();yield return new WaitForSecondsRealtime(.62f);
     var face=HandFace();
     var f=new HandFrame{state="hand",px=.1f+.8f*face.x/W,py=.08f+.84f*face.y/Ground(),gap=1,middleGap=.18f,cocked=true};
     qaSample=f;
     yield return new WaitForSecondsRealtime(.24f);
     qaSample=null;
     var cells=line.Split('\t');
     Verify(flickLatch.Active,"replay locked "+cells[0]);
     bool grabbed=false;
     float begin=Time.unscaledTime;
     for(int i=1;i<cells.Length&&!Flicking;i++){
      while(Time.unscaledTime-begin<(i-1)*.04f)yield return null;
      var parts=cells[i].Split(',');
      if(parts.Length!=2)continue;
      f.middleGap=float.Parse(parts[0],System.Globalization.CultureInfo.InvariantCulture);
      f.gap=float.Parse(parts[1],System.Globalization.CultureInfo.InvariantCulture);
      f.cocked=f.middleGap<FlickTouch&&f.gap>f.middleGap+.09f;
      f.ambiguous=f.gap<.31f&&f.middleGap<=f.gap+.065f;
      ReceiveGesture(f,Time.unscaledTime);
      grabbed|=handGrip||handArmed;
     }
     Verify(Flicking&&!grabbed,"replay fired without grab "+cells[0]);
     yield return new WaitForSecondsRealtime(.2f);
    }
    while(Flicking)yield return null;
   }
   Debug.Log("PALM errors="+errors);Application.Quit(errors);
  }
  IEnumerator FilmFlick(string path){
   yield return new WaitForSecondsRealtime(3);
   if(!desktop.HasStartupVirtualDesktop||Settings.avatarId!="builtin"||!Coordinated||pet==null){
    Debug.LogError("FILM desktop/avatar/core");Application.Quit(3);yield break;
   }
   qaHands=true;Settings.handEnabled=true;Settings.handRequireV=false;lifeAfter=Time.unscaledTime+120;
   yield return new WaitForSecondsRealtime(.65f);
   int h=Mathf.Min(Screen.height,(int)(390*Scale))&~1,w=h,x=Mathf.Clamp((int)(feet.x*Scale)-w/2,0,Screen.width-w);
   var frame=new Texture2D(w,h,TextureFormat.RGBA32,false);
   Debug.Log($"FILM {Screen.width} {Screen.height} {x} {w} {h} avatar={Settings.avatarId}");
   using(var log=new System.IO.StreamWriter(System.IO.Path.Combine(path,"frames.tsv")))
   using(var writer=new SpeechFrameWriter(System.IO.Directory.CreateDirectory(System.IO.Path.Combine(path,"Frames")).FullName,log)){
    float start=Time.realtimeSinceStartup,ready=start+.6f,last=-1;
    int shot=0,count=0;bool active=false;
    var end=new WaitForEndOfFrame();
    while(Time.realtimeSinceStartup-start<32){
     yield return end;
     float now=Time.realtimeSinceStartup;
     if(Flicking){active=true;qaSample=null;}
     else if(active){active=false;count++;ready=now+1.36f;Debug.Log($"FILM done {count} {flickMood} {feet}");}
     if(count==3&&now>=ready)break;
     if(!Flicking&&count<3&&now>=ready){
      float px=.1f+.8f*(HandFace().x+FaceRadius*(count==1?.32f:-.32f))/W,py=.08f+.84f*HandFace().y/Ground();
      bool charge=now-ready<.52f;
      qaSample=new HandFrame{state="hand",px=px,py=py,x=px,y=py,gap=.85f,middleGap=charge?.16f:1.1f,mx=px,my=py,cocked=charge,fired=!charge};
      if(now-ready>1){Debug.Log("FILM retry "+FlickPause+" "+mind.State);ready=now+.4f;qaSample=null;}
     }
     if(now-last<.021f)continue;
     last=now;frame.ReadPixels(new Rect(x,0,w,h),0,0,false);shot++;
     writer.Add(shot,frame.GetRawTextureData(),FormattableString.Invariant($"{shot} {now-start:F4} {flickPhase} {feet.x:F2} {feet.y:F2} {flickSize:F3} {flickMood??"-"} {flickFace??"-"} {flickRise:F2} {flickRun:F2} {shadowOpacity:F2} {motions.Walking}"));
    }
   }
   Destroy(frame);qaSample=null;Application.Quit();
  }
  bool qaHands;
  HandFrame qaSample;
  IEnumerator TouchScene(int round){
   if(!desktop.HasStartupVirtualDesktop||Settings.avatarId!="builtin"||!Coordinated||string.IsNullOrEmpty(Environment.GetEnvironmentVariable("MORI_TEST_PROFILE")))throw new InvalidOperationException("isolated test only");
   qaHands=true;Settings.handEnabled=true;Settings.handRequireV=false;lifeAfter=Time.unscaledTime+120;
   var seq=(Environment.GetEnvironmentVariable("SO1MATE_QA_TOUCH_SEQUENCE")??"fgspspf-").ToCharArray();
   char kind=round<=seq.Length?seq[round-1]:'-';
   IEnumerator Feed(float seconds,float gap,float mid,float from,float to,float y,float up=0){
    var face=HandFace();var radius=FaceRadius;float start=Time.unscaledTime;
    while(Time.unscaledTime-start<seconds){
     float u=(Time.unscaledTime-start)/seconds;
     float px=.1f+.8f*face.x/W,py=.08f+.84f*face.y/Ground();
     qaSample=new HandFrame{state="hand",px=px,py=py,x=px,y=py-up*u,gap=gap,middleGap=mid,mx=px,my=py,
      cocked=mid<.30f,fired=mid>.8f,pointing=kind=='s'||kind=='p',
      fx=px+.8f*radius*Mathf.Lerp(from,to,u)/W,fy=py+.84f*radius*y/Ground()};
     yield return null;
    }
   }
   float until=Time.unscaledTime+12;
   while((FlickPause!=null||Time.unscaledTime<handCooldown||Time.unscaledTime<nextFingerTouch)&&Time.unscaledTime<until)yield return null;
   yield return new WaitForSecondsRealtime(.4f);
   Debug.Log("D7 begin "+round+" "+kind+" "+mind.State+" block="+FingerPause);
   if(kind=='f'){
    yield return Feed(.68f,.85f,.16f,0,0,0);yield return Feed(.26f,.85f,1.1f,0,0,0);
   }else if(kind=='g'){
    yield return Feed(.46f,.93f,1,0,0,0);yield return Feed(.56f,.16f,1,0,0,0,.115f);
    Debug.Log("D7 grip="+handGrip);yield return Feed(.32f,.93f,1,0,0,0);
   }else if(kind=='s'){
    yield return Feed(.37f,.9f,1,-.78f,-.78f,-1);yield return Feed(.56f,.9f,1,-.78f,.81f,-1);
   }else if(kind=='p'){
    yield return Feed(.39f,.9f,1,1.6f,1.6f,0);yield return Feed(.26f,.9f,1,1.6f,.3f,0);yield return Feed(.33f,.9f,1,.3f,.3f,0);
   }
   qaSample=null;StopFinger();
   yield return new WaitForSecondsRealtime(kind=='f'?4.45f:kind=='g'?2.6f:1.45f);
   Debug.Log("D7 result "+round+" "+string.Join(" | ",ReadFrame().touch??Array.Empty<string>()));
  }
  bool qaDrive;
  float qaBusyUntil;
  IEnumerator DriveScene(int round){
   if(!desktop.HasStartupVirtualDesktop||Settings.avatarId!="builtin"||!Coordinated||string.IsNullOrEmpty(Environment.GetEnvironmentVariable("MORI_TEST_PROFILE")))throw new InvalidOperationException("P7B isolated QA only");
   if(round==1){
    qaDrive=true;testingShare=true;Settings.shareLife=true;mind.Autonomous=true;lifeAfter=0;
    float until=Time.unscaledTime+172,next=0;
    string prev=null;
    while(Time.unscaledTime<until&&shareOutcome!="shown"){
     var v=CurrentLifeView;
     string key=v?.drive+" "+v?.drivePhase+" "+v?.opportunity+" "+living?.choice?.kind+" "+shareOutcome;
     if(key!=prev||Time.unscaledTime>=next){
      Debug.Log($"B7 t={Time.unscaledTime:0.0} {key} urge={v?.urgency:F2} cause={v?.driveReason} appraisal={v?.appraisal} busy={Time.unscaledTime<qaBusyUntil} available={ShareEligible} idle={desktopObservation?.idleSeconds} state={mind.State}");
      prev=key;next=Time.unscaledTime+10;
     }
     if(shareOutcome!=null&&shareOutcome!="pending")break;
     yield return null;
    }
    Debug.Log($"B7 outreach outcome={shareOutcome} count={Settings.shareCount} budget={ShareBudget}");
    yield return new WaitForSecondsRealtime(2);
   }
   if(round==3||round==5){
    var pos=BackGripOnScreen();
    liftCheckRunning=true;BeginDrag(pos);UpdateDrag(pos+new Vector2(31,-53));
    yield return new WaitForSecondsRealtime(.65f);EndDrag();liftCheckRunning=false;
    yield return new WaitForSecondsRealtime(1.9f);
   }
   if(round==6){
    var limit=Time.unscaledTime+48;
    while(Time.unscaledTime<limit&&living?.entry==null)yield return null;
   }
   var view=CurrentLifeView;
   Debug.Log($"B7 turn={round} focus={view?.drive} phase={view?.drivePhase} reason={view?.driveReason} emotion={Feeling?.feeling} appraisal={view?.appraisal} count={Settings.shareCount} activity={living?.entry?.action}");
  }
 }
}
