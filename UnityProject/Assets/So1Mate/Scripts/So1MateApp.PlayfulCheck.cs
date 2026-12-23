using System;
using System.Collections;
using System.IO;
using UnityEngine;
namespace Mori {
 public sealed partial class So1MateApp {

  IEnumerator FilmPlayful(string folder){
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
    if(avatarLoading||Settings.avatarId=="builtin"){Debug.LogError("FOUR model fail");Application.Quit(3);yield break;}
   }
   yield return new WaitForSecondsRealtime(1);
   Debug.Log("FOUR rig "+memory.Avatar(Settings.avatarId).name);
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
   for(int n=1;n<=4;n++){
    if(dialogueWalk!=null)FinishDialogueWalk(false);
    if(motions.Busy)motions.Stop();
    EndDaily("interrupted");ClearSeat();dailyTestSeat=false;pet.GuideArm=Vector2.zero;
    taskRunning=false;carrying=false;holdDialoguePose=false;mind.Autonomous=false;
    focusEdgePhase=FocusEdgePhase.None;Settings.focus=false;mind.Quiet=false;eightPointer=null;
    pointAtUntil=0;studyLevel=0;studyStart=-1;
    feet=goal=new Vector2(baseline,Ground());controlsVisible=false;mind.Set("Idle","QA",90);
    bool seated=n==2,rest=n==1||n==3;
    if(seated){
     dailyTestSeat=true;
     StartWindowSeat(IntPtr.Zero,"QA ledge",new Rect(baseline-138,Ground()-72,276,90),baseline);
    }
    for(int z=0;z<(seated?58:38);z++)yield return null;
    float scale=pet.Root.lossyScale.x;
    float bottom=seated?Ground()-72:Ground();
    int id=n==2?31:32;
    var owner=new ResponseRecord{id=Guid.NewGuid().ToString("N"),action="daily."+id};
    string label=n switch{1=>"坐地发呆",2=>"窗沿平衡",3=>"趴着晃脚",_=>"轻快小舞步"};
    bool start=true,seen=false,early=false;
    if(rest){
     start=TryLocalChat(label,out _)&&activeDesktopRest!=null;
     for(int z=0;z<90&&motions.Playback==null;z++)yield return null;
     start&=motions.Playback!=null;
    }else{
     var entry=PlanGestures("聊聊").actions.Find(x=>x.id==owner.action);
     start=entry!=null&&entry.label==label;
     if(!seated){
      currentResponse=owner;
      start=start&&TryNamedChatGesture(label);
     }
    }
    int frames=n switch{1=>199,2=>119,3=>303,_=>155};
    int starts=0; bool was=false;
    float miss=0,delta=0,sole=999,tailY=999;
    var origin=perch;
    for(int f=0;f<frames;f++){
     if(seated){
      // Start with harmless jitter, then displace the same support without changing its identity.
      float x=f==0?0:f<13?(f%2==0?1:-1):side*71*BeatCurve.Rise(f,14,25);
      perch=new Rect(origin.x+x,origin.y,origin.width,origin.height);
     }
     yield return end;
     bool on=n==1?motions.Musing:n==3?motions.Paddling:dailyId==id;
     if(on&&!was)starts++;
     seen|=on;was=on;
     if(rest&&on){
      var rig=motions.VisibleHumanoid;
      float Height(HumanBodyBones b)=>(rig.GetBoneTransform(b).position.y-pet.Root.position.y)/scale;
      sole=Mathf.Min(sole,Mathf.Min(Height(HumanBodyBones.LeftFoot),Height(HumanBodyBones.RightFoot)));
      if(motions.VisibleTail!=null)tailY=Mathf.Min(tailY,(motions.VisibleTail.LowestJoint-pet.Root.position.y)/scale);
     }
     if(seated){
      if(f<14&&on)early=true;
      miss=Mathf.Max(miss,Mathf.Abs(feet.x-perch.center.x));
     }
     delta=Mathf.Max(delta,Mathf.Abs(feet.x-baseline));
     cam.orthographicSize=(seated?1.91f:n==3?1.97f:1.91f)*scale;
     var aim=World(new Vector2(baseline+(seated?side*35:0),bottom));
     cam.transform.position=new Vector3(aim.x,aim.y+(seated?.72f:1.32f)*scale,-12);
     if(seated){
      marker.gameObject.SetActive(true);
      marker.position=World(new Vector2(feet.x,bottom))+new Vector3(0,-.06f*scale,1);
      marker.localScale=new Vector3(1.88f*scale,.12f*scale,.04f);
     }
     cam.Render();marker.gameObject.SetActive(false);
     var old=RenderTexture.active;RenderTexture.active=rt;
     picture.ReadPixels(new Rect(0,0,600,660),0,0,false);
     RenderTexture.active=old;
     File.WriteAllBytes(Path.Combine(folder,$"A{n:00}-{f:000}.jpg"),picture.EncodeToJPG(95));
    }
    bool ok=sole>=0&&start&&seen&&starts==1&&!early&&dailyId==0&&activeDesktopRest==null&&
     (n!=4||owner.actionResult=="completed")&&perched==seated&&
     (seated?miss<1&&delta>65:delta<1&&mind.State=="Idle");
    currentResponse=null;
    if(!ok)errors++;
    Debug.Log($"FOUR {n} pass={ok} start={start} seen={seen} starts={starts} early={early} offset={miss:F1} delta={delta:F1} state={mind.State} action={owner.actionResult} label={label} ankle={sole:F3} tail={tailY:F3}");
   }
   for(int z=0;z<180;z++)yield return null;
   var cancel=new ResponseRecord{id=Guid.NewGuid().ToString("N"),action="daily.32"};
   currentResponse=cancel;
   bool playing=TryNamedChatGesture("轻快小舞步");
   for(int z=0;z<42;z++)yield return null;
   bool started=playing&&dailyId==32;
   InterruptBodyChannels("voice_start");
   yield return null;
   bool stopped=started&&dailyId==0&&cancel.actionResult=="interrupted";
   if(!stopped)errors++;
   Debug.Log($"FOUR 5 pass={stopped} started={started} interrupted={cancel.actionResult}");
   Debug.Log($"FOUR errors={errors}");Application.Quit(errors);
  }
 }
}
