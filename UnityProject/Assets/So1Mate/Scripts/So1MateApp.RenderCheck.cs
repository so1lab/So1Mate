using System;
using System.IO;
using System.Collections;
using UnityEngine;
namespace Mori {
 public sealed partial class So1MateApp {
  IEnumerator CheckRendering(string folder){
   yield return new WaitForSecondsRealtime(1.7f);
   bool checkPockets=Array.IndexOf(Environment.GetCommandLineArgs(),"--qa-pocket-return")>=0;
   if(checkPockets){
    Settings.allowFullscreenActivity=true;Settings.quietHours=false;
    Settings.windows=false;Settings.focus=false;mind.Quiet=false;
    lifeAfter=Time.unscaledTime+90;mind.Set("Idle","Pocket check",90);
   }
   var profile=memory.Avatar(Settings.avatarId);
   Debug.Log($"Render QA: {profile.name} size={profile.size} light={profile.light} enhanced={Settings.display.enhancedAvatar} MSAA={QualitySettings.antiAliasing} api={SystemInfo.graphicsDeviceType}");
   bool ok=Settings.avatarId=="builtin"&&Mathf.Approximately(profile.size,.63f)&&Mathf.Approximately(profile.light,.56f);
   var preview=new ControlRequest{id=profile.id,value=profile.size,second=profile.light};
   float deadline=Time.realtimeSinceStartup+8;
   AvatarPreviewFrame frame;
   do{yield return new WaitForSecondsRealtime(.16f);frame=PreviewAvatar(preview);}
   while(frame.image==null&&Time.realtimeSinceStartup<deadline);
   ok&=frame.image!=null;
   bool BothTucked(PetBody body)=>body!=null&&Mathf.Min(body.Tucked.x,body.Tucked.y)>.99f;
   if(checkPockets){
    Debug.Log($"Pocket start: desktop={pet.Tucked} preview={portraitBody?.Tucked}");
    ok&=BothTucked(pet)&&BothTucked(portraitBody);
   }
   void Set(bool use){
    var settings=DisplayProfile.Normalize(Settings.display);
    settings.enhancedAvatar=use;
    HandleControl(new ControlRequest{action="display",display=settings});
    ok&=new PetMemory(profileDirectory).Value.settings.display.enhancedAvatar==use;
   }
   // Camera renders can vary slightly even without a switch. Check every modified
   // material value exactly, and separately bound the observed raster difference.
   Set(false);
   string State(Transform root){
    var text=new System.Text.StringBuilder();
    foreach(var r in root.GetComponentsInChildren<Renderer>(true))foreach(var mat in r.sharedMaterials){
     if(!mat||mat.shader.name!="VRM10/MToon10")continue;
     text.Append(mat.GetInstanceID()).Append(mat.IsKeywordEnabled("SO1MATE_DETAIL"));
     foreach(var k in new[]{"_Color","_ShadeColor","_RimColor"})text.Append(mat.GetColor(k).ToString("R"));
     foreach(var k in new[]{"_RimFresnelPower","_RimLift","_RimLightingMix","_ShadingToonyFactor","_ShadingShiftFactor"})
      text.Append(mat.GetFloat(k).ToString("R")).Append(';');
    }
    return text.ToString();
   }
   string baseline=State(pet.Root),previewBase=State(portraitBody.Root);
   Set(true);
   ok&=baseline.Length>0&&baseline!=State(pet.Root)&&previewBase!=State(portraitBody.Root);
   var cam=new GameObject("Render A-B").AddComponent<Camera>();
   cam.CopyFrom(camera3d);cam.enabled=false;cam.orthographic=true;cam.clearFlags=CameraClearFlags.SolidColor;
   var orig=new DisplayProfile{enhancedAvatar=false};var fine=new DisplayProfile{enhancedAvatar=true};
   var noSample=new DisplayProfile{enhancedAvatar=true,msaa=0};
   void Pair(string name,Color bg,float angle=0,bool close=false,bool audit=false){
    int width=close?480:348,height=close?480:370;
    var texture=new Texture2D(width*2,height,TextureFormat.RGB24,false);
    var target=new RenderTexture(width,height,24,RenderTextureFormat.ARGB32){antiAliasing=4};
    var saved=RenderTexture.active;
    cam.backgroundColor=bg;cam.targetTexture=target;cam.aspect=(float)width/height;
    cam.orthographicSize=close?.84f*profile.size:camera3d.orthographicSize*height/Screen.height;
    var rot=Quaternion.Euler(0,angle,0);
    var center=close?pet.FaceCenterWorld+Vector3.up*(.028f*profile.size):pet.Root.position+Vector3.up*cam.orthographicSize*.88f;
    cam.transform.SetPositionAndRotation(center-rot*Vector3.forward*10,rot);
    void Capture(DisplayProfile setting,int start){
     motions.SetFinish(setting);cam.Render();RenderTexture.active=target;
     texture.ReadPixels(new Rect(0,0,width,height),start,0,false);RenderTexture.active=saved;
    }
    if(audit){
     Capture(orig,0);Capture(orig,width);
     File.WriteAllBytes(Path.Combine(folder,"repeat.png"),texture.EncodeToPNG());
    }
    Capture(orig,0);Capture(fine,width);
    File.WriteAllBytes(Path.Combine(folder,name+".png"),texture.EncodeToPNG());
    if(audit){
     var snapshot=texture.GetPixels32();
     Capture(orig,0);Capture(fine,width);
     File.WriteAllBytes(Path.Combine(folder,"restored.png"),texture.EncodeToPNG());
     // Measure both renders separately. A few silhouette samples can differ
     // even on a frozen mesh, so use per-mode RMS and check the settings exactly.
     int changed=0,peak=0,distinct=0,visibleChanges=0;double[] squareError={0,0};
     var current=texture.GetPixels32();
     for(int i=0;i<snapshot.Length;i++){
      var x=current[i];var y=snapshot[i];
      if(i%(width*2)<width&&!x.Equals(current[i+width]))distinct++;
      int gap=Math.Max(Math.Abs(x.r-y.r),Math.Max(Math.Abs(x.g-y.g),Math.Abs(x.b-y.b)));
      if(gap>0)changed++;if(gap>2)visibleChanges++;peak=Math.Max(peak,gap);
      squareError[(i/width)%2]+=(x.r-y.r)*(x.r-y.r)+(x.g-y.g)*(x.g-y.g)+(x.b-y.b)*(x.b-y.b);
     }
     Debug.Log($"Render diff: {changed} pixels, peak={peak}");
     double rms=Math.Sqrt(Math.Max(squareError[0],squareError[1])/(3*width*height));
     Debug.Log($"Render maximum per-mode RMSE={rms:F4} of 255, >2 levels: {visibleChanges}");
     bool same=rms<.25&&visibleChanges<snapshot.Length/2000&&distinct>1000;
     Debug.Log($"Render image within tolerance={same} distinct={distinct} samples={target.antiAliasing}");ok&=same;
     Capture(noSample,0);Capture(fine,width);
     File.WriteAllBytes(Path.Combine(folder,"sampling.png"),texture.EncodeToPNG());
     // Higher-resolution render of the same pose as a reference for sub-pixel detail.
     var hi=new RenderTexture(width*4,height*4,24,RenderTextureFormat.ARGB32);
     var refTex=new Texture2D(width*4,height*4,TextureFormat.RGB24,false);
     cam.targetTexture=hi;motions.SetFinish(noSample);cam.Render();RenderTexture.active=hi;
     refTex.ReadPixels(new Rect(0,0,width*4,height*4),0,0,false);RenderTexture.active=saved;
     File.WriteAllBytes(Path.Combine(folder,"reference.png"),refTex.EncodeToPNG());
     cam.targetTexture=target;hi.Release();Destroy(hi);Destroy(refTex);motions.SetFinish(fine);
    }
    cam.targetTexture=null;target.Release();Destroy(target);Destroy(texture);
   }
   yield return new WaitForEndOfFrame();
   Pair("blue",new Color(.18f,.49f,.60f),audit:true);
   Pair("paper",new Color(.98f,.97f,.96f));
   Pair("night",new Color(.09f,.12f,.20f),-29);
   Pair("portrait",new Color(.88f,.94f,.98f),0,true);
   void Inspect(Transform root,string label){
    int active=0;var seen=new System.Collections.Generic.HashSet<Material>();
    foreach(var renderer in root.GetComponentsInChildren<Renderer>(true))foreach(var mat in renderer.sharedMaterials){
     if(!mat||!seen.Add(mat)||!mat.name.Contains("01_"))continue;
     Debug.Log($"Render {label} {mat.name} {mat.shader.name} rim={mat.GetColor("_RimColor")} detail={mat.IsKeywordEnabled("SO1MATE_DETAIL")}");
     if(mat.GetColor("_RimColor").b>.05f)active++;
    }
    ok&=active>0;
   }
   Inspect(pet.Root,"idle");Inspect(portraitBody.Root,"preview");
   Set(false);
   bool pristine=State(pet.Root)==baseline&&State(portraitBody.Root)==previewBase;
   Debug.Log($"Render exact material restore={pristine}");ok&=pristine;
   Set(true);
   bool playing=TryPlay(DesktopMotions.BuiltInId(4),"Render check");
   deadline=Time.realtimeSinceStartup+6;
   while(playing&&motions.Playback==null&&Time.realtimeSinceStartup<deadline)yield return null;
   yield return new WaitForSecondsRealtime(.48f);
   yield return new WaitForEndOfFrame();
   ok&=motions.Playback!=null;
   Inspect(pet.Root,"wave");
   Debug.Log("Render waving="+(motions.Playback!=null));
   for(int i=0;i<5;i++){
    if(i!=0){yield return new WaitForSecondsRealtime(.12f);yield return new WaitForEndOfFrame();}
    Pair("wave-"+i,new Color(.21f,.25f,.37f));
   }
   motions.SetFinish(orig);
   string both=State(pet.Root);
   motions.SetFinish(fine);
   ok&=both!=State(pet.Root);
   motions.SetFinish(orig);
   ok&=both==State(pet.Root);
   motions.SetFinish(fine);
   if(checkPockets){
    motions.Stop();deadline=Time.unscaledTime+4;
    while((motions.Blending||motions.Busy||!BothTucked(pet))&&Time.unscaledTime<deadline)yield return null;
    ok&=BothTucked(pet)&&!motions.Busy&&!motions.Blending;
    Debug.Log($"Pocket after wave: {pet.Tucked} {mind.State}");
    var owner=new ResponseRecord{id=Guid.NewGuid().ToString("N")};
    float origin=feet.x;float dest=origin<W*.5f?origin+130:origin-130;
    bool walked=StartDialogueWalk(new DialogueWalkOption{id=dest>origin?MoveRight:MoveLeft,target=dest},owner);
    deadline=Time.unscaledTime+8;
    while(walked&&dialogueWalk!=null&&Time.unscaledTime<deadline)yield return null;
    deadline=Time.unscaledTime+5;
    while((mind.State!="Idle"||motions.Blending||motions.Busy||!BothTucked(pet))&&Time.unscaledTime<deadline)yield return null;
    ok&=walked&&owner.movementResult=="arrived"&&Mathf.Abs(feet.x-origin)>100&&BothTucked(pet)&&mind.State=="Idle"&&!motions.Busy;
    Debug.Log($"Pocket after walk: {pet.Tucked} {mind.State} dx={feet.x-origin} result={owner.movementResult}");
    yield return new WaitForEndOfFrame();
    Pair("settled",new Color(.18f,.49f,.60f));
   }
   Destroy(cam.gameObject);
   Debug.Log((ok?"PASS: ":"FAIL: ")+"Render modes, preview, switching and motion");
   Application.Quit(ok?0:1);
  }
 }
}
