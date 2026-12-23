using System;
using System.Collections;
using System.IO;
using UnityEngine;
namespace Mori {
 public sealed partial class So1MateApp {

  IEnumerator FilmNext(string folder){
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
    if(avatarLoading||Settings.avatarId=="builtin"){Debug.LogError("NEXT model fail");Application.Quit(3);yield break;}
   }
   yield return new WaitForSecondsRealtime(1);
   Debug.Log("NEXT rig "+memory.Avatar(Settings.avatarId).name);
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
   for(int n=1;n<=10;n++){
    if(dialogueWalk!=null)FinishDialogueWalk(false);
    if(motions.Busy)motions.Stop();
    EndDaily("interrupted");ClearSeat();dailyTestSeat=false;pet.GuideArm=Vector2.zero;
    taskRunning=false;carrying=false;holdDialoguePose=false;mind.Autonomous=false;
    focusEdgePhase=FocusEdgePhase.None;Settings.focus=false;mind.Quiet=false;eightPointer=null;
    pointAtUntil=0;studyLevel=0;studyStart=-1;
    feet=goal=new Vector2(baseline,Ground());controlsVisible=false;mind.Set("Idle","QA",90);
    bool seated=n==8||n==9||n==10;
    if(seated){
     dailyTestSeat=true;
     StartWindowSeat(IntPtr.Zero,"QA ledge",new Rect(baseline-180,Ground()-60,360,90),baseline);
    }
    for(int z=0;z<(seated?58:38);z++)yield return null;
    float scale=pet.Root.lossyScale.x;
    int id=n==9?25:n==10?26:n+22;
    var owner=new ResponseRecord{id=Guid.NewGuid().ToString("N"),action="daily."+id};
    var plan=PlanGestures("聊聊");
    var entry=plan.actions.Find(x=>x.id==owner.action);
    bool auto=n==1||n==2||n==8;
    bool start=entry!=null&&entry.cues!=null&&entry.cues.Length>0;
    if(auto){
     Settings.autonomous=mind.Autonomous=true;
     if(n==2){desktopEditing=true;desktopEditorDeadline=Time.unscaledTime+10;typingAt=Time.time-1.2f;}
     else{casualDue=Time.time+.12f;casualNext=0;casualSeat=perched;}
    }else{
     currentResponse=owner;
     start=start&&TryNamedChatGesture(entry.label);
    }
    float bottom=seated?Ground()-60:Ground();
    int frames=Mathf.CeilToInt(Everyday.Duration(-id)*30)+15;
    float biggest=0;bool seen=false;
    var initial=pet.HeadLocalRotation;
    for(int f=0;f<frames;f++){
     yield return end;
     seen|=dailyId==id;
     if(auto&&f==10)Settings.autonomous=mind.Autonomous=false;
     biggest=Mathf.Max(biggest,Quaternion.Angle(initial,pet.HeadLocalRotation));
     if(n>8)continue;
     cam.orthographicSize=1.89f*scale;
     var aim=World(new Vector2(baseline,bottom));
     cam.transform.position=new Vector3(aim.x,aim.y+(seated?.90f:1.43f)*scale,-12);
     if(seated){
      marker.gameObject.SetActive(true);
      marker.position=aim+new Vector3(0,-.06f*scale,1);
      marker.localScale=new Vector3(2.63f,.12f*scale,.04f);
     }
     cam.Render();marker.gameObject.SetActive(false);
     var old=RenderTexture.active;RenderTexture.active=rt;
     picture.ReadPixels(new Rect(0,0,600,660),0,0,false);
     RenderTexture.active=old;
     File.WriteAllBytes(Path.Combine(folder,$"A{n:00}-{f:000}.jpg"),picture.EncodeToJPG(95));
    }
    bool ok=start&&seen&&dailyId==0&&(auto||owner.actionResult=="completed")&&perched==seated&&Mathf.Abs(feet.x-baseline)<1;
    currentResponse=null;desktopEditing=false;Settings.autonomous=mind.Autonomous=false;
    if(!ok)errors++;
    Debug.Log($"NEXT {n} pass={ok} start={start} seen={seen} state={mind.State} head={biggest:F1} action={owner.actionResult} auto={auto} label={entry?.label}");
   }
   ClearSeat();dailyTestSeat=false;mind.Set("Idle","QA",90);
   for(int z=0;z<45;z++)yield return null;
   var cancel=new ResponseRecord{id=Guid.NewGuid().ToString("N"),action="daily.27"};
   currentResponse=cancel;
   bool playing=TryNamedChatGesture("远远招手");
   for(int z=0;z<34;z++)yield return null;
   bool started=playing&&dailyId==27;
   InterruptBodyChannels("voice_start");
   yield return null;
   bool stopped=started&&dailyId==0&&cancel.actionResult=="interrupted";
   if(!stopped)errors++;
   Debug.Log($"NEXT 11 pass={stopped} started={started} interrupted={cancel.actionResult}");
   Debug.Log($"NEXT errors={errors}");Application.Quit(errors);
  }
 }
}
