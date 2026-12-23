using System;
using System.Linq;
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
   public AgentReceipt pending;
   public int epoch;
   public float until;
   public bool pulled;
   public ExtensionActivity receipt;
   public ResponseRecord owner;
  }
  DelegateTicket delegateOffer,delegateTask;
  string delegateLease,delegateAutoPersona,delegateAutoAvatar,lastDelegateId,lastDelegateFingerprint;
  int delegateEpoch;
  bool delegateReady;
  float delegatePoll;
  bool DelegationAvailable=>delegateLease!=null&&Time.realtimeSinceStartup-delegatePoll<8&&AgentOnline(Harness)&&
     emotionCore?.Ready==true&&emotionCore.AgentDelegation;
  bool AutomaticDelegation=>DelegationAvailable&&delegateAutoPersona==memory.CurrentPersonaId&&delegateAutoAvatar==Settings.avatarId;
  bool DelegateOccupied=>delegateOffer!=null||delegateTask!=null||agentJobs.Any(j=>j.delegated!=null&&j.Pending);

  string ConfigureDelegation(ControlRequest request){
   if(!request.flag){
    delegateAutoPersona=delegateAutoAvatar=null;delegateEpoch++;
    return "已恢复逐次确认。";
   }
   if(!DelegationAvailable||request.id!=Harness||request.extra!=delegateLease||DelegateOccupied)
    throw new InvalidOperationException("连接已变化或有任务进行中，请稍后重新确认。");
   delegateEpoch++;
   delegateAutoPersona=memory.CurrentPersonaId;delegateAutoAvatar=Settings.avatarId;
   return "已为本次连接开启自动委派。含材料的整理仍需确认。";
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
     result.agentProposal is not ("summary" or "plan" or "draft" or "compare")){
    session.UseDisplayedReply("没有转交。");
    AddChat("notice","这次没发出去。DSH 连接或任务状态发生了变化。","DSH · 未发送");
    return;
   }
   var t=new DelegateTicket{session=id,epoch=delegateEpoch,owner=currentResponse,avatar=Settings.avatarId,basis=basis,
     persona=memory.CurrentPersonaId,prompt=turn.Prompt,category=result.agentProposal,until=Time.realtimeSinceStartup+90,
     excerpt=basis==null?null:result.agentPick};
   if(basis==null&&AutomaticDelegation&&result.agentAutoSafe&&t.category!="summary"){
    QueueDelegate(t,true);return;
   }
   // Render the exact outgoing string, never a model-supplied summary. The
   // manager shows this same preview in chat above the two choice buttons.
   string header="只发送本条原话给已连接的 DSH 会话";
   string preview=result.Reply.text+"\n"+header+"\n"+t.prompt;
   if(basis!=null){
    header="请 DSH 改第 "+basis.value.revision+" 版？附原要求"+(basis.edits.Length>0?"、修改记录":"")+"和全文。";
    preview=RevisionPreview(t,header);
   }
   ClearQuestion();
   pendingQuestion=new PetQuestion{id=Guid.NewGuid().ToString("N"),prompt=header,options=new[]{basis==null?"发给 DSH":"确认改稿","不发送"}};
   questionBody=preview;pagedReply=null;desktopExpanded=false;
   if(desktopEditing&&editorQuestionId==null)editorQuestionId=pendingQuestion.id;
   delegateOffer=t;
   currentResponse.status="awaiting_confirmation";
   session.UseDisplayedReply(result.Reply.text);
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
      Time.realtimeSinceStartup<t.until&&DelegationAvailable&&delegateReady&&!DelegateOccupied){
    QueueDelegate(t,false);return;
   }
   t.owner.status="cancelled";t.prompt=null;
   session.UseDisplayedReply("本轮没有向 DSH 发送任务。");
   TraceDelegate("declined");
   if(option=="write"){BeginChat(answer);return;}
   AddChat("notice",option=="first"?"连接已变化或请求已过期，这条没有发送。":"已取消，没有发送给 DSH。","DSH · 未发送",t.owner);
  }
  void QueueDelegate(DelegateTicket t,bool automatic){
   t.receipt=Activity(Harness,t.basis==null?"DSH · 文字任务":"DSH · 修改第 "+t.basis.value.revision+" 版","待接收","等待当前会话领取已授权内容。");
   t.until=Time.realtimeSinceStartup+12;
   t.owner.relatedOperationId=t.receipt.id;t.owner.goal="dsh_"+t.category;t.owner.status="queued";
   delegateTask=t;
   string line=t.basis!=null?"已确认，等 DSH 接收第 "+t.basis.value.revision+" 版和修改意见。":
    automatic?"这条文字任务已排队，等 DSH 接收。":"已确认，正在等 DSH 接收。";
   session.UseDisplayedReply(line);
   AddChat("notice",line,automatic?"DSH · 自动委派":"DSH · 本次委派",t.owner);
   // Our own progress line must not block its receipt for the ordinary
   // eight-second reading time. Other conversations retain their full time.
   if(desktopReply==line)desktopReplyUntil=Time.unscaledTime+1.45f;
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
    delegateRevisions=revisionCapable;
    delegateLease??=Guid.NewGuid().ToString("N");delegatePoll=now;delegateReady=(bool)p["ready"];
    var task=delegateTask;
    if(!delegateReady||task==null||task.pulled||now>=task.until||!SameDelegate(task)||!ValidBasis(task))return new JObject{["idle"]=true};
    // Claim before replying. A lost pipe response must never trigger a replay.
    task.pulled=true;task.until=now+123;task.owner.status="running";delegateReady=false;
    string prompt=task.prompt;
    task.pending=PendingReceipt(task);task.prompt=null;
    TrackClaim(task);
    Complete(task.receipt,"处理中","当前 DSH 会话已领取，尚未收到结果。");
    TraceDelegate("pulled "+task.category+" base="+(task.basis?.value.revision??0)+" edits="+(task.basis?.edits.Length??0));
    var ticket=JObject.FromObject(new{taskId=task.receipt.id,prompt,timeoutMs=120000});
    if(task.basis!=null)ticket["revision"]=RevisionData(task);
    return ticket;
   }
   string key=AgentKey(p,"taskId"),status=RpcText(p,"status",16,true);
   if(status is not ("completed" or "failed" or "cancelled" or "busy" or "approval"))
    throw new RpcFault(-32602,"Invalid task result");
   string text=null;
   if(status=="completed"){
    text=p["text"]?.Type==JTokenType.String?(string)p["text"]:null;
    if(string.IsNullOrWhiteSpace(text)||text.Length>1000||text.Any(c=>char.IsControl(c)&&c!='\n'&&c!='\r'&&c!='\t'))
     throw new RpcFault(-32602,"Invalid reply");
   }else if(p["text"]!=null)throw new RpcFault(-32602,"Unexpected reply");
   if(p["truncated"]!=null&&(status!="completed"||p["truncated"].Type!=JTokenType.Boolean))
    throw new RpcFault(-32602,"Invalid completion flag");
   bool truncated=p["truncated"]!=null&&(bool)p["truncated"];
   var fingerprint=DelegateDigest(status+"\n"+truncated+"\n"+text);
   if(key==lastDelegateId&&fingerprint==lastDelegateFingerprint)return new JObject{["accepted"]=true};
   var t=delegateTask;
   if(!SameDelegate(t)||!t.pulled||now>=t.until||key!=t.receipt.id)throw new RpcFault(-32004,"Unknown or closed task");
   lastDelegateId=key;lastDelegateFingerprint=fingerprint;
   CloseDelegate(t,status,text,truncated);
   return new JObject{["accepted"]=true};
  }
  static string DelegateDigest(string input){
   using var sha=System.Security.Cryptography.SHA256.Create();
   return Convert.ToBase64String(sha.ComputeHash(System.Text.Encoding.UTF8.GetBytes(input)));
  }
  void CloseDelegate(DelegateTicket t,string status,string text=null,bool truncated=false){
   delegateTask=null;t.prompt=null;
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
  void EndDelegateLease(bool reportLoss){
   ForgetReceipts();
   delegateRevisions=false;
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
   float now=Time.realtimeSinceStartup;
   if(delegateLease!=null&&(!AgentOnline(Harness)||now-delegatePoll>=8||!ReceiptScopeMatches||delegateAutoPersona!=null&&
     (delegateAutoPersona!=memory.CurrentPersonaId||delegateAutoAvatar!=Settings.avatarId))){
    EndDelegateLease(true);return;
   }
   if(delegateOffer!=null&&(now>=delegateOffer.until||!SameDelegate(delegateOffer)||delegateOffer.owner!=currentResponse))ClearQuestion();
   var t=delegateTask;
   if(t==null)return;
   if(!SameDelegate(t)){EndDelegateLease(false);return;}
   if(now>=t.until)CloseDelegate(t,t.pulled?"unknown":"cancelled");
  }
  void TraceDelegate(string message){
   if(agentCheck)Debug.Log("DSH TASK "+message+" t="+Time.realtimeSinceStartup.ToString("F3"));
  }
 }
}
