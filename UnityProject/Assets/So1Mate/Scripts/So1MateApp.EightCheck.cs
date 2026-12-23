using System;
using System.Collections;
using System.IO;
using UnityEngine;
namespace Mori {
 public sealed partial class So1MateApp {
  Vector2? eightPointer;
  IEnumerator FilmEight(string folder){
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
    if(avatarLoading||Settings.avatarId=="builtin"){Debug.LogError("EIGHT model fail");Application.Quit(3);yield break;}
   }
   yield return new WaitForSecondsRealtime(1);
   Debug.Log("EIGHT rig "+memory.Avatar(Settings.avatarId).name);
   var cam=new GameObject("Daily isolated character capture").AddComponent<Camera>();
   cam.CopyFrom(camera3d);cam.enabled=false;cam.backgroundColor=new Color(.83f,.9f,.93f,1);
   cam.clearFlags=CameraClearFlags.SolidColor;
   var rt=new RenderTexture(600,660,24){antiAliasing=4};rt.Create();
   cam.targetTexture=rt;cam.aspect=600f/660;
   var picture=new Texture2D(600,660,TextureFormat.RGB24,false);
   var end=new WaitForEndOfFrame();
   Time.captureFramerate=30;
   int errors=0;

   float baseline=W*(model==null?.31f:.65f);
   int side=model==null?1:-1;
   var marker=Instantiate(windowSurface);
   marker.gameObject.SetActive(false);
   for(int n=1;n<=8;n++){
    if(dialogueWalk!=null)FinishDialogueWalk(false);
    if(motions.Busy)motions.Stop();
    EndDaily("interrupted");ClearSeat();dailyTestSeat=false;pet.GuideArm=Vector2.zero;
    taskRunning=false;carrying=false;holdDialoguePose=false;mind.Autonomous=false;
    focusEdgePhase=FocusEdgePhase.None;Settings.focus=false;mind.Quiet=false;eightPointer=null;
    pointAtUntil=0;studyLevel=0;studyStart=-1;
    feet=goal=new Vector2(baseline,Ground());controlsVisible=false;mind.Set("Idle","QA",90);
    if(n==6){
     dailyTestSeat=true;
     StartWindowSeat(IntPtr.Zero,"QA ledge",new Rect(baseline-180,Ground()-60,360,90),baseline);
    }
    for(int z=0;z<(n==6?58:38);z++)yield return null;
    float scale=pet.Root.lossyScale.x;
    var owner=new ResponseRecord{id=Guid.NewGuid().ToString("N")};
    bool start=true,seen=false;
    float bottom=n==6?Ground()-60:Ground();
    int id=n==4?19:n==5?20:n==6?21:0;
    if(n==1){
     Settings.focus=true;focusEdgePhase=FocusEdgePhase.Tucked;focusEdgeSide=side;
     focusPeek=0;focusPeekUntil=0;
     feet.x=FocusSideX(-FocusBodyHeight*.68f);
     mind.Set("FocusTucked","QA",90);
     eightPointer=new Vector2(W*.5f,0);
     for(int z=0;z<15;z++)yield return null;
    }
    if(n==3)start=StartDialogueWalk(new DialogueWalkOption{id=MoveRight,target=baseline+146},owner);
    if(id>0){
     owner.action="daily."+id;
     var plan=PlanGestures("聊聊");
     var entry=plan.actions.Find(x=>x.id==owner.action);
     currentResponse=owner;
     start=entry!=null&&TryNamedChatGesture(entry.label);
    }
    if(n==7)start=TryDesktopRestCommand("趴一会儿",out _);
    int frames=n switch{1=>107,2=>98,3=>122,4=>81,5=>102,6=>137,7=>287,_=>129};
    float biggest=0;
    var initial=pet.HeadLocalRotation;
    for(int f=0;f<frames;f++){
     if(n==1){
      eightPointer=f>=9&&f<51?new Vector2(FocusSideX(4),FocusEdgeMarker(4).center.y):new Vector2(W*.5f,0);
     }
     if(n==2){
      iconPoint=new Vector2(baseline+side*scale*103,Ground()-scale*(54+13*Mathf.Sin(f*.093f)));
      if(f>=7&&f<74)pointAtUntil=Time.time+.06f;
     }
     if(n==3&&f==69)StopDialogueTravelForTurn("听我讲个事情");
     if(n==7&&f==80){desktopEditing=true;desktopEditorDeadline=Time.unscaledTime+2;}
     if(n==7&&f==96)desktopEditing=false;
     if(n==8){
      if(f==10){liftCheckRunning=true;BeginDrag(BackGripOnScreen());}
      if(f>=11&&f<=85)UpdateDrag(grabMouse+new Vector2(34*Mathf.Sin((f-11)*.098f)*Mathf.Clamp01((50-f)/13f),-103*Mathf.SmoothStep(0,1,Mathf.Clamp01((f-10)/12f))));
      if(f==86){EndDrag();liftCheckRunning=false;}
     }
     yield return end;
     seen|=n switch{1=>focusPeek>.96f,2=>studyLevel>.94f,3=>dailyId==22,7=>motions.RestingOnSide,8=>dragging&&moved,_=>dailyId==id};
     biggest=Mathf.Max(biggest,Quaternion.Angle(initial,pet.HeadLocalRotation));
     cam.orthographicSize=n==8?1.65f:(n==7?2.0f:1.86f)*scale;
     float x=n==1?FocusSideX(.57f*scale*95):n==3?Mathf.Lerp(baseline+36,feet.x,.26f):baseline;
     var aim=World(new Vector2(x,bottom));
     cam.transform.position=new Vector3(aim.x,aim.y+(n==6?.84f:n==8?1.78f:n==7?1.28f:1.39f)*scale,-12);
     if(n==1||n==2||n==6){
      marker.gameObject.SetActive(n!=2||f>=5&&f<75);
      if(n==1){
       marker.position=World(new Vector2(FocusSideX(-1.13f*scale*95),Ground()))+new Vector3(0,0,-3);
       marker.localScale=new Vector3(2.26f*scale,6,.04f);
      }else if(n==2){
       marker.position=World(iconPoint)+Vector3.forward;
       marker.localScale=new Vector3(.103f,.103f,.015f);
      }else{
       marker.position=aim+new Vector3(0,-.06f*scale,1);
       marker.localScale=new Vector3(2.63f,.12f*scale,.04f);
      }
     }
     cam.Render();marker.gameObject.SetActive(false);
     var old=RenderTexture.active;RenderTexture.active=rt;
     picture.ReadPixels(new Rect(0,0,600,660),0,0,false);
     RenderTexture.active=old;
     File.WriteAllBytes(Path.Combine(folder,$"A{n:00}-{f:000}.jpg"),picture.EncodeToJPG(95));
    }
    bool ok=start&&seen&&(id==0||owner.actionResult=="completed")&&(n!=6||perched)&&
     (n!=3||owner.movementResult=="interrupted"&&feet.x<baseline+140)&&(n!=7||activeDesktopRest==null)&&
     (n!=1||focusPeek<.08f)&&(n!=8||!dragging&&mind.State!="Fall");
    if(id>0)currentResponse=null;
    if(!ok)errors++;
    Debug.Log($"EIGHT {n} pass={ok} start={start} seen={seen} state={mind.State} delta={feet.x-baseline:F1} head={biggest:F1} action={owner.actionResult} move={owner.movementResult}");
   }
   Debug.Log($"EIGHT errors={errors}");Application.Quit(errors);
  }
 }
}
