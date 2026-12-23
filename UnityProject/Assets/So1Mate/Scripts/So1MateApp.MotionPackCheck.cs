using System;
using System.Collections;
using System.IO;
using System.Linq;
using UnityEngine;
using UniGLTF;
using UniVRM10;

namespace Mori {
 public sealed partial class So1MateApp {
  static bool ReadPackClip(string path){
   try{
    using var data=new AutoGltfFileParser(path).Parse();
    using var importer=new VrmAnimationImporter(data);
    var go=importer.LoadAsync(new ImmediateCaller()).GetAwaiter().GetResult().gameObject;
    try{
     var clip=go.GetComponent<Animation>()?.clip;
     return go.GetComponent<Vrm10AnimationInstance>()!=null&&clip!=null&&clip.length>0;
    }finally{UnityEngine.Object.Destroy(go);}
   }catch(Exception ex){Debug.LogWarning("Pack read error "+ex.Message);return false;}
  }
  IEnumerator VerifyMotionPack(string isolated){
   if(!desktop.IsolatedContact||!desktop.HasStartupVirtualDesktop||string.IsNullOrEmpty(isolated)){
    Application.Quit(2);yield break;
   }
   mind.Autonomous=false;lifeAfter=Time.unscaledTime+600;
   string expectedAvatar=Settings.avatarId;
   yield return new WaitForSecondsRealtime(2);
   // A restored VRM can still be loading when the initial desktop overlay appears.
   float loadDeadline=Time.realtimeSinceStartup+30;
   while(avatarLoading&&Time.realtimeSinceStartup<loadDeadline)yield return null;
   if(avatarLoading||Settings.avatarId!=expectedAvatar){
    Debug.LogError("PACK failed to restore the selected avatar");Application.Quit(1);yield break;
   }
   var list=memory.Value.actions;
   var pack=list.Where(x=>!string.IsNullOrEmpty(x.packKey)).ToArray();
   var plan=PlanGestures("聊聊");
   var eligible=plan.actions.Where(x=>x.variant?.adapter=="vrma"&&!x.requested).ToArray();
   int scene=pack.Count(a=>a.packSection=="scene"),errors=0;
   int daily=plan.actions.Count(x=>x.variant?.adapter=="daily");
   int originals=pack.Count(x=>x.packKind=="original");
   bool checkAll=Environment.GetCommandLineArgs().Contains("--qa-pack-full");
   Debug.Log($"PACK avatar={memory.Avatar(Settings.avatarId).name} total={list.Count} pack={pack.Length} originals={originals} scene={scene} eligible={eligible.Length} daily={daily} menu={OfferMotions(plan).Length} permission={pack.Count(a=>a.autonomous)}");
   if(pack.Length==0||pack.Select(a=>a.packKey).Distinct().Count()!=pack.Length||list.Select(a=>a.id).Distinct().Count()!=list.Count||daily==0)errors++;
   if(checkAll&&(eligible.Length<60||pack.Any(a=>a.autonomous)||eligible.Any(x=>memory.Action(x.id)?.packSection=="scene")))errors++;
   var p8=pack.Where(a=>memory.ActingFor(a.id)?.edition=="P8").ToArray();
   Debug.Log($"P8 clips={p8.Length} ready={p8.Count(a=>eligible.Any(h=>h.id==a.id))} tagged={eligible.Count(h=>h.cues?.Length>0)}");
   if(Environment.GetCommandLineArgs().Contains("--qa-p8")&&(p8.Length!=36||p8.Any(a=>!eligible.Any(h=>h.id==a.id&&h.cues?.Length>0))))errors++;
   int loaded=0;
   foreach(var a in pack){
    string path=memory.AssetPath(a.id,".vrma");
    if(!File.Exists(path)||checkAll&&!ReadPackClip(path)){
     errors++;Debug.LogWarning("PACK missing or invalid "+a.label);continue;
    }
    if(++loaded%6==0)yield return null;
   }
   if(checkAll){
    var samples=new System.Collections.Generic.List<string>{"掩嘴偷笑","叉腰得意","站姿点头·通二","前向慢跑·通一","地坐·坐下再起身","躺下·休息再起身","作业甲·单段·中型"};
    if(pack.Any(a=>a.label=="柜台前等候"))samples.Add("柜台前等候");
    bool review=Environment.GetCommandLineArgs().Contains("--qa-p8");
    if(review)samples=p8.Select(a=>a.label).ToList();
    foreach(string label in samples){
     var a=pack.FirstOrDefault(v=>v.label==label);
     bool shown=false;
     if(a!=null&&PlayLibraryMotion(a.id)){
      float limit=Time.unscaledTime+10;
      while(motions.Playback==null&&Time.unscaledTime<limit)yield return null;
      yield return new WaitForSecondsRealtime(review?memory.ActingFor(a.id).millis*.00048f:.75f);
      shown=motions.Playback!=null&&motions.Playback.normalizedTime>0;
      if(shown){
       if(a.restSequence)yield return new WaitForSecondsRealtime(1.6f);
       yield return new WaitForEndOfFrame();
       SaveOverlayPreview(Path.Combine(isolated,"sample-"+label+".png"),feet.x-118,feet.y-172,feet.x+118,feet.y+30);
      }
      HandleControl(new ControlRequest{action="stop_motion"});
      yield return new WaitForSecondsRealtime(review?.36f:.65f);
     }
     if(!shown)errors++;
     Debug.Log($"PACK play={label} shown={shown}");
    }
   }
   Debug.Log($"PACK done={loaded} full={checkAll} errors={errors}");
   Application.Quit(errors);
  }
 }
}

