using System;
using System.Collections;
using System.IO;
using UnityEngine;
namespace Mori {
 public sealed partial class So1MateApp {
  IEnumerator CheckDesktopLook(string folder){
   yield return new WaitForSecondsRealtime(2f);
   var profile=memory.Avatar(Settings.avatarId);
   var fresh=new AvatarProfile();
   bool ok=Mathf.Approximately(fresh.size,.63f)&&Mathf.Approximately(fresh.light,.56f)
    &&Mathf.Approximately(pet.Root.localScale.x,profile.size)&&Mathf.Approximately(portraitLight.intensity,DisplayLight(profile.light));
   Debug.Log($"Appearance loaded: {profile.id} size={profile.size} light={profile.light} active={pet.Root.localScale.x}/{portraitLight.intensity} MSAA={QualitySettings.antiAliasing}");
   var preview=new ControlRequest{id=profile.id,value=.49f,second=.72f};
   float end=Time.realtimeSinceStartup+10;
   AvatarPreviewFrame result;
   do{yield return new WaitForSecondsRealtime(.15f);result=PreviewAvatar(preview);}
   while(result.image==null&&Time.realtimeSinceStartup<end);
   ok&=result.image!=null&&Mathf.Approximately(portraitBody.Root.localScale.x,preview.value)
    &&Mathf.Approximately(portraitStageLight.intensity,DisplayLight(preview.second))
    &&Mathf.Approximately(pet.Root.localScale.x,profile.size)&&Mathf.Approximately(portraitLight.intensity,DisplayLight(profile.light));
   yield return new WaitForEndOfFrame();
   // Same frame and pixel density for both looks. Only the isolated player is rendered.
   var cam=new GameObject("Appearance review").AddComponent<Camera>();
   cam.CopyFrom(camera3d);cam.enabled=false;cam.orthographic=true;
   cam.clearFlags=CameraClearFlags.SolidColor;
   const int width=320,height=368;
   var target=new RenderTexture(width,height,24,RenderTextureFormat.ARGB32){antiAliasing=Mathf.Max(1,QualitySettings.antiAliasing)};
   var texture=new Texture2D(width,height,TextureFormat.RGB24,false);
   cam.targetTexture=target;cam.aspect=(float)width/height;
   float halfHeight=camera3d.orthographicSize*height/Screen.height;
   var saved=RenderTexture.active;
   foreach(var look in new[]{new AvatarProfile{size=.55f,light=.65f},fresh}){
    // Skinning is cached for this frame. Vary the orthographic framing instead of rescaling the rig mid-frame.
    cam.orthographicSize=halfHeight*profile.size/look.size;
    cam.transform.SetPositionAndRotation(pet.Root.position+Vector3.up*(cam.orthographicSize*.89f)-Vector3.forward*10,Quaternion.identity);
    portraitLight.intensity=DisplayLight(look.light);
    foreach(bool dark in new[]{true,false}){
     cam.backgroundColor=dark?new Color(.18f,.49f,.6f):new Color(.98f,.97f,.96f);
     cam.Render();RenderTexture.active=target;
     texture.ReadPixels(new Rect(0,0,width,height),0,0,false);RenderTexture.active=saved;
     var name=Mathf.RoundToInt(100*look.size)+(dark?"-blue.png":"-paper.png");
     File.WriteAllBytes(Path.Combine(folder,name),texture.EncodeToPNG());
    }
   }
   portraitLight.intensity=DisplayLight(profile.light);
   cam.targetTexture=null;target.Release();Destroy(texture);Destroy(target);Destroy(cam.gameObject);
   Debug.Log((ok?"PASS: ":"FAIL: ")+"Appearance defaults and isolated preview");
   Application.Quit(ok?0:1);
  }
  IEnumerator CheckStandingIdle(string folder){
   yield return new WaitForSecondsRealtime(1.5f);
   Settings.allowFullscreenActivity=true;
   mind.Autonomous=true;mind.Quiet=false;
   mind.Set("Idle","Idle pose check",55);lifeAfter=Time.unscaledTime+60;
   bool cycle=Array.IndexOf(Environment.GetCommandLineArgs(),"--qa-stance-cycle")>=0;
   pet.Standing.ReviewAll=cycle;
   qaAttentionOffset=new Vector2(590,-180);
   string frames=Path.Combine(folder,"frames");Directory.CreateDirectory(frames);
   var camera=new GameObject("Idle pose review").AddComponent<Camera>();
   camera.CopyFrom(camera3d);camera.enabled=false;camera.orthographic=true;
   camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=new Color(.29f,.48f,.61f);
   const int width=384,height=472;
   var target=new RenderTexture(width,height,24,RenderTextureFormat.ARGB32){antiAliasing=4};
   var texture=new Texture2D(width,height,TextureFormat.RGB24,false);
   camera.targetTexture=target;camera.aspect=(float)width/height;
   var rig=pet.Root.GetComponentInChildren<Animator>();
   Vector3 Bone(HumanBodyBones bone)=>pet.Root.InverseTransformPoint(rig.GetBoneTransform(bone).position);
   string V(Vector3 v)=>FormattableString.Invariant($"{v.x:F4},{v.y:F4},{v.z:F4}");
   float begin=Time.time,next=0;
   int captures=0,tuckedFrames=0,offTarget=0;
   using(var log=new StreamWriter(Path.Combine(folder,"pose.csv"))){
    log.WriteLine("t,state,hipX,hipY,hipZ,headX,headY,headZ,lx,ly,lz,rx,ry,rz,ax,ay,az,bx,by,bz,tilt,turn,leftPocket,rightPocket,beat");
    while(Time.time-begin<26){
     yield return new WaitForEndOfFrame();
     float t=Time.time-begin;
     qaAttentionOffset=!cycle&&t>=10&&t<12?new Vector2(-115,-215):new Vector2(590,-180);
     holdDialoguePose=!cycle&&t>=21&&t<23;
     if(t<next)continue;
     if(Mathf.Min(pet.Tucked.x,pet.Tucked.y)>.99f&&t>1){
      tuckedFrames++;
      var spine=Bone(HumanBodyBones.Spine);
      var l=Bone(HumanBodyBones.LeftHand)-spine;var r=Bone(HumanBodyBones.RightHand)-spine;
      if(l.z>-.14f||r.z>-.14f||Mathf.Abs(l.x+r.x)>.09f||Mathf.Abs(l.y)+Mathf.Abs(r.y)>.12f)offTarget++;
     }
     var rot=pet.HeadLocalRotation.eulerAngles;
     log.WriteLine(FormattableString.Invariant($"{t:F4},{mind.State},{V(Bone(HumanBodyBones.Hips))},{V(Bone(HumanBodyBones.Head))},{V(Bone(HumanBodyBones.LeftHand))},{V(Bone(HumanBodyBones.RightHand))},{V(Bone(HumanBodyBones.LeftFoot))},{V(Bone(HumanBodyBones.RightFoot))},{Mathf.DeltaAngle(0,rot.z):F2},{Mathf.DeltaAngle(0,rot.y):F2},{pet.Tucked.x:F3},{pet.Tucked.y:F3},{pet.Standing.Current}"));
     float scale=pet.Root.lossyScale.y;
     camera.orthographicSize=1.64f*scale;
     camera.transform.SetPositionAndRotation(pet.Root.position+Vector3.up*(1.42f*scale)-Vector3.forward*10,Quaternion.identity);
     if(captures%48==24){
      foreach(int yaw in new[]{-65,0,45,90}){
       var angle=Quaternion.Euler(0,yaw,0);
       camera.orthographicSize=.63f*scale;
       camera.transform.SetPositionAndRotation(pet.Root.position+Vector3.up*(1.26f*scale)-angle*Vector3.forward*10,angle);
       camera.Render();
       var prev=RenderTexture.active;RenderTexture.active=target;
       texture.ReadPixels(new Rect(0,0,width,height),0,0,false);RenderTexture.active=prev;
       File.WriteAllBytes(Path.Combine(folder,$"waist-{captures}-{yaw}.png"),texture.EncodeToPNG());
      }
      camera.orthographicSize=1.64f*scale;
      camera.transform.SetPositionAndRotation(pet.Root.position+Vector3.up*(1.42f*scale)-Vector3.forward*10,Quaternion.identity);
     }
     camera.Render();
     var saved=RenderTexture.active;RenderTexture.active=target;
     texture.ReadPixels(new Rect(0,0,width,height),0,0,false);RenderTexture.active=saved;
     File.WriteAllBytes(Path.Combine(frames,Mathf.RoundToInt(t*1000).ToString("D5")+".png"),texture.EncodeToPNG());
     next=Mathf.Max(next+1f/24,t+.001f);captures++;
    }
   }
   camera.targetTexture=null;target.Release();Destroy(texture);Destroy(target);Destroy(camera.gameObject);
   bool ok=captures>180&&tuckedFrames>captures*(cycle?.90f:.33f)&&offTarget<tuckedFrames*.05f;
   Debug.Log((ok?"PASS: ":"FAIL: ")+$"Idle stance frames {captures}, both tucked {tuckedFrames}, off target {offTarget}");
   Application.Quit(ok?0:1);
  }
 }
}
