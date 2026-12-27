using System;
using System.IO;
using System.Collections;
using System.Linq;
using UnityEngine;
namespace Mori {
 public sealed partial class So1MateApp {
  IEnumerator CheckShow(string root){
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
   // Reuse the enabled extension when a multi-broadcast check relaunches the same isolated profile.
   if(extensions.Find(MineId)?.enabled!=true){
    var preview=InspectExtension(new ControlRequest{id="mines"});
    if(preview.error!=null){Debug.LogError(preview.error);Application.Quit(2);yield break;}
    Debug.Log(ExtensionControl(new ControlRequest{action="extension_install",id=preview.ticket,flag=true}));
   }
   string file=Path.Combine(root,"scenarios.txt");
   var tests=File.ReadAllLines(file).Where(x=>!string.IsNullOrWhiteSpace(x)).Take(6).ToArray();
   var tap=UnityEngine.Object.FindFirstObjectByType<AudioListener>().gameObject.AddComponent<SpeechCheckTap>();
   OpenBroadcast(null);
   bool bridge=desktop.IsolatedContact&&File.Exists(Path.Combine(root,"multiplayer"));
   if(bridge){
    RoomManage("room_link"); RoomManage("room_text");
    File.WriteAllText(Path.Combine(root,"qa-room"),roomPort.Pair);
   }
   File.WriteAllText(Path.Combine(root,"ready"),hz.ToString());
   deadline=Time.realtimeSinceStartup+90;
   while(!File.Exists(Path.Combine(root,"begin"))&&Time.realtimeSinceStartup<deadline)yield return null;
   if(!LiveActive||Time.realtimeSinceStartup>=deadline){Application.Quit(3);yield break;}
   tap.pcm=new float[hz*450];
   int ok=0;
   using(var log=new StreamWriter(Path.Combine(root,"show.tsv")){AutoFlush=true}){
    for(int k=0;k<tests.Length;k++){
     var lines=tests[k].Split('|');
     bool first=false,second=false,late=false;
     feet=goal=new Vector2(W/2+108,Ground());mind.Set("Idle","测试待机",2);
     Debug.Log("SHOW begin "+(k+1)+" "+LiveMines());
     var a=arcade;if(a==null)break;
     // Isolated renderer regression. Only a recorded terminal observation is replayed.
     var fixture=Path.Combine(root,"qa-fall.txt");
     if(k==0&&desktop.IsolatedContact&&File.Exists(fixture)){
      string cells=File.ReadAllText(fixture).Trim();
      if(cells.Length!=25||cells.Count(c=>c=='!')!=1||cells.Count(c=>c=='*')!=4||
         cells.Any(c=>"012345678!?*".IndexOf(c)<0))throw new InvalidDataException();
      Debug.Log("QA recorded fall replay (excluded from game statistics)");
      a.choice=new ArcadeChoice{impact="startled",impactFace="dizzy",index=cells.IndexOf('!')};
      var state=new ArcadeBoard{version=1,size=5,mines=5,round=a.round,game="mines",state="lost",
        revision=1,cells=cells,last=cells.IndexOf('!')};
      a.cameraPlan=new StudioCue{impactZoom=1.36f,flightEase=.085f,onLoss="回放测试",goal="回放测试",label="",streak=""};
      a.observed=System.Threading.Tasks.Task.FromResult(state);
     }
     int count=0;
     while(arcade==a&&tap.count<tap.pcm.Length-hz&&LiveActive){
      yield return new WaitForEndOfFrame();
      var b=a.board;var p=a.poll;
      if(!first&&b?.state=="playing"&&b.revision>=(lines.Length>3&&int.TryParse(lines[3],out int at)?at:0)){
       first=true;
       if(lines.Length>0&&lines[0].Length>0)Debug.Log("SIM "+PostComment(a,lines[0])+" "+lines[0]);
      }
      if(p!=null&&p.task==null&&lines.Length>1&&count<lines[1].Length&&p.deadline-Time.unscaledTime<3.44f-.64f*count){
       string side=lines[1][count].ToString();
       Debug.Log($"SIM ballot {side} accepted={PostComment(a,side,"sim"+count)}");count++;
      }
      if(p?.selected!=null&&!late){
       late=true;Debug.Log("SIM late accepted="+PostComment(a,"B","late"));
      }
      if(!second&&b?.state=="playing"&&b.revision>=(lines.Length>4&&int.TryParse(lines[4],out int follow)?follow:2)&&lines.Length>2&&lines[2].Length>0&&a.poll==null&&a.observed==null){
       second=true;Debug.Log("SIM "+PostComment(a,lines[2])+" "+lines[2]);
      }
      log.WriteLine(FormattableString.Invariant($"{DateTime.UtcNow.Ticks}\t{tap.count}\t{k+1}\t{b?.revision}\t{b?.state}\t{a.audience.phase}\t{v.Playing}\t{expressionPlayback.Mouth.Rms:F4}\t{a.stage.aim}\t{a.choice?.index}\t{a.stage.mode}\t{a.audience.quote}\t{a.caption}\t{a.audience.cue?.text}\t{expressionPlayback.ActiveId}\t{a.ownsVoice}\t{flickPhase}\t{Time.frameCount}"));
     }
     if(!a.ended||a.error!=null||!LiveActive)break;
     ok++;
     yield return new WaitForSecondsRealtime(.64f);
    }
   }
   int n=tap.count;
   File.WriteAllText(Path.Combine(root,"end"),n.ToString());
   using(var fileOut=new BinaryWriter(File.Create(Path.Combine(root,"show.pcm"))))
    for(int i=0;i<n;i++)fileOut.Write((short)(Mathf.Clamp(tap.pcm[i],-1,1)*32767));
   Debug.Log($"SHOW done games={ok} underruns={v.Underruns} samples={n}");Destroy(tap);
   yield return new WaitForSecondsRealtime(2);
   Application.Quit(ok==tests.Length?0:1);
  }
 }
}
