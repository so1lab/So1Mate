using System;
using System.Collections;
using System.Linq;
using UnityEngine;
namespace Mori {
 public sealed partial class So1MateApp {
  IEnumerator CheckAttention(){
   if(!desktop.HasStartupVirtualDesktop||Settings.avatarId!="builtin"||!desktop.IsolatedContact||SelfManagedChat){
    Debug.LogError("ATTN invalid test desktop");Application.Quit(1);yield break;
   }
   bool ok=true;
   void Test(bool valid,string label){
    ok&=valid;Debug.Log("ATTN "+(valid?"PASS ":"FAIL ")+label+" "+AttentionNow?.focus+" "+AttentionNow?.scene);
   }
   IEnumerator Until(Func<bool> ready,float seconds){
    float deadline=Time.realtimeSinceStartup+seconds;
    while(!ready()&&Time.realtimeSinceStartup<deadline)yield return null;
   }
   IEnumerator Ask(string prompt){
    BeginChat(prompt);yield return Until(()=>!modelStatusLive.pending,65);
    yield return new WaitForSecondsRealtime(.8f);
    var line=conversation.LastOrDefault();
    Test(line?.role=="assistant"&&line?.source=="deepseek-flash"&&desktopReply==line.text,prompt+" => "+line?.text);
   }
   testingShare=true;Settings.windows=false;Settings.senseMusic=Settings.senseAudio=true;
   Settings.autonomous=mind.Autonomous=true;nextDesktopObservation=Time.unscaledTime+230;
   desktopObservation=new DesktopObservation{windowAvailable=true,idleSeconds=24,playback="paused"};
   Vector2 far=new Vector2(580,-160),near=new Vector2(-145,-180);
   qaAttentionOffset=far;lifeAfter=Time.unscaledTime+210;
   yield return Until(()=>AttentionNow?.focus=="rest",10);
   Test(AttentionNow?.focus=="rest"&&softLook.sqrMagnitude<.01f,"far pointer ignored "+memory.Avatar(Settings.avatarId).name);
   SaveModelProfile(ModelEndpoint.Normalize(new ModelProfile{enabled=true,includeMemory=true,desktopBubble=true}),null);
   if(!hasApiKey||Settings.connection.provider!="deepseek"){Debug.LogError("ATTN no model");Application.Quit(1);yield break;}
   ResetChat();HandleControl(new ControlRequest{action="life_sharing",flag=true,id=memory.CurrentPersonaId});
   qaAttentionOffset=near;yield return new WaitForSecondsRealtime(.14f);qaAttentionOffset=far;
   yield return new WaitForSecondsRealtime(1.4f);
   Test(lastLook==null,"brief flyby");
   desktopObservation.fullscreen=true;desktopObservation.playback="playing";lifeAfter=0;
   yield return new WaitForSecondsRealtime(4);
   Test(AttentionNow?.focus=="quiet"&&living==null&&conversation.Count==0,"fullscreen inhibits voluntary motion and speech");
   desktopObservation.fullscreen=false;desktopObservation.playback="paused";lifeAfter=Time.unscaledTime+210;
   yield return new WaitForSecondsRealtime(1.3f);
   Test(AttentionNow?.focus=="settle","quiet release");
   yield return Until(()=>AttentionNow?.focus=="rest",6);
   desktopObservation.playback="playing";
   yield return Until(()=>AttentionNow?.focus=="playback",4);
   Test(AttentionNow?.focus=="playback","stable music signal");
   desktopObservation.idleSeconds=0;qaAttentionOffset=near;yield return Until(()=>lastLook=="鼠标",5);
   Test(AttentionNow?.focus=="pointer"&&softLook.x<-.12f,"rendered gaze "+softLook);
   yield return new WaitForSecondsRealtime(4);
   desktopObservation.idleSeconds=6;
   Test(softLook.sqrMagnitude<.01f&&AttentionNow?.focus!="pointer"&&conversation.Count==0,"release stationary pointer");
   qaAttentionOffset=far;
   yield return new WaitForSecondsRealtime(1.2f);
   Debug.Log("ATTN evidence "+JsonUtility.ToJson(AttentionForChat()));
   yield return Ask("刚刚你那一眼是在看啥，什么把你吸引过去了？");
   yield return Ask("你能听出来放的是哪首，曲风怎么样吗？");
   yield return Ask("前面你安安静静的那会儿，我是在打游戏吗？");
   HandleControl(new ControlRequest{action="life_attention",flag=false,id=memory.CurrentPersonaId});
   yield return new WaitForSecondsRealtime(1.5f);
   Test(CurrentLifeView?.attention==null&&AttentionForChat()==null&&lastLook==null,"disabled and cleared");
   Debug.Log("ATTN DONE "+ok);Application.Quit(ok?0:1);
  }
 }
}
