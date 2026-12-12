using System;
using System.Collections;
using System.Linq;
using System.IO;
using UnityEngine;

namespace Mori {
 public sealed partial class So1MateApp {
  bool testingShare;
  IEnumerator CheckSharing(){
   yield return new WaitForSecondsRealtime(2);
   var args=Environment.GetCommandLineArgs();
   var folder=Environment.GetEnvironmentVariable("MORI_TEST_PROFILE");
   if(args.Contains("--share-budget")&&desktop.HasStartupVirtualDesktop&&Settings.avatarId=="builtin"){
    var loaded=Settings.shareAwaiting&&Settings.shareCount==1&&Settings.shareNextUtc>DateTime.UtcNow.Ticks&&!ShareBudget;
    var until=Settings.shareNextUtc;int day=Settings.shareDay;
    Settings.shareNextUtc=0;
    bool stillSilent=!ShareBudget;
    Settings.shareAwaiting=false;
    bool afterHour=ShareBudget;
    Settings.shareNextUtc=until;
    bool hourGate=!ShareBudget;
    Settings.shareNextUtc=0;Settings.shareCount=2;Settings.shareDay=ShareDay;
    bool todayBlocked=!ShareBudget;
    Settings.shareDay=ShareDay-1;
    bool tomorrow=ShareBudget;
    Settings.shareAwaiting=true;Settings.shareNextUtc=until;Settings.shareCount=1;Settings.shareDay=day;
    bool ok=loaded&&stillSilent&&afterHour&&hourGate&&todayBlocked&&tomorrow;
    Debug.Log($"SHARE budget loaded={loaded} noReply={stillSilent} nextHour={afterHour} hourGate={hourGate} daily={todayBlocked} tomorrow={tomorrow}");
    Application.Quit(ok?0:1);yield break;
   }
   if(!desktop.HasStartupVirtualDesktop||Settings.avatarId!="builtin"||SelfManagedChat||conversation.Count!=0){
    Debug.LogError("SHARE unexpected desktop, model or history");Application.Quit(1);yield break;
   }
   var config=ModelEndpoint.Normalize(new ModelProfile{enabled=true,desktopBubble=true,includeMemory=true});
   SaveModelProfile(config,null);
   testingShare=true;
   if(!hasApiKey||config.provider!="deepseek"||!emotionCore.LifeSharing){
    Debug.LogError("SHARE prerequisites key="+hasApiKey+" protocol="+emotionCore.LifeSharing);Application.Quit(1);yield break;
   }
   HandleControl(new ControlRequest{action="life_sharing",flag=true,id=memory.CurrentPersonaId});
   if(args.Contains("--share-ledge")){
    Settings.windows=true;scanAt=Time.time+235;
    if(!desktop.OfferLifeLedge()){Debug.LogError("SHARE no ledge");Application.Quit(1);yield break;}
   }
   Debug.Log("SHARE live "+config.baseUrl+" "+config.model+" "+memory.Avatar(Settings.avatarId).name+" awaiting="+Settings.shareAwaiting);
   var deadline=Time.time+215;
   LifeSession seen=null;float next=0;
   while(Time.time<deadline){
    if(living?.entry!=null&&seen!=living){
     seen=living;
     Debug.Log($"SHARE confirmed t={Time.time:F2} action={seen.entry.action} motive={seen.entry.motive} gaze={seen.rendered} seated={pet.LooksSeated()} seconds={seen.choice.seconds:F1} history={conversation.Count}");
    }
    if(Time.time>=next){
     next=Time.time+10;
     Debug.Log($"SHARE t={Time.time:F2} status={ShareStatus()} can={ShareEligible} state={mind.State} idle={desktopObservation?.idleSeconds} outcome={shareOutcome}");
    }
    if(shareOutcome!=null&&shareOutcome!="pending")break;
    yield return null;
   }
   var line=conversation.LastOrDefault();
   Debug.Log($"SHARE outcome={shareOutcome} input={shareInput} output={shareOutput} line={line?.text} sync={desktopReply==line?.text} evidence="+JsonUtility.ToJson(EpisodeSnapshot()));
   if(shareOutcome!="shown"||line?.role!="assistant"||line.text!=desktopReply||conversation.Count!=1||
     session.History.LastOrDefault()?.content!=line.text||shareOutput<=0||ShareBudget||!Settings.shareAwaiting||Settings.shareCount!=1){
    Debug.LogError("SHARE not displayed or mismatch");Application.Quit(1);yield break;
   }
   yield return new WaitForSecondsRealtime(.45f);
   ScreenCapture.CaptureScreenshot(Path.Combine(folder,"share.png"));
   if(args.Contains("--share-reply")){
    yield return new WaitForSecondsRealtime(2);
    BeginChat("刚才你主动说的那件事，哪里最合你心意呀？");
    deadline=Time.time+98;
    while(modelStatusLive.pending&&Time.time<deadline)yield return null;
    var last=conversation.Last();
    Debug.Log($"SHARE reply={last.text} in={modelStatusLive.inputTokens} out={modelStatusLive.outputTokens} sync={last.text==desktopReply} waiting={Settings.shareAwaiting}");
    if(conversation.Count!=3||last.role!="assistant"||last.text!=desktopReply||modelStatusLive.outputTokens<1||
       Settings.shareAwaiting||ShareBudget){Debug.LogError("SHARE followup failed");Application.Quit(1);yield break;}
   }else{
    yield return new WaitForSecondsRealtime(18);
    if(!Settings.shareAwaiting||ShareBudget||conversation.Count!=1||Time.unscaledTime<desktopReplyUntil){
     Debug.LogError("SHARE repeated or lingered");Application.Quit(1);yield break;
    }
    Debug.Log("SHARE ignored 18s dismissed, no second line");
   }
   Debug.Log("SHARE PASS");Application.Quit();
  }
 }
}
