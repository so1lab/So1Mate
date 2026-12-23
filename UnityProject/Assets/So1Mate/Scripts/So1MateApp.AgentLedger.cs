using System;
using System.Linq;
using System.Threading.Tasks;
using Newtonsoft.Json;
using UnityEngine;

namespace Mori {
 public sealed partial class So1MateApp {
  // Only a projection of the Core ledger. Pairing secrets, permission flags,
  // claims and chat messages never enter a save or restore request.
  int ledgerGeneration;
  bool ledgerLoaded,ledgerLoading,ledgerWarned;
  string ledgerPersona,ledgerAvatar,ledgerToken,ledgerStatus,ledgerIssue;
  AgentReceipt ledgerPending;
  bool SupportsLedger=>emotionCore?.Ready==true&&emotionCore.AgentLedger;
  bool LedgerScope=>ledgerPersona==memory.CurrentPersonaId&&ledgerAvatar==Settings.avatarId;
  bool LedgerReady=>!SupportsLedger||ledgerLoaded&&LedgerScope;
  bool RememberTasks=>SupportsLedger&&Settings.saveLocalConversation;
  void LedgerWarning(){
   if(ledgerWarned)return;
   ledgerWarned=true;
   AddChat("notice","任务记录读写失败，本次进展可能无法在重启后找回。旧稿不会自动重发。","DSH · 本机记录");
  }
  void SendLedger(AgentLedgerEvent change,Action<AgentLedgerState> done=null){
   int stamp=ledgerGeneration;
   var envelope=new CoreEvent{kind="agent_ledger",id=Guid.NewGuid().ToString("N"),
    persona=memory.CurrentPersonaId,avatar=Settings.avatarId,agentLedger=change};
   emotionCore.Send(envelope,r=>{
    if(stamp!=ledgerGeneration||memory.CurrentPersonaId!=envelope.persona||Settings.avatarId!=envelope.avatar)return;
    var state=r?.kind=="agent_ledger"?r.agentLedger:null;
    TraceDelegate("ledger "+change.op+" ok="+(state!=null)+" saved="+(state?.rows?.Length??0)+" status="+state?.status);
    if(state==null)LedgerWarning();
    done?.Invoke(state);
   });
  }
  void InvalidateLedger(){
   ledgerGeneration++;ledgerLoading=ledgerLoaded=false;
   ledgerToken=ledgerStatus=ledgerIssue=ledgerPersona=ledgerAvatar=null;ledgerPending=null;
  }
  void ClearLocalTasks(bool all){
   ForgetDelegateContext();
   if(!SupportsLedger)return;
   SendLedger(new AgentLedgerEvent{op=all?"purge":"clear"});
  }
  void PollLedger(){
   if(!SupportsLedger||memory==null||string.IsNullOrEmpty(memory.CurrentPersonaId)||string.IsNullOrEmpty(Settings.avatarId))return;
   if((ledgerLoaded||ledgerLoading)&&!LedgerScope)EndDelegateLease(false);
   if(ledgerLoaded||ledgerLoading)return;
   ledgerPersona=memory.CurrentPersonaId;ledgerAvatar=Settings.avatarId;
   if(!Settings.saveLocalConversation){ledgerLoaded=true;return;}
   ledgerLoading=true;
   SendLedger(new AgentLedgerEvent{op="load"},state=>{
    ledgerLoading=false;ledgerLoaded=true;
    if(state==null||state.rows==null||state.rows.Length>8)return;
    if(state.rows.Any(row=>row?.value==null||string.IsNullOrEmpty(row.value.result)||row.edits==null||row.edits.Length>7)){
     LedgerWarning();return;
    }
    receiptVersions.Clear();
    foreach(var row in state.rows)receiptVersions.Add(new ReceiptVersion{value=row.value,edits=row.edits});
    receiptFocus=state.focus>0&&state.focus<=receiptVersions.Count?receiptVersions[state.focus-1]:receiptVersions.FirstOrDefault();
    receiptSequence=state.sequence;receiptEpoch++;
    ledgerToken=state.token;ledgerIssue=state.issue;
    ledgerStatus=state.status=="pending"?"interrupted":state.status;
    ledgerPending=state.pending?.revision>0?state.pending:null;
    TraceDelegate("restored count="+receiptVersions.Count+" status="+ledgerStatus+" focus="+state.focus);
   });
  }
  static string[] RevisionChain(DelegateTicket t)=>t.basis==null?Array.Empty<string>():t.basis.edits.Append(t.pending.edit).ToArray();
  void TrackClaim(DelegateTicket t){
   if(t.pending==null||!SupportsLedger)return;
   t.ledgerId=ledgerToken=Guid.NewGuid().ToString("N");
   ledgerPending=t.pending;ledgerStatus="live";ledgerIssue=null;
   if(!RememberTasks)return;
   var copy=JsonConvert.DeserializeObject<AgentReceipt>(JsonConvert.SerializeObject(t.pending));
   SendLedger(new AgentLedgerEvent{op="start",token=t.ledgerId,row=new AgentLedgerRow{value=copy,edits=RevisionChain(t)}});
  }
  void TrackOutcome(DelegateTicket t,string status,string issue=null){
   if(t?.ledgerId==null||ledgerToken!=t.ledgerId||!LedgerScope||ledgerStatus!="live")return;
   ledgerStatus=status;ledgerIssue=issue;
   if(status=="completed")ledgerPending=null;
   if(RememberTasks)SendLedger(new AgentLedgerEvent{op="finish",token=t.ledgerId,status=status,issue=issue,
    row=status=="completed"?new AgentLedgerRow{value=t.pending,edits=RevisionChain(t)}:null});
  }
  void SaveTaskFocus(){
   if(RememberTasks&&ledgerToken!=null&&ledgerStatus!="live"&&receiptFocus!=null)
    SendLedger(new AgentLedgerEvent{op="focus",token=ledgerToken,focus=receiptVersions.IndexOf(receiptFocus)+1});
  }

  // Independent worker: remote review must not block the body/gesture pipe.
  void BeginAgentReview(AgentNoticeJob job){
   var t=job.revisionTicket;
   if(t?.pending==null||!SupportsLedger)return;
   var candidate=JsonConvert.DeserializeObject<AgentReceipt>(JsonConvert.SerializeObject(t.pending));
   candidate.result=job.prompt;
   string payload=JsonConvert.SerializeObject(new AgentCheckJob{profile=Settings.connection,candidate=candidate,
    previous=t.basis?.value.result,priorEdits=t.basis?.edits??Array.Empty<string>(),excerpt=t.excerpt});
   var core=WorkerCall.CorePath;
   Complete(job.receipt,"核验中","已收到 DSH 文字，正在核对原要求和修改内容。");
   job.review=Task.Run(()=>{
    try{return JsonConvert.DeserializeObject<AgentCheckResult>(WorkerCall.Run(core,"--agent-check",payload,14500));}
    catch(Exception){return null;}
   });
  }
  bool ReviewReady(AgentNoticeJob job){
   if(job.review==null)return true;
   if(!job.review.IsCompleted)return false;
   var result=job.review.Result;
   job.review=null;
   job.verdict=result?.status is "verified" or "mismatch"?result.status:"unverified";
   job.issue=job.verdict=="verified"?null:result?.detail;
   TraceDelegate("review "+job.verdict+" base="+(job.revisionTicket?.basis?.value.revision??0));
   return true;
  }
 }
}
