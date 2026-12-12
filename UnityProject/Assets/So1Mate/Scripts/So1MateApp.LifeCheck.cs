using System;
using System.Collections;
using System.IO;
using System.Linq;
using UnityEngine;

namespace Mori {
 public sealed partial class DesktopBridge {
  internal bool OfferLifeLedge(){
   var window=OpenIsolatedLedge();
   if(window==IntPtr.Zero)return false;
   var area=WorkArea;
   if(!SetWindowPos(window,IntPtr.Zero,(int)(area.x+area.width*.59f),(int)(area.y+area.height*.65f),
    (int)(area.width*.36f),(int)(area.height*.25f),0x0040|0x0010|0x0004)||!QueryWindow(window,out var bounds))return false;
   LastExternal=new WindowTarget{Handle=window,Title="隔离测试窗",Bounds=bounds};
   return true;
  }
 }
 public sealed partial class So1MateApp {
  IEnumerator CheckGrowth(){
   yield return new WaitForSecondsRealtime(2.5f);
   var folder=Environment.GetEnvironmentVariable("MORI_TEST_PROFILE");
   var args=Environment.GetCommandLineArgs();
   if(!desktop.HasStartupVirtualDesktop||Settings.avatarId!="builtin"||conversation.Count!=0){
    Debug.LogError("GROWTH wrong profile");Application.Quit(1);yield break;
   }
   if(args.Contains("--qa-life-window")){
    Settings.windows=true;scanAt=Time.time+240;
    if(!desktop.OfferLifeLedge()){Debug.LogError("GROWTH no ledge");Application.Quit(1);yield break;}
   }
   float limit=Time.realtimeSinceStartup+220;
   int before=-1;
   LifeSession seen=null;
   while(Time.realtimeSinceStartup<limit){
    var v=CurrentLifeView;
    if(v?.interests?.Length==6){
     int total=v.interests.Sum(i=>i.completed);
     if(before<0){
      before=total;Debug.Log("GROWTH start "+memory.Avatar(Settings.avatarId).name+" "+JsonUtility.ToJson(v));
      if(args.Contains("--qa-habit-controls")){
       if(v.habits==null||!v.habits.Any(h=>h.established)){Debug.LogError("HABIT missing multi-day fixture");Application.Quit(1);yield break;}
       // Only the simulated QA profile is changed by this suite.
       var h=v.habits.First(item=>item.established);
       var fingerprint=JsonUtility.ToJson(v.interests.First(row=>row.kind==h.kind));
       float until=Time.realtimeSinceStartup+12;
       while(!File.Exists(Path.Combine(folder,"ui-ready"))&&Time.realtimeSinceStartup<until)yield return null;
       foreach(var op in new[]{"pause","resume","pause_all","resume_all","forget"}){
        int rev=CurrentLifeView.revision;
        HandleControl(new ControlRequest{action="life_habit",id=v.persona,text=h.id,extra=op});
        float timeout=Time.realtimeSinceStartup+4;
        while(CurrentLifeView.revision==rev&&Time.realtimeSinceStartup<timeout)yield return null;
        var state=CurrentLifeView;
        var entry=state.habits.FirstOrDefault(item=>item.id==h.id);
        bool ok=op=="forget"?entry==null:op.EndsWith("_all")?state.habitsPaused==(op=="pause_all"):entry?.paused==(op=="pause");
        if(!ok||state.revision==rev||JsonUtility.ToJson(state.interests.First(row=>row.kind==h.kind))!=fingerprint){
         Debug.LogError("HABIT control mismatch "+op);Application.Quit(1);yield break;
        }
        Debug.Log("HABIT PASS "+op);
       }
       var appPath=Path.Combine(Directory.GetParent(Application.dataPath).FullName,"So1MateManager.exe");
       HandleControl(new ControlRequest{action="desktop_app_add",description="隔离测试应用",text=appPath,flag=false});
       var app=DesktopApps.First(row=>row.path==appPath);
       bool valid=true;
       foreach(bool mark in new[]{true,false}){
        HandleControl(new ControlRequest{action="desktop_app_game",id=app.id,flag=mark});
        var current=DesktopApps.First(row=>row.id==app.id);
        valid&=current.gameContext==mark&&!current.enabled;
       }
       HandleControl(new ControlRequest{action="desktop_app_remove",id=app.id});
       Debug.Log("HABIT game marker independent="+valid);Application.Quit(valid?0:1);yield break;
      }
      if(args.Contains("--qa-growth-signals")){
       float interest=v.interests[1].preference;
       foreach(var signal in new[]{"more","less","clear"}){
        HandleControl(new ControlRequest{action="life_signal",id=v.persona,text="observe",extra=signal});
        var expected=signal=="more"?1:signal=="less"?-1:0;
        float deadline=Time.realtimeSinceStartup+3;
        while(CurrentLifeView?.interests[1].signal!=expected&&Time.realtimeSinceStartup<deadline)yield return null;
        var item=CurrentLifeView?.interests[1];
        if(item==null||item.signal!=expected||item.preference!=interest){Debug.LogError("GROWTH feedback mismatch");Application.Quit(1);yield break;}
        Debug.Log("GROWTH signal "+signal+" unchanged="+interest);
       }
       Application.Quit();yield break;
      }
      if(args.Contains("--qa-growth-read")){
       Debug.Log("GROWTH read only hasExperience="+HasExperience);Application.Quit(v.status=="restored"&&!HasExperience?0:1);yield break;
      }
     }
     if(living?.entry!=null&&seen!=living){
      seen=living;
      Debug.Log($"GROWTH confirmed start={living.start:F2} at={Time.time:F2} state={mind.State} seated={pet.LooksSeated()} gaze={living.rendered} "+JsonUtility.ToJson(living.choice));
      ScreenCapture.CaptureScreenshot(Path.Combine(folder,"growth-"+total+".png"));
     }
     if(total>before){
      Debug.Log("GROWTH end "+JsonUtility.ToJson(v));
      if(conversation.Count==0&&seen!=null&&v.status is "saved" or "restored"){
       Debug.Log("GROWTH PASS no chat");Application.Quit();yield break;
      }
      break;
     }
    }
    yield return null;
   }
   Debug.LogError("GROWTH did not finish");Application.Quit(1);
  }
  IEnumerator CheckLiveLife(){
   yield return new WaitForSecondsRealtime(3);
   var folder=Environment.GetEnvironmentVariable("MORI_TEST_PROFILE");
   if(!desktop.HasStartupVirtualDesktop||Settings.avatarId!="builtin"||SelfManagedChat||conversation.Count!=0){
    Debug.LogError("LIVE prerequisites failed");Application.Quit(1);yield break;
   }
   bool ledge=Environment.GetCommandLineArgs().Contains("--qa-life-window");
   if(ledge){
    Settings.windows=true;scanAt=Time.time+180;
    if(!desktop.OfferLifeLedge()){Debug.LogError("NO LEDGE");Application.Quit(1);yield break;}
    Debug.Log("LIVE fixture: real isolated window, no activity assigned");
   }
   Debug.Log("LIVE passive "+memory.Avatar(Settings.avatarId).name+" autonomous="+mind.Autonomous);
   float deadline=Time.realtimeSinceStartup+80;
   int seen=0;
   float logAt=0;
   while(Time.realtimeSinceStartup<deadline){
    if(Time.realtimeSinceStartup>=logAt){
     Debug.Log($"LIVE t={Time.time:F1} enabled={LifeEnabled} quiet={LifeQuiet} engaged={LifeEngaged} ready={CanChooseLife} state={mind.State} until={mind.Until:F1} choice={living?.choice.kind} seat={LifeSeat(out _)} idle={desktopObservation?.idleSeconds}");
     logAt=Time.realtimeSinceStartup+6;
    }
    if(living?.entry!=null&&Time.time-living.start>1.5f&&(RecentLife()?.Count??0)>seen){
     seen=RecentLife().Count;
     Debug.Log($"LIVE executed t={Time.time:F1} {JsonUtility.ToJson(living.choice)} state={mind.State} gazeOrBeat={living.rendered} seatedRig={pet.LooksSeated()} posture={PhysicalNow()}");
     ScreenCapture.CaptureScreenshot(Path.Combine(folder,"life-"+seen+".png"));
     if(seen>=2){yield return new WaitForSecondsRealtime(4);break;}
    }
    yield return null;
   }
   Debug.Log("LIVE before chat turns="+conversation.Count+" evidence="+JsonUtility.ToJson(EpisodeSnapshot()));
   if(seen<1||conversation.Count!=0||modelStatusLive.pending){Debug.LogError("NO PASSIVE HISTORY");Application.Quit(1);yield break;}
   var config=ModelEndpoint.Normalize(new ModelProfile{enabled=true,desktopBubble=true,includeMemory=false});
   SaveModelProfile(config,null);
   if(!hasApiKey||config.provider!="deepseek"){Debug.LogError("NO MODEL");Application.Quit(1);yield break;}
   var probe=new EpisodeProbe{actual=new ModelConnection(()=>profileDirectory,()=>memory.CurrentPersonaId)};
   conversationBackend=probe;
   Debug.Log("LIVE "+config.baseUrl+" "+config.model);
   int n=0;
   string[] prompts=ledge?new[]{"我刚没跟你说话，你自己做了些什么？","最早那下是出于什么心思？","后来为什么换了，谁决定的呀？","我们说话前你做了什么、为什么想这么做？现在还在做吗？"}:new[]{"刚刚我没跟你说话的时候，你自己都在干嘛？","最开始怎么突然有这个念头了？","后来为啥又停了，是周围没什么好玩的，还是我让你停的？","开聊前你是怎么打发这段时间的？为什么想这么做？"};
   foreach(string prompt in prompts){
    if(n==3)ResetChat();
    probe.raw=probe.summary=probe.request=null;
    BeginChat(prompt);
    deadline=Time.realtimeSinceStartup+95;
    while(modelStatusLive.pending&&Time.realtimeSinceStartup<deadline)yield return null;
    if(probe.raw==null&&CanRetryChat){
     RetryModelChat();deadline=Time.realtimeSinceStartup+55;
     while(modelStatusLive.pending&&Time.realtimeSinceStartup<deadline)yield return null;
    }
    yield return new WaitForSecondsRealtime(.5f);
    var last=conversation.Last();
    Debug.Log($"LIVE TURN {++n} history={probe.history} in={modelStatusLive.inputTokens} out={modelStatusLive.outputTokens} Q={prompt} | context={probe.summary} | request={probe.request} | raw={probe.raw} | shown={last.text} | bubble={desktopReply==last.text}");
    if(probe.raw==null||modelStatusLive.outputTokens<1||last.role!="assistant"||desktopReply!=last.text){
     Debug.LogError("MODEL OR BUBBLE ERROR: "+modelStatusLive.detail);Application.Quit(1);yield break;
    }
    ScreenCapture.CaptureScreenshot(Path.Combine(folder,"reply-"+n+".png"));
    yield return new WaitForSecondsRealtime(.8f);
   }
   Debug.Log("LIVE PASS");Application.Quit(0);
  }
 }
}
