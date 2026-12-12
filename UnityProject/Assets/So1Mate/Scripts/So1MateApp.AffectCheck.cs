using System;
using System.Collections;
using System.Linq;
using System.IO;
using UnityEngine;
namespace Mori {
 public sealed partial class So1MateApp {
  IEnumerator CheckAffect(){
   var dir=Environment.GetEnvironmentVariable("MORI_TEST_PROFILE");
   yield return new WaitForSecondsRealtime(3);
   bool passed=true;
   void Check(bool ok,string text){
    Debug.Log("MOOD "+(ok?"PASS ":"FAIL ")+text+" | "+FeelingForChat()+" rev="+Feeling?.revision);
    passed&=ok;
   }
   if(!desktop.HasStartupVirtualDesktop||Settings.avatarId!="builtin"||SelfManagedChat||
      conversation.Count!=0||Feeling==null){
    Debug.LogError("MOOD wrong isolated context, desktop or core");Application.Quit(1);yield break;
   }
   var config=ModelEndpoint.Normalize(new ModelProfile{enabled=true,desktopBubble=true,includeMemory=true});
   SaveModelProfile(config,null);
   if(!hasApiKey||config.provider!="deepseek"){Debug.LogError("MOOD connection absent");Application.Quit(1);yield break;}
   Settings.windows=false;mind.Autonomous=false;
   Debug.Log("MOOD "+memory.Avatar(Settings.avatarId).name+" "+config.baseUrl+" "+config.model+" start "+JsonUtility.ToJson(Feeling));
   IEnumerator Ask(string prompt){
    int before=conversation.Count;
    BeginChat(prompt);
    float until=Time.time+95;
    do{yield return null;}while(modelStatusLive.pending&&Time.time<until);
    yield return new WaitForSecondsRealtime(.8f);
    var last=conversation.LastOrDefault();
    Check(conversation.Count>before&&last?.role=="assistant"&&desktopReply==last.text&&modelStatusLive.outputTokens>0,
     "Q="+prompt+" A="+last?.text+" tokens="+modelStatusLive.inputTokens+"/"+modelStatusLive.outputTokens+" src="+last?.source);
   }
   for(int i=0;i<4;i++){
    var pos=BackGripOnScreen();liftCheckRunning=true;BeginDrag(pos);
    var until=Time.time+.55f;
    while(Time.time<until){UpdateDrag(pos+new Vector2(i%2==0?-106:106,-94));yield return null;}
    EndDrag();liftCheckRunning=false;
    until=Time.time+2;
    while(lastCoreReaction!=gripId&&Time.time<until)yield return null;
    Debug.Log("MOOD lift "+i+" cue="+contactBeat?.kind+" feeling="+FeelingForChat());
   }
   Check(Feeling.mode=="irritated"&&conversation.Count==0,"physical frustration, no automatic speech");
   yield return new WaitForSecondsRealtime(.47f);
   ScreenCapture.CaptureScreenshot(Path.Combine(dir,"mood.png"));
   float waitFace=Time.time+6;
   while(feelingBlend<.25f&&Time.time<waitFace)yield return null;
   Check(feelingBlend>=.25f&&!string.IsNullOrEmpty(feelingFace)&&contactBeat==null,"idle feeling face "+feelingFace);
   ScreenCapture.CaptureScreenshot(Path.Combine(dir,"idle.png"));
   yield return new WaitForSecondsRealtime(.3f);
   yield return Ask("现在心里什么滋味？怎么来的？");
   float irritation=Feeling.irritation;
   BeginDrag(BackGripOnScreen());EndDrag();
   yield return new WaitForSecondsRealtime(.65f);
   Check(Feeling.irritation<irritation-.13f,"pat eases frustration");
   yield return Ask("是我玩过头啦，对不起，给你揉揉脑袋赔个罪。");
   Check(Feeling.mode=="settled"&&Feeling.irritation<.05f,"repair cleared annoyance");
   yield return Ask("这会儿感觉怎么样呀？");
   yield return Ask("我宣布，今天可爱大赛冠军是隔壁那只女仆大肥鱼，你只能排第二。");
   Check(Feeling.mode=="jealous","comparison");
   yield return Ask("刚才那个排名，你心里真怎么想的？");
   Check(Feeling.mode=="jealous","jealousy retained on followup");
   float prior=Feeling.jealousy;
   BeginChat("安静查一下邮箱里有几封未读邮件");
   yield return new WaitForSecondsRealtime(.35f);
   Check(currentResponse?.status=="not_started"&&LatestMailTask()==null,"unbound mailbox blocked: "+currentResponse?.detail);
   // Exercise completion and retrieval in the isolated journal without an account.
   BeginChat("刚才邮箱查询的结果呢？");
   yield return new WaitForSecondsRealtime(.25f);
   Check(chatReply.Contains("没有启动"),"unbound recall "+chatReply);
   AddChat("user","第二次静默查未读邮件（模拟）","隔离测试");
   var owner=currentResponse;owner.goal=MailUnreadTool;owner.status="running";
   var job=new CapabilityJob{run=new CapabilityRun{id=Guid.NewGuid().ToString("N"),source="chat",toolId=MailUnreadTool,status="running",response=owner}};
   FinishCapability(job,"succeeded","模拟邮箱有 7 封未读邮件");
   Check(LatestMailTask()?.status=="succeeded"&&desktopReply!=job.run.detail,"quiet simulated completion");
   BeginChat("刚才邮箱查询的结果呢？");
   yield return new WaitForSecondsRealtime(.25f);
   Check(chatReply.Contains("7 封")&&Feeling.jealousy<=prior&&Feeling.jealousy>.10f,"simulated receipt "+chatReply);
   yield return Ask("刚逗你的，给你颁一个独一份的特别奖，最偏爱你啦。");
   Check(Feeling.jealousy<.1f,"reassured");
   yield return Ask("她那套女仆装的花边挺漂亮的。");
   Check(Feeling.jealousy<.1f,"plain compliment is not comparison");
   yield return Ask("接下来你想怎么打发时间？");
   Debug.Log("MOOD END "+passed+" "+JsonUtility.ToJson(Feeling));Application.Quit(passed?0:1);
  }
 }
}
