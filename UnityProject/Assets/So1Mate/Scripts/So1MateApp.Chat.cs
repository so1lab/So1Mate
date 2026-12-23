using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Mori {
 public sealed partial class So1MateApp {
  readonly List<ChatLine> conversation=new List<ChatLine>();
  readonly ConversationSession session=new ConversationSession();
  IConversationBackend conversationBackend;
  ModelStatus modelStatusLive=>session.Status;
  ChatMemorySuggestion memorySuggestion;
  OperationSuggestion operationSuggestion;
  string chatReply;
  bool hasApiKey;
  int chatRevision;
  bool CanRetryChat=>session.RetryPrompt!=null&&modelStatusLive?.pending!=true&&(Settings.connection.enabled||SelfManagedChat);

  bool SelfManagedChat=>emotionCore?.SelfManagedChat==true;
  bool ChatBackendAvailable=>SelfManagedChat||(Settings.connection.enabled&&(!ModelEndpoint.RequiresKey(Settings.connection.provider)||hasApiKey));

  void CommitDeliveredValues(ChatLine line){
   var response=line?.response;
   if(response==null||line.role!="assistant"||line.personaId!=memory.CurrentPersonaId||
      !Settings.connection.includeMemory||string.IsNullOrEmpty(response.pendingLine)||response.pendingLine!=line.text)return;
   var question=response.valueQuestion;
   line.selfChoice=response.pendingChoice;
   response.valueQuestion=response.pendingLine=response.pendingChoice=null;
   if(!UseStyleArchive||line.historyExcluded)return;
   if(!string.IsNullOrEmpty(line.selfChoice))StyleForTurn(line.selfChoice);
   if(!string.IsNullOrEmpty(question))QueueValueReview(question,line.text,response);
  }

  void InitializeChat() {
   var config=Settings.connection;
   hasApiKey=desktop.Available&&ModelCredentials.HasKey(config);
   session.Configure(ModelEndpoint.ChatUrl(config));
  }

  void SaveModelProfile(ModelProfile proposed,string key) {
   CancelShare();
   var profile=ModelEndpoint.Normalize(proposed);
   if(!string.IsNullOrWhiteSpace(key))ModelCredentials.SaveKey(profile,key.Trim());
   var before=Settings.connection;
   bool destinationChanged=before.provider!=profile.provider||before.baseUrl!=profile.baseUrl||before.model!=profile.model;
   if(destinationChanged||before.includeMemory!=profile.includeMemory||!profile.enabled)
    InvalidateModelContext();
   else CancelModelRequest(false);
   if(visionConsent!=null)ClearQuestion();
   Settings.connection=profile;memory.Save();InitializeChat();
  }

  void RemoveModelKey() {
   ModelCredentials.DeleteKey(Settings.connection);
   InvalidateModelContext();Settings.connection.enabled=false;memory.Save();InitializeChat();
  }

  void InvalidateModelContext() {
   ForgetDelegateContext();
   performanceSession=new object();
   ClearObservations();
   StopStyleReview();
   CancelShare();
   previousGuide=null;EndGuide("reset");DiscardConversation();ClearInputQueue();deferredReports.Clear();CancelAnchoredGesture();ClearQuestion();session.ClearContext();threads.Clear();lastLineAt=-1;lastCadence=null;memorySuggestion=null;DismissCapabilitySuggestion();chatRevision++;
  }

  void StoreUserPreference(string id,string label,string content,string personaId=null,bool localOnly=false) {
   label=Required(label,26,"记忆标题");
   var existing=string.IsNullOrEmpty(id)?memory.Value.memories.Find(m=>m.label==label&&m.personaId==personaId)?.id:id;
   memory.Remember(existing,label,Required(content,160,"记忆内容"),personaId,localOnly);
   InvalidateModelContext();
  }

  void AcceptMemorySuggestion() {
   var candidate=memorySuggestion??throw new InvalidOperationException("当前没有可保存的建议。");
   var pendingOperation=operationSuggestion;
   operationSuggestion=null;
   try {StoreUserPreference(null,candidate.label,candidate.content,memory.CurrentPersonaId,true);}
   finally {operationSuggestion=pendingOperation;}
   AddChat("assistant","好，我记住了「"+candidate.label+"」。","已保存到本机");
  }

  void CancelModelRequest(bool note=true) {
   if(guidance==null)StopProbe();
   bool queued=ClearInputQueue();
   if(!session.Cancel()&&!queued)return;
   if(note)AddChat("notice","已停止等待这条回复。","本机");
  }

  void ResetChat() {
   ClearLocalTasks(false);
   if(taskSequence!=null){taskSequence.discard=true;StopSequence(taskSequence,"已开始新对话，后续步骤取消。");}
   lastSequence=null;
   StopSpeech();
   CancelEncore();
   EndListeningSession();
   CancelDesktopLayout();actorTopic=false;lastActorScene=null;InvalidateModelContext();previousGuide=null;EndGuide("reset");currentResponse=null;conversation.Clear();chatReply=null;desktopReply=null;chatRevision++;
   chatHistoryDirty=Settings.saveLocalConversation;
   FlushResidentHistory();
  }

  object performanceSession=new();
  ResponseRecord currentResponse;
  void AddChat(string role,string text,string source,ResponseRecord owner=null,bool silent=false) {
   if(stage!=null&&owner!=stage.owner&&!silent)CancelStage("another_message");
   if(role=="user"){
    float gap=Time.realtimeSinceStartup-lastLineAt;
    lastCadence=lastLineAt<0?"opening":gap<4?"quick":gap<22?"conversation":"returning";
   }else if(role=="assistant"&&!silent)lastLineAt=Time.realtimeSinceStartup;
   if(role=="user")currentResponse=new ResponseRecord{id=Guid.NewGuid().ToString("N"),personaId=memory.CurrentPersonaId,
    performanceSession=performanceSession,performanceAvatarRevision=gestureAvatarRevision,
    goal="dialogue",delivery=QuietCompany||SilentDelivery(text)?"quiet":"normal",actionResult="none",expressionResult="none"};
   if(role=="user"){
    currentResponse.turnId=currentResponse.batchId=currentResponse.traceId=currentResponse.id;
    currentResponse.inputRevision=1;currentResponse.submittedUtc=DateTime.UtcNow.ToString("o");
    TrackShareAnswer(true);
   }
   var response=owner??currentResponse;
   if(response?.personaId!=memory.CurrentPersonaId&&owner==null)response=null;
   if(role=="assistant"&&response!=null&&response.plan==null)AttachTurnPlan(response,BuildTurnPlan(text,action:response.action,expression:response.expression,stayStill:holdDialoguePose));
   if(response!=null&&string.IsNullOrEmpty(response.turnId))response.turnId=response.id;
   if(role=="assistant"&&response!=null&&string.IsNullOrEmpty(response.replyReadyUtc))response.replyReadyUtc=DateTime.UtcNow.ToString("o");
   var line=new ChatLine{response=response,personaId=response?.personaId??memory.CurrentPersonaId,role=role,text=text,time=DateTime.Now.ToString("MM-dd HH:mm"),source=source};
   if(!Settings.saveLocalConversation||response?.historyExcluded==true)ExcludeFromHistory(line);
   if(role=="user"||role=="assistant"&&!silent)WatchStage(response);
   conversation.Add(line);
   CommitDeliveredValues(line);
   TrimConversation();
   chatHistoryDirty=Settings.saveLocalConversation;
   if(response!=null&&string.IsNullOrEmpty(response.status)&&role=="assistant")response.status="answered";
   if(role=="assistant"&&!silent&&line.personaId==memory.CurrentPersonaId)chatReply=Limit(text,150);
   if(!silent)OnDesktopConversationLine(line);
   if(role=="user"){
    StopSpeech(false,"new_input");
    if(!silent)BeginAttention();
    // After an idle release, overlap voice startup with the model request.
    var voice=speechPlayer;
    if(!silent&&response?.delivery!="quiet"&&MaySpeak&&voice?.options.speechEnabled==true&&
       !voice.OnDemand&&voice.Error==null&&voice.Installed)voice.Wake(true);
   }
   if(role=="assistant"&&!silent&&line.personaId==memory.CurrentPersonaId&&response?.delivery!="quiet"&&nearScene==null&&
     source?.StartsWith("能力结果 · ",StringComparison.Ordinal)!=true&&source?.StartsWith("本机 · 文件",StringComparison.Ordinal)!=true)
    SpeakReply(text,response);
   else if(role=="assistant"&&!silent&&response!=null&&nearScene==null&&response.speech==null)
    SkipSpeech(response,response.delivery=="quiet"?"quiet":"local_only");
   chatRevision++;
  }

  const string AttachmentMarker="【用户提供的附件资料】";
  void BeginAttachmentChat(string prompt,ChatAttachment[] files){
   CancelEncore();
   if(modelStatusLive.pending)throw new InvalidOperationException("请等上一条回复完成。");
   if(files.Length>8||files.Any(f=>f==null||string.IsNullOrWhiteSpace(f.name)||f.name.Length>255||(f.excerpt?.Length??0)>6000))
    throw new ArgumentException("附件数据不完整，请重新添加。");
   bool ask=string.IsNullOrWhiteSpace(prompt)||prompt.Trim().TrimEnd('。','！') is "帮我看看" or "看看" or "帮我看看这个文件";
   prompt=string.IsNullOrWhiteSpace(prompt)?"请介绍这些附件，并说明哪些内容可以读取。":prompt.Trim();
   var titles=string.Join("、",files.Select(f=>f.name));
   InterruptMotionPreviewForChat();
   ClearQuestion();session.ForgetRetry();memorySuggestion=null;DismissCapabilitySuggestion();
   CancelDesktopLayout();
   AddChat("user",prompt+"\n附件 · "+titles,"你");
   if(ask){AskQuestion("这份附件，你想先看什么？",new[]{"三句摘要","找出待办"},files);return;}
   RespondToFiles(prompt,files);
  }
  void RespondToFiles(string prompt,ChatAttachment[] files){
   var config=Settings.connection;
   if(!ChatBackendAvailable){
    if(prompt=="三句摘要"||prompt=="找出待办"){
     var lines=files.Where(f=>!string.IsNullOrWhiteSpace(f.excerpt)).SelectMany(f=>f.excerpt.Split(new[]{'\n','。','！','？'},StringSplitOptions.RemoveEmptyEntries))
      .Select(line=>line.Trim()).Where(line=>line.Length>0);
     bool tasks=prompt=="找出待办";
     if(tasks)lines=lines.Where(line=>line.Contains("待办")||line.Contains("需要")||line.Contains("记得")||line.Contains("[ ]")||line.IndexOf("TODO",StringComparison.OrdinalIgnoreCase)>=0);
     var found=lines.Take(tasks?6:3).Select(line=>"· "+Limit(line,130)).ToArray();
     var result=found.Length==0?(tasks?"已读取的文字里没有找到明确标记的待办。":"没有可摘录的正文。"):
      (tasks?"从正文中找到的待办线索：":"本地摘录的前三句：")+"\n"+string.Join("\n",found);
     AddChat("assistant",result,"本机 · 文件摘录");return;
    }
    string summary=string.Join("\n",files.Select(f=>f.name+" · "+f.size+" 字节"+(string.IsNullOrEmpty(f.excerpt)?"（仅文件信息）":"\n"+Limit(f.excerpt,180))));
    AddChat("assistant","已收到附件。本地预览：\n"+summary+"\n开启模型后可重新附上文件并提问。","本机 · 文件预览");return;
   }
   BeginModelRequest(AttachmentMarker+"\n"+JsonUtility.ToJson(new AttachmentQuestion{question=prompt,files=files}),false);
  }
  [Serializable] sealed class AttachmentQuestion{public string question;public ChatAttachment[] files;}
  void BeginChat(string prompt,bool sceneLine=false,ListeningReceipt hearing=null) {
   StopSpeech();
   LeaveRoom();
   prompt=prompt?.Trim();
   if(string.IsNullOrEmpty(prompt))throw new ArgumentException("请填写对话内容。");
   if(encore!=null){
    if(TryEncoreAnswer(prompt,sceneLine))return;
    CancelEncore();
   }
   if(nearScene!=null)EndCloseUp(true);
   StopContact();
   if((ProtestVisible||maidPerformanceOwner!=null)&&prompt.TrimEnd('。','！','!') is ("先别闹" or "收起弹窗" or "把弹窗收起来")){
    InterruptMotionPreviewForChat();
    CancelMaidPerformance("用户让她收起弹窗");
    if(ProtestVisible)ToggleProtest();
    AddChat("user",prompt,"你");
    ShowChatLine("……好，我收起来。","本机 · 桌面观察");
    return;
   }
   if(HandleSequenceControl(prompt))return;
   if(StopFollowChat(prompt))return;
   if(HandleDialogueInterruption(prompt))return;
   if(TryTaskDirective(prompt))return;
   if(proneDesktopRest&&!holdDialoguePose&&!mind.Quiet)motions.ListenOnSide();
   AttendLifeChat();
   if(modelStatusLive.pending||waitingInputs.Count>0&&!drainingInput){
    AcceptDuringRequest(prompt,hearing);return;
   }
   InterruptMotionPreviewForChat();
   CancelMaidPerformance("用户开始了新一轮对话");
   peerLookUntil=0;
   if(pendingTurnCue!=null)MarkInterruption(pendingTurnCue.Owner,"new_user_turn");
   CancelAnchoredGesture("new_user_turn");chatAttentionUntil=0;
   string instruction=prompt.TrimEnd('。','！','？','!','?');
   bool resume=instruction is "可以动了" or "继续动吧";
   if(!DialogueInterruption.IsStop(prompt)&&(resume||RequestedSpokenAction(prompt)!=null||
     ExplicitTravel.IsMatch(instruction)||GestureMemory.TryName(prompt,out _,out var skillKind)&&skillKind=="action")){
    holdDialoguePose=false;
    if(resume)quietCompanyUntil.Remove(memory.CurrentPersonaId);
   }
   // One explicit performance may borrow the body without clearing the quiet agreement.
   explicitGestureOwner=null;
   if(resume){
    ClearQuestion();
    AddChat("user",prompt,"你");
    ShowChatLine("好，我在。","本机 · 对话动作");
    return;
   }
   bool afterChoice=modelQuestion;
   CancelDesktopLayout();
   ClearQuestion();session.ForgetRetry();
   AddChat("user",prompt,"你");
   if(!holdDialoguePose&&RequestedSpokenAction(prompt)!=null)explicitGestureOwner=currentResponse;
   StopDialogueTravelForTurn(prompt);
   EndGuide("new_turn");StopProbe();
   if(IsCompoundRequest(prompt)){
    lastSequence=null;
    memorySuggestion=null;DismissCapabilitySuggestion();
    if(!ChatBackendAvailable||SelfManagedChat||Settings.connection.provider!="deepseek"){
     currentResponse.status="not_started";ShowChatLine("这组操作需要先连接 DeepSeek 来规划。我还没有执行。","本机 · 任务");return;
    }
    if(emotionCore!=null&&!emotionCore.Ready)StartCoroutine(RouteAfterHandshake(prompt,dialogueGeneration,false));
    else BeginModelRequest(prompt,false);
    return;
   }
   if(WantsPlayback(prompt)&&!FindCapability(PlayTool).view.available){
    ShowChatLine("要恢复音乐，请先在「能力与扩展」开启音乐播放感知和允许播放或恢复音乐。","本机 · 操作权限");return;
   }
   if(ReportedPointer(prompt))ClearGuideInput();
   else{
    if(TryVisualGuide(prompt))return;
    if(RouteGuide(prompt,afterChoice))return;
    if(TryScreenVision(prompt))return;
   }
   if(TryCloseUpCommand(prompt,instruction))return;
   if(TryRecallQuery(prompt,out string recall,out var previousRun)){
    currentResponse.goal=previousRun?.toolId==FolderCapability.Id?"recall_folder":"recall_mail";currentResponse.relatedOperationId=previousRun?.id;
    if(previousRun!=null){
     ConsumeReport(previousRun);
     RecordTurnEffect(currentResponse,"lookup",previousRun.id,previousRun.status,previousRun.detail);
    }
    PresentChat(recall,"本机 · 查询回执");return;
   }
   memorySuggestion=null;DismissCapabilitySuggestion();
   try {
    if(prompt.TrimEnd('。','？','！') is "陪我聊聊" or "问我一个问题"){
     CoreDialogue("question",null,null,prompt);return;
    }
    if(!ChatBackendAvailable&&TryRecallActivity(prompt,out var experience)){
     currentResponse.goal="recall_activity";
     PresentChat(experience,"本机 · 活动记录");return;
    }
    if(RelationChat(prompt))return;
    if(TryDialogueWalkCommand(prompt))return;
    if(TryOpenAppChat(prompt))return;
    bool grounded=ChatBackendAvailable&&HasExperience;
    if(TryActorQuestion(prompt,grounded)||TryDesktopLayoutChat(prompt,grounded))return;
    if(TryLocalChat(prompt,out string local)) {PresentChat(local,"本机 · 任务与设置");return;}
    if(TryNamedChatGesture(prompt))return;
    if(TryKnowledgeAnswer(prompt,out string knowledgeReply)){PresentChat(knowledgeReply,"本机 · 知识库");return;}
    if(emotionCore!=null&&!emotionCore.Ready)StartCoroutine(RouteAfterHandshake(prompt,dialogueGeneration,afterChoice,hearing));
    else RouteChat(prompt,afterChoice,hearing);
   } catch(ArgumentException error) {AddChat("notice",error.Message,"本机");}
     catch(InvalidOperationException error) {AddChat("notice",error.Message,"本机");}
     catch(System.IO.IOException error) {AddChat("notice",error.Message,"本机");}
  }

  System.Collections.IEnumerator RouteAfterHandshake(string prompt,int generation,bool afterChoice,ListeningReceipt hearing=null){
   float until=Time.realtimeSinceStartup+2;
   while(!emotionCore.Ready&&generation==dialogueGeneration&&Time.realtimeSinceStartup<until)yield return null;
   if(generation==dialogueGeneration&&!modelStatusLive.pending)RouteChat(prompt,afterChoice,hearing);
  }
  void RouteChat(string prompt,bool afterChoice=false,ListeningReceipt hearing=null){
   // A connected dialogue model evaluates the full turn before the offline phrase planner.
   if(ChatBackendAvailable){BeginModelRequest(prompt,false,afterChoice,hearing:hearing,directChat:true);return;}
   if(emotionCore?.CompanionPlanning==true){
    var e=Observe("appraise");e.text=prompt;e.resting=QuietCompany;e.recentSuccess=e.resting&&companySuccess.Contains(e.persona);e.roleNote=memory.RoleNote;e.personaName=memory.CurrentPersona.name;
    var names=memory.Value.memories.Where(m=>m.label=="称呼"&&(m.personaId==e.persona||string.IsNullOrEmpty(m.personaId)));
    e.address=Limit(names.OrderByDescending(m=>m.personaId==e.persona).FirstOrDefault()?.content??"",18);
    e.recentEffort=conversation.Take(Math.Max(0,conversation.Count-1)).Reverse().Take(4)
     .Any(line=>line.personaId==e.persona&&line.role=="user"&&(line.text.Contains("再试")||line.text.Contains("最后一次")));
    int generation=dialogueGeneration;
    emotionCore.Send(e,reply=>{
     if(generation!=dialogueGeneration||!Current(e))return;
     if(reply?.kind=="companion"&&!string.IsNullOrWhiteSpace(reply.text)){
      ApplyCompany(reply);Receipt(e,reply,true);
     }else RouteOrdinary(prompt);
    });
   }else RouteOrdinary(prompt);
  }
  void RouteOrdinary(string prompt){
   if(ChatBackendAvailable)BeginModelRequest(prompt,false);
   else PresentOfflineChat(prompt);
  }

  bool TryLocalChat(string prompt,out string reply) {
   string command=prompt.TrimEnd('。','！','!','？','?').Trim();
   if(TryDesktopRestCommand(command,out reply))return true;
   if(command=="你在做什么"&&ChatBackendAvailable&&HasExperience)return false;
   if(TryDesktopSourceAnswer(command,out reply))return true;
   if(IsUnreadRequest(command)){
    if(currentResponse.delivery=="quiet")KeepQuietCompany(180);
    currentResponse.goal=MailUnreadTool;
    CapabilityRun mail;
    try {mail=StartCapability(MailUnreadTool,"chat",true);}
    catch(InvalidOperationException error){currentResponse.status="not_started";currentResponse.detail=error.Message;
     RecordTurnEffect(currentResponse,"operation",MailUnreadTool,"not_started",null);
     throw new InvalidOperationException("还没能连接到已授权的邮箱，这次没有查询未读邮件。",error);}
    operationSuggestion=new OperationSuggestion{id=mail.toolId,receiptId=mail.id,label=mail.name};
    reply="要查收件箱的未读数量吗？";return true;
   }
   if(System.Text.RegularExpressions.Regex.IsMatch(command,@"^(?:请\s*)?(?:帮我\s*)?(?:检查(?:一下)?|查看(?:一下)?|看一下)\s*(?:指定|授权)(?:的)?文件夹$")){
    ObserveSingle(StartCapability(FolderCapability.Id,"chat",false),prompt);
    reply=currentResponse.delivery=="quiet"?"查完我先留着。":"我去检查你授权的文件夹，查完就告诉你。";return true;
   }
   if(System.Text.RegularExpressions.Regex.IsMatch(command,@"^(?:请\s*)?(?:帮我\s*)?(?:(?:检查|查看)(?:一下)?|看一眼|看一下)\s*演示目录(?=$|[\s，,。]|等我|晚点)")) {
    bool later=Settings.focus||command.Contains("晚点")||command.Contains("忙完")||command.Contains("专注");
    BeginWatch(null,later);reply=QuietCompany?"好，我查完留着，等你问。":later?"我去看看演示目录。查完后等你有空，再问你要不要听结果。":"我去看看演示目录，查完就回来。";return true;
   }
   if(command=="结束专注"||command=="我忙完了"){
    SetFocus(false);
    if(command=="我忙完了"&&memory.Value.task?.personaId==memory.CurrentPersonaId&&WatchReportOffered&&ReportWatch(force:true,transcript:false))reply=lastAction;
    else reply="好，专注结束了。";
    return true;
   }
   if(command=="进入专注"||command=="我在忙"){SetFocus(true);reply="我在旁边安静陪你。";return true;}
   if(command=="取消待办"||command=="停止检查"){
    reply=memory.CancelCheck()?"好，这件事先放下。":"目前没有待检查或待汇报的事项。";return true;
   }
   if(command=="现在汇报"||command=="汇报任务结果"){
    reply=ReportWatch(force:true,transcript:false)?lastAction:DescribeWatch();return true;
   }
   if(command.Contains("任务进度")||!QuietCompany&&command.Contains("做到哪")||command.Contains("检查完")||command=="你在做什么") {
    reply=command=="你在做什么"?BehaviorMind.Label(mind.State)+"。"+mind.Reason:DescribeWatch();return true;
   }
   if(command.StartsWith("记住：",StringComparison.Ordinal)||command.StartsWith("记住:",StringComparison.Ordinal)) {
    string pair=command.Substring(3).Trim();int split=pair.IndexOfAny(new[]{'=','＝'});
    if(split<1)throw new ArgumentException("用「记住：标题=内容」，例如「记住：称呼=小林」。");
    StoreUserPreference(null,pair.Substring(0,split),pair.Substring(split+1));
    reply="我记下了。你随时可以在「我们的相处」里更正。";return true;
   }
   reply=null;return false;
  }

  string DescribeWatch() {
   var task=memory.Value.task;
   return task?.phase switch {
    "checking"=>"我还在检查文件夹。", "waiting"=>Settings.focus?"已经查完，等你结束专注后我会问你。":"已经查完。你可以说「现在汇报」。",
    "reported" or "failed" or "cancelled" or "interrupted"=>task.result,
    "expired"=>"上次检查已过期，可以重新发起。",_=>"手上没有正在检查的事项。"
   };
  }

  string OfflineChat(string prompt) {
   if(prompt.TrimEnd('？','?','。','！','!') is "你是谁" or "介绍一下自己" or "你是什么角色"){
     return "我是「"+(memory.CurrentPersona.name)+"」。"+Limit(memory.RoleNote,180);
   }
   if(prompt.Contains("你好")||prompt.Contains("在吗")) {
    var name=(memory.Value.memories.Find(m=>m.personaId==memory.CurrentPersonaId&&m.label=="称呼")??
     memory.Value.memories.Find(m=>string.IsNullOrEmpty(m.personaId)&&m.label=="称呼"))?.content;
    return string.IsNullOrEmpty(name)?memory.CurrentPersona.tone=="俏皮"?"在呢。要我在旁边陪你吗？":"你好，我在这里。":"你好，"+Limit(name,18)+"。我在这儿。";
   }
   return "我现在用本地模式。可以试试「你在做什么」「检查演示目录，等我忙完再说」或「记住：称呼=小林」。自由对话在「AI 与连接」中开启。";
  }

  void BeginModelRequest(string prompt,bool test,bool afterChoice=false,bool refreshed=false,int inputCount=1,ListeningReceipt hearing=null,bool directChat=false) {
   if(modelStatusLive.pending)throw new InvalidOperationException("上一条请求还在处理。");
   var config=Settings.connection;
   if(SelfManagedChat)config=new ModelProfile{provider="core",baseUrl="",model="本地核心",enabled=true,includeMemory=config.includeMemory,desktopBubble=config.desktopBubble};
   if(ModelEndpoint.RequiresKey(config.provider)&&!hasApiKey)throw new InvalidOperationException(ModelEndpoint.MissingKey(config.provider));
   bool sequence=!test&&IsCompoundRequest(prompt);
   if(sequence&&(emotionCore?.Ready!=true||!emotionCore.ToolPlans||config.provider!="deepseek")){
    ShowChatLine("当前核心或连接不支持多步任务，尚未执行。","本机 · 任务");return;
   }
   var plan=test||sequence?null:PlanGestures(prompt);
   var offered=test?Array.Empty<CapabilityDefinition>():sequence?SequenceCatalog(prompt):OfferedCapabilities(prompt);
   if(sequence&&offered.Length<2){
    currentResponse.status="not_started";ShowChatLine("可用能力不足，整组都还没执行。请在「能力与扩展」核对授权和连接。","本机 · 任务");return;
   }
   var receipts=test||!config.includeMemory||!DiaryAI||!AdaptiveSteps||prompt.StartsWith(AttachmentMarker,StringComparison.Ordinal)?
    Array.Empty<CapabilityRun>():LookupCandidates();
   string context=test||sequence?"":ModelContext(prompt,plan,offered,inputCount:inputCount,receipts:receipts);
   if(prompt.StartsWith(AttachmentMarker,StringComparison.Ordinal)){
    context=memory.CurrentPersona.name;
    plan=null;offered=Array.Empty<CapabilityDefinition>();
   }
   var turn=session.Begin(context,prompt,test,afterChoice);
   if(directChat&&!test&&!afterChoice&&!sequence&&!refreshed&&inputCount==1&&config.provider=="deepseek"&&
      plan!=null&&!prompt.StartsWith(AttachmentMarker,StringComparison.Ordinal))OfferDelegation(turn);
   if(Coordinated&&!test&&!sequence&&config.includeMemory&&!prompt.StartsWith(AttachmentMarker,StringComparison.Ordinal)){
    WatchStage(currentResponse,hearing?.last);turn.world=DialogueFrame();
   }
   if(!test&&config.includeMemory)turn.selfChoices=conversation.Where(x=>x.role=="assistant"&&x.personaId==memory.CurrentPersonaId&&
     !string.IsNullOrEmpty(x.selfChoice)&&x.selfChoice.Length<=256).TakeLast(32).Select(x=>x.selfChoice).ToArray();
   if(!test&&config.includeMemory&&UseStyleArchive&&!sequence&&!turn.Prompt.StartsWith(AttachmentMarker,StringComparison.Ordinal)){
    var archive=StyleForTurn(null);
    if(archive!=null){turn.selfChoices=archive.decisions.ToArray();turn.aesthetic=archive.insight;turn.valueLedger=archive.values;if(ChatBond&&!Bond.paused){turn.growthState=archive.growth;turn.growthAvatar=Settings.avatarId;turn.relationshipLedger=archive.relationship;turn.promiseLedger=archive.promises;}}
   }
   if(sequence)turn.taskMenu=offered.Select(SequenceOffer).ToArray();
   turn.inputCount=inputCount;
   if(hearing!=null&&!test&&!sequence&&!afterChoice&&plan!=null&&!plan.still&&!QuietCompany){
    hearing.revision=inputCount;turn.hearing=hearing;
   }
   turn.receiptKeys=receipts.Select(run=>run.id).ToArray();
   if(!test){turn.traceId=currentResponse?.id;turn.parentId=currentResponse?.parentId;turn.batchId=currentResponse?.batchId;}
   turn.performanceV2=stageMode!="off"&&!test&&!afterChoice&&plan!=null&&!plan.still&&emotionCore?.Ready==true&&
    emotionCore.PerformanceV2&&!QuietCompany&&Settings.connection.desktopBubble;
   if(turn.performanceV2&&plan!=null&&!TextConstraint(prompt)){
    turn.useModelPipe=emotionCore?.ModelPipe==true;
    turn.prepareAudio=MaySpeak&&speechPlayer?.options.speechEnabled==true&&speechPlayer.options.speechVolume>0&&!speechPreview;
    turn.Progress=frame=>{
     if(session.Active==turn&&currentResponse?.id==turn.traceId&&plan.epoch==bodyEpoch&&
        plan.avatarRevision==gestureAvatarRevision&&!carrying&&!ListeningNow&&!holdDialoguePose)
      HandleSpeechProgress(turn,frame);
    };
   }
   conversationBackend??=new ModelConnection(()=>profileDirectory,()=>memory.CurrentPersonaId);
   var sent=plan==null?null:BodyEvidence();
   if(plan!=null&&!plan.still&&!perched&&
      (RequestedActionSentence(prompt)!=0&&RequestedSpokenAction(prompt)!=null||
       turn.performanceV2&&plan.menu?.Length>0&&!TextConstraint(prompt)&&!Settings.focus&&!mind.Quiet&&!QuietCompany))
    StartCoroutine(PrepareAnchoredRig(turn,plan));
   var peerAtSend=plan==null?null:JsonUtility.FromJson<PresenceOnly>(context).desktopNow;
   StartCoroutine(conversationBackend.Ask(config,turn,result=>{
    // A lift, drop or completed return during inference invalidates a description of "now".
    bool stalePeer=!turn.Cancellation.IsCancellationRequested&&result.Reply?.recheckPeer==true&&peerAtSend!=null&&
       !SameDesktopPeer(peerAtSend,ObservePresence());
    if(!turn.Cancellation.IsCancellationRequested&&plan!=null&&
       (stalePeer||ReceiptChanged(result.Reply,turn.world,sent))){
     if(!refreshed){
      session.Cancel();
      BeginModelRequest(prompt,false,afterChoice,true,inputCount,hearing);return;
     }
     result.Error=stalePeer?"同伴的位置又变了，刚才的观察已过期。":"回答时姿态又变了，刚才那条结果已过期。";
    }
    FinishModelRequest(turn,config,result,plan,offered);
   }));
  }

  bool ReceiptChanged(ConversationReply reply,CompanionFrame sent,string legacy){
   if(reply?.bodyRequest!="recall_activity")return false;
   if(sent?.cognitionVersion!=1||string.IsNullOrEmpty(reply.recallSources))return legacy!=BodyEvidence();
   var now=ReadFrame();
   if(now.persona!=sent.persona||now.avatar!=sent.avatar||now.contextEpoch!=sent.contextEpoch||
      now.privateHistory!=sent.privateHistory||now.held!=sent.held||now.posture!=sent.posture)return true;
   foreach(var key in reply.recallSources.Split('+')){
    switch(key){
     case "work":
      if(now.operationId!=sent.operationId||now.status!=sent.status||now.scanResult!=sent.scanResult)return true;
      break;
     case "life":
      if(now.activityId!=sent.activityId||now.progress!=sent.progress||now.activity!=sent.activity||now.priorResult!=sent.priorResult)return true;
      break;
     case "past":
      if(now.interruptionId!=sent.interruptionId||now.recovery!=sent.recovery||now.recovering!=sent.recovering)return true;
      break;
     case "stage":case "voice":break; // Previous turn's immutable playback receipts.
     default:return legacy!=BodyEvidence();
    }
   }
   return false;
  }

  void RetryModelChat(){
   if(!CanRetryChat)throw new InvalidOperationException("当前没有可以重试的消息。");
   BeginModelRequest(session.RetryPrompt,false,session.RetryAfterChoice,inputCount:session.RetryInputCount);
  }

  CapabilityDefinition[] OfferedCapabilities(string prompt){
   string requestedApp=RequestedAppTool(prompt);
   return CapabilityCatalog().Where(item=>item.view.available&&(!IsAppTool(item.view.id)||item.view.id==requestedApp)&&
     (item.view.id!=PlayTool||WantsPlayback(prompt)&&requestedApp==null))
    .OrderByDescending(item=>item.view.id==requestedApp||prompt.IndexOf(item.view.name,StringComparison.OrdinalIgnoreCase)>=0)
    .Take(16).ToArray();
  }

  // Only the host can say which face and eye target actually reached the stage.
  // Keep this distinct from the broader rotation history (which includes starts).
  void LastDeliveredPose(ResponseRecord record,RecentInteraction row,DateTime now) {
   if(record.id==currentResponse?.id||record.performanceSession!=performanceSession||record.performanceAvatarRevision!=gestureAvatarRevision||
      string.IsNullOrEmpty(record.personaId)||record.personaId!=memory.CurrentPersonaId||string.IsNullOrEmpty(record.id)||
      record.id!=record.turnId||record.status!="answered"||record.delivery=="quiet"||record.interruptedLine||
      !string.IsNullOrEmpty(record.interruptSource)||record.speech!=null&&record.speech.state!="completed"||
      record.actionResult=="interrupted"||record.effects==null)return;
   DateTime faceEnd=default,lookEnd=default;
   string face=null,cue=null,look=null;
   bool Timestamp(string s,out DateTime t)=>DateTime.TryParseExact(s,"o",System.Globalization.CultureInfo.InvariantCulture,
    System.Globalization.DateTimeStyles.RoundtripKind,out t)&&t.Kind==DateTimeKind.Utc;
   foreach(var e in record.effects){
    if(e==null||e.parentId!=record.id||e.channel is not ("expression" or "gaze"))continue;
    if(e.state=="interrupted")return;
    if(e.state is not ("completed" or "shown")||!Timestamp(e.startedUtc,out var start)||
       !Timestamp(e.endedUtc,out var end)||end<start||end>now)continue;
    if(e.channel=="expression"&&end>=faceEnd&&record.expressionResult=="shown"){
     // v1 writes the rendered ID to target. v2 puts the cue in target
     // and the actual facet in variantId, including a possible speech tail.
     var id=string.IsNullOrEmpty(e.variantId)&&e.state=="shown"?e.target:e.variantId;
     if(string.IsNullOrEmpty(id))continue;
     cue=!string.IsNullOrEmpty(e.variantId)&&RoleVocabulary.Known(e.target)?e.target:face==id?cue:null;
     face=id;faceEnd=end;
    }else if(e.channel=="gaze"&&end>=lookEnd&&!string.IsNullOrEmpty(e.target)){
     look=e.target;lookEnd=end;
    }
   }
   var latest=faceEnd==default?lookEnd:faceEnd;
   if(latest==default||(now-latest).TotalMilliseconds>=int.MaxValue)return;
   row.priorAgeMs=Math.Max(1,(int)(now-latest).TotalMilliseconds);
   row.priorFace=face;row.priorCue=cue;row.priorLook=look;
  }

  string ModelContext(string prompt,GesturePlan plan=null,CapabilityDefinition[] offered=null,PersonaProfile preview=null,int inputCount=1,CapabilityRun[] receipts=null) {
   plan??=PlanGestures(prompt);
   var operations=new List<string>();
   if(preview==null&&Settings.demoFiles&&memory.Value.task?.phase is not ("waiting" or "checking"))operations.Add("inspect_demo");
   if(preview==null&&Settings.icons)operations.Add("gaze_desktop_icon");
   var avatar=memory.Avatar(Settings.avatarId);
   var persona=preview??memory.CurrentPersona;
   var task=memory.Value.task;
   if(task?.personaId!=memory.CurrentPersonaId)task=null;
   var now=DateTime.UtcNow;
   var previous=conversation.Where(line=>line.role=="assistant"&&line.personaId==memory.CurrentPersonaId&&line.response!=null)
    .Reverse().GroupBy(line=>line.response.id).Take(8).Select(group=>{
     var record=group.First().response;
     bool executed=record.actionResult is "started" or "completed"||record.effects?.Any(e=>e.channel=="action"&&e.variantId==record.action&&!string.IsNullOrEmpty(e.startedUtc))==true;
     var row=new RecentInteraction{pace=record.plan?.pace,played=PlayedChannels(record),goal=record.goal,action=record.action,
      executedLabel=executed?memory.Action(record.action)?.label:null,executedGroup=executed?memory.ActingFor(record.action)?.family:null,
      outcome=record.actionResult,reason=record.bodyReason,basis=record.plan?.body?.basis,expression=record.expressionResult=="shown"?record.expression:null};
     if(preview==null)LastDeliveredPose(record,row,now);
     return row;
    }).ToArray();
   var agreements=new List<CompanyAgreement>();
   if(holdDialoguePose)agreements.Add(new CompanyAgreement{scope="body",source="user_stop",ends="user_resumes_motion"});
   if(QuietCompany)agreements.Add(new CompanyAgreement{scope="company",source="quiet_request",ends="resume_or_expiry",
    remainingSeconds=Mathf.CeilToInt(quietCompanyUntil[memory.CurrentPersonaId]-Time.realtimeSinceStartup)});
   if(task?.reportOnRequest==true&&task.phase is ("checking" or "waiting"))
    agreements.Add(new CompanyAgreement{scope="folder_report",source="quiet_request",ends="asked_or_task_closed",subject=task.id});
   var facts=new ChatContext{lastSpeech=preview==null&&DiaryAI&&Settings.connection?.includeMemory==true?
    RecentShows().FirstOrDefault()?.speech:null,guideQuery=preview==null?pendingGuide:null,interaction=preview==null?InteractionNow():null,priorChoices=preview==null&&DiaryAI?PriorChoices():null,peerAccess=Settings.windows,cadence=preview==null?lastCadence:null,threads=preview==null?ThreadContext():null,bodyPausedByUser=DialogueInterruption.IsStop(prompt),requestedGesture=RequestedSpokenAction(prompt),gestureSentence=RequestedActionSentence(prompt),turnReceipts=preview==null&&DiaryAI?TurnReceipts():null,reflection=preview==null&&DiaryAI?LiveReflection:null,myInquiry=preview==null?InquiryForChat():null,attentionNow=preview==null?AttentionForChat():null,personalWish=preview==null?WishForChat():null,physicalNow=PhysicalNow(),allowDiary=preview==null&&DiaryAI,ownHypotheses=preview==null?OwnHypotheses():null,bondVersion=Bond?.revision??-1,learnTopics=preview==null&&AllowTalkTopics,learnBond=preview==null&&ChatBond&&!Bond.paused,relationshipHints=preview==null?BondSummary():null,shareTopic=preview==null&&ChatBond?ShareTopic:null,currentFeeling=preview==null?FeelingForChat():null,feelingMode=preview==null?Feeling?.mode:null,feelingVersion=Feeling?.revision??-1,desktopNow=preview==null?ObservePresence():null,verifiedScene=currentResponse!=null&&currentResponse.goal=="inspect_actor"?lastActorScene:null,conversationActor=ConversationTarget(),selfPersonaId=memory.CurrentPersonaId,selfAppearance=CurrentAppearance(),otherActor=Settings.windows&&Time.unscaledTime-companionsObservedAt<45?lastActorScene?.other:null,selfRegion=desktop.Available?OwnScreenRegion(desktopMonitors):null,
    lastCompanionObservation=Settings.windows&&Time.unscaledTime-companionsObservedAt<45?observedCompanions:null,
    companionObservationAgeSeconds=Settings.windows&&observedCompanions!=null&&Time.unscaledTime-companionsObservedAt<45?(int)(Time.unscaledTime-companionsObservedAt):-1,
    agreements=agreements.ToArray(),role=persona.name,tone=persona.tone,selfDescription=persona.SelfDescription(),personaTrial=preview!=null,defaultWorkwear=avatar?.id=="builtin"&&persona.SelfDescription()==PersonaProfile.DefaultSelfDescription&&avatar.notes?.role==AvatarAttribution.BuiltIn().role,avatarName=avatar?.name,avatarRoleNote=avatar?.notes?.role,
    posture=DialoguePosture,observation=desktopObservation,latestOperation=LatestOperationContext(),currentState=BehaviorMind.Label(mind.State),focused=mind.Quiet,resting=QuietCompany,
    recentInteractions=previous,lastHandling=RecentHandling(),experience=preview==null?EpisodeSnapshot():null,lifePreferences=preview==null&&Settings.connection?.includeMemory==true?LifeSummary():null,reportOnRequest=task?.reportOnRequest==true,taskPhase=task?.phase??"none",actions=plan.actions,expressions=plan.expressions,moves=plan.moves,
    spokenClips=preview==null&&DialoguePosture=="standing"&&!plan.still&&!Calm(plan)&&!holdDialoguePose&&
     !Settings.focus&&!mind.Quiet&&!QuietCompany&&!plan.actions.Any(a=>a.requested||a.named)?
      plan.actions.Where(VoiceClipReady).Select(a=>a.id).ToArray():Array.Empty<string>(),
    spokenGestures=preview!=null||plan.still||holdDialoguePose||Settings.focus||mind.Quiet||QuietCompany?
     Array.Empty<string>():SpokenMovements.Where(g=>SpeechGestureAllowed(plan,g)&&
      (plan.style!="subdued"||g is not ("shrug" or "small_laugh"))).ToArray(),
    motionMenu=preview==null&&!Settings.focus&&!mind.Quiet&&!QuietCompany?OfferMotions(plan):null,
    unavailableActions=GestureDirectory(plan.unavailableActions),unavailableExpressions=GestureDirectory(plan.unavailableExpressions),operations=operations,
    visualEffects=preview==null?plan.visualEffects:Array.Empty<ToolHint>(),
    capabilities=(offered??OfferedCapabilities(prompt)).Select(item=>new ToolHint{id=item.view.id,name=item.view.name,description=item.view.description}).ToArray()};
   if(inputCount>1)facts.inputSequence=inputCount+" 条用户消息按发送顺序合并，后发的修正优先，综合回应一次。";
   if(receipts?.Length>0)facts.recentTasks=receipts.Select((run,i)=>new ReceiptHint{
    key="r"+i,tool=run.toolId==OrganizeTool?"文件归类和移动":run.toolId==FolderCapability.Id?"只读清点文件":"查询未读邮件",
    state=run.status,verified=run.delegation?.verified==true}).ToArray();
   return JsonUtility.ToJson(facts);
  }

  void FinishModelRequest(ConversationTurn turn,ModelProfile config,ConversationResult result,GesturePlan plan,CapabilityDefinition[] offered) {
   if(!session.Finish(turn,result))return;
   if(!turn.Test&&currentResponse?.id==turn.traceId&&currentResponse!=null)
    currentResponse.modelReturnedUtc=DateTime.UtcNow.ToString("o");
   if(turn.Test){managerNotice=modelStatusLive.detail;return;}
   if(result.Error!=null){CancelPreparedLine();StopProbe();AddChat("notice",result.Error+" 可以重试上条消息。","模型连接");return;}
   if(!string.IsNullOrEmpty(result.agentFollowup)){
    CancelPreparedLine();
    HandleFollowup(turn,result);
    return;
   }
   if(!string.IsNullOrEmpty(result.agentProposal)){
    CancelPreparedLine();
    ProposeDelegate(turn,result);
    return;
   }
   var reply=result.Reply;
   // Retain only the exact pre-filter offer for the silent end of this turn.
   // Never reinsert it into the on-speech candidate list, even for fallbacks.
   var tail=EmptyCue(reply?.afterSpeechId)||reply.speechAvoid is not {Length:>0 and <=96}||
    !reply.speechAvoid.Contains(reply.afterSpeechId)?null:plan?.actions.Find(h=>h.id==reply.afterSpeechId&&
      !h.named&&!h.requested&&h.cues?.FirstOrDefault() is ("laugh" or "tired" or "sleepy")&&VoiceClipReady(h));
   if(plan!=null&&reply?.speechAvoid is {Length:>0 and <=96}&&speechPlayer?.options.speechEnabled==true){
    var excluded=new HashSet<string>(reply.speechAvoid,StringComparer.Ordinal);
    // Filter the per-turn snapshot once, so a later fallback (intent lookup,
    // stage, or expression pairing) cannot select the same excluded motion.
    // Never alter the stored library or the user's explicit selections.
    plan.actions.RemoveAll(x=>!x.requested&&!x.named&&excluded.Contains(x.id));
   }
   if(plan!=null&&turn.growthState!=null&&UseStyleArchive&&ChatBond&&!Bond.paused&&reply?.faceRanks is {Length:>0 and <=16})
    plan.faceRanks=reply.faceRanks;
   if(currentResponse!=null&&currentResponse.id==turn.traceId&&config.includeMemory&&
      (reply?.assessValues==true||!string.IsNullOrEmpty(reply?.tasteMark)&&reply.tasteMark.Length<=256)){
    currentResponse.valueQuestion=reply.assessValues?turn.Prompt:null;
    currentResponse.pendingChoice=reply.tasteMark;
    currentResponse.pendingLine=reply.text;
   }
   if(turn.taskMenu!=null){
    CancelPreparedLine();
    if(turn.traceId==currentResponse?.id)StartTaskSequence(turn,offered,reply.taskSteps);
    return;
   }
   speechDirective=ValidDirective(result.Speech,turn.traceId,turn.inputCount)?result.Speech:null;
   if(speechDirective?.mode!="allow")CancelPreparedLine();
   if(probe!=null&&probe.owner==currentResponse){
    PresentProbe(reply.guideId,reply.text,config.model,turn.Prompt);return;
   }
   if(!string.IsNullOrEmpty(reply.guideId)&&turn.Context!=null&&turn.Context.StartsWith("{",StringComparison.Ordinal)){
    var query=JsonUtility.FromJson<ChatContext>(turn.Context)?.guideQuery;
    if(query?.items?.Length>0){AnswerGuide(reply.guideId,reply.text,config.model,turn.Prompt,query);return;}
   }
   if(reply.answerKind=="operation"&&reply.receiptOnly&&turn.receiptKeys?.Length>0){
    AnswerFromReceipt(turn,reply.operationRef);return;
   }
   if(turn.inputCount>1&&TextConstraint(turn.Prompt)){
    reply.textOnly=true;reply.actionId=reply.actionIntent=reply.expression=reply.gestureBeat=reply.scene=null;
    reply.participation="words";reply.performance=null;reply.arc=null;reply.visualEffect=null;
    reply.moveId=reply.bodyRequest=reply.bodyScope=null;reply.describeAction=false;
   }
   if(reply.answerKind=="operation"&&LastDeniedOperation() is ResponseRecord denied){
    currentResponse.goal="operation_lookup";
    RecordTurnEffect(currentResponse,"lookup",denied.id,"not_started",null);
    string line=denied.goal==MailUnreadTool?"上次没有启动邮箱查询，我没读取邮件，也不知道未读数。":"那次操作没有启动，没有执行结果。";
    session.UseDisplayedReply(line);ShowChatLine(line,"本机 · 执行回执");return;
   }
   bool retrospective=reply.bodyRequest=="recall_activity"&&reply.answerKind is ("position" or "dialogue" or "preference" or "gesture" or "movement" or "autonomy" or "voice");
   if(retrospective&&reply.answerKind=="gesture"&&turn.Context!=null){
    // Only the originating host can confirm a status. Never turn a retrospective check into a new gesture.
    var trace=JsonUtility.FromJson<ChatContext>(turn.Context)?.turnReceipts?.LastOrDefault(t=>t.channel=="gesture");
    if(trace!=null&&trace.status is ("completed" or "interrupted" or "skipped")){
     string target=trace.target;
     var label=CatalogEntries("ledge").FirstOrDefault(e=>e.id==target)?.label;
     if(!string.IsNullOrEmpty(label))target=label;
     else if(target==DialogueNod)target="点头";
     else if(target=="gesture.bow")target="鞠躬";
     var receipt=trace.status switch{"completed"=>"已完成","interrupted"=>"中途停止",_=>"没有播放"};
     RecordTurnEffect(currentResponse,"lookup",trace.id,"succeeded",trace.status);
     if(reply.receiptOnly){
      string statusLine="「"+target+"」"+receipt+"。";
      session.UseDisplayedReply(statusLine);ShowChatLine(statusLine,"本机 · 动作回执");return;
     }
    }
   }
   string spokenAction=null;
   string text=retrospective?reply.text.Trim():WithoutSelfAction(UncommittedLine(reply),out spokenAction);
   bool containedOnlyAction=string.IsNullOrWhiteSpace(text);
   if(containedOnlyAction)text="我听见啦。";
   if(!retrospective&&!containedOnlyAction&&RequestedSpokenAction(turn.Prompt)!=null)
    text=AlignDialogueClauses(text,RequestedActionSentence(turn.Prompt));
   session.UseDisplayedReply(text);
   if(turn.Prompt.StartsWith(AttachmentMarker,StringComparison.Ordinal)){ShowChatLine(text,config.model);return;}
   if(reply.newSubject&&currentResponse!=null&&currentResponse.id==turn.traceId)
    currentResponse.performanceSession=performanceSession=new object();
   AcceptThread(turn,reply);
   AcceptDialogueFeeling(turn,reply);
   LearnConversationInterest(turn,reply);
   LearnBond(turn,reply);
   ApplyLifeFeedback(turn,reply);
   if(liveDialogueCheck){
    liveModelReply=reply;
    if(plan!=null)Debug.Log("QA visual: offered="+string.Join(",",plan.visualEffects.Select(v=>v.id))+
     " selected="+reply.visualEffect+" keep="+plan.cue.KeepPosition+" body="+reply.bodyRequest+
     " mode="+reply.exchangeMode+" available="+CloseSpaceFree+" allowed="+CanShowConversationPopups()+
     " quiet="+QuietCompany+" wordCount="+text.Length);
   }
   if(currentResponse!=null){
    if(!string.IsNullOrWhiteSpace(reply.responseGoal))currentResponse.goal=Limit(reply.responseGoal,160);
    if(reply.delivery=="quiet")currentResponse.delivery="quiet";
   }
   var subject=PeerReferent;
   if(currentResponse!=null&&subject!=null&&reply.discussedActor==subject.actorRef){
    currentResponse.actorRef=subject.actorRef;currentResponse.actorName=subject.actorName;currentResponse.actorAlias=subject.actorAlias;
    var quote=reply.stanceQuote?.Trim();
    if(reply.stanceKind is "affect" or "preference" && !string.IsNullOrEmpty(quote)&&quote.Length<=180&&text.Contains(quote)){
     currentResponse.actorStanceKind=reply.stanceKind;currentResponse.actorStanceQuote=quote;
    }
   }
   if(plan!=null)plan.style=reply.expressionStyle;

   bool wordsOnly=turn.inputCount>1&&TextConstraint(turn.Prompt);
   if(wordsOnly){spokenAction=null;if(plan!=null)plan.still=true;}
   string requestedAction=retrospective||wordsOnly?null:RequestedSpokenAction(turn.Prompt);
   if(reply.company=="resume")quietCompanyUntil.Remove(memory.CurrentPersonaId);
   if(reply.company=="quiet"&&requestedAction==null){
    KeepQuietCompany(180);
    companySuccess.Remove(memory.CurrentPersonaId);
    // The company preference and an explicitly requested task may coexist.
   }
   if(reply.intent=="recall_folder_check"&&memory.Value.task?.personaId==memory.CurrentPersonaId){
    bool reported=ReportWatch(force:true,transcript:false);
    string resultText=reported?lastAction:DescribeWatch();
    RecordTurnEffect(currentResponse,"lookup",memory.Value.task.id,memory.Value.task.phase,resultText);
    session.UseDisplayedReply(resultText);ShowChatLine(resultText,"本机 · 目录回执");return;
   }
   if(HandleInteraction(turn,reply,plan,text,config.model,retrospective,requestedAction))return;
   if(!turn.AfterChoice&&!containedOnlyAction&&spokenAction==null&&
      operationSuggestion==null&&TryMarkedSpeech(reply,plan,turn.Prompt,text,config.model)){
    ArmSpeechTail(turn.traceId,reply,tail);return;
   }
   ResolveDelivery(reply,plan,turn.Prompt,text,turn.performanceV2,!retrospective&&requestedAction==null&&spokenAction==null&&
    reply.bodyScope is not ("intent" or "free")&&EmptyCue(reply.bodyRequest)&&EmptyCue(reply.moveId)&&EmptyCue(reply.intent));
   if(requestedAction==null&&plan!=null&&!plan.cue.KeepPosition&&RouteActorMove(reply,plan,turn.Prompt))return;
   if(TryModelCloseUp(reply,plan,turn.Prompt,text,config.model,retrospective||containedOnlyAction||turn.AfterChoice||
      requestedAction!=null||spokenAction!=null||RequestedActionSentence(turn.Prompt)>0))return;
   if(!reply.textOnly&&requestedAction==null&&reply.bodyRequest=="perform"&&
      SelectConversationVisual(reply,plan,turn.Prompt,false)!=null){
    // Keep the spoken line, its gesture and the visual effect in the same turn.
    reply.bodyRequest=null;
    reply.bodyScope=null;
    reply.describeAction=false;
   }
   var contract=requestedAction!=null?BodyGoal("perform_intent",requestedAction,"same_intent","user_request"):
    reply.bodyScope=="free"?BodyGoal("respond_freely",null,"any_ready","user_delegated"):
    (reply.bodyScope=="intent"||reply.bodyRequest=="perform")?BodyGoal("perform_intent",reply.actionIntent,"same_intent","model_interpretation"):null;
   currentResponse.pendingBody=contract;
   if(contract!=null){currentResponse.commitment=contract.requestedTarget;currentResponse.commitmentState="planned";}
   bool superseded=plan!=null&&(plan.epoch!=bodyEpoch||ListeningNow);
   if(superseded){plan.still=true;currentResponse.bodyReason="body_context_changed";}
   if(!reply.textOnly&&reply.performance?.version!=2&&!superseded&&!retrospective&&contract==null&&requestedAction==null&&!turn.AfterChoice&&spokenAction==null)
    ConsiderDialogueBeat(plan,reply);
   bool restrained=reply.participation is "words" or "face";
   // Named actions keep their established path. A discretionary encore can be declined.
   bool minimal=superseded||(restrained||QuietCompany)&&requestedAction==null&&contract?.successCondition!="perform_intent";
   if(requestedAction!=null&&plan!=null&&RequestedActionSentence(turn.Prompt)==0&&!plan.still){
    reply.bodyRequest="perform";reply.actionAnchor=null;reply.performance=null;
   }
   if((requestedAction==null||reply.bodyRequest=="perform")&&(!minimal||reply.bodyRequest is "inventory" or "recall_move")&&HandleBodyRequest(reply,plan,turn.Prompt,config.model,containedOnlyAction?"":text))return;
   if(plan!=null&&(reply.expressionTone is "firm_decline" or "gentle_decline" or "comfort"))plan.style="subdued";
   string exactAction=requestedAction??spokenAction;
   bool suppressBody=minimal||plan?.still==true||requestedAction==null&&
    (reply.company=="quiet"||reply.delivery=="quiet"||reply.actionIntent=="none");
   string actionId=suppressBody?null:exactAction==null?SelectDialogueAction(plan,reply):SpokenActionId(plan,exactAction);
   if(actionId!=null&&requestedAction!=null)text=WithoutStalePause(text);
   if(contract?.successCondition=="perform_intent"&&requestedAction==null&&!suppressBody){
    actionId=ResolveCatalogMotion(plan,contract.requestedTarget,actionId)?.id;
   }
   if(contract!=null&&actionId==null){
    currentResponse.action=contract.requestedTarget??reply.actionId;
    SetGestureReceipt(currentResponse,"skipped",superseded?"body_context_changed":suppressBody?"restricted":"no_ready_variant");
   }
   if(contract!=null&&actionId==null)reply.scene=null;
   bool describeAction=!suppressBody&&(reply.describeAction||exactAction!=null);
   string expression=reply.textOnly||reply.participation=="words"?null:
    currentResponse.presentationReason?.EndsWith("_face",StringComparison.Ordinal)==true?reply.expression:SelectDialogueExpression(plan,reply);
   var capability=offered.FirstOrDefault(item=>item.view.id==reply.intent);
   if(capability==null&&!QuietCompany&&reply.company!="quiet"&&!turn.AfterChoice&&reply.options!=null){
    var choices=reply.options.Where(x=>!string.IsNullOrWhiteSpace(x)).Select(x=>x.Trim()).Distinct().Take(2).ToArray();
    if(choices.Length==2){
     string prompt=WithoutSelfAction(reply.choicePrompt,out _);
     if(string.IsNullOrWhiteSpace(prompt)||prompt.Length>72)prompt="接下来你想选哪一个？";
     if(currentResponse!=null)currentResponse.status="awaiting_choice";
     DeliverModelLine(text,config.model,actionId,expression,plan,null,describeAction,
      line=>AskQuestion(prompt,choices,fromModel:true,fullReply:line));
     return;
    }
   }
   string candidateLabel=Limit(reply.rememberLabel,26),candidateValue=Limit(reply.rememberValue,160);
   if(!Relation().pauseLearning&&candidateLabel.Length>0&&candidateValue.Length>0)memorySuggestion=new ChatMemorySuggestion{label=candidateLabel,content=candidateValue};
   operationSuggestion=reply.intent switch {
    "inspect_demo" when Settings.demoFiles&&memory.Value.task?.phase is not ("waiting" or "checking")=>
     new OperationSuggestion{id=reply.intent,label="只读检查演示目录"},
    "gaze_desktop_icon" when Settings.icons=>new OperationSuggestion{id=reply.intent,label="读取图标位置并看过去"},
    _=>null
   };
   if(operationSuggestion==null&&capability!=null){
    bool desktopTool=IsDesktopTool(capability.view.id);
    try{
     var receipt=StartCapability(capability.view.id,"model",!desktopTool,offeredGrant:capability.grantId);
     ObserveSingle(receipt,turn.Prompt);
     if(desktopTool){
      text=DesktopToolReply(receipt);
      if(receipt.toolId==OrganizeTool)session.UseDisplayedReply(receipt.status=="awaiting_confirmation"?
       "已展示整理计划。后续状态以本机最新回执为准。":"没有待移动的项目。");
      if(receipt.status=="awaiting_confirmation")operationSuggestion=OrganizeSuggestion(receipt);
     }else operationSuggestion=new OperationSuggestion{id=receipt.toolId,receiptId=receipt.id,label=receipt.name+" · "+receipt.scope};
    }catch(Exception error)when(error is ArgumentException or InvalidOperationException or System.IO.IOException or UnauthorizedAccessException){
     text="当前无法发起这项能力。"+error.Message;
    }
   }
   bool walking=false;
   if(!minimal&&!string.IsNullOrEmpty(reply.moveId)){
    var move=plan?.moves?.Find(item=>item.id==reply.moveId);
    walking=move!=null&&plan.avatarRevision==gestureAvatarRevision&&operationSuggestion==null&&capability==null&&
     StartDialogueWalk(move,currentResponse);
    if(!walking)SetDialogueWalkReceipt(currentResponse,reply.moveId,"skipped",feet.x,feet.x);
   }
   string visual=SelectConversationVisual(reply,plan,turn.Prompt,walking||capability!=null||operationSuggestion!=null);
   if(turn.performanceV2&&visual==null&&!walking&&!minimal&&capability==null&&operationSuggestion==null&&
      exactAction==null&&contract==null&&!retrospective&&!containedOnlyAction&&RequestedActionSentence(turn.Prompt)==0&&
      TryStage(reply,plan,text,config.model)){
    ArmSpeechTail(turn.traceId,reply,tail);return;
   }
   if(currentResponse.presentationReason=="eligible")currentResponse.presentationReason="fallback";
   // A busy body can still acknowledge the line. Never replay an unrelated clip.
   if((currentResponse.presentationReason=="occupied"||currentResponse.presentationReason=="fallback")&&
      !minimal&&!walking&&!reply.textOnly&&!reply.describeAction&&reply.participation=="act"&&
      visual==null&&capability==null&&operationSuggestion==null&&exactAction==null&&contract==null&&
      !retrospective&&!containedOnlyAction&&!holdDialoguePose&&!Settings.focus&&!QuietCompany&&
      !dragging&&!TaskBusy&&!ListeningNow&&CanStyleFace&&plan!=null&&plan.avatarRevision==gestureAvatarRevision){
    var cue=RoleVocabulary.Known(reply.arc?.accent)?reply.arc.accent:reply.performanceCue;
    if(RoleVocabulary.Known(cue)&&(!Calm(plan)||SoftCue(cue))){
     expression=PickFace(plan,cue,RoleVocabulary.Tone(cue),expression);
     if(expression!=null){actionId=null;suppressBody=true;currentResponse.presentationReason+="_face";}
    }
   }
   if(visual==ProtestEffect){
    // This performance owns its own hands and face, so a second gesture does not replace them.
    actionId=null;expression=null;describeAction=false;
   }
   var visualOwner=currentResponse;
   DeliverModelLine(text,config.model,walking?null:actionId,expression,plan,
    walking||suppressBody||exactAction!=null||visual==ProtestEffect?null:reply.scene,describeAction,
    show:visual==null?null:line=>{ShowChatLine(line,config.model);PlayConversationVisual(visualOwner,visual);},
    draft:reply.performance,legacyAnchor:reply.actionAnchor,requestedSentence:RequestedActionSentence(turn.Prompt),
    actionIntent:exactAction??reply.actionIntent,prompt:turn.Prompt,syncCelebration:visual==ExcitedEffect);
  }

  OperationSuggestion OrganizeSuggestion(CapabilityRun run)=>new OperationSuggestion{
   id=run.toolId,receiptId=run.id,reviewId=ReviewKey(run),
   label=run.delegation.revision>1?"目录已变化 · 查看新计划":"整理文件 · 查看完整计划",
   plan="目录 · "+run.scope+"\n清单版本 "+run.delegation.revision+" · 不覆盖已有文件\n\n"+run.detail
  };

  int organizeReviewRequest;
  void RunSuggestedOperation(string expectedReceipt=null,string reviewId=null) {
   var candidate=operationSuggestion??throw new InvalidOperationException("当前没有可执行的建议。");
   if(candidate.receiptId!=null){
    if(taskSequence?.active==candidate.receiptId&&
       (expectedReceipt!=candidate.receiptId||taskSequence.owner!=currentResponse||taskSequence.stop!=null||
        taskSequence.deadline<=DateTime.UtcNow||!SequenceGrants(taskSequence)))
     throw new InvalidOperationException("任务或授权已变化，无法使用上次的确认。");
    if(candidate.id==OrganizeTool&&!string.Equals(expectedReceipt,candidate.receiptId,StringComparison.Ordinal))
     throw new InvalidOperationException("请打开并确认当前整理计划。");
    ConfirmCapability(candidate.receiptId,reviewId);
    operationSuggestion=null;
    AddChat("notice","已确认："+candidate.label+"。","本机");
    return;
   }
   switch(candidate.id) {
    case "inspect_demo":BeginWatch(null,Settings.focus);break;
    case "gaze_desktop_icon":ScanDesktopIcons();break;
    default:throw new InvalidOperationException("不支持这个操作。");
   }
   operationSuggestion=null;
   AddChat("notice","已开始："+candidate.label+"。","本机 · 已确认");
  }

  void PresentChat(string text,string source,string expression=null,string actionId=null,GesturePlan plan=null,string scene=null) {
   if(scene=="greeting"&&string.IsNullOrEmpty(actionId)&&string.IsNullOrEmpty(expression)&&HasWelcomeRule()){Welcome(false);return;}
   if(source=="本机"&&KnownScene(scene)){
    string line=SceneFor(memory.Avatar(Settings.avatarId),scene).line;
    if(!string.IsNullOrWhiteSpace(line))text=line;
   }
   if(plan==null||plan.avatarRevision==gestureAvatarRevision){
    if(!string.IsNullOrEmpty(actionId)||!string.IsNullOrEmpty(expression))ApplyChatGesture(plan,expression,actionId);
    else if(CanStyleBody)PresentScene(scene,plan?.still==true);
   }
   ShowChatLine(text,source);
  }

  void ShowChatLine(string text,string source) {
   AddChat("assistant",text,source);
   if(PresentationNow.DialogueSpeech&&Settings.connection.desktopBubble)Say(Limit(text,100),5);
  }

  ResponseRecord LastDeniedOperation(){
   // A permission rejection happens before a connector creates a job. Keep it distinct from any older results.
   var last=conversation.Where(l=>l.role=="user"&&l.personaId==memory.CurrentPersonaId&&l.response!=currentResponse)
    .Reverse().Take(4).Select(l=>l.response).FirstOrDefault(r=>r!=null&&(r.status=="not_started"||!string.IsNullOrEmpty(r.operationId)));
   return last?.status=="not_started"?last:null;
  }
  string LatestOperationContext(){
   if(LastDeniedOperation() is ResponseRecord denied)return denied.goal+" / not_started";
   var run=capabilityJournal?.Runs.FirstOrDefault(r=>r.response!=null&&r.response.personaId==memory.CurrentPersonaId);
   // Keep connector-provided free text out of model instructions.
   return run==null?null:run.toolId+" / "+run.status+" / delivery="+run.response.delivery+" / posture="+run.response.completionPosture;
  }
  [Serializable] sealed class RecentInteraction {
   public string priorFace,priorCue,priorLook;
   public int priorAgeMs;
   public string pace;public string[] played;public string goal,action,outcome,expression,reason,basis,executedLabel,executedGroup;
  }
  [Serializable] sealed class CompanyAgreement {public string scope,source,subject,ends;public int remainingSeconds;}
  [Serializable] sealed class PresenceOnly {public DesktopPresence desktopNow;}
  [Serializable] sealed class ChatContext {public int facialScore=1;public bool defaultWorkwear;public string[] spokenGestures,spokenClips;public SpeechReceipt lastSpeech;public MotionOffer[] motionMenu;public GuideQuery guideQuery;public InteractionView interaction;public ChoiceView[] priorChoices;public int gestureSentence;public bool peerAccess;public ReceiptHint[] recentTasks;public string cadence,inputSequence;public ThreadView[] threads;public int roleCatalogVersion=1;public bool bodyPausedByUser;public string requestedGesture;public TurnTrace[] turnReceipts;public ReflectionView reflection;public InquiryView myInquiry;public AttentionEvidence attentionNow;public WishView personalWish;public string physicalNow;public bool allowDiary;public string[] ownHypotheses;public int bondVersion;public bool learnBond,learnTopics;public string relationshipHints,shareTopic;public int feelingVersion;public string currentFeeling,feelingMode,lifePreferences;public DesktopPresence desktopNow;public SceneActors verifiedScene;public TalkTarget conversationActor;public ActorDescription selfAppearance,otherActor;public string selfPersonaId,selfRegion,lastCompanionObservation;public int companionObservationAgeSeconds;public CompanyAgreement[] agreements;public RecentInteraction[] recentInteractions;public string lastHandling;public EmbodiedExperience experience;public bool reportOnRequest;public DesktopObservation observation;public string latestOperation;public string role,tone,selfDescription,avatarName,avatarRoleNote,currentState,taskPhase,posture;public bool focused,resting,personaTrial;public List<GestureHint> actions,expressions;public List<DialogueWalkOption> moves;public GestureDirectoryGroup[] unavailableActions,unavailableExpressions;public List<Fact> memories;public List<string> operations;public ToolHint[] capabilities,visualEffects;}
  [Serializable] sealed class ToolHint {public string id,name,description;}
  [Serializable] sealed class Fact {public string label,content;}
 }
}
