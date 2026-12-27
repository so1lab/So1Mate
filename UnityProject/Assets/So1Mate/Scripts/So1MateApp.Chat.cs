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

  float nextPipeCheck;
  // Send only routing/identity information. Preparation, effective permissions,
  // isolation, session restoration and teardown remain the Core's decisions.
  void PrepareChatPipe(){
   if(!WorkerCall.NeedsPipe||Time.unscaledTime<nextPipeCheck||memory==null||!hasApiKey||SelfManagedChat)return;
   var profile=Settings.connection;
   if(profile==null||!profile.enabled||profile.agentRuntime!="dsh"||profile.provider!="deepseek")return;
   nextPipeCheck=Time.unscaledTime+4f;
   if(profile.agentMcpServers?.Any(x=>x!=null&&x.enabled)==true)return;
   var hint=new ModelJob{directory=profileDirectory,persona=memory.CurrentPersonaId,runtimeSession=agentSessionId,
    runtimeHistory=Settings.saveLocalConversation&&profile.includeMemory,
    learnRelationship=Settings.saveLocalConversation&&profile.includeMemory&&(Bond==null||!Bond.paused),
    profile=new ModelProfile{provider=profile.provider,model=profile.model,baseUrl=profile.baseUrl,
      agentRuntime=profile.agentRuntime,enabled=profile.enabled,includeMemory=profile.includeMemory,
      agentWorkspace=profile.agentWorkspace,agentExport=profile.agentExport,agentCompute=profile.agentCompute,
      agentMcpEnabled=profile.agentMcpEnabled,agentMcpInstalled=profile.agentMcpInstalled,disableWeb=profile.disableWeb}};
   WorkerCall.PrepareConversation(WorkerCall.CorePath,ModelConnection.PipeScope(profileDirectory,hint.persona,profile),JsonUtility.ToJson(hint));
  }

  void InitializeChat() {
   var config=Settings.connection;
   hasApiKey=!vaultQA&&desktop.Available&&ModelCredentials.HasKey(config);
   session.Configure(ModelEndpoint.ChatUrl(config));
  }

  void SaveModelProfile(ModelProfile proposed,string key) {
   CancelShare();
   var profile=ModelEndpoint.Normalize(proposed);
   if(!string.IsNullOrWhiteSpace(key))ModelCredentials.SaveKey(profile,key.Trim());
   var before=Settings.connection;
   bool destinationChanged=before.provider!=profile.provider||before.baseUrl!=profile.baseUrl||before.model!=profile.model;
   if((destinationChanged||!string.IsNullOrWhiteSpace(key))&&Settings.firstMeet!=null){
    Settings.firstMeet.verifiedModel=Settings.firstMeet.verifiedProvider=null;
   }
   if(destinationChanged||before.includeMemory!=profile.includeMemory||!profile.enabled||
      before.agentRuntime=="dsh"||profile.agentRuntime=="dsh")
    InvalidateModelContext();
   else CancelModelRequest(false);
   if(visionConsent!=null)ClearQuestion();
   // Save can synchronously launch --memory. Start the new, long-lived pipe
   // only after that short-lived worker has finished and closed its handles.
   Settings.connection=profile;InitializeChat();memory.Save();
   SavePreviewSwitches();
   PrepareChatPipe();
  }

  void RemoveModelKey() {
   ModelCredentials.DeleteKey(Settings.connection);
   InvalidateModelContext();Settings.connection.enabled=false;memory.Save();InitializeChat();
   SavePreviewSwitches();
  }

  string agentSessionId=Guid.NewGuid().ToString("N");
  void RotateAgentSession(){
   agentSessionId=Guid.NewGuid().ToString("N");
   WorkerCall.ResetConversationRuntime();nextPipeCheck=0;
  }
  void InvalidateModelContext() {
   RotateAgentSession();
   if(currentResponse!=null)currentResponse.commitLesson=null;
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
   PrepareChatPipe();
   chatHistoryDirty=Settings.saveLocalConversation;
   FlushResidentHistory();
  }

  object performanceSession=new();
  ResponseRecord currentResponse;
  void AcceptShown(ChatLine line,string shown){
   var response=line?.response;
   if(response?.runtimeAck==null||response!=currentResponse||!response.runtimeShared||
      line.historyExcluded||line.personaId!=memory.CurrentPersonaId)return;
   WorkerCall.AcceptConversation(response.runtimeAck,shown);
   response.runtimeAck=null;
  }
  void AddChat(string role,string text,string source,ResponseRecord owner=null,bool silent=false) {
   if(stage!=null&&owner!=stage.owner&&!silent)CancelStage("another_message");
   if(role=="user"){
    if(currentResponse!=null)currentResponse.commitLesson=null;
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
   bool unfolding=stage?.transcript!=null&&response==stage.owner&&role=="assistant"&&!silent;
   if(role=="assistant"&&!unfolding)AcceptShown(line,text);
   CommitDeliveredValues(line);
   TrimConversation();
   chatHistoryDirty=Settings.saveLocalConversation;
   if(response!=null&&string.IsNullOrEmpty(response.status)&&role=="assistant")response.status="answered";
   if(role=="assistant"&&!silent&&line.personaId==memory.CurrentPersonaId)chatReply=Limit(text,150);
   if(unfolding)SetDesktopReply(stage.clock.Part.text,memory.CurrentPersona.name,8);
   else if(!silent)OnDesktopConversationLine(line);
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
    SpeakReply(unfolding?stage.clock.Part.text:text,response);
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
  // Reserve the connector's namespace before local desktop shortcuts can
  // consume a title or a progress question. Only Core decides what it means.
  bool HarnessTurn(string prompt)=>ChatBackendAvailable&&!SelfManagedChat&&Settings.connection.provider=="deepseek"&&
   !string.IsNullOrEmpty(prompt)&&!prompt.StartsWith(AttachmentMarker,StringComparison.Ordinal)&&
   (System.Text.RegularExpressions.Regex.IsMatch(prompt,@"(?i)(?<![a-z0-9_])(?:dsh|deepseek\s*[- ]?\s*harness)(?![a-z0-9_])")||
    Settings.connection.includeMemory&&DiaryAI&&
    System.Text.RegularExpressions.Regex.IsMatch(prompt,@"复盘|试演过|练过|练了几|用过几|用了几|应用.{0,4}次|纠正了|我教的|你查到的|哪次调研|调研.{0,12}(?:结论|出处|来源)")&&
    CurrentKnowledge().Any(d=>d.research?.saved==true));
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
   if(!TimerCanReceiveStop(prompt)&&HandleDialogueInterruption(prompt))return;
   bool drafting=IsBehaviorDesign(prompt)&&Settings.connection?.agentRuntime!="dsh";
   bool addressed=HarnessTurn(prompt);
   if(!addressed&&!drafting&&TryTaskDirective(prompt))return;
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
   if(OfferMeetGrant(prompt))return;
   bool afterChoice=modelQuestion;
   CancelDesktopLayout();
   ClearQuestion();session.ForgetRetry();
   AddChat("user",prompt,"你");
   if(!holdDialoguePose&&RequestedSpokenAction(prompt)!=null)explicitGestureOwner=currentResponse;
   StopDialogueTravelForTurn(prompt);
   EndGuide("new_turn");StopProbe();
   if(addressed){
    memorySuggestion=null;DismissCapabilitySuggestion();
    if(emotionCore!=null&&!emotionCore.Ready)StartCoroutine(RouteAfterHandshake(prompt,dialogueGeneration,afterChoice,hearing));
    else RouteChat(prompt,afterChoice,hearing);
    return;
   }
   if(drafting){
    memorySuggestion=null;DismissCapabilitySuggestion();
    if(!ChatBackendAvailable||SelfManagedChat||Settings.connection.provider!="deepseek"){
     ShowChatLine("制作行为扩展需要先连接 DeepSeek，并在能力与扩展中配对 DSH。尚未发送。","本机 · 扩展");return;
    }
    BeginModelRequest(prompt,false,hearing:hearing,directChat:true);return;
   }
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
   // A document destination is not a reference to visible screen contents.
   // Cursor / screen commands still require the original visual consent flow.
   bool agentDocument=Settings.connection?.agentRuntime=="dsh"&&DesktopDestination.IsMatch(prompt)&&
      !DirectFollow.IsMatch(prompt)&&!LocalLook.IsMatch(prompt)&&
      !HasTaskWord(prompt,"看屏|屏幕|截图|这张图|这幅图|这一帧|画面中|图中|图里");
   if(agentDocument||ReportedPointer(prompt))ClearGuideInput();
   else{
    if(TryExcerpt(prompt))return;
    if(TryVisualGuide(prompt))return;
    if(RouteGuide(prompt,afterChoice))return;
    // A possible screen reference can be the destination of a task. Let
    // Core disambiguate the user's turn before either local reader runs.
    if(WantsScreen(prompt)||DesktopDestination.IsMatch(prompt)){
     if(ChatBackendAvailable&&!SelfManagedChat&&Settings.connection.provider=="deepseek"&&!afterChoice&&personaTrial?.pending!=true){
      memorySuggestion=null;DismissCapabilitySuggestion();
      if(emotionCore!=null&&!emotionCore.Ready)StartCoroutine(RouteAfterHandshake(prompt,dialogueGeneration,false,hearing));
      else RouteChat(prompt,false,hearing);
      return;
     }
     if(TryScreenVision(prompt))return;
    }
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

  SubjectFrame ReadSubjectFrame(GesturePlan plan,bool memoryOn){
   var avatar=memory.Avatar(Settings.avatarId);
   bool history=memoryOn&&DiaryAI;
   bool free=!plan.still&&!holdDialoguePose&&!Settings.focus&&!QuietCompany&&!mind.Quiet&&!plan.cue.KeepPosition;
   var permitted=plan.actions.Concat(plan.unavailableActions.Where(h=>h.state=="by_request"&&
     h.mode==GestureChatMode.Request&&CatalogState(h.variant,true,avatar)=="ready"));
   var bridge=extensions.Find(Harness);
   var link=bridge==null?"missing":!bridge.enabled?"disabled":string.IsNullOrEmpty(bridge.tokenHash)?"unpaired":
      !AgentOnline(Harness)?"offline":!DelegationAvailable?"no_lease":DelegateOccupied||!delegateReady?"busy":"ready";
   var lastBody=conversation.TakeLast(8).LastOrDefault(x=>x.role=="assistant"&&x.personaId==memory.CurrentPersonaId&&
    x.response?.actionResult is "completed" or "started"&&!string.IsNullOrEmpty(x.response.action))?.response;
   return new SubjectFrame{version=1,interactionVersion=1,lastPlayedId=lastBody?.action,
    lastPlayedLabel=lastBody==null?null:memory.Action(lastBody.action)?.label,
    visibleWidgets=widgets.Where(x=>x.owner==memory.CurrentPersonaId&&!x.close&&!x.child.HasExited).Select(x=>x.id).ToArray(),
    panelFocus=RecentWidget()?.id,researchVersion=1,lessonVersion=1,behaviorVersion=1,developmentVersion=devLink?2:1,delegateState=link,
    researchDelegateVersion=link=="ready"&&researchLink&&ResearchEnabled?1:0,
    lessonFocus=history?conversation.LastOrDefault(x=>x.role=="assistant"&&x.personaId==memory.CurrentPersonaId)?.response?.research?.id:null,
    studies=history?ResearchContext():null,
    unfinishedStudy=history&&LessonsOn?OpenStudyForCurrentPersona():null,
    coachingVersion=1,coaching=history&&LessonsOn?DeliveredCoaching():null,
    availableModes=new[]{ "独立直播窗口","模拟弹幕互动与投票",extensions.Find(MineId)?.enabled==true?"扫雷扩展":null,
     speechPlayer?.options.speechEnabled==true?"语音输出已开启":null,
     avatar!=null?"桌面角色表情和动作":null}.Where(v=>v!=null).ToArray(),
    recentAim=history?conversation.AsEnumerable().Reverse().Where(x=>x.role=="assistant"&&x.personaId==memory.CurrentPersonaId)
     .Take(10).Select(x=>x.response?.research).FirstOrDefault(x=>x?.owner==memory.CurrentPersonaId&&x.state=="aim")?.aim:null,
    practiceLog=history?conversation.Where(x=>x.role=="assistant"&&x.personaId==memory.CurrentPersonaId&&x.response?.research?.lessonEvent!=null&&
     (x.response.research.lessonEvent=="临场发挥"||x.response.research.saved&&x.response.research.lessonEvent is ("实际练习" or "自主应用"))&&x.text?.Length is >0 and <=160)
     .TakeLast(5).Select(x=>new ConversationMessage{role=x.response.research.lessonEvent,content=x.text,studyTopic=x.response.research.id}).ToArray():null,
    studio=LiveActive,game=arcade!=null,
    speaker=speechPlayer?.options.speechSpeaker,voice=speechPlayer?.options.speechEnabled==true,
    learn=history&&!Relation().pauseLearning,store=history&&Settings.saveLocalConversation,
    rounds=history?extensionLog.Where(x=>x.pluginId==MineId&&x.subjectRound?.owner==memory.CurrentPersonaId)
     .Take(32).Reverse().Select(x=>x.subjectRound).ToArray():null,
    skills=free?permitted.Where(h=>h.variant!=null&&h.variant.posture==CatalogPosture&&
       h.mode!=GestureChatMode.Off&&memory.Action(h.id)?.restSequence!=true)
     .Select(h=>new SubjectSkill{id=h.id,label=h.label,kind=h.variant.intent,onRequest=h.mode==GestureChatMode.Request||h.state=="by_request"})
     .Take(400).ToArray():null};
  }
  void BeginModelRequest(string prompt,bool test,bool afterChoice=false,bool refreshed=false,int inputCount=1,ListeningReceipt hearing=null,bool directChat=false,string excerpt=null,ModelProfile oneTurn=null) {
   if(modelStatusLive.pending)throw new InvalidOperationException("上一条请求还在处理。");
   var config=oneTurn??Settings.connection;
   if(SelfManagedChat)config=new ModelProfile{provider="core",baseUrl="",model="本地核心",enabled=true,includeMemory=config.includeMemory,desktopBubble=config.desktopBubble};
   if(ModelEndpoint.RequiresKey(config.provider)&&!hasApiKey)throw new InvalidOperationException(ModelEndpoint.MissingKey(config.provider));
   // Design requests may describe operations. Never offer live tools or a sequence plan for them.
   bool drafting=!test&&IsBehaviorDesign(prompt)&&config.agentRuntime!="dsh";
   bool addressed=!test&&HarnessTurn(prompt);
   bool primary=config.agentRuntime=="dsh"&&config.provider=="deepseek"&&
    (test||oneTurn!=null||!drafting&&excerpt==null&&!prompt.StartsWith(AttachmentMarker,StringComparison.Ordinal)&&
      !WantsScreen(prompt)&&!IsCompoundRequest(prompt)&&personaTrial?.pending!=true);
   bool sequence=oneTurn==null&&!test&&!drafting&&!addressed&&IsCompoundRequest(prompt);
   if(sequence&&(emotionCore?.Ready!=true||!emotionCore.ToolPlans||config.provider!="deepseek")){
    ShowChatLine("当前核心或连接不支持多步任务，尚未执行。","本机 · 任务");return;
   }
   var plan=test||sequence?null:PlanGestures(prompt);
   var offered=test||drafting||addressed?Array.Empty<CapabilityDefinition>():sequence?SequenceCatalog(prompt):OfferedCapabilities(prompt);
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
   if(primary){
    turn.runtimeSession=agentSessionId;
    turn.runtimeHistory=Settings.saveLocalConversation&&config.includeMemory&&!test;
    turn.runtimeLearn=turn.runtimeHistory&&ChatBond&&!Bond.paused;
    // The initial life snapshot arrives asynchronously. Unknown is not a
    // user opt-out. Keep the original role/session pinned while we wait.
    if(turn.runtimeHistory&&Bond==null){
     var owner=memory.CurrentPersonaId;
     turn.pendingLearningPolicy=()=>{
      if(!Settings.saveLocalConversation||Settings.connection?.includeMemory!=true||
         memory.CurrentPersonaId!=owner||agentSessionId!=turn.runtimeSession)return false;
      if(emotionCore?.Ready==true&&(!LifeEnabled||!emotionCore.LifeGrowth||!emotionCore.BondLearning))return false;
      var policy=Bond;
      return policy==null?(bool?)null:!policy.paused;
     };
    }
    // Never replay unrelated chats, screens, attachments or an unfinished pair.
    if(turn.runtimeHistory&&currentResponse!=null){
     turn.runtimeResume=conversation.Where(l=>l.role=="user"&&!l.historyExcluded&&
       l.response?.runtimeShared==true&&l.personaId==memory.CurrentPersonaId&&
       l.response.id!=currentResponse.id&&!string.IsNullOrEmpty(l.response.id))
      .TakeLast(8).SelectMany(first=>{
       var last=conversation.FirstOrDefault(l=>l.role=="assistant"&&!l.historyExcluded&&
         l.personaId==first.personaId&&l.response?.id==first.response.id&&l.response.runtimeShared);
       return last==null?Array.Empty<ConversationMessage>():new[]{
         new ConversationMessage{role="user",content=first.text},
         new ConversationMessage{role="assistant",content=last.text}};
      }).ToArray();
    }
   }
   if(plan!=null&&!test&&!afterChoice&&(directChat||currentResponse?.goal=="inspect_actor")&&!refreshed&&inputCount==1&&config.provider=="deepseek"&&personaTrial?.pending!=true)
    turn.subject=ReadSubjectFrame(plan,config.includeMemory);
   if(excerpt!=null){turn.subject=ReadSubjectFrame(plan,false);turn.subject.excerpt=excerpt;}
   if(excerpt==null&&directChat&&!test&&!afterChoice&&!sequence&&!refreshed&&inputCount==1&&config.provider=="deepseek"&&
      plan!=null&&!prompt.StartsWith(AttachmentMarker,StringComparison.Ordinal))OfferDelegation(turn);
   // Explicit office handoffs still go through the existing per-task approval flow.
   if(primary&&addressed&&!string.IsNullOrEmpty(turn.delegateSession)){
    turn.runtimeSession=null;turn.runtimeHistory=false;turn.runtimeResume=null;
   }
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
     if(frame.kind=="work"){
      if(session.Active==turn&&currentResponse?.id==turn.traceId&&plan.avatarRevision==gestureAvatarRevision)
       ReceiveWork(turn,frame);
      return;
     }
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
    if(result.order!=null&&result.Error==null&&!test&&session.Active==turn&&currentResponse?.id==turn.traceId){
     StartCoroutine(DispatchWidget(turn,result,()=>FinishModelRequest(turn,config,result,plan,offered)));
     return;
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
   // Yield the body before the reply takes its first animation slot.
   if(turn==notebookTurn&&turn==session.Active&&opening>0&&!workBlocked&&!dragging&&result.Error==null){
    notebookTurn=null;workCue=null;
    StartCoroutine(StowBeforeReply(turn,()=>FinishModelRequest(turn,config,result,plan,offered)));
    return;
   }
   if(!session.Finish(turn,result))return;
   if(turn.runtimeHistory&&result.Error==null&&result.Reply!=null&&currentResponse?.id==turn.traceId&&
      currentResponse!=null&&!currentResponse.historyExcluded&&Settings.saveLocalConversation&&Settings.connection.includeMemory)
   {
    currentResponse.runtimeShared=true;
    currentResponse.runtimeAck=result.runtimeAck;
   }
   if(!turn.Test&&currentResponse?.id==turn.traceId&&currentResponse!=null)
    currentResponse.modelReturnedUtc=DateTime.UtcNow.ToString("o");
   if(turn.Test){
    if(result.Error!=null&&Settings.firstMeet is {step:2,complete:false}&&Settings.firstMeet.firstDay!=null&&Settings.connection==config){
     Settings.connection.enabled=false;memory.Save();SavePreviewSwitches();
    }
    managerNotice=modelStatusLive.detail;return;
   }
   if(agentCheck&&turn.subject?.coachingVersion==1)
    Debug.Log($"P24 QA result v={result.coaching?.version} kind={result.coaching?.kind} exact={result.coaching?.line==result.Reply?.text} review={result.reviewScreen} draft={result.studyReport?.save} task={result.agentProposal}");
   if(result.Error!=null){CancelPreparedLine();StopProbe();AddChat("notice",result.Error+" 可以重试上条消息。","模型连接");return;}
   if(result.reviewScreen){
    CancelPreparedLine();
    if(currentResponse==null||turn.traceId!=currentResponse.id||currentResponse.personaId!=memory.CurrentPersonaId)return;
    // The classifier may nominate a consent card, never a capture. Check
    // the original user text again, independently of the model's return.
    if(turn.subject?.coachingVersion==1&&turn.subject.excerpt==null&&turn.inputCount==1&&!turn.AfterChoice&&
       conversation.LastOrDefault() is ChatLine input&&input.role=="user"&&input.response==currentResponse&&input.text==turn.Prompt&&
       TryScreenVision(turn.Prompt)){
     session.UseDisplayedReply(visionConsent==null?conversation.LastOrDefault()?.text:"等待本次看屏确认，尚未截图。");
    }else{
     const string reason="没有收到明确的看屏请求，未截取屏幕。";
     session.UseDisplayedReply(reason);AddChat("notice",reason,"本机 · 全屏视觉");
    }
    return;
   }
   if(!string.IsNullOrEmpty(result.agentFollowup)){
    CancelPreparedLine();
    HandleFollowup(turn,result);
    return;
   }
   if(string.IsNullOrEmpty(result.agentProposal)&&turn.traceId==currentResponse?.id&&currentResponse?.personaId==memory.CurrentPersonaId&&result.skill!=null)
    WidgetWindow(result.skill,result.skill.goal);
   if(!string.IsNullOrEmpty(result.agentProposal)){
    CancelPreparedLine();
    ProposeDelegate(turn,result);
    return;
   }
   var reply=result.Reply;
   if(turn.subject?.coachingVersion==1&&currentResponse!=null&&turn.traceId==currentResponse.id&&
      currentResponse.personaId==memory.CurrentPersonaId&&turn.inputCount==1&&!turn.AfterChoice&&turn.subject.excerpt==null){
    if(result.studyReport?.save==true){
     CancelPreparedLine();
     ProposeStudyFile(currentResponse,result.studyReport,turn.subject);return;
    }
    if(result.coaching!=null)AwaitCoachingDelivery(currentResponse,result.coaching,turn.subject,reply?.text);
   }
   // A new DSH note can enter the library only via TickResearch after the
   // approved ticket is verified. Normal turns may revise an existing one.
   if(result.research?.version==1&&turn.subject?.researchVersion==1&&currentResponse!=null&&turn.traceId==currentResponse.id&&
      currentResponse.personaId==memory.CurrentPersonaId&&result.research.owner==memory.CurrentPersonaId&&
      (result.research.executor!="dsh"||turn.subject.studies?.Any(s=>s!=null&&s.executor=="dsh"&&
       s.id==result.research.id&&!string.IsNullOrEmpty(s.taskId)&&s.taskId==result.research.taskId)==true)&&
      !string.IsNullOrEmpty(result.research.id)&&reply!=null){
    if(result.research.archive){
     var learned=result.research;
     // Do not expose unconfirmed counters or an undelivered sample in history.
     currentResponse.research=new ResearchReceipt{version=1,id=learned.id,owner=learned.owner,executor=learned.executor,
      taskId=learned.taskId,topic=learned.topic,state="awaiting_delivery",reason="没有完整送达，未计入学习记录"};
     AwaitStudyDelivery(currentResponse,learned,turn.subject,reply.text);
    }else currentResponse.research=result.research;
   }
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
   if(probe!=null&&probe.owner==currentResponse&&probe.reading?.kind!="selection"){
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
   if(plan!=null&&!wordsOnly&&!retrospective&&!reply.textOnly&&reply.delivery!="quiet"&&reply.company!="quiet"){
    plan.faceInhibited=reply.faceSource=="inhibit";
    if(reply.faceSource is "named" or "react"&&plan.expressions.Any(f=>f.id==reply.facePick&&f.state=="ready")){
     plan.coreFace=reply.facePick;plan.coreNamed=reply.faceSource=="named";
     if(plan.coreNamed&&reply.participation=="face"&&EmptyCue(reply.bodyRequest)&&EmptyCue(reply.intent)&&requestedAction==null){
      var exact=ReadyCoreFace(plan);
      currentResponse.presentationReason=exact==null?"face_blocked":"core_named_face";
      DeliverModelLine(text,config.model,null,exact,plan,null,false);
      return;
     }
    }
   }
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
   if(!string.IsNullOrEmpty(result.showSkill)&&!wordsOnly&&!retrospective&&plan!=null){
    var pick=turn.subject?.skills?.FirstOrDefault(x=>x.id==result.showSkill);
    var hint=plan.actions.Concat(plan.unavailableActions).FirstOrDefault(h=>h.id==pick?.id);
    if(hint==null||plan.still||plan.epoch!=bodyEpoch||plan.avatarRevision!=gestureAvatarRevision||
       Settings.focus||QuietCompany||mind.Quiet||ListeningNow||holdDialoguePose||
       hint.state is not ("ready" or "by_request")||
       CatalogState(hint.variant,pick.onRequest,memory.Avatar(Settings.avatarId))!="ready"){
      currentResponse.action=result.showSkill;SetGestureReceipt(currentResponse,"skipped","body_context_changed");
      PublishBodyResult("这会儿动作没能开始。","本机 · 动作回执");return;
    }
    if(!plan.actions.Contains(hint)){
      hint.requested=true;hint.state="ready";plan.actions.Add(hint);
    }
    currentResponse.pendingBody=BodyGoal("play_asset",hint.id,"none","core_selection");
    reply.bodyRequest="perform";reply.actionId=hint.id;reply.actionAnchor=null;reply.performance=null;
    if(HandleBodyRequest(reply,plan,turn.Prompt,config.model,text))return;
   }
   if(!string.IsNullOrEmpty(turn.runtimeSession)&&!turn.AfterChoice&&!containedOnlyAction&&spokenAction==null&&
      requestedAction==null&&operationSuggestion==null&&TrySentenceStage(reply,plan,turn.Prompt,text,config.model))return;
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
   if(plan?.faceInhibited==true)expression=null;
   else if(plan?.coreFace!=null&&!reply.textOnly)expression=ReadyCoreFace(plan);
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
   if(plan?.faceInhibited==true)expression=null;
   else if(plan?.coreFace!=null&&!reply.textOnly&&visual==null)expression=ReadyCoreFace(plan);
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
