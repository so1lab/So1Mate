using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace Mori {
 public sealed partial class So1MateApp {
  // All policy and semantic decisions belong to Core. This object is the host's
  // one-shot capability, bound to a particular user turn, avatar and connection.
  const string Harness="so1lab.dsh";
  sealed class DelegateTicket {
   public string session,avatar,persona,prompt,category,excerpt,ledgerId;
   public ReceiptVersion basis;
   public SkillRecipe skill;
   public int attempt;
   public float retryAfter;
   public BehaviorPlan behavior;
   public ResearchGrant research;
   public AgentReceipt pending;
   public int epoch;
   public float until;
   public bool pulled;
   public string waitingBubble;
   public ExtensionActivity receipt;
   public ResponseRecord owner;
  }
  DelegateTicket delegateOffer,delegateTask;
  string delegateLease,delegateAutoPersona,delegateAutoAvatar,lastDelegateId,lastDelegateFingerprint;
  int delegateEpoch;
  bool devLink,researchLink;
  bool delegateReady;
  float delegatePoll;
  bool DelegationAvailable=>delegateLease!=null&&Time.realtimeSinceStartup-delegatePoll<8&&AgentOnline(Harness)&&
     emotionCore?.Ready==true&&emotionCore.AgentDelegation;
  bool AutomaticDelegation=>DelegationAvailable&&delegateAutoPersona==memory.CurrentPersonaId&&delegateAutoAvatar==Settings.avatarId;
  bool DelegateOccupied=>devBusy||draftReview!=null||researchReview!=null||delegateOffer!=null||delegateTask!=null||agentJobs.Any(j=>j.delegated!=null&&j.Pending);

  string ConfigureDelegation(ControlRequest request){
   if(!request.flag){
    delegateAutoPersona=delegateAutoAvatar=null;delegateEpoch++;
    return "已恢复逐次确认。";
   }
   if(!DelegationAvailable||request.id!=Harness||request.extra!=delegateLease||DelegateOccupied)
    throw new InvalidOperationException("连接已变化或有任务进行中，请稍后重新确认。");
   delegateEpoch++;
   delegateAutoPersona=memory.CurrentPersonaId;delegateAutoAvatar=Settings.avatarId;
   return "已为本次连接开启自动委派。含材料的整理和联网调研仍需逐次确认。";
  }

  void OfferDelegation(ConversationTurn turn){
   if((!DelegationAvailable&&!RememberTasks)||!LedgerReady||agentQuestion!=null||personaTrial?.pending==true||
      turn.Prompt.Length>480||turn.Prompt.Any(c=>char.IsControl(c)&&c!='\n'&&c!='\r'&&c!='\t')||
      conversation.Count==0||conversation[^1].role!="user"||conversation[^1].response!=currentResponse||
      conversation[^1].text!=turn.Prompt||currentResponse?.personaId!=memory.CurrentPersonaId)return;
   turn.delegateEpoch=delegateEpoch;
   if(DelegationAvailable&&delegateReady&&!DelegateOccupied)turn.delegateSession=agentSessions[Harness];
   SnapshotReceipts(turn);
  }
  bool SameDelegate(DelegateTicket t)=>t!=null&&t.persona==memory.CurrentPersonaId&&t.avatar==Settings.avatarId&&
    agentSessions.TryGetValue(Harness,out string sessionKey)&&t.session==sessionKey;
  void ProposeDelegate(ConversationTurn turn,ConversationResult result,ReceiptVersion basis=null){
   if(currentResponse==null||turn.traceId!=currentResponse.id)return;
   if(turn.delegateSession==null||turn.delegateEpoch!=delegateEpoch||!DelegationAvailable||!delegateReady||DelegateOccupied||
     !agentSessions.TryGetValue(Harness,out string id)||id!=turn.delegateSession||turn.Prompt.Length>480||
     result.agentProposal is not ("summary" or "plan" or "draft" or "compare" or "behavior" or "skill" or "research")){
    session.UseDisplayedReply("没有转交。");
    AddChat("notice","这次没发出去。DSH 连接或任务状态发生了变化。","DSH · 未发送");
    return;
   }
   bool coding=result.agentProposal=="skill";
   if(coding&&(!devLink||turn.subject?.developmentVersion!=2||result.skill?.version!=1||basis!=null||
      string.IsNullOrWhiteSpace(result.studyBrief)||result.studyBrief.Length>1800)){
    AddChat("notice","开发通道未就绪，请更新并重新连接 dsh-so1mate。","DSH");return;
   }
   bool making=result.agentProposal=="behavior";
   if(making&&(result.behavior?.version!=1||turn.subject?.behaviorVersion!=1||basis!=null||
      string.IsNullOrWhiteSpace(result.studyBrief)||result.studyBrief.Length>400||result.studyBrief.Any(char.IsControl)))return;
   bool survey=result.agentProposal=="research";
   if(survey&&(!researchLink||turn.subject?.researchDelegateVersion!=1||!ResearchEnabled||basis!=null||
      string.IsNullOrWhiteSpace(result.studyBrief)||result.studyBrief.Length>160||result.studyBrief.Any(char.IsControl))){
    session.UseDisplayedReply("本次调研没有发给 DSH。");
    AddChat("notice","没有发送调研。请检查联网权限、检索词和 dsh-so1mate 的版本及连接。","DSH · 未发送");
    return;
   }
   bool study=!survey&&!making&&!coding&&!string.IsNullOrEmpty(result.studyBrief);
   if(study&&(basis!=null||result.agentProposal!="plan"||result.studyBrief.Length>400||
       result.studyBrief.Any(char.IsControl)||turn.subject?.version!=1))return;
   var t=new DelegateTicket{session=id,epoch=delegateEpoch,owner=currentResponse,avatar=Settings.avatarId,basis=basis,
     persona=memory.CurrentPersonaId,behavior=making?result.behavior:null,skill=coding?result.skill:null,attempt=1,prompt=coding||study||making?result.studyBrief:turn.Prompt,category=result.agentProposal,until=Time.realtimeSinceStartup+90,
     excerpt=basis==null?null:result.agentPick};
   if(survey)t.research=new ResearchGrant{prompt=t.prompt,query=result.studyBrief,requested=result.research,
      context=turn.Context,subject=turn.subject,archive=result.research?.archive==true&&turn.subject.learn&&turn.subject.store&&LessonsOn};
   if(survey&&result.research?.brief!=null&&!ValidLocalBrief(result.research.brief,t.persona)){
    AddChat("notice","本轮学习指导与角色不符，未发送调研。","DSH · 未发送");return;
   }
   if(!survey&&!coding&&!making&&!study&&basis==null&&AutomaticDelegation&&result.agentAutoSafe&&t.category!="summary"){
    QueueDelegate(t,true);return;
   }
   // Render the exact outgoing string, never a model-supplied summary. The
   // manager shows this same preview in chat above the two choice buttons.
   string header=study?"仅发送下方学习任务给 DSH · 纯文字，不联网"+(RememberTasks?"，核验后存本机任务记录":""):"只发送本条原话给已连接的 DSH 会话";
   string preview=coding?result.Reply.text+"\n仅发这份规格及本任务生成的源码和报错，最多三轮。验收后再确认启用。":making?"发给 DSH 的文案需求 · 安装前再确认\n"+t.prompt:result.Reply.text+"\n"+header+"\n"+t.prompt;
   if(survey){
    header="授权 DSH 只读检索公开网页？"+(t.research.archive?"核验后存到当前角色知识库。":"本次不写入知识库。");
    preview=header+"\n公开检索词 · "+t.research.query+"\n发送给 DSH 的原话 · "+t.prompt;
    var local=t.research.requested?.brief;
    if(local!=null&&!string.IsNullOrWhiteSpace(local.deliverable))preview+="\n本地整理 · "+local.deliverable;
   }
   if(basis!=null){
    header="请 DSH 改第 "+basis.value.revision+" 版？附原要求"+(basis.edits.Length>0?"、修改记录":"")+"和全文。";
    preview=RevisionPreview(t,header);
   }
   ClearQuestion();
   pendingQuestion=new PetQuestion{id=Guid.NewGuid().ToString("N"),prompt=header,options=new[]{survey?"仅本次调研":basis==null?"发给 DSH":"确认改稿","不发送"}};
   questionBody=preview;pagedReply=null;desktopExpanded=false;
   if(desktopEditing&&editorQuestionId==null)editorQuestionId=pendingQuestion.id;
   delegateOffer=t;
   currentResponse.status="awaiting_confirmation";
   session.UseDisplayedReply(survey?"等待你确认本次公开调研，尚未发送。":result.Reply.text);
   AddChat("notice",preview,basis==null?"DSH · 等你确认":"DSH · 核对修改内容");
   TraceDelegate("confirm "+t.category+" base="+(basis?.value.revision??0));
  }
  void DismissDelegation(){
   if(delegateOffer==null)return;
   delegateOffer.owner.status="cancelled";
   delegateOffer.prompt=null;delegateOffer=null;
   if(desktopReply==questionBody){desktopReplyUntil=0;desktopReply=null;}
   if(editorQuestionId==pendingQuestion?.id)editorQuestionId=null;
  }
  void AnswerDelegation(string option,string answer){
   var t=delegateOffer;delegateOffer=null;
   ClearQuestion();editorQuestionId=null;desktopReplyUntil=0;
   if(option=="first"&&SameDelegate(t)&&t.owner==currentResponse&&t.epoch==delegateEpoch&&ValidBasis(t)&&
      Time.realtimeSinceStartup<t.until&&DelegationAvailable&&delegateReady&&!DelegateOccupied&&ResearchAuthorized(t)){
    QueueDelegate(t,false);return;
   }
   t.owner.status="cancelled";t.prompt=null;
   session.UseDisplayedReply("本轮没有向 DSH 发送任务。");
   TraceDelegate("declined");
   if(option=="write"){BeginChat(answer);return;}
   AddChat("notice",option=="first"?"连接已变化或请求已过期，这条没有发送。":"已取消，没有发送给 DSH。","DSH · 未发送",t.owner);
  }
  void QueueDelegate(DelegateTicket t,bool automatic){
   t.receipt=Activity(Harness,t.research!=null?"DSH · 公开调研":t.skill!=null?"DSH · 开发 "+t.skill.name+" 第 "+t.attempt+" 轮":t.behavior!=null?"DSH · 制作扩展":t.basis==null?"DSH · 文字任务":"DSH · 修改第 "+t.basis.value.revision+" 版","待接收","等待当前会话领取已授权内容。");
   t.until=Time.realtimeSinceStartup+12;
   t.owner.relatedOperationId=t.receipt.id;t.owner.goal="dsh_"+t.category;t.owner.status="queued";
   if(t.research!=null)t.owner.studyPhase="queued";
   delegateTask=t;
   if(t.skill!=null)DevProgress(t,"等待 DSH 编写第 "+t.attempt+" 版");
   string line=t.basis!=null?"已确认，等 DSH 接收第 "+t.basis.value.revision+" 版和修改意见。":
    t.research!=null?"已确认，正在等 DSH 领取调研。":automatic?"这条文字任务已排队，等 DSH 接收。":"已确认，正在等 DSH 接收。";
   session.UseDisplayedReply(line);
   AddChat("notice",line,automatic?"DSH · 自动委派":"DSH · 本次委派",t.owner);
   // Our own progress line must not block its receipt for the ordinary
   // eight-second reading time. Other conversations retain their full time.
   if(desktopReply==line){
    t.waitingBubble=line;
    // A progress placeholder cannot own the bubble while the pointer rests on it.
    desktopReplyAutoDismiss=true;
    desktopReplyUntil=Time.unscaledTime+1.45f;
   }
   TraceDelegate("queued "+t.category+" auto="+automatic);
  }

  JToken DelegateRpc(string method,JObject p,ExtensionCatalog.Entry entry){
   Need(entry,"agent.delegate");
   if(entry.Id!=Harness||entry.manifest.kind!="bridge"||!entry.automatic)throw new RpcFault(-32003,"Delegation disabled");
   string sid=AgentKey(p,"sessionId");
   if(!agentSessions.TryGetValue(Harness,out string active)||sid!=active||!AgentOnline(Harness))
    throw new RpcFault(-32004,"Session no longer linked");
   float now=Time.realtimeSinceStartup;
   if(method=="agent.task.pull"){
    if(emotionCore?.Ready!=true||!emotionCore.AgentDelegation)throw new RpcFault(-32009,"Delegation Core unavailable");
    if(p["ready"]?.Type!=JTokenType.Boolean)throw new RpcFault(-32602,"Expected ready");
    if(delegateLease!=null&&now-delegatePoll>=8)EndDelegateLease(true);
    bool revisionCapable=p["revisionVersion"]?.Type==JTokenType.Integer&&p["revisionVersion"].ToString()=="1";
    if(delegateLease!=null&&revisionCapable!=delegateRevisions)EndDelegateLease(true);
    bool canCode=p["developmentVersion"]?.Type==JTokenType.Integer&&p["developmentVersion"].ToString()=="1";
    if(delegateLease!=null&&canCode!=devLink)EndDelegateLease(true);
    bool canResearch=p["researchVersion"]?.Type==JTokenType.Integer&&p["researchVersion"].ToString()=="1";
    if(delegateLease!=null&&canResearch!=researchLink)EndDelegateLease(true);
    researchLink=canResearch;devLink=canCode;
    delegateRevisions=revisionCapable;
    delegateLease??=Guid.NewGuid().ToString("N");delegatePoll=now;delegateReady=(bool)p["ready"];
    var task=delegateTask;
    if(!delegateReady||task==null||task.pulled||now<task.retryAfter||now>=task.until||!SameDelegate(task)||!ValidBasis(task)||!ResearchAuthorized(task))return new JObject{["idle"]=true};
    if(task.attempt>1&&task.research!=null&&task.owner!=currentResponse)return new JObject{["idle"]=true};
    // Claim before replying. A lost pipe response must never trigger a replay.
    task.pulled=true;task.until=now+123;task.owner.status="running";delegateReady=false;
    if(task.waitingBubble!=null&&ReferenceEquals(desktopReply,task.waitingBubble)&&Time.unscaledTime<desktopReplyUntil)
     SetDesktopReply("DSH 已领取，等它回信。","对话状态",1.1f,true);
    task.waitingBubble=null;
    string prompt=task.prompt;
    if(task.research!=null)task.owner.studyPhase="claimed";
    if(task.behavior==null&&task.skill==null&&task.research==null){task.pending=PendingReceipt(task);TrackClaim(task);}
    task.prompt=null;
    Complete(task.receipt,"处理中","当前 DSH 会话已领取，尚未收到结果。");
    TraceDelegate("pulled "+task.category+" base="+(task.basis?.value.revision??0)+" edits="+(task.basis?.edits.Length??0));
    var ticket=JObject.FromObject(new{taskId=task.receipt.id,prompt,timeoutMs=120000});
    if(task.research!=null)ticket["research"]=new JObject{["version"]=1,["query"]=task.research.query};
    if(task.skill!=null)ticket["development"]=new JObject{["version"]=1,["attempt"]=task.attempt,["id"]=task.skill.id};
    if(task.basis!=null)ticket["revision"]=RevisionData(task);
    return ticket;
   }
   string key=AgentKey(p,"taskId"),status=RpcText(p,"status",16,true);
   if(status is not ("completed" or "failed" or "cancelled" or "busy" or "approval"))
    throw new RpcFault(-32602,"Invalid task result");
   string text=null;
   if(status=="completed"){
    text=p["text"]?.Type==JTokenType.String?(string)p["text"]:null;
    int limit=delegateTask?.skill!=null||key==lastDelegateId?3500:delegateTask?.research!=null?2800:1000;
    if(string.IsNullOrWhiteSpace(text)||text.Length>limit||text.Any(c=>char.IsControl(c)&&c!='\n'&&c!='\r'&&c!='\t'))
     throw new RpcFault(-32602,"Invalid reply");
   }else if(p["text"]!=null)throw new RpcFault(-32602,"Unexpected reply");
   if(p["truncated"]!=null&&(status!="completed"||p["truncated"].Type!=JTokenType.Boolean))
    throw new RpcFault(-32602,"Invalid completion flag");
   bool truncated=p["truncated"]!=null&&(bool)p["truncated"];
   string reason=p["reason"]==null?null:RpcText(p,"reason",32,true);
   if(reason!=null&&(status is not ("busy" or "failed")||reason.Any(c=>(c<'a'||c>'z')&&c!='_')))
    throw new RpcFault(-32602,"Invalid failure code");
   var fingerprint=DelegateDigest(status+"\n"+truncated+"\n"+text+"\n"+reason);
   if(key==lastDelegateId&&fingerprint==lastDelegateFingerprint)return new JObject{["accepted"]=true};
   var t=delegateTask;
   if(!SameDelegate(t)||!t.pulled||now>=t.until||key!=t.receipt.id)throw new RpcFault(-32004,"Unknown or closed task");
   lastDelegateId=key;lastDelegateFingerprint=fingerprint;
   CloseDelegate(t,status,text,truncated,reason);
   return new JObject{["accepted"]=true};
  }
  static string DelegateDigest(string input){
   using var sha=System.Security.Cryptography.SHA256.Create();
   return Convert.ToBase64String(sha.ComputeHash(System.Text.Encoding.UTF8.GetBytes(input)));
  }
  void CloseDelegate(DelegateTicket t,string status,string text=null,bool truncated=false,string reason=null){
   delegateTask=null;t.prompt=null;
   if(t.research!=null){ReceiveResearch(t,status,text,truncated,reason);return;}
   if(t.skill!=null){ReceiveCode(t,status,text,truncated);return;}
   if(t.behavior!=null){ReceiveBehavior(t,status,text,truncated);return;}
   string outcome=status switch{"completed"=>"delegate_result","approval"=>"delegate_approval",
    "cancelled"=>"delegate_cancelled","unknown"=>"delegate_unknown",_=>"delegate_failed"};
   t.owner.status=status=="completed"?"received":status;
   Complete(t.receipt,"待告知",status=="completed"?"已收到本轮文字结果。":"没有可确认的文字结果。");
   if(agentJobs.Count>=128){
    var old=agentJobs.FindIndex(j=>!j.Pending);
    if(old>=0)agentJobs.RemoveAt(old);
   }
   var notice=new AgentNoticeJob{receipt=t.receipt,delegated=t.owner,delegateCategory=t.category,avatar=t.avatar,persona=t.persona,
    revisionTicket=status=="completed"&&!truncated?t:null,truncated=truncated,
    kind=outcome,task=t.receipt.id,session=t.session,prompt=text,revision=1,expires=Time.realtimeSinceStartup+300};
   agentJobs.Add(notice);
   if(status!="completed"||truncated)TrackOutcome(t,truncated?"truncated":status);
   else BeginAgentReview(notice);
   TraceDelegate("received "+status);
  }
  void RecordDelegateReply(AgentNoticeJob job,string line){
   // A DSH reply is an external receipt, never user intent, a tool instruction,
   // a new assistant turn, an automatically extracted memory, or an approval.
   AddChat("notice",line,"DSH · 任务回执",job.delegated,true);
   // Keep status, never replay untrusted DSH output in future model prompts.
   if(currentResponse==job.delegated&&!session.WaitingForReply)
    session.UseDisplayedReply(job.kind=="delegate_result"?"本次委派已收到 DSH 文字回信，显示在聊天记录里。没有执行电脑操作。":
     "本次委派没有收到可交付的文字结果。");
   TraceDelegate("delivered "+job.kind);
  }
  // Frozen local context is for Core alone. The bridge sees only prompt + query.
  sealed class ResearchGrant {
   public string prompt,query,context;
   public bool archive;
   public SubjectFrame subject;
   public ResearchReceipt requested;
  }
  sealed class ResearchCheck {
   public DelegateTicket ticket;
   public CancellationTokenSource stop;
   public Task<ModelWireResult> waiting;
   public Task<StudyRecovery> failure;
   public StudyFailure observation;
  }
  ResearchCheck researchReview;
  bool ResearchEnabled=>!SelfManagedChat&&Settings.connection is {enabled:true,disableWeb:false,provider:"deepseek"}&&ChatBackendAvailable;
  bool ResearchAuthorized(DelegateTicket t)=>t.research==null||
    researchLink&&ResearchEnabled&&t.epoch==delegateEpoch&&(!t.research.archive||LessonsOn);
  void ResearchOutcome(DelegateTicket t,string line,ResearchReceipt verified=null,bool show=true){
   bool ok=verified!=null;
   t.owner.status=ok?"completed":"failed";
   t.owner.studyPhase=ok?(verified.saved?"archived":"verified"):"failed";
   if(!ok&&string.IsNullOrEmpty(t.owner.studyFailure))t.owner.studyFailure="unverified";
   if(!ok&&show&&SameDelegate(t)&&ResearchAuthorized(t)&&t.research.archive&&t.owner.studyFailure!="cancelled"&&
      t.research.requested?.owner==t.persona&&!t.owner.historyExcluded){
    var pending=JObject.FromObject(t.research.requested).ToObject<ResearchReceipt>();
    pending.state="interrupted";pending.saved=false;pending.taskId=t.receipt.id;pending.reason=t.owner.studyFailure;
    pending.utc=DateTime.UtcNow.ToString("o");t.owner.unfinishedStudy=pending;
   }
   string state=ok?(verified.saved?"核验并入库":"已核验"):t.owner.studyFailure=="cancelled"?"已取消":"调研未完成";
   Complete(t.receipt,state,ok?("核验来源 "+verified.sources.Length+" 条。"+(verified.saved?"已保存到当前角色知识库。":"未写入知识库。")):line);
   TraceDelegate("research task="+t.receipt.id+" state="+state+" saved="+(verified?.saved==true));
   if(!show||!SameDelegate(t))return;
   bool current=t.owner==currentResponse&&!session.WaitingForReply;
   if(current)session.UseDisplayedReply(line);
   bool quiet=!current||Settings.focus||mind.Quiet||QuietCompany||pendingQuestion!=null||agentQuestion!=null;
   // The only assistant text is the verified Core reply. No raw report,
   // including truncated or rejected replies, goes into the model history.
   AddChat(ok?"assistant":"notice",line,"DSH · "+state,t.owner,quiet);
   if(ok&&t.research.archive&&!verified.saved)
    AddChat("notice",verified.reason??"未写入知识库。","DSH · 未保存",t.owner,true);
  }
  void ReceiveResearch(DelegateTicket t,string status,string text,bool truncated,string reason=null){
   TraceDelegate("research received="+status+" task="+t.receipt.id+" truncated="+truncated+" reason="+reason);
   t.owner.studyPhase="received";
   if(status!="completed"||truncated||!SameDelegate(t)||!ResearchAuthorized(t)){
    if(!SameDelegate(t)||!ResearchAuthorized(t)||!DelegationAvailable){
     ResearchOutcome(t,"会话或授权已经变化，未写入知识库。");return;
    }
    var failure=new StudyFailure{version=1,attempt=t.attempt,pulled=t.pulled,status=status,reason=reason,truncated=truncated};
    var cancel=new CancellationTokenSource();
    try{
     string path=WorkerCall.CorePath,body=JsonConvert.SerializeObject(failure);
     var ct=cancel.Token;
     researchReview=new ResearchCheck{ticket=t,stop=cancel,observation=failure,
       failure=Task.Run(()=>JsonConvert.DeserializeObject<StudyRecovery>(WorkerCall.Run(path,"--study-failure-v1",body,4500,ct)))};
    }catch{cancel.Dispose();ResearchOutcome(t,"调研没有完成，未能获取原因。");}
    return;
   }
   var grant=t.research;
   var stop=new CancellationTokenSource();
   try{
    string payload=JsonConvert.SerializeObject(new{version=1,taskId=t.receipt.id,profile=Settings.connection,
      persona=t.persona,directory=profileDirectory,grant.prompt,grant.context,grant.subject,grant.query,
      research=grant.requested,raw=text});
    string exe=WorkerCall.CorePath;
    var token=stop.Token;
    var check=Task.Run(()=>JsonConvert.DeserializeObject<ModelWireResult>(
      WorkerCall.Run(exe,"--research-review-v1",payload,65000,token)));
    researchReview=new ResearchCheck{ticket=t,stop=stop,waiting=check};
    t.owner.studyPhase="verifying";
    Complete(t.receipt,"核验中","已收到 DSH 的回信，正在核对公开来源。");
   }catch{
    stop.Dispose();ResearchOutcome(t,"无法启动调研核验，没有写入知识库。");
   }
  }
  void AbortResearch(bool show){
   var w=researchReview;if(w==null)return;
   researchReview=null;
   try{w.stop.Cancel();}finally{w.stop.Dispose();}
   ResearchOutcome(w.ticket,"连接、角色或授权已变化，本次调研核验已停止。",show:show);
  }
  void TickResearch(){
   var w=researchReview;if(w==null)return;
   var t=w.ticket;
   if(!SameDelegate(t)||!ResearchAuthorized(t)||!DelegationAvailable){AbortResearch(true);return;}
   if(w.failure!=null){
    if(!w.failure.IsCompleted)return;
    researchReview=null;w.stop.Dispose();
    StudyRecovery outcome=null;
    try{outcome=w.failure.GetAwaiter().GetResult();}catch(Exception){/* no blind retries */}
    if(outcome?.version!=1||outcome.message is not {Length:>0 and <=140}||outcome.message.Any(char.IsControl)){
     ResearchOutcome(t,"调研没有完成，未能确认失败原因。没有写入知识库。");return;
    }
    // Only the same grant may be reused, and only when the plugin attests it
    // did not submit the request. Never replay after a tool call or timeout.
    if(outcome.retry&&w.observation is {status:"busy",reason:"agent_busy",truncated:false}&&
       t.owner==currentResponse&&t.attempt==1&&t.pulled&&t.epoch==delegateEpoch&&
       !DelegateOccupied&&pendingQuestion==null&&!session.WaitingForReply&&
       Time.realtimeSinceStartup+108<t.until){
     Complete(t.receipt,"等待重试",outcome.message);
     t.attempt++;t.pulled=false;t.prompt=t.research.prompt;t.retryAfter=Time.realtimeSinceStartup+1.5f;
     t.receipt=Activity(Harness,"DSH · 公开调研重试","待接收",outcome.message);
     t.until=Time.realtimeSinceStartup+12;t.owner.relatedOperationId=t.receipt.id;
     t.owner.studyPhase="retry_queued";t.owner.status="queued";delegateTask=t;
     AddChat("notice",outcome.message,"DSH · 等待重试",t.owner,true);return;
    }
    t.owner.studyFailure=outcome.code;
    var explanation=outcome.retry?"这次请求未进入会话，已停止等待。":outcome.message;
    ResearchOutcome(t,explanation+"没有写入知识库。");return;
   }
   if(!w.waiting.IsCompleted)return;
   researchReview=null;w.stop.Dispose();
   ModelWireResult result;
   try{result=w.waiting.GetAwaiter().GetResult();}
   catch{ResearchOutcome(t,"调研核验未完成，没有写入知识库。");return;}
   var r=result?.research;
   if(result?.version==1&&result.error is {Length:>0 and <=108}&&!result.error.Any(char.IsControl)){
    ResearchOutcome(t,result.error+" 没有写入知识库。");return;
   }
   if(result?.version!=1||!string.IsNullOrEmpty(result.error)||r?.version!=1||r.executor!="dsh"||
      r.taskId!=t.receipt.id||r.owner!=t.persona||string.IsNullOrWhiteSpace(r.id)||r.state!="done"||
      r.sources==null||r.sources.Length==0||string.IsNullOrWhiteSpace(r.topic)||string.IsNullOrWhiteSpace(r.note)||
      string.IsNullOrWhiteSpace(result.reply?.text)){
    ResearchOutcome(t,"这次 DSH 调研没有通过来源核验，没有写入知识库。");return;
   }
   r.saved=false;
   r.archive&=t.research.archive;
   // The verified research belongs in the library even if the user switches
   // away before the example is shown. Keep its first trial pending separately.
   ResearchReceipt trial=null;
   if(r.routine?.events?.LastOrDefault()?.kind=="trial"){
    trial=JObject.FromObject(r).ToObject<ResearchReceipt>();
    r.routine.events=Array.Empty<LessonEvent>();r.routine.trials=0;
    r.lessonEvent="形成练习方法";
   }
   if(r.archive)ArchiveStudy(r,t.research.subject);
   t.owner.research=r;
   if(trial!=null&&r.saved&&currentResponse==t.owner){
    var basis=new SubjectFrame{version=1,learn=true,store=true,studies=new[]{r}};
    AwaitStudyDelivery(t.owner,trial,basis,result.reply.text,result.studyReport);
   }
   else if(trial==null&&r.saved)PublishStudyMaterial(r,result.studyReport);
   ResearchOutcome(t,result.reply.text,r);
  }
  void EndDelegateLease(bool reportLoss){
   ForgetReceipts();
   delegateRevisions=false;
   researchLink=false;AbortResearch(reportLoss);
   devLink=false;AbortDevelopment();AbortDraft();
   if(delegateLease==null&&delegateOffer==null&&delegateTask==null)return;
   delegateEpoch++;delegateReady=false;delegateLease=delegateAutoPersona=delegateAutoAvatar=null;
   lastDelegateFingerprint=lastDelegateId=null;
   if(delegateOffer!=null)ClearQuestion();
   var task=delegateTask;
   if(task==null)return;
   if(reportLoss&&SameDelegate(task))CloseDelegate(task,task.pulled?"unknown":"cancelled");
   else{
    delegateTask=null;task.prompt=null;task.owner.status="interrupted";
    Complete(task.receipt,"已中断",task.pulled?"已停止接收，原会话可能仍在执行。":"已取消，未转交。");
   }
  }
  void ForgetDelegateContext(){
   EndDelegateLease(false);
   foreach(var job in agentJobs.Where(j=>j.delegated!=null))
    FinishAgentNotice(job,"cancelled","已取消","对话已更换。");
  }
  void TickDelegation(){
   PollLedger();
   TickDevelopment();TickDraft();
   float now=Time.realtimeSinceStartup;
   if(delegateLease!=null&&(!AgentOnline(Harness)||now-delegatePoll>=8||!ReceiptScopeMatches||delegateAutoPersona!=null&&
     (delegateAutoPersona!=memory.CurrentPersonaId||delegateAutoAvatar!=Settings.avatarId))){
    EndDelegateLease(true);return;
   }
   TickResearch();
   if(delegateOffer!=null&&(now>=delegateOffer.until||!SameDelegate(delegateOffer)||delegateOffer.owner!=currentResponse||!ResearchAuthorized(delegateOffer)))ClearQuestion();
   var t=delegateTask;
   if(t==null)return;
   if(!SameDelegate(t)){EndDelegateLease(false);return;}
   if(t.research!=null&&t.attempt>1&&!t.pulled&&currentResponse!=t.owner){CloseDelegate(t,"cancelled");return;}
   if(!ResearchAuthorized(t)){CloseDelegate(t,t.pulled?"unknown":"cancelled");return;}
   if(now>=t.until)CloseDelegate(t,t.pulled?"unknown":"cancelled");
  }
  void TraceDelegate(string message){
   if(agentCheck)Debug.Log("DSH TASK "+message+" t="+Time.realtimeSinceStartup.ToString("F3"));
  }
 }
}
