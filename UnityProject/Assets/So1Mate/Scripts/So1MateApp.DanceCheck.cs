using System;
using System.Collections;
using System.IO;
using System.Linq;
using UnityEngine;

namespace Mori {
 public sealed partial class So1MateApp {
  IEnumerator CheckDance() {
   var folder=Environment.GetEnvironmentVariable("MORI_DANCE_QA");
   var clip=Environment.GetEnvironmentVariable("MORI_DANCE_CLIP");
   if(string.IsNullOrEmpty(folder)||!File.Exists(clip)||string.IsNullOrEmpty(Environment.GetEnvironmentVariable("MORI_TEST_PROFILE"))) {
    Debug.LogError("Dance QA requires a VRMA, a capture directory and an isolated profile.");
    Application.Quit(1);yield break;
   }
   Directory.CreateDirectory(folder);
   yield return new WaitForSeconds(1.2f);
   mind.Autonomous=false;Settings.reactions.Clear();speechUntil=0;
   HandleControl(new ControlRequest{action="motion_import",text=clip});
   var label=Limit(Path.GetFileNameWithoutExtension(clip),16);
   float until=Time.realtimeSinceStartup+12;
   while(memory.Value.actions.All(a=>a.label!=label)&&Time.realtimeSinceStartup<until)yield return null;
   var action=memory.Value.actions.Find(a=>a.label==label);
   if(action==null){Debug.LogError("Dance import failed.");Application.Quit(1);yield break;}

   var camera=new GameObject("Dance review camera").AddComponent<Camera>();
   camera.CopyFrom(camera3d);camera.enabled=false;
   camera.backgroundColor=new Color(.78f,.86f,.93f);
   camera.allowMSAA=false;camera.aspect=1;camera.orthographicSize=1.46f;
   var center=pet.Root.position+Vector3.up*.95f;
   camera.transform.position=center+new Vector3(-2.3f,.32f,-4.2f);
   camera.transform.LookAt(center);
   const int size=512;
   var image=new Texture2D(size,size,TextureFormat.RGB24,false);
   var target=new RenderTexture(size,size,24,RenderTextureFormat.ARGB32);
   camera.targetTexture=target;

   float start=0,complete=0,tailSwing=0,maxStep=0,floor=float.PositiveInfinity,highest=0;
   for(int pass=0;pass<2;pass++) {
    bool dance=pass==1;
    HandleControl(new ControlRequest{action="motion_save",id=action.id,text=label,value=1,second=1,enabled=dance});
    if(!TryPlay(action.id,"动作验收",ActionPlayback.Once)) {
     Debug.LogError("Dance playback could not start.");Application.Quit(1);yield break;
    }
    until=Time.realtimeSinceStartup+10;
    while(motions.Busy&&motions.VisibleTail==pet.Tail&&Time.realtimeSinceStartup<until)yield return new WaitForEndOfFrame();
    var tail=motions.VisibleTail;
    if(tail==null||tail==pet.Tail){Debug.LogError("Dance did not bind the playback tail.");Application.Quit(1);yield break;}
    start=Time.time;float nextCapture=0;int frame=0;
    var first=tail.Tip.position-tail.Pivot.position;var previous=first;
    tailSwing=maxStep=0;floor=float.PositiveInfinity;highest=-90;
    while(motions.Busy&&Time.time-start<120) {
     yield return new WaitForEndOfFrame();
     if(!motions.Busy)break;
     var direction=tail.Tip.position-tail.Pivot.position;
     tailSwing=Mathf.Max(tailSwing,Vector3.Angle(first,direction));
     maxStep=Mathf.Max(maxStep,Vector3.Angle(previous,direction));
     floor=Mathf.Min(floor,tail.LowestJoint-pet.Root.position.y);
     highest=Mathf.Max(highest,Mathf.Asin(Mathf.Clamp(direction.normalized.y,-1,1))*Mathf.Rad2Deg);
     previous=direction;
     if(dance&&Time.time-start>=nextCapture) {
      camera.Render();
      var savedTarget=RenderTexture.active;RenderTexture.active=target;
      image.ReadPixels(new Rect(0,0,size,size),0,0,false);RenderTexture.active=savedTarget;
      File.WriteAllBytes(Path.Combine(folder,$"dance-{frame:D4}.png"),image.EncodeToPNG());
      frame++;nextCapture=frame/18f;
     }
    }
    complete=Time.time-start;
    Debug.Log(FormattableString.Invariant($"Dance tail {(dance?"follow":"default")}: {complete:F2}s; tip swing {tailSwing:F1}°; max frame {maxStep:F1}°; max tip elevation {highest:F1}°; minimum ground clearance {floor:F3}; frames {frame}"));
    if(dance) {
     bool passTail=complete>15&&tailSwing>12&&maxStep<38&&floor>=-.025f&&highest<52&&frame>120&&motions.Blending;
     if(!passTail){Debug.LogError("Dance tail failed movement, clearance, recording or exit blend checks.");Application.Quit(1);yield break;}
    }
    yield return new WaitForSeconds(.35f);
   }
   target.Release();Destroy(target);Destroy(image);Destroy(camera.gameObject);
   Debug.Log("Imported dance and tail checks passed.");
   Application.Quit();
  }
 }
}
