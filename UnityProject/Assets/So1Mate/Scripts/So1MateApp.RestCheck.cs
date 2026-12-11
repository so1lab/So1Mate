using System;
using System.Collections;
using System.IO;
using System.Linq;
using UnityEngine;

namespace Mori {
 public sealed partial class So1MateApp {
  IEnumerator CheckRestSequences(){
   string folder=Environment.GetEnvironmentVariable("SO1PET_REST_QA");
   if(!Directory.Exists(folder)||string.IsNullOrEmpty(Environment.GetEnvironmentVariable("MORI_TEST_PROFILE"))){Application.Quit(1);yield break;}
   yield return new WaitForSecondsRealtime(2);
   mind.Autonomous=false;Settings.reactions.Clear();speechUntil=0;

   var camera=new GameObject("Ground rest review camera").AddComponent<Camera>();
   camera.CopyFrom(camera3d);camera.enabled=false;camera.allowMSAA=false;camera.aspect=1;
   camera.clearFlags=CameraClearFlags.SolidColor;
   camera.backgroundColor=new Color(.84f,.90f,.94f);
   camera.orthographicSize=1.05f;
   var center=pet.Root.position+Vector3.up*.55f;
   const int size=384;
   var image=new Texture2D(size,size,TextureFormat.RGB24,false);
   var target=new RenderTexture(size,size,24,RenderTextureFormat.ARGB32);
   camera.targetTexture=target;
   string[] names={"地坐·坐下再起身","躺下·休息再起身"};
   float[] lengths={5.65f,9.05f};
   for(int i=0;i<names.Length;i++){
    string name=names[i];
    HandleControl(new ControlRequest{action="motion_import",text=Path.Combine(folder,name+".vrma"),restSequence=true});
    float deadline=Time.realtimeSinceStartup+10;
    while(memory.Value.actions.All(a=>a.label!=name)&&Time.realtimeSinceStartup<deadline)yield return null;
    var action=memory.Value.actions.Find(a=>a.label==name);
    if(action==null||!action.restSequence){Debug.LogError("Ground rest import failed: "+name);Application.Quit(1);yield break;}

    HandleControl(new ControlRequest{action="motion_play",id=action.id});
    while(motions.Playback==null&&motions.Busy&&Time.realtimeSinceStartup<deadline)yield return new WaitForEndOfFrame();
    if(motions.Playback==null||motions.LoopingPreview||motions.VisibleTail==null){Debug.LogError("Ground rest must play once with a tail.");Application.Quit(1);yield break;}
    float minFloor=float.PositiveInfinity,minTipBody=float.PositiveInfinity,minHip=float.PositiveInfinity,minHead=float.PositiveInfinity;
    float start=Time.time,next=0;
    var rig=motions.VisibleHumanoid;
    var hips=rig.GetBoneTransform(HumanBodyBones.Hips);
    var head=rig.GetBoneTransform(HumanBodyBones.Head);
    var chest=rig.GetBoneTransform(HumanBodyBones.Chest);
    float standing=hips.position.y;
    int captures=0;
    while(motions.ManualBusy&&Time.time-start<13){
     yield return new WaitForEndOfFrame();
     if(!motions.ManualBusy)break;
     var tail=motions.VisibleTail;
     minFloor=Mathf.Min(minFloor,tail.LowestJoint-pet.Root.position.y);
     minTipBody=Mathf.Min(minTipBody,Vector3.Distance(tail.Tip.position,chest.position));
     minHip=Mathf.Min(minHip,hips.position.y);
     minHead=Mathf.Min(minHead,head.position.y-pet.Root.position.y);
     if(Time.time-start>=next){
      var offset=captures%2==0?new Vector3(3.5f,1.15f,-4):new Vector3(4,1.35f,2.5f);
      camera.transform.position=center+offset;camera.transform.LookAt(center);
      camera.Render();
      var saved=RenderTexture.active;RenderTexture.active=target;
      image.ReadPixels(new Rect(0,0,size,size),0,0,false);
      RenderTexture.active=saved;
      File.WriteAllBytes(Path.Combine(folder,$"rest-{i}-{captures:D3}.png"),image.EncodeToPNG());
      captures++;next+=.18f;
     }
    }
    float elapsed=Time.time-start, finalHip=hips.position.y;
    Debug.Log(FormattableString.Invariant($"REST {i}: elapsed {elapsed:F2}s, floor {minFloor:F4}m, tip-to-chest {minTipBody:F3}m, hip drop {standing-minHip:F3}m, lowest head {minHead:F3}m, stood {finalHip-minHip:F3}m, frames {captures}"));
    if(motions.ManualBusy||Mathf.Abs(elapsed-lengths[i])>.45f||!motions.Blending||minFloor<-.006f||finalHip-minHip<.12f||captures<10){
     Debug.LogError("Ground rest failed timing, floor or stand-up checks.");Application.Quit(1);yield break;
    }
    yield return new WaitForSecondsRealtime(.4f);
   }
   target.Release();Destroy(target);Destroy(image);Destroy(camera.gameObject);
   Debug.Log("PASS: both ground rest sequences played once and returned through exit blend.");
   Application.Quit();
  }
 }
}
