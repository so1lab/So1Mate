using System;
using System.Collections;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEngine;

namespace Mori {
 public sealed partial class So1MateApp {
  const string VisionLookup="so1mate.windows.screen.vision";
  sealed class ScreenRequest {
   public string prompt,layout,persona;
   public VisualPatch patch;
   public ModelProfile profile;
   public float expires;
   public ResponseRecord owner;
  }
  ScreenRequest visionConsent;
  ConversationTurn visionTurn;

  // Only a user turn can request the prompt. No model output, event or attachment can approve it.
  static bool WantsScreen(string text){
   if(string.IsNullOrWhiteSpace(text)||text.StartsWith(AttachmentMarker,StringComparison.Ordinal)||
      Regex.IsMatch(text,@"(?:不要|不许|不用|不准|(?<!分)别|禁止|无需|停止|取消).{0,8}(?:看|读|截|拍|发|传|扫|识别|访问)|(?:隐私|权限|关闭看屏|如何开启|怎么开启|截屏快捷键|截图快捷键)"))return false;
   if(DesktopDestination.IsMatch(text))return false;
   if(Regex.IsMatch(text,@"^(?:请|帮我|你)?(?:看屏|看全屏|截屏看看|截图看看|看看屏幕|截(?:一张|个)?全屏)"))return true;
   if(!Regex.IsMatch(text,@"屏幕|全屏|显示器|桌面|画面|屏上|主屏|副屏|屏里|电脑上|电脑里"))return false;
   if(Regex.IsMatch(text,@"(?:整理|删除|移动|打开|新建|重命名).{0,6}桌面|(?:图标|快捷方式).{0,8}(?:几个|多少|排布)|(?:几个|多少).{0,6}图标"))return false;
   bool visible=Regex.IsMatch(text,@"穿|衣服|服装|打扮|长[啥什]|颜色|色的|图案|姿势|动作|写[了着的]|文字|报错|壁纸|背景|画的|画面|显示的|读出|读一下|看清|看得见|看得到|截图|长相|表情|在干[啥什]|正在做");
   if(text.Contains("桌面")&&!visible&&!Regex.IsMatch(text,@"屏幕|全屏|显示器|屏上|主屏|副屏")&&
      Regex.IsMatch(text,@"图标|整洁|乱不乱|布局|有哪些文件|几个文件|你在哪|桌面.{0,8}(?:有什么|有啥|有哪些|有谁)|桌面[。！？?! ]*$"))return false;
   // Mentioning a visible object in a story is not a request to inspect the monitors.
   bool inspect=Regex.IsMatch(text,@"(?:请|帮(?:我)?|麻烦|能不能|给我|你来|你去|你|^)(?:先|再|现在|仔细|直接)?(?:看|瞧|观察|扫描|分析|识别|读|描述|截|检查|找|认)|看看|看一[下眼]|瞧瞧|读一下|读读|读出|认一下|扫一下");
   bool question=Regex.IsMatch(text,@"[?？]|什么|啥|哪[个些里边]|谁|几[个张只条]|多少|怎么|怎样|如何|是不是|能否|能不能|有没有|看得到|看得见|看清|[吗呢][。！! ]*$");
   return inspect||question;
  }

  DesktopMonitor[] VisionMonitors()=>desktop.ReadMonitors().OrderByDescending(m=>m.primary).ThenBy(m=>m.left).ThenBy(m=>m.top).ToArray();
  static string MonitorKey(DesktopMonitor[] ms)=>string.Join(";",ms.Select(m=>$"{m.primary}/{m.left},{m.top},{m.right},{m.bottom}"));

  bool TryScreenVision(string prompt,VisualPatch patch=null){
   if(patch==null&&!WantsScreen(prompt))return false;
   currentResponse.goal=patch==null?"inspect_screen":patch.Id;
   memorySuggestion=null;DismissCapabilitySuggestion();
   bool Skip(string reason){
    RecordTurnEffect(currentResponse,"lookup",VisionLookup,"skipped",reason);
    ShowChatLine(reason,patch==null?"本机 · 全屏视觉":"本机 · 视觉指认");return true;
   }
   if(Settings.disableScreenVision)return Skip("看屏已关闭。可以在「能力与扩展 → 全屏视觉」允许请求看屏。");
   var profile=ModelEndpoint.Normalize(Settings.connection);
   bool local=patch?.localOnly==true;
   if(!local&&!profile.enabled)return Skip("请先在「AI 与连接」启用支持图片的对话模型，例如 deepseek-flash。");
   if(!local&&ModelEndpoint.RequiresKey(profile.provider)&&!hasApiKey)return Skip(ModelEndpoint.MissingKey(profile.provider));
   var monitors=VisionMonitors();
   if(monitors.Length<1||monitors.Length>8||desktopSession is "locked" or "suspended")return Skip("现在无法读取全部显示器，未截图。");
   string destination=local?"":new Uri(profile.baseUrl).Authority;
   string question=$"将全部 {monitors.Length} 块屏幕截图发送给 {destination} 吗？";
   string warning=$"模型 {profile.model} 会收到所有可见窗口、通知和任务栏。请先隐藏隐私内容。";
   if(patch!=null){
    question=$"仅发送蓝框内的 {patch.width}×{patch.height} 画面给 {destination} 吗？";
    warning=$"模型 {profile.model} 只看确认后的这一帧。请先暂停视频并隐藏私密内容。";
   }
   string approve=patch==null?"仅这次发送":"仅发送蓝框";
   if(patch?.tracking==true){
    approve=local?"本机追踪 20 秒":"发送首帧并追踪";
    warning=local?"鼠标指定目标，画面不联网。按 Esc 停止。":$"只发送第一帧给 {destination} 的 {profile.model}。后续仅本机处理，Esc 停止。";
    question=$"允许在蓝框内连续读取画面最多 20 秒吗？";
   }
   AskQuestion(question,new[]{approve,"取消"},fullReply:warning+"\n"+question,permission:true);
   visionConsent=new ScreenRequest{patch=patch,prompt=prompt,layout=MonitorKey(monitors),persona=memory.CurrentPersonaId,owner=currentResponse,
     profile=profile,expires=Time.realtimeSinceStartup+90};
   RecordTurnEffect(currentResponse,"lookup",VisionLookup,"awaiting_confirmation");
   return true;
  }

  bool VisionValid(ScreenRequest request,DesktopMonitor[] monitors){
   var config=Settings.connection;
   return request.owner==currentResponse&&request.persona==memory.CurrentPersonaId&&Time.realtimeSinceStartup<=request.expires&&
    !Settings.disableScreenVision&&desktopSession is not ("locked" or "suspended")&&(request.patch?.localOnly==true||config.enabled&&
    request.profile.includeMemory==config.includeMemory&&request.profile.model==config.model&&request.profile.provider==config.provider&&request.profile.baseUrl==config.baseUrl)&&
    (request.patch==null||PatchValid(request.patch,false))&&request.layout==MonitorKey(monitors)&&(visionFixture!=null||desktop.VisibleOnUserDesktop());
  }

  void AnswerVision(string option,string answer){
   var request=visionConsent;ClearQuestion();
   desktopReplyUntil=0;speechUntil=0;desktopReply=null;pagedReply=null;desktopExpanded=false;
   var monitors=VisionMonitors();
   if(option!="first"||modelStatusLive.pending||!VisionValid(request,monitors)){
    RecordTurnEffect(request.owner,"lookup",VisionLookup,"cancelled");
    if(option=="write")BeginChat(answer);
    else ShowChatLine(option=="first"?"看屏确认已过期，或窗口、桌面、模型发生了变化。请重新问我。":"已取消，未截图。",request.patch==null?"本机 · 全屏视觉":"本机 · 视觉指认");
    return;
   }
   if(request.patch?.localOnly==true){StartCoroutine(StartPointerFollow(request));return;}
   var persona=memory.CurrentPersona;
   var head=DesktopHead();
   var center=desktop.ToScreen(Mathf.RoundToInt(head.x*Scale),Mathf.RoundToInt(head.y*Scale));
   string identity="我的名字："+persona.name+"；我在"+OwnScreenRegion(monitors)+"。";
   if(visionFixture==null){
    int i=Array.FindIndex(monitors,m=>center.x>=m.left&&center.x<m.right&&center.y>=m.top&&center.y<m.bottom);
    if(i>=0){
     var m=monitors[i];
     identity+=$"我头部大概在屏幕 {i+1} 从左往右 {Mathf.RoundToInt((center.x-m.left)*100/(m.right-m.left))}%，从上往下 {Mathf.RoundToInt((center.y-m.top)*100/(m.bottom-m.top))}% 的位置。";
    }
   }
   if(request.patch!=null)identity="我的名字："+persona.name+"。";
   var turn=session.Begin(identity,request.prompt,false);
   if(request.profile.includeMemory&&Settings.connection.includeMemory){
    turn.personaDescription=persona.SelfDescription();
    turn.avatarRoleNote=memory.Avatar(Settings.avatarId)?.notes?.role;
   }
   turn.traceId=request.owner?.id;
   visionTurn=turn;
   StartCoroutine(ReadScreenOnce(request,turn));
  }

  IEnumerator ReadScreenOnce(ScreenRequest request,ConversationTurn turn){
   try{
    // Wait for the consent card to leave the composited desktop. Never capture the scan animation.
    yield return new WaitForSecondsRealtime(.18f);
    if(turn.Cancellation.IsCancellationRequested)yield break;
    string error=null;
    try{
     var monitors=VisionMonitors();
     if(!VisionValid(request,monitors))throw new InvalidOperationException("桌面状态已变化，本次未发送。");
     turn.screens=request.patch!=null?ReadPatch(request.patch):visionFixture!=null?visionFixture():DesktopPixels.Read(monitors);
     if(!VisionValid(request,VisionMonitors()))throw new InvalidOperationException("桌面状态已变化，本次未发送。");
    }catch(Exception ex){error=ex is InvalidOperationException&&ex.Message.Length<=64?ex.Message:"无法读取完整屏幕，本次未发送。";}
    void Finish(ConversationResult result){
     if(!session.Finish(turn,result))return;
     session.ForgetRetry();
     var owner=request.owner;
     RecordTurnEffect(owner,"lookup",VisionLookup,result.Error==null?"succeeded":"failed",result.Error);
     if(owner!=currentResponse||request.persona!=memory.CurrentPersonaId)return;
     if(result.Error!=null){ShowChatLine("这次没能看清屏幕。"+result.Error,request.patch==null?"全屏视觉":"视觉指认");return;}
     var reply=result.Reply;
     if(request.patch!=null){
      bool same=PatchValid(request.patch,true)&&desktop.VisibleOnUserDesktop();
      ShowChatLine(same?reply.text:"按刚才那一帧看，"+reply.text,"视觉指认 · "+request.profile.model);
      if(same)StartVisualPoint(request,reply);
     }else ShowChatLine(reply.text,"全屏视觉 · "+request.profile.model);
     if(!QuietCompany&&!holdDialoguePose&&!TextConstraint(request.prompt)&&reply.performanceCue is ("explain" or "expect" or "laugh" or "startle")){
      var plan=PlanGestures(request.prompt);
      var face=PickFace(plan,reply.performanceCue,RoleVocabulary.Tone(reply.performanceCue));
      if(!plan.still&&!string.IsNullOrEmpty(face))ApplyChatGesture(plan,face,null,owner);
     }
    }
    if(error!=null){Finish(new ConversationResult{Error=error});yield break;}
    RecordTurnEffect(request.owner,"lookup",VisionLookup,"running");
    StartCoroutine(ScreenPulse());
    conversationBackend??=new ModelConnection(()=>profileDirectory,()=>memory.CurrentPersonaId);
    yield return conversationBackend.Ask(request.profile,turn,Finish);
   }finally{
    if(request.patch?.reference!=null){Array.Clear(request.patch.reference,0,request.patch.reference.Length);request.patch.reference=null;}
    turn.screens=null;
    if(turn.Cancellation.IsCancellationRequested)RecordTurnEffect(request.owner,"lookup",VisionLookup,"cancelled");
    if(visionTurn==turn)visionTurn=null;
   }
  }
  IEnumerator ScreenPulse(){
   StartDesktopScan();float start=desktopScanStart;
   yield return new WaitForSecondsRealtime(.65f);
   if(desktopScanStart==start)EndDesktopScan();
  }
 }
}
