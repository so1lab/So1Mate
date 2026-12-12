using System;
using System.Collections;
using System.Linq;
using UnityEngine;
namespace Mori {
 public sealed partial class So1MateApp {
  IEnumerator CheckReflection(){
   if(!desktop.HasStartupVirtualDesktop||Settings.avatarId!="builtin"||!desktop.IsolatedContact||SelfManagedChat){
    Debug.LogError("REVISIT invalid desktop");Application.Quit(1);yield break;
   }
   bool ok=true;
   void Test(bool valid,string label){
    ok&=valid;Debug.Log("REVISIT "+(valid?"PASS ":"FAIL ")+DateTime.Now.ToString("HH:mm:ss")+" "+label+" "+LiveReflection?.stage);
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
   bool resume=Environment.GetCommandLineArgs().Contains("--resume-question");
   bool story=Environment.GetCommandLineArgs().Contains("--qa-story");
   bool quietCheck=Environment.GetCommandLineArgs().Contains("--quiet-check");
   Settings.windows=false;Settings.senseMusic=true;testingShare=true;
   Settings.autonomous=mind.Autonomous=true;nextDesktopObservation=Time.unscaledTime+650;
   desktopObservation=new DesktopObservation{windowAvailable=true,idleSeconds=24,playback="paused"};
   qaAttentionOffset=new Vector2(600,-180);lifeAfter=Time.unscaledTime+16;
   yield return Until(()=>Diary?.entries?.Length>0&&AttentionNow?.focus=="rest",14);
   SaveModelProfile(ModelEndpoint.Normalize(new ModelProfile{enabled=true,includeMemory=true,desktopBubble=true}),null);
   if(!hasApiKey||Settings.connection.provider!="deepseek"){Debug.LogError("REVISIT missing model");Application.Quit(1);yield break;}
   if(quietCheck){
    int prior=conversation.Count,spent=Settings.shareCount;
    Test(Settings.shareAwaiting&&!ShareBudget&&spent==1,"awaiting reply survived restart");
    desktopObservation.playback="playing";lifeAfter=0;
    yield return new WaitForSecondsRealtime(20);
    Test(conversation.Count==prior&&shareOutcome==null&&spent==Settings.shareCount,"no repeat after restart");
    Debug.Log("STORY RESTART "+ok);Application.Quit(ok?0:1);yield break;
   }
   if(story&&resume){
    HandleControl(new ControlRequest{action="life_sharing",flag=true,id=memory.CurrentPersonaId});
    Test(StoryEnabled&&ShareBudget,"permission enabled with fresh budget");
   }
   Test(ReflectionEnabled&&DiaryAI&&conversation.Count==0,"isolated "+memory.Avatar(Settings.avatarId).name+" diary="+Diary?.entries?.Length);
   lifeAfter=0;
   if(!resume){
    desktopObservation.playback="playing";
    yield return Until(()=>living?.entry!=null&&CurrentInquiry?.phase=="active",14);
    Test(living?.entry?.kind=="listen"&&living.rendered&&conversation.Count==0,"initial voluntary movement");
    if(!ok){Application.Quit(1);yield break;}
    var grip=BackGripOnScreen();liftCheckRunning=true;BeginDrag(grip);UpdateDrag(grip+new Vector2(26,-70));
    yield return new WaitForSecondsRealtime(.7f);EndDrag();liftCheckRunning=false;
    desktopObservation.playback="paused";
    yield return Until(()=>LiveReflection?.stage=="pending",7);
    yield return new WaitForSecondsRealtime(3);
    Test(LiveReflection?.stage=="pending"&&CurrentLifeView.interests[5].completed==0&&conversation.Count==0,
     "lift saved unanswered "+JsonUtility.ToJson(LiveReflection)+" diary="+Diary?.entries?.Length+" inquiry="+CurrentInquiry?.phase);
    Application.Quit(ok?0:1);yield break;
   }
   yield return Until(()=>LiveReflection!=null,6);
   Test(LiveReflection!=null&&LiveReflection.reviewed==0,"restored "+JsonUtility.ToJson(LiveReflection));
   if(!ok){Application.Quit(1);yield break;}
   string key=LiveReflection.id;
   yield return Until(()=>LiveReflection?.stage=="recalled",255);
   Test(LiveReflection?.id==key&&LiveReflection.stage=="recalled"&&conversation.Count==0&&
    LiveReflection.recalled-LiveReflection.opened>=TimeSpan.TicksPerSecond*90,
    "unprompted recall, playback still paused "+JsonUtility.ToJson(LiveReflection)+" activity="+living?.choice?.kind);
   if(!ok){Application.Quit(1);yield break;}
   yield return Until(()=>!string.IsNullOrEmpty(LiveReflection?.note),15);
   Test(!string.IsNullOrEmpty(LiveReflection?.note),"first private note "+LiveReflection?.note);
   yield return new WaitForSecondsRealtime(6);
   bool Opportunity()=>CanChooseLife||living?.choice.kind=="company"&&!living.choice.planned&&Time.time-living.start>5;
   yield return Until(Opportunity,170);
   Test(Opportunity()&&conversation.Count==0,"fresh opportunity, no chat, activity="+living?.choice.kind);
   desktopObservation.playback="playing";
   yield return Until(()=>living?.entry?.kind=="listen",60);
   Test(living?.entry?.kind=="listen"&&living.rendered&&LiveReflection?.stage=="revisiting","later movement "+CurrentInquiry?.phase+" "+living?.choice?.kind);
   yield return Until(()=>LiveReflection?.reviewed>0,95);
   Test(LiveReflection?.id==key&&LiveReflection.reviewed>LiveReflection.recalled&&
    CurrentLifeView.interests[5].completed>0&&conversation.Count==0,"updated after actual completion "+JsonUtility.ToJson(LiveReflection));
   yield return Until(()=>!string.IsNullOrEmpty(LiveReflection?.note),15);
   Test(!string.IsNullOrEmpty(LiveReflection?.note)&&conversation.Count==0,"second private note "+LiveReflection?.note);
   if(story){
    yield return Until(()=>shareOutcome!=null&&shareOutcome!="pending",42);
    var msg=conversation.LastOrDefault();
    var receipt=msg?.response;
    Test(shareOutcome=="shown"&&conversation.Count==1&&msg?.role=="assistant"&&msg?.source=="主动分享 · DeepSeek"&&
     receipt?.goal=="主动分享"&&desktopReply==msg.text&&shareOutput>0,
     "STORY line="+msg?.text+" result="+shareOutcome+" budget="+Settings.shareCount+" idle="+CanChooseLife+
     " enabled="+StoryEnabled+" topic="+LiveReflection?.stage+" shareReady="+ShareEligible);
    if(!ok||receipt==null){Application.Quit(1);yield break;}
    var head=pet.Root.GetComponentsInChildren<Animator>().FirstOrDefault(a=>a.isHuman)?.GetBoneTransform(HumanBodyBones.Head);
    Quaternion initial=head==null?Quaternion.identity:head.localRotation;
    float maxFace=0,maxAngle=0;
    float until=Time.realtimeSinceStartup+3.5f;
    while(Time.realtimeSinceStartup<until){
     if(expressionPlayback.ActiveId==receipt.expression){
      maxFace=Mathf.Max(maxFace,expressionPlayback.Weight);
      if(head!=null)maxAngle=Mathf.Max(maxAngle,Quaternion.Angle(initial,head.localRotation));
     }
     yield return null;
    }
    Test(receipt.actionResult=="completed"&&receipt.effects.Any(v=>v.channel=="action"&&v.startedUtc!=null)&&maxAngle>1,
     "STORY motion="+receipt.action+" result="+receipt.actionResult+" head delta="+maxAngle);
    Test(receipt.expressionResult=="shown"&&maxFace>.15f,"STORY face="+receipt.expression+" weight="+maxFace);
    Test(Settings.shareAwaiting&&!ShareBudget&&Settings.shareCount==1&&Settings.shareNextUtc>DateTime.UtcNow.AddMinutes(58).Ticks,"STORY cooldown and no reply gate");
    yield return new WaitForSecondsRealtime(24);
    Test(conversation.Count==1&&Settings.shareCount==1&&!ShareBudget&&Settings.shareAwaiting,"STORY stayed silent");
    Debug.Log("STORY DONE "+ok);Application.Quit(ok?0:1);yield break;
   }
   yield return Ask("刚才我没和你说话的时候，有没有自己想起什么没弄明白的事？");
   yield return Ask("你后来又试过没有？这两次能得出一样的结论吗？");
   yield return Ask("照你这么说，前后两次都确实帮你解闷了，对吗？");
   HandleControl(new ControlRequest{action="life_reflection",id=memory.CurrentPersonaId,text=key,extra="dismiss"});
   yield return new WaitForSecondsRealtime(2);
   Test(LiveReflection==null,"dismissed");
   Debug.Log("REVISIT DONE "+ok);Application.Quit(ok?0:1);
  }
 }
}
