using System;
using System.Collections;
using System.Linq;
using UnityEngine;
namespace Mori {
 public sealed partial class So1MateApp {
  IEnumerator CheckInquiry(){
   if(!desktop.HasStartupVirtualDesktop||Settings.avatarId!="builtin"||!desktop.IsolatedContact||SelfManagedChat){
    Debug.LogError("WONDER invalid desktop");Application.Quit(1);yield break;
   }
   bool ok=true,lift=Environment.GetCommandLineArgs().Contains("--inquiry-lift");
   bool observe=Environment.GetCommandLineArgs().Contains("--inquiry-observe");
   int index=observe?1:5;
   void Test(bool valid,string label){ok&=valid;Debug.Log("WONDER "+(valid?"PASS ":"FAIL ")+label+" "+CurrentInquiry?.phase);}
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
   Settings.windows=false;Settings.senseMusic=true;testingShare=true;
   Settings.autonomous=mind.Autonomous=true;nextDesktopObservation=Time.unscaledTime+230;
   desktopObservation=new DesktopObservation{windowAvailable=true,idleSeconds=24,playback="paused"};
   qaAttentionOffset=new Vector2(600,-180);lifeAfter=Time.unscaledTime+22;
   yield return Until(()=>Diary?.entries?.Length>0&&AttentionNow?.focus=="rest",14);
   Test(InquiriesEnabled&&CurrentInquiry==null&&Diary?.traits?.Length==0,"no initial inference "+memory.Avatar(Settings.avatarId).name+" diary="+Diary?.status+" samples="+Diary?.entries?.Length);
   SaveModelProfile(ModelEndpoint.Normalize(new ModelProfile{enabled=true,includeMemory=true,desktopBubble=true}),null);
   if(!hasApiKey||Settings.connection.provider!="deepseek"){Debug.LogError("WONDER missing model");Application.Quit(1);yield break;}
   ResetChat();HandleControl(new ControlRequest{action="life_sharing",flag=true,id=memory.CurrentPersonaId});
   lifeAfter=0;desktopObservation.playback="playing";
   yield return Until(()=>CurrentInquiry!=null,6);
   Test(CurrentInquiry?.phase=="considering"&&living==null,"association "+JsonUtility.ToJson(CurrentInquiry)+" focus="+AttentionNow?.focus);
   if(!ok){Application.Quit(1);yield break;}
   lifeAfter=0;
   yield return Until(()=>living?.entry!=null&&CurrentInquiry?.phase=="active",10);
   Test(living?.choice.inquiryId==CurrentInquiry?.id&&living?.entry?.kind==(observe?"observe":"listen")&&living.rendered&&conversation.Count==0,"rendered, no prompt or speech");
   if(!ok){Application.Quit(1);yield break;}
   if(lift){
    var grip=BackGripOnScreen();liftCheckRunning=true;BeginDrag(grip);UpdateDrag(grip+new Vector2(26,-70));
    yield return new WaitForSecondsRealtime(.6f);EndDrag();liftCheckRunning=false;
   }
   yield return Until(()=>CurrentInquiry?.phase is "supported" or "weak" or "closed",24);
   lifeAfter=Time.unscaledTime+175;
   yield return new WaitForSecondsRealtime(2);
   Test(CurrentInquiry?.execution?.Contains(observe?"转头":"点头")==true,"execution evidence "+CurrentInquiry?.execution);
   Test(CurrentInquiry!=null&&(lift?CurrentInquiry.phase=="closed"&&CurrentLifeView.interests[index].completed==0:
    (CurrentInquiry.phase=="supported"||CurrentInquiry.phase=="weak")&&CurrentLifeView.interests[index].completed==1),"verified result "+JsonUtility.ToJson(CurrentInquiry));
   Test(conversation.Count==0&&shareOutcome==null,"no forced share");
   if(lift){
    yield return Ask("刚才你像在试什么，我把你拎起来以后你试出结果没？");
    yield return Ask("那以前的那回和这回，你能分开讲讲吗？");
   }else if(observe){
    yield return Ask("音乐响起来以后你怎么想起做这件事的呀？");
    yield return Ask("你刚才扭头有看到谁吗，还是只是好奇？");
    yield return Ask("我没注意到，你到底有没有转过头？能确定旁边是谁吗？");
   }else{
    yield return Ask("刚才怎么突然想动一动啦，想起哪件事了？");
    yield return Ask("所以你这回试下来是什么感觉，以后每次都会这样吗？");
   }
   HandleControl(new ControlRequest{action="life_inquiry",flag=false,id=memory.CurrentPersonaId});
   yield return new WaitForSecondsRealtime(1.5f);
   Test(InquiryForChat()==null&&CurrentLifeView?.inquiry==null,"cleared after opt out");
   Debug.Log("WONDER DONE "+ok);Application.Quit(ok?0:1);
  }
 }
}
