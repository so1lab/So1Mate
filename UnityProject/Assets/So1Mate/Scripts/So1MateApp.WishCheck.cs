using System;
using System.Collections;
using System.Linq;
using System.IO;
using UnityEngine;
namespace Mori {
 public sealed partial class So1MateApp {
  IEnumerator CheckWish(){
   var args=Environment.GetCommandLineArgs();
   bool waiting=args.Contains("--wish-wait"),lift=args.Contains("--wish-lift");
   var folder=Environment.GetEnvironmentVariable("MORI_TEST_PROFILE");
   bool ok=true;
   void Test(bool valid,string label){ok&=valid;Debug.Log("WISH "+(valid?"PASS ":"FAIL ")+label);}
   WishView Now()=>CurrentLifeView?.wish;
   IEnumerator Until(Func<bool> ready,float seconds){
    float deadline=Time.realtimeSinceStartup+seconds;
    while(!ready()&&Time.realtimeSinceStartup<deadline)yield return null;
   }
   IEnumerator Ask(string prompt){
    BeginChat(prompt);yield return Until(()=>!modelStatusLive.pending,70);
    yield return new WaitForSecondsRealtime(.8f);
    var line=conversation.LastOrDefault();
    Test(line?.role=="assistant"&&line?.source=="deepseek-flash"&&desktopReply==line.text&&
     new[]{"音乐","节奏","拍子","点头","跟着","歌","摇","晃","旋律","律动"}.Any(term=>line.text.Contains(term)),prompt+" => "+line?.text);
   }
   if(!desktop.HasStartupVirtualDesktop||Settings.avatarId!="builtin"||!desktop.IsolatedContact||SelfManagedChat){
    Debug.LogError("WISH invalid test desktop");Application.Quit(1);yield break;
   }
   testingShare=true;Settings.windows=false;Settings.senseMusic=true;
   Settings.autonomous=mind.Autonomous=true;nextDesktopObservation=Time.unscaledTime+210;
   desktopObservation=new DesktopObservation{windowAvailable=true,idleSeconds=24,playback="paused"};
   lifeAfter=Time.unscaledTime+8;
   yield return Until(()=>Now()!=null,7);
   Test(Now()?.kind=="listen"&&Now()?.phase=="waiting"&&living==null,"waiting without playback "+memory.Avatar(Settings.avatarId).name+" "+JsonUtility.ToJson(Now()));
   if(!ok){Application.Quit(1);yield break;}
   string link=Path.Combine(folder,"wish-id.txt");
   string key=Now().id;
   if(!lift){
    SaveModelProfile(ModelEndpoint.Normalize(new ModelProfile{enabled=true,includeMemory=true,desktopBubble=true}),null);
    if(!hasApiKey||Settings.connection.provider!="deepseek"){Application.Quit(1);yield break;}
    ResetChat();
    HandleControl(new ControlRequest{action="life_sharing",flag=true,id=memory.CurrentPersonaId});
   }
   if(waiting){
    File.WriteAllText(link,key);
    yield return new WaitForSecondsRealtime(3);
    Test(conversation.Count==0&&shareOutcome==null,"no unsolicited speech while waiting");
    yield return Ask("这会儿你有什么自己想做、还没等到机会的事吗？");
    yield return Ask("要是接下来由你自己挑，你在盼着什么呀？");
    ResetChat();Application.Quit(ok?0:1);yield break;
   }
   if(!lift)Test(File.ReadAllText(link)==key,"same intention after restart");
   desktopObservation.playback="playing";desktopObservation.fullscreen=true;
   lifeAfter=0;
   yield return new WaitForSecondsRealtime(4);
   Test(Now()?.id==key&&Now()?.phase=="waiting"&&living==null&&conversation.Count==0,"fullscreen defers action and speech");
   desktopObservation.fullscreen=false;
   yield return Until(()=>living?.entry!=null||Now()?.phase=="closed",15);
   Test(living?.choice?.wishId==key&&living.rendered&&living.entry?.kind=="listen"&&Now()?.phase!="done",
    "real rendered sway, simulated playback "+mind.State+" "+JsonUtility.ToJson(Now())+" ready="+CanChooseLife+" playing="+HeardMusic);
   if(!ok){Application.Quit(1);yield break;}
   yield return new WaitForSecondsRealtime(2);
   Test(Now()?.phase=="active"&&conversation.Count==0,"active confirmed, no early speech");
   if(lift){
    var grip=BackGripOnScreen();liftCheckRunning=true;BeginDrag(grip);UpdateDrag(grip+new Vector2(26,-70));
    yield return new WaitForSecondsRealtime(.6f);EndDrag();liftCheckRunning=false;
    yield return new WaitForSecondsRealtime(3);
    Test(Now()?.id==key&&Now()?.phase=="waiting"&&shareOutcome==null&&CurrentLifeView.interests[5].completed==0,"interrupted without credit "+Now()?.detail);
    HandleControl(new ControlRequest{action="life_wish",id=memory.CurrentPersonaId,text=key,extra="drop"});
    yield return Until(()=>Now()?.phase=="closed",4);
    Test(Now()?.phase=="closed"&&conversation.Count==0,"dismissal honored");
   }else{
    yield return Until(()=>Now()?.phase is "done" or "closed",21);
    Test(Now()?.phase=="done"&&CurrentLifeView.interests[5].completed==1,"completed once "+JsonUtility.ToJson(Now()));
    yield return Until(()=>shareOutcome!=null&&shareOutcome!="pending",27);
    var line=conversation.LastOrDefault();
    Test(shareOutcome=="shown"&&line!=null&&conversation.Count==1&&desktopReply==line.text&&Settings.shareAwaiting&&!ShareBudget,
     "DeepSeek share "+shareOutcome+" "+line?.text+" benefit="+CurrentLifeView.interests[5].benefit+" count="+Settings.shareCount);
    yield return new WaitForSecondsRealtime(5);
    Test(conversation.Count<=1,"no repeat");
    yield return Ask("刚才那件你自己惦记的事，后来怎么样了？");
   }
   Debug.Log("WISH done "+ok);
   yield return new WaitForSecondsRealtime(2);
   Application.Quit(ok?0:1);
  }
 }
}
