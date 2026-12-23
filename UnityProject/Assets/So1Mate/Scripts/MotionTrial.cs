using System;
using System.Collections;
using System.IO;
using UnityEngine;
using UniGLTF;
using UniVRM10;

namespace Mori {
 public sealed class MotionTrial : MonoBehaviour {
  public static void Run() => new GameObject("VRMA preview").AddComponent<MotionTrial>();

  async void Start(){
   try{
    string directory=Environment.GetEnvironmentVariable("MORI_TRIAL");
    var avatar=await Vrm10.LoadPathAsync(Path.Combine(directory,"Companion.vrm"),canLoadVrm0X:true);
    CompanionRig.Validate(avatar.GetComponent<Animator>());
    var tail=CompanionTail.Bind(avatar);
    var runtime=avatar.Runtime;
    var expressions=new CompanionExpressions(avatar);
    var faceTrack=new ExpressionPlayback();
    CompanionRig.CreateFacingPivot(avatar.transform,null);
    MotionTailDriver tailDriver=null;
    if(tail!=null){
     runtime.SpringBone.ReconstructSpringBone();
     var floor=new GameObject("Preview floor reference").transform;
     floor.position=Vector3.up*Mathf.Min(avatar.Humanoid.GetBoneTransform(HumanBodyBones.LeftFoot).position.y,
      avatar.Humanoid.GetBoneTransform(HumanBodyBones.RightFoot).position.y);
     tailDriver=avatar.gameObject.AddComponent<MotionTailDriver>();
     tailDriver.Bind(tail,floor,avatar.Humanoid);
     avatar.gameObject.AddComponent<TailFloorClearance>().Bind(tail,floor);
    }
    var bounds=new Bounds();bool first=true;
    foreach(var renderer in avatar.GetComponentsInChildren<SkinnedMeshRenderer>()){
     if(first){bounds=renderer.bounds;first=false;}else bounds.Encapsulate(renderer.bounds);
    }
    var camera=new GameObject("Preview camera").AddComponent<Camera>();
    camera.orthographic=true;
    camera.orthographicSize=bounds.size.y*.75f;
    camera.transform.position=new Vector3(bounds.center.x,bounds.center.y,-8);
    camera.clearFlags=CameraClearFlags.SolidColor;
    camera.backgroundColor=new Color(.78f,.86f,.92f);
    var light=new GameObject("Preview light").AddComponent<Light>();
    light.type=LightType.Directional;light.intensity=.50f;
    light.transform.rotation=Quaternion.Euler(22,-22,0);
    var paths=Directory.GetFiles(directory,"VRMA_*.vrma");
    Array.Sort(paths,StringComparer.Ordinal);
    Application.targetFrameRate=60;
    foreach(var path in paths){
     using var data=new AutoGltfFileParser(path).Parse();
     using var importer=new VrmAnimationImporter(data);
     var source=await importer.LoadAsync(new ImmediateCaller());
     var motion=source.GetComponent<Vrm10AnimationInstance>();
     motion.BoxMan.enabled=false;
     var playback=motion.GetComponent<Animation>();
     runtime.VrmAnimation=expressions.ReviewedFish?expressions.WithPlayback(motion,faceTrack):motion;
     playback.wrapMode=WrapMode.Loop;
     if(!playback.Play())throw new InvalidOperationException("VRMA clip did not start");
     string name=Path.GetFileNameWithoutExtension(path);
     var state=playback[playback.clip.name];
     state.wrapMode=WrapMode.Loop;
     if(tailDriver!=null)tailDriver.Begin(name.Substring("VRMA_".Length),state,tail.Pivot.localRotation);
     Debug.Log("VRMA playing: "+name+" / "+playback.clip.length+" seconds");
     bool captured=false;
     StartCoroutine(Capture(directory,name,playback,()=>captured=true));
     while(!captured)await System.Threading.Tasks.Task.Yield();
     tailDriver?.Stop();
     runtime.VrmAnimation=null;
     Destroy(source.gameObject);
    }
    Application.Quit();
   }catch(Exception e){Debug.LogException(e);Application.Quit(1);}
  }

  IEnumerator Capture(string directory,string name,Animation playback,Action done){
   const float interval=1f/24f;
   int frames=Mathf.CeilToInt(playback.clip.length/interval);
   float start=Time.realtimeSinceStartup;
   for(int i=0;i<frames;i++){
    while(Time.realtimeSinceStartup<start+i*interval)yield return null;
    yield return new WaitForEndOfFrame();
    ScreenCapture.CaptureScreenshot(Path.Combine(directory,$"{name}-live-{i:D3}.png"));
   }
   yield return new WaitForEndOfFrame();
   done();
  }
 }
}

