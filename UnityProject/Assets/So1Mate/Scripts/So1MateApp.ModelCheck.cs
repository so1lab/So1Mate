using System;
using System.Collections;
using System.Linq;
using UnityEngine;

namespace Mori {
 public sealed partial class So1MateApp {
  IEnumerator CheckModel() {
   string endpoint=Environment.GetEnvironmentVariable("MORI_TEST_MODEL_URL");
   if(string.IsNullOrEmpty(Environment.GetEnvironmentVariable("MORI_TEST_PROFILE"))||!Uri.TryCreate(endpoint,UriKind.Absolute,out Uri target)||!target.IsLoopback) {
    Debug.LogError("Model QA requires an isolated profile and a loopback stub.");Application.Quit(1);yield break;
   }
   yield return new WaitForSeconds(.8f);
   bool Check(bool pass,string title) {
    if(pass){Debug.Log("PASS: "+title);return true;}
    Debug.LogError("FAIL: "+title+" · "+modelStatusLive.detail);Application.Quit(1);return false;
   }
   var official=ModelEndpoint.Normalize(new ModelProfile());
   if(!Check(ModelEndpoint.ChatUrl(official)=="https://api.deepseek.com/chat/completions"&&ModelEndpoint.NormalizeBase(endpoint+"/chat/completions/")==endpoint,"official route and compatible base normalization"))yield break;
   bool rejected=false;
   try { ModelEndpoint.NormalizeBase("http://example.com/api"); }
   catch(ArgumentException){rejected=true;}
   if(!Check(rejected,"non-loopback plaintext endpoint rejected"))yield break;
   var config=Settings.connection;
   if(!Check(config.provider=="compatible"&&config.baseUrl==endpoint&&!config.enabled,"legacy profile preserves the configured model connection"))yield break;
   BeginModelRequest("连接测试",true);
   yield return WaitForModel();
   if(!Check(modelStatusLive.phase=="连接正常"&&modelStatusLive.inputTokens==18&&conversation.Count==0,"connection test reaches API despite exhausted legacy quota"))yield break;
   config.enabled=true;SaveModelProfile(config,null);
   BeginChat("请记下我说的测试词：蓝灯");yield return WaitForModel();
   if(!Check(chatReply=="收到蓝灯。"&&session.History.Count==2,"structured model reply adds a session turn"))yield break;
   BeginChat("上一句的测试词是什么？");yield return WaitForModel();
   if(!Check(chatReply=="刚才说的是蓝灯。"&&memorySuggestion?.label=="测试偏好","follow-up retrieves previous turn and exposes a pending suggestion"))yield break;
   if(!Check(!memory.Value.memories.Any(m=>m.label=="测试偏好"),"model cannot write memory without confirmation"))yield break;
   if(!Check(operationSuggestion?.id=="inspect_demo"&&string.IsNullOrEmpty(memory.Value.task?.phase),"read-only proposal has not executed before confirmation"))yield break;
   RunSuggestedOperation();yield return new WaitForSeconds(1.25f);
   if(!Check(memory.Value.task?.phase=="reported"&&operationSuggestion==null,"approved proposal uses the real local folder task and reports once"))yield break;
   AcceptMemorySuggestion();
   if(!Check(memory.Value.memories.Any(m=>m.label=="测试偏好")&&session.History.Count==0,"approval writes memory and invalidates cached context"))yield break;
   string longReply=new string('蓝',2700)+"完整回复结尾";
   BeginChat("长回复检查");yield return WaitForModel();
   if(!Check(conversation.Last().text==longReply&&session.History.Last().content==longReply,"compatible plain-text reply is retained in full"))yield break;
   BeginChat("限流测试");yield return WaitForModel();
   if(!Check(modelStatusLive.detail.Contains("429")&&conversation.Last().role=="notice","rate limit remains visible to the user"))yield break;
   BeginChat("中止测试");yield return new WaitForSeconds(.2f);CancelModelRequest();yield return new WaitForSeconds(1.35f);
   if(!Check(modelStatusLive.phase=="已取消"&&!conversation.Exists(c=>c.text=="不应显示的迟到回复"),"aborted request cannot deliver stale reply"))yield break;
   var previousStatus=modelStatusLive;
   BeginChat("检查演示目录，等我忙完再说");yield return new WaitForSeconds(1.2f);
   if(!Check(memory.Value.task?.phase=="waiting"&&previousStatus==modelStatusLive,"task instruction stays local with connection enabled"))yield break;
   BeginChat("记住：称呼=验收访客");
   if(!Check(memory.Value.memories.Exists(m=>m.content=="验收访客")&&previousStatus==modelStatusLive,"explicit remember stays local"))yield break;
   BeginChat("长回复检查");yield return WaitForModel();
   for(int turn=1;turn<=42;turn++) {
    BeginChat("连续对话 "+turn);yield return WaitForModel();
    if(modelStatusLive.phase!="连接正常") {
     Check(false,"continuous model calls reached turn "+turn);yield break;
    }
   }
   if(!Check(conversation.Count>60&&conversation[0].text.Contains("蓝灯")&&conversation.Any(line=>line.text==longReply)&&
    session.History.Count==16&&session.History[0].content=="连续对话 35"&&session.History[^2].content=="连续对话 42",
    "42 continuous calls retain visible history while the model uses recent turns"))yield break;
   ResetChat();
   if(!Check(conversation.Count==0&&session.History.Count==0,"new conversation clears text and remote context"))yield break;
   mind.Autonomous=false;motions.Stop();expressionPlayback.Clear();
   if(!Check(mind.Quiet&&PlanGestures("请挥手").actions.Count==0&&PlanGestures("请做个思考表情").expressions.Count==0,
    "focus prevents gesture proposals while replies remain available"))yield break;
   SetFocus(false);expressionPlayback.Clear();
   var catalog=pet.Expressions.Profiles;
   if(!Check(memory.Value.actions.All(a=>!string.IsNullOrEmpty(a.description))&&catalog.All(e=>!string.IsNullOrEmpty(e.description)),
    "every loaded action and expression has skill memory"))yield break;
   if(!Check(PlanGestures("聊聊今天").actions.All(a=>a.id!="Dance_Loop")&&
      PlanGestures("不要做动作，请和我聊天").actions.Count==0,"casual and no-motion prompts omit long or unwanted motions"))yield break;
   BeginChat("项目成功了！");yield return WaitForModel();
   if(!Check(chatReply=="太好了！"&&lastChatMotion=="KayKit_Jump_Full_Short"&&motions.ManualBusy&&
    expressionPlayback.ActiveId=="preset:happy","model selects and visibly starts the matching motion and expression"))yield break;
   motions.Stop();
   if(!Check(PlanGestures("另一个好消息").actions.Count==0,"automatic motion pauses during the conversation cooldown"))yield break;
   BeginChat("请跳个舞给我看");yield return WaitForModel();
   if(!Check(lastChatMotion=="Dance_Loop"&&motions.ManualBusy,"explicit request retrieves and plays the dance"))yield break;
   motions.Stop();expressionPlayback.Clear();nextChatMotion=0;lastChatMotionUntil=0;
   BeginChat("聊聊今天");yield return WaitForModel();
   if(!Check(chatReply=="今天过得怎么样？"&&!motions.ManualBusy&&expressionPlayback.ActiveId!="custom:think"&&
    pet.Expressions.Find("custom:think")==null,"an unoffered motion and retired expression cannot play"))yield break;
   var planned=PlanGestures("请做个斜眼打量表情");
   const string approved="custom:斜眼打量";
   if(!Check(planned.expressions.Any(e=>e.id==approved),"approved expression is available before disabling"))yield break;
   HandleControl(new ControlRequest{action="expression_save",id=approved,extra=Settings.avatarId,
    description="侧眼打量，适合比较。",chatMode=GestureChatMode.Off});
   expressionPlayback.Clear();
   if(!Check(!ApplyChatGesture(planned,approved,null),"changed chat permission is checked again at playback"))yield break;
   var restored=new PetMemory(profileDirectory);
   if(!Check(restored.Value.expressionSkills.Exists(s=>s.avatarId=="builtin"&&s.expressionId==approved&&
    s.description=="侧眼打量，适合比较。"&&s.chatMode==GestureChatMode.Off),"edited expression memory persists outside personal preferences"))yield break;
   config.enabled=false;SaveModelProfile(config,null);
   BeginChat("我有点难过");
   if(!Check(expressionPlayback.ActiveId=="preset:relaxed"&&!motions.ManualBusy&&chatReply.Contains("陪你"),"offline comfort plays a subtle expression without an action"))yield break;
   Application.Quit();
  }

  IEnumerator WaitForModel() {
   var stop=Time.realtimeSinceStartup+8;
   while(modelStatusLive.pending&&Time.realtimeSinceStartup<stop)yield return null;
  }
 }
}
