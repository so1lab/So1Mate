using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace Mori {
 public sealed partial class So1MateApp {
  // Transport state only. Never forward external text through BeginChat or add it to memory.
  sealed class AgentNoticeJob {
   public ResponseRecord delegated;
   public string delegateCategory;
   public DelegateTicket revisionTicket;
   public System.Threading.Tasks.Task<AgentCheckResult> review;
   public string verdict,issue;
   public bool truncated;
   public ExtensionActivity receipt;
   public string session,task,kind,prompt,persona,avatar,state="queued";
   public int revision,answer=-1;
   public long order;
   public string[] options;
   public float expires,attempt,heartbeat,shownAt;
   public bool sending;
   public bool Pending=>state=="queued"||state=="asking";
   public bool Terminal=>kind is "ended" or "failed" or "cancelled" or "completed" or "report";
   public string Plugin=>receipt.pluginId;
  }
  readonly List<AgentNoticeJob> agentJobs=new();
  readonly Dictionary<string,float> agentLinks=new();
  readonly Dictionary<string,string> agentSessions=new();
  AgentNoticeJob agentQuestion;
  float nextAgentDispatch;
  bool AgentOnline(string id)=>agentLinks.TryGetValue(id,out float last)&&Time.realtimeSinceStartup-last<16;
  static string AgentKey(JObject p,string field){
   var key=RpcText(p,field,32,true);
   if(key.Length!=32||key.Any(c=>!Uri.IsHexDigit(c)))throw new RpcFault(-32602,"Invalid "+field);
   return key;
  }
  void FinishAgentNotice(AgentNoticeJob job,string state,string status,string detail){
   if(!job.Pending)return;
   if(state!="shown")TrackOutcome(job.revisionTicket,state=="expired"?"expired":"interrupted");
   job.state=state;job.options=null;job.prompt=null;job.revisionTicket=null;job.review=null;
   if(agentQuestion==job)agentQuestion=null;
   Complete(job.receipt,status,detail);
  }
  void ResetAgentNotices(string id){
   if(id==Harness)EndDelegateLease(false);
   agentLinks.Remove(id);agentSessions.Remove(id);
   foreach(var job in agentJobs.Where(j=>j.Plugin==id))FinishAgentNotice(job,"cancelled","已取消","连接设置已更改。");
   agentJobs.RemoveAll(j=>j.Plugin==id);
   if(extensionBubbleOwner==id){desktopReplyUntil=0;extensionBubbleOwner=null;}
  }
  static JToken AgentResult(AgentNoticeJob job)=>JObject.FromObject(new{
   id=job.receipt.id,state=job.state,answer=job.state=="answered"?job.answer:(int?)null
  });
  JToken AgentRpc(string method,JObject p,ExtensionCatalog.Entry entry){
   Need(entry,"agent.notify");
   if(entry.manifest.kind!="bridge"||!entry.automatic)throw new RpcFault(-32003,"Automatic notifications disabled");
   string plugin=entry.Id,sessionKey=AgentKey(p,"sessionId");
   float now=Time.realtimeSinceStartup;
   agentSessions.TryGetValue(plugin,out string linked);
   if(linked!=null&&linked!=sessionKey&&AgentOnline(plugin))
    throw new RpcFault(-32010,"Already linked to a different session");
   if(method=="agent.link"){
    if(p["disconnect"]?.Type==JTokenType.Boolean&&(bool)p["disconnect"]){
     foreach(var item in agentJobs.Where(j=>j.Plugin==plugin&&j.session==sessionKey))
      FinishAgentNotice(item,"cancelled","已取消","会话已解绑。");
     if(linked==sessionKey){if(plugin==Harness)EndDelegateLease(true);agentLinks.Remove(plugin);agentSessions.Remove(plugin);}
    }else{
     if(plugin==Harness&&(linked!=sessionKey||!AgentOnline(plugin)))EndDelegateLease(true);
     if(linked!=null&&linked!=sessionKey)
      foreach(var stale in agentJobs.Where(j=>j.Plugin==plugin&&j.session==linked))
       FinishAgentNotice(stale,"cancelled","已取消","旧会话已失联。");
     agentLinks[plugin]=now;agentSessions[plugin]=sessionKey;
    }
    return JObject.FromObject(new{version=1,online=AgentOnline(plugin)});
   }
   if(linked!=sessionKey)throw new RpcFault(-32004,"Session no longer linked");
   string task=AgentKey(p,"taskId");
   if(method!="agent.notice.submit"){
    string id=AgentKey(p,"operationId");
    var job=agentJobs.Find(j=>j.Plugin==plugin&&j.session==sessionKey&&j.task==task&&j.receipt.id==id);
    if(job==null)throw new RpcFault(-32004,"Notice unavailable");
    if(job.kind=="needs_choice")Need(entry,"agent.choice");
    if(method=="agent.notice.cancel")FinishAgentNotice(job,"cancelled","已取消","请求方已结束等待。");
    if(job.state=="answered"&&job.receipt.status=="已选择")Complete(job.receipt,"已回传","已将选择交给配对客户端，不授予任何权限。");
    job.heartbeat=now;agentLinks[plugin]=now;
    return AgentResult(job);
   }
   if(emotionCore?.Ready!=true||!emotionCore.AgentNotices)throw new RpcFault(-32009,"Agent notice Core unavailable");
   string eventKey=AgentKey(p,"eventId"),kind=RpcText(p,"status",16,true);
   if(kind is not ("started" or "ended" or "failed" or "cancelled" or "approval" or "needs_choice" or "completed" or "report"))
    throw new RpcFault(-32602,"Invalid status");
   if(p["order"]?.Type!=JTokenType.Integer||!long.TryParse(p["order"].ToString(),out long order)||order<=0)
    throw new RpcFault(-32602,"Invalid order");
   string prompt=null;string[] labels=null;
   if(kind=="needs_choice"){
    Need(entry,"agent.choice");
    prompt=RpcText(p,"question",96,true);
    if(p["options"] is not JArray arr||arr.Count<2||arr.Count>4||arr.Any(t=>t.Type!=JTokenType.String))
     throw new RpcFault(-32602,"Invalid options");
    labels=arr.ToObject<string[]>();
    if(labels.Any(t=>string.IsNullOrWhiteSpace(t)||t.Length>24||t.Any(char.IsControl))||
       labels.Distinct(StringComparer.OrdinalIgnoreCase).Count()!=labels.Length)throw new RpcFault(-32602,"Invalid labels");
   }else if(p["options"]!=null||p["question"]!=null)throw new RpcFault(-32602,"Unexpected options");
   if(kind=="report"){Need(entry,"agent.report");prompt=RpcText(p,"note",64,true);}
   var key=(plugin,"agent:"+eventKey);
   var signature=JsonConvert.SerializeObject(new{sessionKey,task,kind,prompt,labels});
   var duplicate=FindRepeatedExtensionKey(key,signature);
   if(duplicate!=null){
    EnsureExtensionHistorySaved();
    var cached=agentJobs.Find(j=>j.receipt.id==duplicate);
    return cached!=null?AgentResult(cached):JObject.FromObject(new{id=duplicate,state="interrupted"});
   }
   var previous=agentJobs.FindLast(j=>j.Plugin==plugin&&j.session==sessionKey&&j.task==task);
   if(previous!=null){
    if(previous.order>=order||previous.Terminal||kind=="started")throw new RpcFault(-32007,"Stale event");
    if(previous.kind=="needs_choice"&&previous.Pending&&kind is ("approval" or "needs_choice"))throw new RpcFault(-32008,"Question already pending");
   }
   if(agentJobs.Count(j=>j.Plugin==plugin&&j.Pending&&j!=previous)>=5)throw new RpcFault(-32008,"Too many pending tasks");
   if(agentJobs.Count>=128){
    int old=agentJobs.FindIndex(j=>!j.Pending);
    if(old<0)throw new RpcFault(-32008,"Queue full");
    agentJobs.RemoveAt(old);
   }
   if(previous!=null)FinishAgentNotice(previous,"superseded","已更新","已收到任务的后续状态。");
   var notice=new AgentNoticeJob{receipt=Activity(plugin,"DSH · "+kind,"等待中","等待桌伴安排提醒。"),
    session=sessionKey,task=task,revision=(previous?.revision??0)+1,kind=kind,order=order,
    prompt=prompt,options=labels,avatar=Settings.avatarId,persona=memory.CurrentPersonaId,
    heartbeat=now,expires=now+(labels!=null?120:kind=="approval"?16:180)};
   agentJobs.Add(notice);agentLinks[plugin]=now;agentSessions[plugin]=sessionKey;
   RememberExtensionKey(key,notice.receipt.id,signature);EnsureExtensionHistorySaved();
   return AgentResult(notice);
  }

  bool AgentQuiet=>mind.Quiet||Settings.focus||QuietCompany||DesktopObservationQuiet;
  bool AgentWindow=>!AgentQuiet&&DesktopChatVisible&&pendingQuestion==null&&!desktopEditing&&!desktopExpanded&&!DesktopWaiting&&
   !ListeningNow&&!WatchReportOffered&&!avatarLoading&&PresentationNow.AutomaticExtensionWindow&&PresentationNow.ExtensionBubble;
  void TickAgentNotices(){
   float now=Time.realtimeSinceStartup;
   if(agentJobs.Count==0||now<nextAgentDispatch)return;
   nextAgentDispatch=now+.12f;
   AgentNoticeJob next=null;
   foreach(var job in agentJobs){
    if(!job.Pending)continue;
    if(now>=job.expires||job.options!=null&&now-job.heartbeat>15||job.avatar!=Settings.avatarId||job.persona!=memory.CurrentPersonaId){
     FinishAgentNotice(job,"expired","已过期","请求已过期或角色发生变化。");continue;
    }
    if(job==agentQuestion||job.sending||now<job.attempt||!ReviewReady(job))continue;
    if(next==null||next.options==null&&job.options!=null)next=job;
   }
   if(next==null||agentQuestion!=null||emotionCore?.Ready!=true||!emotionCore.AgentNotices||!SaveExtensionHistory())return;
   var e=Observe("agent_notice",next.task);
   e.sequence=next.revision;e.state=next.kind;e.quiet=AgentQuiet;e.available=AgentWindow;
   e.text=next.prompt;e.selection=next.options==null?null:JsonConvert.SerializeObject(next.options);
   e.outcome=next.delegated!=null?next.delegateCategory:agentJobs.FindLast(j=>j.Plugin==next.Plugin&&j.session==next.session&&j.task==next.task&&
     j.revision<next.revision&&j.kind=="needs_choice")?.state;
   e.recentSuccess=agentJobs.Any(j=>j.Plugin==next.Plugin&&j.session==next.session&&(next.delegated!=null?j.kind=="delegate_result":j.Terminal)&&
     j.state=="shown"&&now-j.shownAt<45);
   if(next.delegated!=null)e.recentEffort=holdDialoguePose||agentJobs.Any(j=>j.session==next.session&&j.delegated!=null&&
     j.delegateCategory==next.delegateCategory&&j.state=="shown"&&now-j.shownAt<20);
   next.sending=true;next.attempt=now+.8f;
   emotionCore.Send(e,r=>{
    next.sending=false;
    if(!next.Pending||!Current(e)||Time.realtimeSinceStartup>=next.expires)return;
    if(r==null||r.kind!="agent_notice"||r.activityId!=e.context||r.sequence!=e.sequence)return;
    if(r.intent=="defer"){
     if(agentCheck&&next.receipt.status=="等待中"&&next.receipt.detail=="等待桌伴安排提醒。")
      Debug.Log("DSH QA deferred "+next.kind+" quiet="+e.quiet);
     if(next.receipt.detail=="等待桌伴安排提醒。")Complete(next.receipt,"等待中","当前不便打扰，等待合适时机。");
     return;
    }
    if(r.intent=="silent"){FinishAgentNotice(next,"silent","已接收","无需打扰。");return;}
    if(r.intent!="notify"||string.IsNullOrWhiteSpace(r.text)||r.text.Length>(next.delegated!=null?1100:160)||
       next.options!=null&&(r.text!=next.prompt||r.options==null||!r.options.SequenceEqual(next.options))){
     FinishAgentNotice(next,"rejected","已拒绝","核心未接受该请求。");return;
    }
    if(!AgentWindow||agentQuestion!=null)return;
    bool played=false;
    if(PresentationNow.ExtensionGesture&&!next.truncated&&(next.verdict==null||next.verdict=="verified")){
     bool nod=next.delegated!=null&&r.pose=="nod";
     bool still=next.delegated!=null&&holdDialoguePose;
     if(nod&&!still)played=StartDialogueNod(next.delegated);
     var work=new Presentation{receipt=next.receipt,intent=nod||still?null:r.pose,expressionId=r.face,automatic=true};
     played|=PlayExtensionGesture(work);
    }
    if(next.options!=null){
     next.state="asking";agentQuestion=next;agentBounds=default;
     Complete(next.receipt,"等待中","已展示普通选项，等待本人选择。");
    }else{
     next.shownAt=Time.realtimeSinceStartup;
     if(next.delegated!=null){
      r.text=CommitReceipt(next,r);
      RecordDelegateReply(next,r.text);
     }
     SetDesktopReply(r.text,"DeepSeek Harness",Mathf.Clamp(r.duration,4,12),next.delegated==null);extensionBubbleOwner=next.Plugin;
     string delivery=next.kind switch{
      "delegate_result"=>"已显示文字回执，可在聊天中查看。",
      "delegate_failed"=>"本轮未能交付结果。",
      "delegate_approval"=>"请回到 DSH 查看审批。",
      "delegate_unknown"=>"未确认任务结果，请检查原会话。",
      "delegate_cancelled"=>"任务已取消。",
      _=>played?"已发起表情动作并显示提醒。":"已显示提醒，保留现有动作。"};
     bool rejected=next.truncated||next.verdict is "unverified" or "mismatch";
     if(rejected)delivery="这份回信未采用，已保留原来的进度。";
     FinishAgentNotice(next,"shown",rejected?"未采用":next.delegated!=null&&next.kind!="delegate_result"?"未交付":"已展示",delivery);
    }
    if(agentCheck)Debug.Log("DSH QA present "+next.kind+" state="+next.state+" gesture="+played+" pose="+r.pose+" face="+r.face+" text="+r.text);
   });
  }
 }
}
