using System;
using System.Collections;
using System.IO;
using UnityEngine;
namespace Mori {
 public sealed partial class So1MateApp {
  bool gaitCheckJog;
  IEnumerator FilmGait(string folder){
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
    if(avatarLoading||Settings.avatarId=="builtin"){Debug.LogError("GAIT model fail");Application.Quit(3);yield break;}
   }
   yield return new WaitForSecondsRealtime(1);
   Debug.Log("GAIT rig "+memory.Avatar(Settings.avatarId).name);
   var cam=new GameObject("Daily isolated character capture").AddComponent<Camera>();
   cam.CopyFrom(camera3d);cam.enabled=false;cam.backgroundColor=new Color(.83f,.9f,.93f,1);
   cam.clearFlags=CameraClearFlags.SolidColor;
   var rt=new RenderTexture(600,660,24){antiAliasing=4};rt.Create();
   cam.targetTexture=rt;cam.aspect=600f/660;
   var picture=new Texture2D(600,660,TextureFormat.RGB24,false);
   var end=new WaitForEndOfFrame();
   Time.captureFramerate=30;
   int errors=0;

   using var report=new StreamWriter(Path.Combine(folder,"stride.csv"));
   report.WriteLine("test,frame,travel,rootYaw,xL,yL,xR,yR,pitch,walk,elbow,knee,tail");
   var ticks=new Transform[9];
   for(int i=0;i<ticks.Length;i++){
    ticks[i]=Instantiate(windowSurface);
    ticks[i].gameObject.SetActive(false);
   }
   float baseline=W*(model==null?.23f:.55f);
   for(int n=1;n<=6;n++){
    EndDaily("interrupted");ClearSeat();dailyTestSeat=false;pet.GuideArm=Vector2.zero;
    taskRunning=false;carrying=false;holdDialoguePose=false;mind.Autonomous=false;
    feet=goal=new Vector2(baseline,Ground());controlsVisible=false;mind.Set("Idle","QA",90);
    for(int z=0;z<22;z++)yield return null;
    float scale=pet.Root.lossyScale.x;
    var owner=new ResponseRecord{id=Guid.NewGuid().ToString("N")};
    bool start=true;
    if(n<=2){
     gaitCheckJog=n==2;
     start=StartDialogueWalk(new DialogueWalkOption{id=MoveRight,target=baseline+(n==1?136:337)},owner);
    }
    if(n==3)motions.Play(3,Debug.LogWarning);
    if(n==4){
     dailyTestSeat=true;
     StartWindowSeat(IntPtr.Zero,"QA ledge",new Rect(baseline-180,Ground()-60,360,90),baseline);
    }
    if(n==5)start=TryDesktopRestCommand("趴一会儿",out _);
    if(n==6)start=TryDesktopRestCommand("坐下",out _);
    bool seen=false;
    int frames=n==1?132:n==2?119:n==3?98:n==4?168:n==5?290:240;
    for(int f=0;f<frames;f++){
     yield return end;
     seen|=n<=2?motions.Walking:n==4?perched:motions.ManualBusy;
     var rig=motions.VisibleHumanoid;
     Vector3 Pos(HumanBodyBones b)=>95*(rig.GetBoneTransform(b).position-World(new Vector2(baseline,Ground())));
     var l=Pos(HumanBodyBones.LeftFoot);var r=Pos(HumanBodyBones.RightFoot);
     report.WriteLine($"{n},{f},{feet.x-baseline:F3},{pet.Root.eulerAngles.y:F2},{l.x:F3},{l.y:F3},{r.x:F3},{r.y:F3},{rig.GetBoneTransform(HumanBodyBones.Head).eulerAngles.x:F1},{motions.Walking},{Pos(HumanBodyBones.LeftLowerArm).y:F3},{Pos(HumanBodyBones.LeftLowerLeg).y:F3},{(motions.VisibleTail==null?0:(motions.VisibleTail.LowestJoint-World(feet).y)*95):F2}");
     cam.orthographicSize=(n==5?1.91f:1.82f)*scale;
     var aim=World(new Vector2(feet.x,n==4?Ground()-60:Ground()));
     cam.transform.position=new Vector3(aim.x,aim.y+(n==4?.90f:n==5?1.32f:1.41f)*scale,-12);
     if(dailyTestSeat){
      windowSurface.position=aim+new Vector3(0,-.06f*scale,1);
      windowSurface.localScale=new Vector3(2.63f,.12f*scale,.04f);windowSurface.gameObject.SetActive(true);
     }
     if(n<3){
      foreach(var tick in ticks)tick.gameObject.SetActive(false);
      for(int j=0;j<ticks.Length;j++){
       ticks[j].position=aim+new Vector3((j-4)*.36f-Mathf.Repeat((feet.x-baseline)/95,.36f),-.061f,1);
       ticks[j].localScale=new Vector3(.085f,.012f,.008f);
       ticks[j].gameObject.SetActive(true);
      }
     }
     cam.Render();
     if(n<3)foreach(var tick in ticks)tick.gameObject.SetActive(false);
     if(dailyTestSeat)windowSurface.gameObject.SetActive(false);
     var old=RenderTexture.active;RenderTexture.active=rt;
     picture.ReadPixels(new Rect(0,0,600,660),0,0,false);
     RenderTexture.active=old;
     File.WriteAllBytes(Path.Combine(folder,$"A{n:00}-{f:000}.jpg"),picture.EncodeToJPG(94));
    }
    bool ok=start&&seen&&(n>2||owner.movementResult=="arrived")&&(n!=5||activeDesktopRest==null);
    if(!ok)errors++;
    report.Flush();
    Debug.Log($"GAIT {n} pass={ok} seen={seen} travel={feet.x-baseline} result={owner.movementResult} scale={scale}");
    gaitCheckJog=false;
    if(dialogueWalk!=null)FinishDialogueWalk(false);
    if(motions.Busy)motions.Stop();
   }
   ClearSeat();dailyTestSeat=false;
   feet=goal=new Vector2(baseline,Ground());mind.Set("Idle","QA",90);
   for(int z=0;z<18;z++)yield return null;
   TryDesktopRestCommand("趴下",out _);
   for(int z=0;z<100;z++)yield return null;
   var checkpoint=activity;
   var when=motions.Playback?.normalizedTime??0;
   var pos=BackGripOnScreen();liftCheckRunning=true;
   BeginDrag(pos);UpdateDrag(pos+new Vector2(30,-68));
   for(int z=0;z<12;z++)yield return null;
   EndDrag();liftCheckRunning=false;
   float deadline=Time.realtimeSinceStartup+7;
   while(activity?.resumed!=true&&Time.realtimeSinceStartup<deadline)yield return null;
   bool resumed=checkpoint!=null&&checkpoint.prone&&checkpoint.resumed&&checkpoint==activity&&
    proneDesktopRest&&motions.Playback?.normalizedTime>=when;
   Debug.Log($"GAIT prone-resume={resumed} negotiated={ActivityEnabled} previous={when} now={motions.Playback?.normalizedTime} stage={checkpoint?.phase} reason={checkpoint?.reason}");
   if(!resumed)errors++;
   if(motions.Busy)motions.Stop();
   foreach(float size in new[]{.38f,.75f}){
    feet=goal=new Vector2(W*.58f,Ground());mind.Set("Idle","QA",90);
    pet.SetDesktopSize(size);motions.RefreshTailScale();motions.SetFacing(24);pet.SetFacing(24);
    for(int z=0;z<20;z++)yield return null;
    var owner=new ResponseRecord{id=Guid.NewGuid().ToString("N")};
    StartDialogueWalk(new DialogueWalkOption{id=MoveLeft,target=feet.x-125},owner);
    bool walked=false;
    for(int f=0;f<141;f++){yield return end;walked|=motions.Walking;}
    bool pass=walked&&owner.movementResult=="arrived";
    if(!pass)errors++;
    Debug.Log($"GAIT left size={size} pass={pass}");
   }
   Debug.Log($"GAIT errors={errors}");
   Application.Quit(errors);
  }
 }
}
