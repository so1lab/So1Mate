using System;
using System.Collections;
using System.IO;
using System.Linq;
using UnityEngine;
using Newtonsoft.Json;
namespace Mori {
 public sealed partial class So1MateApp {
  bool meetAuto,meetOpening,standaloneReady;
  int audioPageRequest;
  string meetGrant,meetPrompt,meetActor;
  ModelProfile meetOriginal;
  float meetDeadline;
  string UserNickname()=> (memory.Value.memories.Find(m=>m.personaId==memory.CurrentPersonaId&&m.label=="称呼")??
      memory.Value.memories.Find(m=>string.IsNullOrEmpty(m.personaId)&&m.label=="称呼"))?.content;
  MeetingPacket MeetDecision(MeetingInput input){
   var packet=new MeetingPacket{state=Settings.firstMeet,profile=Settings.connection,input=input,runtime=standaloneReady,
     saved=hasApiKey,verified=modelStatusLive?.phase=="连接正常"&&modelStatusLive.pending==false};
   var reply=JsonConvert.DeserializeObject<MeetingPacket>(WorkerCall.Run(WorkerCall.CorePath,"--meet-v1",JsonConvert.SerializeObject(packet),3500));
   if(reply==null||!string.IsNullOrEmpty(reply.error))throw new InvalidOperationException(reply?.error??"引导暂时无法使用。");
   return reply;
  }
  void PrepareMeeting(string[] args,bool fresh,bool newAgentProfile){
   var app=Path.GetFullPath(Path.Combine(Application.dataPath,"..","DshRuntime"));
   standaloneReady=File.Exists(Path.Combine(app,"node.exe"))&&File.Exists(Path.Combine(app,"runtime.json"))&&
    new[]{"browser","files","slides"}.All(id=>File.Exists(Path.Combine(app,"Mcp",id+".mjs")));
   bool qa=args.Contains("--qa-meet")&&!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("MORI_TEST_PROFILE"));
   bool inherited=newAgentProfile&&File.Exists(profileScope.PreviewSwitchPath);
   bool interactive=qa||!args.Any(x=>x.StartsWith("--qa-",StringComparison.Ordinal));
   if(newAgentProfile&&inherited){
    Settings.connection=PreviewSwitches.FirstConnection(profileScope.PreviewSwitchPath);
    memory.Save();
   }else if(fresh&&interactive){
    Settings.connection=new ModelProfile{disableWeb=true};
    try{
     var d=MeetDecision(new MeetingInput{op="new"});
     if(d.state==null||d.profile==null)throw new InvalidOperationException();
     Settings.firstMeet=d.state;Settings.connection=d.profile;
    }catch(Exception){Debug.LogWarning("Initial setup unavailable. Tools disabled.");}
    memory.Save();
   }
   meetAuto=interactive&&Settings.firstMeet is {version:1,complete:false,paused:false};
  }
  IEnumerator FirstHello(){
   yield return new WaitForSecondsRealtime(1.4f);
   while(avatarLoading||dragging||mind.State=="Fall")yield return null;
   if(!meetAuto||Settings.firstMeet?.complete!=false||Settings.firstMeet.paused||managementProcess!=null&&!managementProcess.HasExited)yield break;
   mind.Set("Wave","初次见面",3);
   meetOpening=true;
   try{OpenManagement();}finally{meetOpening=false;}
   Say(Settings.firstMeet.step==1?"嗨，我以后怎么叫你呀？":"我们接着上次的设置吧。",6);
  }
  string AdvanceMeeting(ControlRequest req){
   var x=req.meeting??throw new ArgumentException("缺少引导步骤。");
   if(modelStatusLive.pending&&x.op!="later")throw new InvalidOperationException("请等本次回复结束。");
   if(x.op=="name"&&(string.IsNullOrWhiteSpace(x.value)||x.value.Length>20))throw new ArgumentException("请填写 1 到 20 个字的昵称。");
   var d=MeetDecision(x);
   if(d.state==null)throw new InvalidOperationException("请重新打开引导。");
   if(x.op=="connect"){
    if(string.IsNullOrWhiteSpace(req.extra)&&!ModelCredentials.HasKey(d.profile))throw new ArgumentException("请填写密钥或稍后连接。");
    if(Settings.firstMeet!=null){Settings.firstMeet.verifiedProvider=null;Settings.firstMeet.verifiedModel=null;}
    SaveModelProfile(d.profile,req.extra);
    BeginModelRequest("用一句中文回答：连接正常。",true);
    return "正在测试连接…";
   }
   if(d.nickname!=null){
    StoreUserPreference(null,"称呼",d.nickname,memory.CurrentPersonaId);
    mind.Set("Wave","记住称呼",2);Say("记住啦，"+d.nickname+"！",3);
   }
   if(d.profile!=null)SaveModelProfile(d.profile,null);
   if(d.initiative>0){
    var persona=memory.CurrentPersona;
    persona.initiative=d.initiative;
    if(!memory.Value.personas.Any(a=>a.id==persona.id))memory.Value.personas.Add(persona);
    Settings.shareLife=d.initiative>.3f;
    Settings.disableTopicQuestions=d.initiative<.3f;
    ApplyPersonality();
   }
   bool first=d.state.complete&&!string.IsNullOrEmpty(d.state.firstDay)&&!memory.Value.history.Any(h=>h.label=="初次见面");
   Settings.firstMeet=d.state;memory.Save();
   if(first&&Settings.connection.includeMemory)memory.Record("初次见面",d.state.firstDay+"，第一次来到这张桌面。");
   if(x.op=="verified"){mind.Set("Wave","连接成功",2);Say("连上啦！",2);}
   if(x.op=="later"){meetAuto=false;return "进度已保存，在概览可以继续。";}
   if(d.state.complete){
    meetAuto=false;
    if(x.value=="near"){if(!StartCloseUp(null,null))Say("等我站稳，再试一次凑近说吧。",4);}
    else if(x.value=="wave"){mind.Set("Wave","初次互动",4);Say("以后就请多关照啦！",4);}
    else if(x.value=="chat"||x.value=="search"||x.value=="remember"){
     desktopDraft=x.value=="search"?"帮我联网查一下":x.value=="remember"?"我喜欢":"";OpenDesktopEditor();
    }
    return "已设置好，随时可以在管理中调整。";
   }
   return "这一步已保存。";
  }
  void ResetMeetGrant(){meetGrant=meetPrompt=meetActor=null;meetOriginal=null;}
  bool OfferMeetGrant(string prompt){
   var p=Settings.connection;
   bool device=System.Text.RegularExpressions.Regex.IsMatch(prompt,"摄像头|手势|麦克风|听写|语音输入|看见我的手|看到我的手");
   if(!device&&(!standaloneReady||p.agentRuntime!="dsh"||!ChatBackendAvailable||SelfManagedChat||(!p.disableWeb&&(!p.agentWorkspace||p.agentExport)))||
      pendingQuestion!=null||prompt.StartsWith(AttachmentMarker,StringComparison.Ordinal))return false;
   // Cheap candidate filter only. Core decides whether this turn requires consent.
   if(!device&&!prompt.Contains("桌面")&&(!p.disableWeb||!System.Text.RegularExpressions.Regex.IsMatch(prompt,"网|搜|查|浏览")))return false;
   string kind;
   try{kind=MeetDecision(new MeetingInput{op="permission",value=prompt}).permission;}catch(Exception){return false;}
   if(kind!="web"&&kind!="export"&&kind!="camera"&&kind!="mic")return false;
   if(kind=="camera"&&Settings.handEnabled)return false;
   ClearQuestion();AddChat("user",prompt,"你");
   if(kind=="camera"||kind=="mic")
    AskQuestion(kind=="camera"?"去手势设置看看？你开启摄像头之后，我才能看到手势。":"要去设置按键听写吗？现在不会录音。",new[]{"打开设置","先不用"},permission:true,noticeSource:"设备设置");
   else AskQuestion(kind=="web"?"本次允许联网查公开资料吗？检索词会发给外部服务。":"这次可以在桌面新建文件吗？仅本轮有效。",new[]{"仅这一次","先不用"},permission:true,noticeSource:"能力授权");
   meetGrant=kind;meetPrompt=prompt;meetOriginal=p;meetActor=memory.CurrentPersonaId;meetDeadline=Time.unscaledTime+90;
   return true;
  }
  void AnswerMeetGrant(string option){
   var kind=meetGrant;var prompt=meetPrompt;
   bool ok=option=="first"&&Time.unscaledTime<meetDeadline&&meetOriginal==Settings.connection&&meetActor==memory.CurrentPersonaId&&!modelStatusLive.pending;
   ClearQuestion();
   if(!ok){ShowChatLine("本次没有授权，未执行。","能力授权");return;}
   if(kind=="camera"){OpenManagement(showHand:true);return;}
   if(kind=="mic"){audioPageRequest++;OpenManagement();return;}
   var copy=ModelEndpoint.Normalize(Settings.connection);
   if(kind=="web"){copy.disableWeb=false;copy.agentMcpInstalled|=ModelEndpoint.McpBrowser;copy.agentMcpEnabled|=ModelEndpoint.McpBrowser;}
   else copy.agentExport=true;
   BeginModelRequest(prompt,false,oneTurn:copy);
  }
 }
}