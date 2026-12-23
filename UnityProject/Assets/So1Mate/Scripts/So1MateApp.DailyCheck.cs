using System;
using System.Collections;
using System.IO;
using UnityEngine;
namespace Mori {
 public sealed partial class So1MateApp {
  bool dailyTestSeat;
  IEnumerator FilmDaily(string folder){
   yield return new WaitForSecondsRealtime(2);
   if(!desktop.HasStartupVirtualDesktop||!overlay||!desktop.IsolatedContact){Debug.LogError("Daily requires isolated desktop");Application.Quit(2);yield break;}
   Settings.allowFullscreenActivity=true;Settings.autonomous=mind.Autonomous=false;
   Settings.quietHours=false;Settings.windows=false;Settings.focus=false;mind.Quiet=false;
   lifeAfter=Time.unscaledTime+800;
   string model=Environment.GetEnvironmentVariable("MORI_SEAT_TEST_AVATAR");
   if(!string.IsNullOrEmpty(model)){
    ImportAvatar(model);
    yield return null;
    float timeout=Time.unscaledTime+24;
    while(avatarLoading&&Time.unscaledTime<timeout)yield return null;
    if(avatarLoading||Settings.avatarId=="builtin"){Debug.LogError("DAILY model fail");Application.Quit(3);yield break;}
   }
   yield return new WaitForSecondsRealtime(1);
   Debug.Log("DAILY rig "+memory.Avatar(Settings.avatarId).name);
   var cam=new GameObject("Daily isolated character capture").AddComponent<Camera>();
   cam.CopyFrom(camera3d);cam.enabled=false;cam.backgroundColor=new Color(.83f,.9f,.93f,1);
   cam.clearFlags=CameraClearFlags.SolidColor;
   var rt=new RenderTexture(600,660,24){antiAliasing=4};rt.Create();
   cam.targetTexture=rt;cam.aspect=600f/660;
   var picture=new Texture2D(600,660,TextureFormat.RGB24,false);
   var end=new WaitForEndOfFrame();
   Time.captureFramerate=30;
   int errors=0;
   float baseline=W*(model==null?.30f:.70f);
   for(int n=1;n<=18;n++){
    EndDaily("interrupted");ClearSeat();dailyTestSeat=false;pet.GuideArm=Vector2.zero;
    taskRunning=false;carrying=false;holdDialoguePose=false;mind.Autonomous=false;
    feet=goal=new Vector2(baseline,Ground());controlsVisible=false;mind.Set("Idle","Daily QA",90);
    if(n==15||n==16){
     dailyTestSeat=true;
     StartWindowSeat(IntPtr.Zero,"QA ledge",new Rect(baseline-180,Ground()-60,360,90),baseline);
    }
    for(int z=0;z<(dailyTestSeat?38:n>=10&&n<=13?27:13);z++)yield return null;
    float scale=pet.Root.lossyScale.x;
    float mid=baseline;
    if(n==12)mid+=24;
    if(n==10)mid+=17;
    if(n==11)mid+=24;
    if(n==7)mid+=lifeSide*6;
    float bottom=feet.y;
    var owner=new ResponseRecord{id=Guid.NewGuid().ToString("N"),action="daily."+n};
    bool start=false;
    if(n==1){
     var pre=PlanGestures("聊聊");
     var actor=new ResponseRecord{action="daily.5",id=Guid.NewGuid().ToString("N")};
     start=ApplyChatGesture(pre,null,actor.action,actor);
     for(int z=0;z<18;z++)yield return null;
     desktopEditing=true;desktopEditorSession="interruption";
     var signal=new ControlRequest{action="desktop_editor_draft",id=desktopEditorSession,voiceStartedTicks=DateTime.UtcNow.Ticks,voiceCapturing=true};
     ObserveVoice(signal);
     start&=actor.actionResult=="interrupted"&&dailyId==1;
     signal.voiceCapturing=false;ObserveVoice(signal);
     desktopEditing=false;desktopEditorSession=null;
     recentRoleMotions.Remove("daily.5");
    }else if(n==14){
     taskRunning=true;goal=new Vector2(baseline+110,Ground());mind.Set("Deliver","QA",60);
     liftCheckRunning=true;
    }else if(n==13){
     pet.GuideArm=new Vector2(.98f,.22f);
    }else if(n==10||n==11){
     start=StartDialogueWalk(new DialogueWalkOption{id=MoveRight,target=baseline+(n==10?82:48)},owner);
    }else if(n==12)start=StartDaily(n,null,null,1);
    else {
     var plan=PlanGestures("聊聊");
     var hint=plan.actions.Find(x=>x.id==owner.action);
     if(hint!=null)start=ApplyChatGesture(plan,null,hint.id,owner);
    }
    int frames=n==14?114:n==13?94:n==10?45:n==11?68:n==12?38:Mathf.CeilToInt(dailyPose.Length*30)+7;
    bool seen=false;float maxAngle=0;var head=pet.HeadLocalRotation;
    for(int f=0;f<frames;f++){
     if(n==13&&f==28)start=StartDaily(13,null,null,1);
     if(n==14){
      if(f==5)BeginDrag(BackGripOnScreen());
      if(f>=6&&f<32)UpdateDrag(grabMouse+new Vector2(-28,-100)*Mathf.Clamp01((f-5)/11f));
      if(f==32){EndDrag();liftCheckRunning=false;}
     }
     yield return end;
     seen|=pet.daily!=null&&dailyId==n;
     maxAngle=Mathf.Max(maxAngle,Quaternion.Angle(head,pet.HeadLocalRotation));
     float span=Mathf.Max(1.8f*scale,n==14?1.72f:n>=10&&n<=12?1.25f:0);
     cam.orthographicSize=span;
     var aim=World(new Vector2(n==14?Mathf.Lerp(mid,feet.x,.73f):mid,bottom));
     cam.transform.position=new Vector3(aim.x,aim.y+(n==14?1.32f:dailyTestSeat?1.07f:1.40f)*scale,-12);
     if(dailyTestSeat){
      windowSurface.position=aim+new Vector3(0,-.06f*scale,1);
      windowSurface.localScale=new Vector3(2.63f,.12f*scale,.04f);windowSurface.gameObject.SetActive(true);
     }
     cam.Render();
     if(dailyTestSeat)windowSurface.gameObject.SetActive(false);
     var old=RenderTexture.active;RenderTexture.active=rt;
     picture.ReadPixels(new Rect(0,0,600,660),0,0,false);
     RenderTexture.active=old;
     File.WriteAllBytes(Path.Combine(folder,$"A{n:00}-{f:000}.jpg"),picture.EncodeToJPG(95));
    }
    if(n==1)start&=dailyId==0;
    if(n==10){start&=feet.x>baseline+4;FinishDialogueWalk(false);}
    if(n==11)start&=owner.movementResult=="arrived"&&Mathf.Abs(feet.x-baseline-48)<3;
    if(n==14)start=feet.x>baseline+90&&!dragging;
    bool pass=start&&seen&&(!dailyTestSeat||perched&&Mathf.Abs(feet.y-bottom)<2)&&
      (n==1||n>=10&&n<=14||owner.actionResult=="completed");
    if(!pass)errors++;
    Debug.Log($"DAILY {n} pass={pass} start={start} seen={seen} head={maxAngle:F1} state={mind.State} dx={feet.x-baseline:F1} scale={scale} frames={frames} result={owner.actionResult}");
   }
   void CheckExtra(string key,bool ok){
    if(!ok)errors++;
    Debug.Log($"DAILY extra {key} pass={ok}");
   }
   desktopEditing=true;desktopEditorSession="rejected";
   var rejected=new ControlRequest{action="desktop_editor_draft",id=desktopEditorSession,voiceStartedTicks=DateTime.UtcNow.Ticks,voiceCapturing=true};
   ObserveVoice(rejected);rejected.voiceCapturing=false;rejected.voiceUnclear=true;ObserveVoice(rejected);
   CheckExtra("voice_unclear",dailyId==3);
   desktopEditing=false;desktopEditorSession=null;
   EndDaily("interrupted");
   recentRoleMotions.Remove("daily.7");
   var pinned=PlanGestures("安慰一下我，别靠近");
   var guard=new ResponseRecord{id=Guid.NewGuid().ToString("N"),action="daily.7"};
   var fixedX=feet.x;
   bool played=ApplyChatGesture(pinned,null,guard.action,guard);
   for(int z=0;z<76;z++)yield return null;
   CheckExtra("keep_position",Mathf.Abs(fixedX-feet.x)<.01f&&(!played||guard.actionResult=="completed"));
   CheckExtra("still",!PlanGestures("先别动").actions.Exists(m=>m.variant?.adapter=="daily"));
   Debug.Log($"DAILY pinned played={played} dx={feet.x-fixedX}");
   Time.captureFramerate=0;cam.targetTexture=null;rt.Release();Destroy(cam.gameObject);Destroy(picture);
   Debug.Log("DAILY errors="+errors);Application.Quit(errors);
  }
 }
}