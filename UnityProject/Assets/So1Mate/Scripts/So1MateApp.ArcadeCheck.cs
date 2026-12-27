using System;
using System.IO;
using System.Collections;
using System.Linq;
using UnityEngine;
namespace Mori {
 public sealed partial class So1MateApp {
  IEnumerator CheckArcade(string root){
   yield return new WaitForSecondsRealtime(2);
   Settings.quietHours=false;Settings.focus=false;mind.Quiet=false;mind.Autonomous=false;
   Settings.allowFullscreenActivity=true;
   var config=ModelEndpoint.Normalize(new ModelProfile{enabled=true,includeMemory=false,desktopBubble=true});
   SaveModelProfile(config,null);
   var v=speechPlayer;
   if(!hasApiKey||config.provider!="deepseek"||!v.options.speechEnabled){
    Debug.LogError("ARCADE credential or voice unavailable");Application.Quit(1);yield break;
   }
   float deadline=Time.realtimeSinceStartup+LocalSpeech.StartupLimit+5;
   while((!v.Ready||avatarLoading||!emotionCore.Ready)&&v.Error==null&&Time.realtimeSinceStartup<deadline)yield return null;
   if(!v.Ready||!emotionCore.Ready||avatarLoading){Debug.LogError("ARCADE startup "+v.Error);Application.Quit(1);yield break;}
   int hz=AudioSettings.outputSampleRate;
   Debug.Log($"ARCADE ready {modelStatus} {config.model} {v.options.speechSpeaker} {hz} W={W} ground={Ground()}");
   var preview=InspectExtension(new ControlRequest{id="mines"});
   if(preview.error!=null){Debug.LogError(preview.error);Application.Quit(2);yield break;}
   Debug.Log(ExtensionControl(new ControlRequest{action="extension_install",id=preview.ticket,flag=true}));
   var dir=Directory.CreateDirectory(Path.Combine(root,"Frames")).FullName;
   var tap=UnityEngine.Object.FindFirstObjectByType<AudioListener>().gameObject.AddComponent<SpeechCheckTap>();
   tap.pcm=new float[hz*340];
   int w=Mathf.Min(Screen.width,Mathf.RoundToInt(682*Scale))&~1,h=Mathf.RoundToInt(446*Scale)&~1;
   int left=Mathf.Max(0,(Screen.width-w)/2);
   var frame=new Texture2D(w,h,TextureFormat.RGBA32,false);
   int shot=0,wins=0,losses=0;
   if(pet.SetDesktopSize(.78f))motions.RefreshTailScale();
   yield return new WaitForSecondsRealtime(.36f);
   Application.targetFrameRate=60;
   float next=0;
   using(var records=new StreamWriter(Path.Combine(root,"frames.tsv")){AutoFlush=true})
   using(var frames=new SpeechFrameWriter(dir,records,true)){
    var incoming=new[]{"你怎么知道哪一格安全呀？","大肥鱼加油呀！","万一踩雷了你会怪我吗？","打完这局想吃什么呀？"};
    for(int k=1;k<=incoming.Length&&tap.count<hz*250;k++){
     bool sent=false;
     feet=goal=new Vector2(W/2+108,Ground());mind.Set("Idle","测试待机",2);
     Debug.Log("ARCADE begin "+k+" "+ExtensionControl(new ControlRequest{action="extension_test",id=MineId}));
     var a=arcade;
     if(a==null)break;
     while(arcade!=null&&tap.count<tap.pcm.Length-hz){
      yield return new WaitForEndOfFrame();
      float now=Time.realtimeSinceStartup;
      if(now<next)continue;
      next=Mathf.Max(now,next)+1f/26;
      if(!sent&&a.board?.state=="playing"&&a.board.revision>=(k%2)&&a.observed==null){
       PostComment(a,"哈哈哈哈");sent=PostComment(a,incoming[k-1]);
       bool duplicate=PostComment(a,incoming[k-1]);
       Debug.Log($"AUDIT input game={k} rev={a.board.revision} accepted={sent} duplicate={duplicate}");
      }
      int pos=tap.count;
      frame.ReadPixels(new Rect(left,0,w,h),0,0,false);
      frames.Add(shot,frames.Snapshot(frame),FormattableString.Invariant($"{shot}\t{pos}\t{k}\t{w}\t{h}\t{a.board?.revision}\t{a.board?.state}\t{flickPhase}\t{v.Playing}\t{expressionPlayback.Mouth.Rms:F4}\t{a.choice?.source}\t{expressionPlayback.ActiveId}\t{a.stage.extend:F2}\t{a.stage.ponder:F2}\t{a.stage.thrust:F2}\t{a.stage.aim}\t{a.stage.mode}\t{arcadeAudio?.isPlaying}\t{Time.frameCount}\t{a.choice?.gesture}\t{a.choice?.run}\t{a.choice?.context}\t{a.audience.phase}\t{a.audience.target}\t{a.audience.cue?.mode}\t{a.audience.quote}\t{a.audience.cue?.text}\t{a.board?.cells}\t{a.choice?.index}\t{a.stage.marked.Count}"));
      shot++;
     }
     if(!a.ended||a.error!=null)break;
     if(a.board.state=="lost")losses++;else wins++;

    }
   }
   int length=tap.count;
   using(var file=new BinaryWriter(File.Create(Path.Combine(root,"sound.pcm"))))
    for(int i=0;i<length;i++)file.Write((short)(Mathf.Clamp(tap.pcm[i],-1,1)*32767));
   Debug.Log($"ARCADE done wins={wins} losses={losses} shots={shot} samples={length} peak={tap.pcm.Max():F3} underruns={v.Underruns}");
   Destroy(frame);Destroy(tap);Application.Quit(wins+losses>=3?0:1);
  }
 }
}