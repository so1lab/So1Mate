using System;
using System.IO;
using System.Linq;
using System.Collections;
using UnityEngine;
namespace Mori {
 public sealed partial class So1MateApp {
  sealed class EpisodeProbe:IConversationBackend {
   internal IConversationBackend actual;
   internal string raw,request,summary;
   internal int history,calls;
   public IEnumerator Ask(ModelProfile config,ConversationTurn turn,Action<ConversationResult> finish){
    calls++;history=turn.History.Length;
    summary=JsonUtility.ToJson(JsonUtility.FromJson<ChatContext>(turn.Context).experience);
    return actual.Ask(config,turn,result=>{
     request=result.Reply?.bodyRequest;raw=result.Reply?.text;finish(result);
    });
   }
  }
  IEnumerator CheckLiveActivity(){
   yield return new WaitForSecondsRealtime(2);
   string folder=Environment.GetEnvironmentVariable("MORI_TEST_PROFILE");
   Settings.windows=true;Settings.focus=false;Settings.quietHours=false;
   mind.Quiet=false;mind.Autonomous=false;Settings.autonomous=false;Settings.reactions.Clear();
   var config=ModelEndpoint.Normalize(new ModelProfile{enabled=true,desktopBubble=true,includeMemory=false});
   var path=Path.Combine(folder,"prompts.txt");
   if(!File.Exists(path)){Application.Quit(1);yield break;}
   var prompts=File.ReadAllLines(path);
   SaveModelProfile(config,null);
   if(!ActivityEnabled||!hasApiKey||!desktop.HasStartupVirtualDesktop||Settings.avatarId!="builtin"||SelfManagedChat||prompts.Length!=8){
    Debug.LogError("LIVE prerequisites failed");Application.Quit(1);yield break;
   }
   var probe=new EpisodeProbe{actual=new ModelConnection(()=>profileDirectory,()=>memory.CurrentPersonaId)};
   conversationBackend=probe;
   Debug.Log("LIVE "+config.baseUrl+" "+config.model+" "+memory.Avatar(Settings.avatarId).name);
   int n=0;
   IEnumerator Ask(){
    var prompt=prompts[n];
    probe.raw=probe.summary=probe.request=null;probe.history=-1;
    BeginChat(prompt);
    float deadline=Time.realtimeSinceStartup+105;
    while(modelStatusLive.pending&&Time.realtimeSinceStartup<deadline)yield return null;
    if(probe.raw==null&&CanRetryChat){
     RetryModelChat();deadline=Time.realtimeSinceStartup+55;
     while(modelStatusLive.pending&&Time.realtimeSinceStartup<deadline)yield return null;
    }
    yield return new WaitForSecondsRealtime(.45f);
    var last=conversation.Last();
    Debug.Log($"TURN {++n} history={probe.history} state={mind.State} phase={activity?.phase} in={modelStatusLive.inputTokens} out={modelStatusLive.outputTokens} Q={prompt} | context={probe.summary} | request={probe.request} | raw={probe.raw} | shown={last.text} | bubble={desktopReply==last.text}");
    if(probe.raw==null||modelStatusLive.outputTokens<1||last.role!="assistant"||desktopReply!=last.text){
     Debug.LogError("MODEL OR BUBBLE ERROR: "+modelStatusLive.detail);Application.Quit(1);yield break;
    }
    ScreenCapture.CaptureScreenshot(Path.Combine(folder,"reply-"+n+".png"));
    yield return new WaitForSecondsRealtime(.6f);
   }
   void Lift(){
    var pos=BackGripOnScreen();liftCheckRunning=true;
    BeginDrag(pos);UpdateDrag(pos+new Vector2(40,-76));
   }
   void Drop(){EndDrag();liftCheckRunning=false;}
   DialoguePerformanceTest("qa_dialogue_seat");
   yield return new WaitForSecondsRealtime(1.5f);
   if(!pet.LooksSeated()||activity?.kind!="window"){Debug.LogError("NO SEAT");Application.Quit(1);yield break;}
   var window=perchedWindow;
   Lift();yield return new WaitForSecondsRealtime(.6f);
   yield return Ask();
   Drop();yield return new WaitForSecondsRealtime(3.5f);
   if(!pet.LooksSeated()||activity?.resumed!=true||perchedWindow!=window){Debug.LogError("NO RESUME");Application.Quit(1);yield break;}
   Debug.Log("PASS physically seated on original window");
   yield return Ask();
   yield return Ask();
   Lift();yield return new WaitForSecondsRealtime(.45f);
   yield return Ask();
   if(!desktop.CloseIsolatedLedge()||WindowStillExists(window)){Debug.LogError("WINDOW STILL EXISTS");Application.Quit(1);yield break;}
   Debug.Log("PASS original test HWND destroyed");
   Drop();yield return new WaitForSecondsRealtime(3);
   var events=RecentEpisodes();
   if(perched||activity!=null||events?.Count!=2||events[0].grip==events[1].grip||
      events[0].recovery!="已重新坐回原窗沿"||events[1].reason!="原窗口已关闭，窗沿消失"||
      Mathf.Abs(feet.y-Ground())>1||mind.State!="Idle"){
    Debug.LogError("BAD EPISODES "+JsonUtility.ToJson(EpisodeSnapshot()));Application.Quit(1);yield break;
   }
   Debug.Log("PASS two independent episodes and grounded feet");
   yield return Ask();yield return Ask();yield return Ask();
   ResetChat();
   yield return Ask();
   Debug.Log("LIVE DONE");Application.Quit();
  }
 }
}
