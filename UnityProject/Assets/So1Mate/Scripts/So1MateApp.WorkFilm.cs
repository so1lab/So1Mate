using System;
using System.IO;
using System.Collections;
using UnityEngine;
namespace Mori {
 public sealed partial class So1MateApp {
  bool filmingWork;
  // Explicitly opt-in, isolated profile only. Render the live rig, never desktop pixels.
  IEnumerator WorkFilm(string folder){
   filmingWork=true;
   var dir=Directory.CreateDirectory(Path.Combine(folder,"frames")).FullName;
   var camera=new GameObject("Work capture").AddComponent<Camera>();
   camera.CopyFrom(camera3d);camera.enabled=false;
   camera.backgroundColor=new Color(.81f,.9f,.94f,1);camera.clearFlags=CameraClearFlags.SolidColor;
   const int size=680;
   var rt=new RenderTexture(size,size,24){antiAliasing=4};rt.Create();camera.targetTexture=rt;camera.aspect=1;
   var shot=new Texture2D(size,size,TextureFormat.RGB24,false);
   var wait=new WaitForEndOfFrame();
   int count=0;float next=0,active=0,lift=-1;bool tried=false;
   yield return new WaitForSecondsRealtime(1.2f);
   float x=W*.5f,y=Ground();feet=goal=new Vector2(x,y);
   Vector2 grip=default;
   string last=null;
   float started=Time.realtimeSinceStartup;
   while(Time.realtimeSinceStartup-started<360&&count<7500){
    yield return wait;
    float now=Time.realtimeSinceStartup-started;
    if(workPose.hinge>.9f&&!tried){
     active+=Time.deltaTime;
     if(active>2.3f){
      grip=BackGripOnScreen();liftCheckRunning=true;BeginDrag(grip);lift=now;tried=true;
     }
    }
    if(lift>=0){
     float u=now-lift;
     UpdateDrag(grip+new Vector2(19*Mathf.Sin(u*3)+14,-64-14*Mathf.Sin(u*3)));
     if(u>1.22f){EndDrag();liftCheckRunning=false;lift=-1;}
    }
    if(now<next)continue;
    next=Mathf.Max(now,next+.04f);
    var aim=World(new Vector2(feet.x,Ground()));float k=pet.Root.lossyScale.x;
    aim.x=Mathf.Lerp(aim.x,pet.Root.position.x,.65f);
    if(mind.State=="Fall"||dragging)aim.y=Mathf.Max(aim.y,pet.Root.position.y-.69f*k);
    camera.orthographicSize=1.88f*k;
    camera.transform.position=new Vector3(aim.x,aim.y+1.50f*k,-12);
    camera.Render();var prev=RenderTexture.active;RenderTexture.active=rt;
    shot.ReadPixels(new Rect(0,0,size,size),0,0,false);RenderTexture.active=prev;
    File.WriteAllBytes(Path.Combine(dir,count.ToString("D5")+".jpg"),shot.EncodeToJPG(93));
    string state=dragging?"lift":mind.State=="Fall"?"fall":workPose.amount>.01f?(workCue?.attention??"close")+"/"+workBeat:session.WaitingForReply?"waiting":"idle";
    if(last!=state){Debug.Log("WORK frame "+count+" "+state);last=state;}
    File.AppendAllText(Path.Combine(folder,"frames.tsv"),FormattableString.Invariant($"{count}\t{now:F3}\t{state}\t{workPose.hinge:F2}\t{workPose.time:F3}\t{workPose.tap:F2}\t{mind.State}\n"));
    count++;
   }
   camera.targetTexture=null;rt.Release();Destroy(camera.gameObject);Destroy(shot);
   filmingWork=false;
  }
 }
}
