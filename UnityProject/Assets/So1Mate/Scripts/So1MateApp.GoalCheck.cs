using System;
using System.Collections;
using System.IO;
using System.Linq;
using UnityEngine;

namespace Mori {
 public sealed partial class So1MateApp {
  bool goalCheckNear;
  IEnumerator CheckGoals(){
   var args=Environment.GetCommandLineArgs();
   var folder=Environment.GetEnvironmentVariable("MORI_TEST_PROFILE");
   bool lift=args.Contains("--test-interruption"),stop=args.Contains("--test-stop");
   yield return new WaitForSecondsRealtime(2);
   if(!desktop.HasStartupVirtualDesktop||Settings.avatarId!="builtin"||conversation.Count!=0){
    Debug.LogError("GOAL unexpected desktop or profile");Application.Quit(1);yield break;
   }
   Debug.Log("GOAL desktop1 workwear isolated | simulated pointer only, lift="+lift+" stop="+stop);
   goalCheckNear=true;
   float limit=Time.realtimeSinceStartup+63;
   string id=null,previous=null;
   int glances=0,waves=0;
   LifeSession seen=null;
   bool interrupted=false,stopped=false,waiting=false,paused=false;
   while(Time.realtimeSinceStartup<limit){
    var g=CurrentLifeView?.goal;
    if(g!=null&&previous!=g.detail){
     previous=g.detail;Debug.Log($"GOAL {Time.time:F2} {mind.State} "+JsonUtility.ToJson(g));
    }
    if(g?.phase=="paused")paused=true;
    if(g?.phase=="waiting")waiting=true;
    if(living?.entry!=null&&living!=seen){
     seen=living;
     if(id==null)id=seen.choice.goalId;
     if(id!=seen.choice.goalId||seen.choice.motive!="greet"){
      Debug.LogError("GOAL different selection "+JsonUtility.ToJson(seen.choice));Application.Quit(1);yield break;
     }
     if(seen.choice.kind=="observe"&&seen.rendered)glances++;
     if(seen.choice.kind=="wave"&&pet.WavingHandRaised())waves++;
     Debug.Log("GOAL actual "+JsonUtility.ToJson(seen.entry)+" raised="+pet.WavingHandRaised());
     ScreenCapture.CaptureScreenshot(Path.Combine(folder,"check-"+glances+"-"+waves+".png"));
     if(lift&&!interrupted){
      yield return new WaitForSecondsRealtime(.22f);
      var pos=BackGripOnScreen();liftCheckRunning=true;
      BeginDrag(pos);UpdateDrag(pos+new Vector2(34,-65));
      interrupted=moved&&mind.State=="Dragged";
      yield return new WaitForSecondsRealtime(.85f);
      EndDrag();liftCheckRunning=false;
     }
    }
    if(stop&&!stopped&&g?.phase=="ready"){
     BeginChat("先别动");stopped=holdDialoguePose;
    }
    if(g?.phase=="closed"){
     yield return new WaitForSecondsRealtime(2.5f);
     bool valid=g.id==id&&glances==(lift?2:1)&&(!lift||paused&&interrupted&&g.retries==1&&RecentEpisodes()?.LastOrDefault()?.recovery?.Contains("已经挥过手")==true)&&
      (stop?stopped&&waves==0&&holdDialoguePose:waiting&&waves==1)&&living==null;
     Debug.Log("GOAL "+(valid?"PASS":"FAIL")+" glances="+glances+" waves="+waves+" paused="+paused+" stopped="+stopped+" "+JsonUtility.ToJson(EpisodeSnapshot()));
     Application.Quit(valid?0:1);yield break;
    }
    yield return null;
   }
   Debug.LogError("GOAL timeout "+mind.State+" "+JsonUtility.ToJson(CurrentLifeView));Application.Quit(1);
  }
 }
}
