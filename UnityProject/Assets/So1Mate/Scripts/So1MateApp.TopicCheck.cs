using System;
using System.Collections;
using System.Linq;
using UnityEngine;

namespace Mori {
 public sealed partial class So1MateApp {
  IEnumerator CheckTopics(){
   if(!desktop.HasStartupVirtualDesktop||Settings.avatarId!="builtin"||!desktop.IsolatedContact||SelfManagedChat){
    Debug.LogError("TOPIC invalid isolation");Application.Quit(1);yield break;
   }
   bool ok=true;
   void Test(bool valid,string label){
    ok&=valid;Debug.Log("TOPIC "+(valid?"PASS ":"FAIL ")+DateTime.Now.ToString("HH:mm:ss")+" "+label);
   }
   IEnumerator Until(Func<bool> ready,float seconds){
    float deadline=Time.realtimeSinceStartup+seconds;
    while(!ready()&&Time.realtimeSinceStartup<deadline)yield return null;
   }
   bool reply=Environment.GetCommandLineArgs().Contains("--topics-reply");
   qaAttentionOffset=new Vector2(600,-180);
   testingShare=true;Settings.windows=false;Settings.senseMusic=true;Settings.autonomous=mind.Autonomous=true;
   nextDesktopObservation=Time.unscaledTime+360;
   desktopObservation=new DesktopObservation{windowAvailable=true,idleSeconds=24,playback="paused",fullscreen=true};
   yield return Until(()=>(Diary?.traits?.Length>0||Diary?.conversationTopics?.Length>0)&&CurrentLifeView?.supportsTopics==true,12);
   SaveModelProfile(ModelEndpoint.Normalize(new ModelProfile{enabled=true,includeMemory=true,desktopBubble=true}),null);
   HandleControl(new ControlRequest{action="life_sharing",flag=true,id=memory.CurrentPersonaId});
   var trait=Diary?.traits?.FirstOrDefault()??Diary?.conversationTopics?.FirstOrDefault();
   Test(TopicsEnabled&&ShareBudget&&trait?.days==4&&conversation.Count==0,"isolated "+memory.Avatar(Settings.avatarId).name+" "+Settings.connection.model+" days="+trait?.days+" "+trait?.topic);
   if(!ok){Application.Quit(1);yield break;}
   yield return new WaitForSecondsRealtime(7);
   Test(shareOutcome==null&&conversation.Count==0&&Settings.shareCount==0,"silent during fullscreen");
   desktopObservation.fullscreen=false;
   float start=Time.realtimeSinceStartup;
   yield return Until(()=>shareOutcome!=null&&shareOutcome!="pending",195);
   var line=conversation.LastOrDefault();
   var record=line?.response;
   Test(shareOutcome=="shown"&&line?.source=="主动分享 · DeepSeek"&&conversation.Count==1&&
    desktopReply==line.text&&shareOutput>0&&line.text.EndsWith("？")&&openTopicTicket!=null&&openShareKind==trait.topic&&
    session.History.LastOrDefault()?.content==line.text,
    "question "+shareOutcome+" t="+(Time.realtimeSinceStartup-start)+" "+line?.text+" kind="+openShareKind+" mood="+Feeling?.mode+" tokens="+shareOutput);
   if(!ok||record==null){Application.Quit(1);yield break;}
   var head=pet.Root.GetComponentsInChildren<Animator>().First(a=>a.isHuman).GetBoneTransform(HumanBodyBones.Head);
   var arm=pet.Root.GetComponentsInChildren<Animator>().First(a=>a.isHuman).GetBoneTransform(HumanBodyBones.RightUpperArm);
   var armStart=arm.localRotation;float armAngle=0;
   var initial=head.localRotation;
   float angle=0,weight=0,until=Time.realtimeSinceStartup+3.6f;
   while(Time.realtimeSinceStartup<until){
    if(expressionPlayback.ActiveId==record.expression){
     armAngle=Mathf.Max(armAngle,Quaternion.Angle(armStart,arm.localRotation));angle=Mathf.Max(angle,Quaternion.Angle(initial,head.localRotation));weight=Mathf.Max(weight,expressionPlayback.Weight);
    }
    yield return null;
   }
   yield return Until(()=>record.actionResult=="completed"||record.actionResult=="interrupted",10);
   Test(Mathf.Max(angle,armAngle)>1&&weight>.15f&&record.actionResult=="completed"&&record.expressionResult=="shown",
    record.action+" status="+record.actionResult+" head="+angle+" arm="+armAngle+" "+record.expression+" weight="+weight);
   Test(Settings.questionNextUtc>DateTime.UtcNow.AddHours(23).Ticks&&Settings.shareCount==1&&Settings.shareAwaiting&&!ShareBudget,"awaiting user");
   if(reply){
    var answer=trait.topic=="talk.漫画"?"我喜欢科幻漫画，最喜欢看主角开着飞船去冒险。":trait.topic=="listen"?"我听游戏配乐最容易跟着晃，尤其喜欢钢琴那段。":"我喜欢坐在地毯上看漫画，顺便撸猫。";
    BeginChat(answer);
    yield return Until(()=>!modelStatusLive.pending,70);
    yield return new WaitForSecondsRealtime(2);
    var text=conversation.LastOrDefault();
    Test(text?.source=="deepseek-flash"&&text.role=="assistant"&&conversation.Count==3&&!Settings.shareAwaiting&&!ShareBudget&&
     desktopReply==text.text,answer+" => "+text?.text);
   }else{
    yield return new WaitForSecondsRealtime(22);
    Test(conversation.Count==1&&Settings.shareCount==1&&Settings.shareAwaiting,"no follow-up");
   }
   Debug.Log("TOPIC DONE "+ok);Application.Quit(ok?0:1);
  }
 }
}
