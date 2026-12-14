using System;
using System.Collections;
using System.IO;
using System.Linq;
using UnityEngine;

namespace Mori {
 public sealed partial class So1MateApp {
  IEnumerator CheckStage(string path){
   bool ok=true;
   void Check(bool value,string what){Debug.Log((value?"PASS: ":"FAIL: ")+what);ok&=value;}
   yield return new WaitForSecondsRealtime(2.2f);
   for(int i=0;i<150&&avatarLoading;i++)yield return new WaitForSecondsRealtime(.1f);
   Settings.quietHours=false;Settings.focus=false;mind.Autonomous=false;mind.Quiet=false;Settings.windows=true;
   Settings.connection.desktopBubble=true;
   nextDesktopObservation=float.PositiveInfinity;
   qaPeerTargets=Array.Empty<Vector2>();peerLookUntil=0;
   yield return new WaitForSecondsRealtime(1);
   Check(emotionCore.Ready&&emotionCore.PerformanceV2,"v2 negotiated");
   var reply=new ConversationReply{participation="act",text="嗯，我想好了。先把周一藏起来。",performance=new PerformanceDraft{
    version=2,intent="tease",segments=new[]{new TurnSegment{id="a",text="嗯，我想好了。"},new TurnSegment{id="b",text="先把周一藏起来。"}},
    beats=new[]{
     new PerformanceBeat{id="ready",segment="a",when="before_show",gaze="up"},
     new PerformanceBeat{id="one",segment="a",when="on_show",gesture="nod",tone="neutral"},
     new PerformanceBeat{id="two",segment="b",when="on_show",gesture="shrug",tone="thinking",gaze="aside"},
     new PerformanceBeat{id="last",segment="b",when="after_read",pause="half",gesture="small_laugh",tone="mischievous"}
    }}};
   var d=reply.performance;
   Check(!BeatClock.Valid(d,"different"),"text drift rejected");
   var aligned=JsonUtility.FromJson<PerformanceDraft>(JsonUtility.ToJson(d));
   var noComma=reply.text.Replace("，","");
   Check(BeatClock.Valid(aligned,noComma)&&string.Concat(aligned.segments.Select(p=>p.text))==noComma,"separator alignment preserves displayed text");
   var pause=JsonUtility.FromJson<PerformanceDraft>(JsonUtility.ToJson(d));
   pause.segments[0].text="等一下——";pause.segments[1].text="想到啦。";
   Check(BeatClock.Valid(pause,"等一下，想到啦。")&&pause.segments[0].text=="等一下，","pause punctuation keeps boundary");
   Check(!BeatClock.Valid(d,reply.text.Replace("好","不好")),"negation cannot be aligned");
   var amount=JsonUtility.FromJson<PerformanceDraft>(JsonUtility.ToJson(d));
   amount.segments[0].text="1,234";
   Check(!BeatClock.Valid(amount,"1234"+amount.segments[1].text),"numeric boundary protected");
   Check(!BeatClock.Valid(d,reply.text.Replace("。","？")),"question polarity protected");
   Check(GestureLine("我挥手。明天见。")=="明天见。","safe spoken clause survives");
   Check(TextConstraint("只输出结果")&&!TextConstraint("讲个笑话"),"explicit text constraint");
   d.beats[1].id="ready";Check(!BeatClock.Valid(d,reply.text),"duplicate rejected");d.beats[1].id="one";
   d.beats[2].gesture="run";Check(!BeatClock.Valid(d,reply.text),"unknown gesture rejected");d.beats[2].gesture="shrug";
   var legacy=BuildTurnPlan(reply.text,new PerformanceDraft{version=1,segments=d.segments,actionSegmentId="b"},action:DialogueNod);
   Check(legacy.version==1&&legacy.actionSegmentId=="b","legacy second clause");
   AddChat("user","先别动","QA");
   Check(!TryStage(reply,PlanGestures("先别动"),reply.text,"QA"),"stillness blocks stage");
   Settings.connection.desktopBubble=false;
   Check(!TryStage(reply,PlanGestures("你好"),reply.text,"QA"),"disabled bubble blocks stage");
   Settings.connection.desktopBubble=true;
   var silent=new ConversationReply{participation="words",expressionTone="shared_joke",expression="preset:happy"};
   ResolveDelivery(silent,PlanGestures("只用文字"),"只用文字","可以",true,true);
   Check(silent.textOnly&&silent.participation=="words","explicit words beat face");
   var happy=new ConversationReply{participation="words",expressionTone="shared_joke",expression="preset:happy"};
   ResolveDelivery(happy,PlanGestures("聊聊"),"聊聊","好呀",true,true);
   Check(happy.participation=="face"&&happy.expression=="preset:happy","eligible face without body action");
   var jokePlan=PlanGestures("聊聊");
   var joke=new ConversationReply{participation="words",expressionTone="playful_decline",expression="custom:dislike"};
   Check(RequestedMotionFace(jokePlan,joke,"nod")==null,"cooperative gesture excludes accidental refusal");
   if(AllowedFace(jokePlan,joke.expression)==null){
    ResolveDelivery(joke,jokePlan,"聊聊","有点意思",true,true);
    Check(joke.participation!="face","unavailable custom face is not played");
    joke=new ConversationReply{participation="words",expressionTone="shared_joke",expression="preset:happy"};
   }
   string recent=joke.expression;
   recentDialogueFaces[recent]=Time.time;
   ResolveDelivery(joke,jokePlan,"聊聊","有点意思",true,true);
   Check(joke.participation=="face"&&joke.expression!=recent&&AllowedFace(jokePlan,joke.expression)!=null,"direct expressive face rotates");
   recentDialogueFaces.Remove(recent);
   ShowChatLine("好。","QA");
   var simulated=new BeatClock(d);int events=0;
   void Step(bool visible)=>simulated.Advance(.1f,visible,true,_=>events++,()=>{});
   for(int i=0;i<50;i++)Step(false);
   Check(events==0,"no invisible beat");
   for(int i=0;i<55;i++)Step(true);
   Check(events==1&&simulated.Next(),"one exposure despite redraws");
   for(int i=0;i<17;i++)Step(true);
   Check(events==2,"delayed reveal");
   for(int i=0;i<35;i++)Step(true);
   Check(events==3&&simulated.Done,"single after-read");
   ResponseRecord Play(){
    AddChat("user","周末过得太快了。","QA");
    bool accepted=TryStage(reply,PlanGestures("周末过得太快了。"),reply.text,"QA");
    Check(accepted,"accepted "+DialoguePosture+" state="+mind.State+" stageFree="+StageFree+" CanNod="+CanNod+
     " chat="+DesktopChatVisible+" expanded="+desktopExpanded+" bubble="+Settings.connection.desktopBubble+" busy="+motions.Busy+
     " carrying="+carrying+" quiet="+QuietCompany+" held="+holdDialoguePose+" seat="+(seatedGestureOwner!=null)+" peer="+SocialGaze);
    return currentResponse;
   }
   IEnumerator Complete(string label){
    int count=conversation.Count;var owner=Play();bool second=false,finish=false;
    float limit=Time.unscaledTime+10;
    while(stage!=null&&Time.unscaledTime<limit){
     if(stage.age>.37f&&stage.playing?.id=="two"&&!second){
      second=true;yield return new WaitForEndOfFrame();SaveOverlayPreview(Path.Combine(path,label+"-second.png"),feet.x-225,feet.y-185,feet.x+175,feet.y+80);
     }
     if(stage.age>.42f&&stage.playing?.id=="last"&&!finish){
      finish=true;yield return new WaitForEndOfFrame();SaveOverlayPreview(Path.Combine(path,label+"-finish.png"),feet.x-225,feet.y-185,feet.x+175,feet.y+80);
     }
     yield return null;
    }
    Debug.Log("PERF "+label+" "+JsonUtility.ToJson(owner));
    Check(second&&finish&&stage==null&&conversation.Count==count+2&&conversation.Last().text==reply.text,"one message / "+label);
    Check(owner.effects?.Count(e=>e.channel=="action"&&e.state=="completed")==3&&owner.expressionResult=="shown"&&owner.expression!="neutral","applied / "+label);
   }
   yield return Complete("standing");
   yield return CheckCatalogBeats(path,Check);
   var frozen=Play();
   yield return new WaitForSecondsRealtime(.78f);
   HandleControl(new ControlRequest{action="chat",text="先别动"});
   Check(stage==null&&frozen.effects?.Any(e=>e.state=="interrupted")==true,"spoken stop cancels pending beats");
   holdDialoguePose=false;quietCompanyUntil.Remove(memory.CurrentPersonaId);yield return new WaitForSecondsRealtime(.6f);
   d.beats[2].gesture="nod";var interrupted=Play();
   yield return new WaitForSecondsRealtime(.74f);
   var grab=feet+new Vector2(0,-110);liftCheckRunning=true;
   BeginDrag(grab);UpdateDrag(grab+new Vector2(12,-32));
   Check(stage==null&&interrupted.effects?.Any(e=>e.target=="nod"&&e.state=="interrupted")==true&&
    interrupted.effects.Any(e=>e.target=="nod"&&e.state=="skipped")&&conversation.Last().text==d.segments[0].text,"lift stops and drops unrevealed tail");
   Check(TurnReceipts()?.LastOrDefault(t=>t.channel=="gesture")?.status=="interrupted","recall ignores discarded cues");
   EndDrag();liftCheckRunning=false;
   yield return new WaitForSecondsRealtime(2);
   d.beats[2].gesture="shrug";
   if(Environment.GetEnvironmentVariable("SO1MATE_PERF_LIVE")=="1"){
    var config=ModelEndpoint.Normalize(new ModelProfile{enabled=true,includeMemory=true,desktopBubble=true});
    SaveModelProfile(config,null);
    Check(hasApiKey,"DeepSeek credential available");
    if(hasApiKey){
     liveDialogueCheck=true;int played=0,round=0;
     var prompts=Environment.GetEnvironmentVariable("SO1MATE_PERF_VARIANT")=="1"?
      new[]{"我今天的理财方式是路过奶茶店，假装自己已经喝了。","我省了三十块。","其实我在担心这个月交完房租就没多少钱了。","我省了三十块。"}:
      new[]{"我刚发现了一个发财秘诀，每天少买一栋别墅。你觉得呢？","快，咱俩现在就是首富了，第一笔钱你打算怎么花？","我宣布，今天的家务由扫地机器人全权负责。你这个大总管准备干嘛？","其实我今天有点失落，先别逗我了。"};
     foreach(var prompt in prompts){
      liveModelReply=null;
      HandleControl(new ControlRequest{action="chat",text=prompt});
      float until=Time.unscaledTime+65;
      round++;string captured=null;
      do {
       yield return new WaitForEndOfFrame();
       if(stage?.playing!=null&&stage.age>.35f&&stage.playing.id!=captured){
        captured=stage.playing.id;
        SaveOverlayPreview(Path.Combine(path,"live-"+round+"-"+captured+".png"),feet.x-245,feet.y-192,feet.x+190,feet.y+40);
       }
      }while((modelStatusLive.pending||stage!=null||conversation.Last().role=="user")&&Time.unscaledTime<until);
      Debug.Log("PERF live "+prompt+" => "+conversation.Last().text+" proposal="+JsonUtility.ToJson(liveModelReply)+" receipt="+JsonUtility.ToJson(currentResponse));
      Check(liveModelReply!=null&&!modelStatusLive.pending&&conversation.Last().role=="assistant","live reply");
      if(round==4)Check(liveModelReply?.expressionStyle!="playful"&&
       (currentResponse?.plan?.version!=2||currentResponse.effects.All(e=>e.target!="mischievous"&&e.target!="small_laugh")),"no teasing while subdued");
      if(currentResponse?.plan?.version==2&&currentResponse.effects.Any(e=>e.state=="completed"))played++;
      yield return new WaitForSecondsRealtime(1.5f);
     }
     Check(played>0,"live performed "+played);
     liveDialogueCheck=false;
     if(QuietCompany)Check(stage==null,"quiet suppresses stages");
     quietCompanyUntil.Remove(memory.CurrentPersonaId);holdDialoguePose=false;ClearQuestion();
    }
   }
   var window=desktop.OpenIsolatedLedge();yield return new WaitForSecondsRealtime(.35f);
   try{
    if(desktop.QueryWindow(window,out var bounds)&&TrySeatEdge(bounds,out var edge)){
     StartWindowSeat(window,"test",edge,W*.66f);
     yield return new WaitForSecondsRealtime(2);
     yield return Complete("window");Check(perched,"remains seated");
    }else Check(false,"missing ledge");
   }finally{desktop.CloseIsolatedLedge();}
   yield return new WaitForSecondsRealtime(2);
   var fixture=Environment.GetEnvironmentVariable("MORI_EXPRESSION_AVATAR");
   if(File.Exists(fixture)){
    var old=Play();yield return new WaitForSecondsRealtime(.75f);
    ImportAvatar(fixture);
    float until=Time.unscaledTime+20;
    while(avatarLoading&&Time.unscaledTime<until)yield return null;
    yield return new WaitForSecondsRealtime(1);
    Check(Settings.avatarId!="builtin"&&stage==null&&old.effects?.Any(e=>e.state=="interrupted")==true,"avatar invalidation");
    yield return Complete("vivi");
   }
   Debug.Log("PERF finished "+ok);Application.Quit(ok?0:1);
  }
 }
}
