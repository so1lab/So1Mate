using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace Mori {
 public sealed partial class So1MateApp {
  // Short-lived transport ledger. Core interprets the current user message and
  // chooses the version. Never accept a replacement text, key or edit from it.
  sealed class ReceiptVersion {
   public AgentReceipt value;
   public string[] edits;
  }
  readonly List<ReceiptVersion> receiptVersions=new();
  ReceiptVersion receiptFocus;
  ChatLine pickLine;
  string pickedText;
  bool delegateRevisions;
  int receiptEpoch,receiptSequence;
  string receiptPersona,receiptAvatar,receiptLease;
  bool ReceiptScopeMatches=>receiptLease==null||receiptLease==delegateLease&&receiptPersona==memory.CurrentPersonaId&&receiptAvatar==Settings.avatarId;
  bool CanRevise=>DelegationAvailable&&delegateRevisions&&emotionCore.AgentFollowup;
  bool ValidBasis(DelegateTicket t)=>t.basis==null||CanRevise&&ReceiptScopeMatches&&receiptVersions.Contains(t.basis);

  void ForgetReceipts(){
   InvalidateLedger();
   receiptEpoch++;
   receiptVersions.Clear();receiptFocus=null;receiptSequence=0;pickLine=null;pickedText=null;
   receiptPersona=receiptAvatar=receiptLease=null;
   foreach(var job in agentJobs)
    if(job.delegated!=null&&job.Pending)
     FinishAgentNotice(job,"cancelled","已中断","原连接已关闭，未继续投递。");
  }
  void SnapshotReceipts(ConversationTurn turn){
   if(!emotionCore.AgentFollowup||!ReceiptScopeMatches||receiptVersions.Count==0&&ledgerPending==null)return;
   turn.agentPending=ledgerPending;turn.agentLastStatus=ledgerStatus;turn.agentIssue=ledgerIssue;
   turn.agentReceipts=receiptVersions.Select(r=>r.value).ToArray();
   turn.agentFocus=receiptVersions.IndexOf(receiptFocus)+1;
   // The anchor is a literal slice of the displayed draft, never the
   // assistant's commentary. It expires on any intervening message.
   if(pickLine!=null&&conversation.Count>=2&&ReferenceEquals(conversation[^2],pickLine))
    turn.agentPick=pickedText;
   pickLine=null;pickedText=null;
   turn.agentCanRevise=CanRevise&&turn.delegateSession!=null;
   turn.receiptEpoch=receiptEpoch;
  }
  AgentReceipt PendingReceipt(DelegateTicket t){
   if(!CanRevise)return null; // Old plugins cannot attest that the reply is complete.
   var basis=t.basis?.value;
   return new AgentReceipt{
    task=basis?.task??Guid.NewGuid().ToString("N"),category=t.category,request=basis?.request??t.prompt,
    edit=basis==null?"":t.prompt,parent=basis?.revision??0,created=basis?.created??(receiptSequence+1),
    revision=basis==null?1:receiptVersions.Where(r=>r.value.task==basis.task).Max(r=>r.value.revision)+1
   };
  }
  string CommitReceipt(AgentNoticeJob job,CoreDecision decision){
   // Delivery is the commit point. A cancelled, late, rejected, truncated or
   // unsafe response must never replace a previously visible version.
   if(job.truncated)return decision.text+"\n（回信不完整，本条未纳入改稿。）";
   var t=job.revisionTicket;
   if(t?.pending!=null&&SupportsLedger&&(job.verdict!="verified"||string.IsNullOrEmpty(decision.agentResultText))){
    job.verdict=job.verdict=="mismatch"?"mismatch":"unverified";
    TrackOutcome(t,job.verdict,job.issue);
    string cause=job.verdict=="mismatch"?"这稿没通过核验，":"这稿暂时没法核实，";
    string kept=t.basis==null?"没有作为初稿保存。":"我保留了原稿。";
    return cause+kept+"\n"+(job.issue??"请到 DSH 核对原回复。")+
     (decision.agentResultText==null?"":"\n仅供核对 · "+decision.agentResultText);
   }
   if(t?.pending==null||!CanRevise||!SameDelegate(t)||!ValidBasis(t)||!ReceiptScopeMatches||
      job.kind!="delegate_result"||string.IsNullOrWhiteSpace(decision.agentResultText)||
      decision.agentResultText.Length>1000||decision.agentResultText!=job.prompt?.Trim().Replace("\r\n","\n").Replace('\r','\n').Replace('\t',' ')||
      !decision.text.Contains(decision.agentResultText)){
     TrackOutcome(t,"unverified");
     return decision.text;
   }
   var v=t.pending;
   v.result=decision.agentResultText;
   receiptSequence=Math.Max(receiptSequence,v.created);
   var chain=t.basis==null?Array.Empty<string>():t.basis.edits.Append(v.edit).ToArray();
   var version=new ReceiptVersion{value=v,edits=chain};
   receiptLease=delegateLease;receiptAvatar=t.avatar;receiptPersona=t.persona;
   receiptVersions.Insert(0,version);
   if(receiptVersions.Count>8)receiptVersions.RemoveAt(receiptVersions.Count-1);
   receiptFocus=version;receiptEpoch++;pickLine=null;pickedText=null;
   TrackOutcome(t,"completed");
   TraceDelegate("committed "+v.category+" v="+v.revision+" parent="+v.parent+" stored="+receiptVersions.Count);
   string versionMark="第 "+v.revision+" 版"+(v.parent>0&&v.parent!=v.revision-1?"（基于第 "+v.parent+" 版）":"")+
    (job.verdict=="verified"?" · 要求已核对":"");
   return versionMark+" · "+decision.text;
  }
  static bool UniqueExcerpt(string text,string part){
   if(string.IsNullOrEmpty(text)||string.IsNullOrEmpty(part)||part.Length<4||part.Length>64||
      part!=part.Trim()||part.Any(char.IsControl))return false;
   int i=text.IndexOf(part,StringComparison.Ordinal);
   return i>=0&&text.IndexOf(part,i+1,StringComparison.Ordinal)<0;
  }
  static JObject RevisionData(DelegateTicket t){
   var selected=t.basis;
   var data=JObject.FromObject(new{
    version=1,@base=selected.value.revision,request=selected.value.request,edits=selected.edits,result=selected.value.result
   });
   if(!string.IsNullOrEmpty(t.excerpt))data["excerpt"]=t.excerpt;
   return data;
  }
  static string RevisionPreview(DelegateTicket t,string header){
   var basis=t.basis;
   var sb=new StringBuilder(header);
   if(!string.IsNullOrEmpty(t.excerpt))sb.Append("\n所指原文　").Append(t.excerpt);
   sb.Append("\n本次修改　").Append(t.prompt)
     .Append("\n一起发送的材料如下\n原要求　").Append(basis.value.request);
   for(int i=0;i<basis.edits.Length;i++)
    sb.Append("\n已采用的调整 ").Append(i+1).Append("　").Append(basis.edits[i]);
   return sb.Append("\n第 ").Append(basis.value.revision).Append(" 版正文\n").Append(basis.value.result).ToString();
  }

  ReceiptVersion ResolveReceipt(ConversationTurn turn,int index){
   if(turn.agentReceipts==null||index<1||index>turn.agentReceipts.Length)return null;
   var item=turn.agentReceipts[index-1];
   return receiptVersions.Find(r=>ReferenceEquals(r.value,item));
  }
  void HandleFollowup(ConversationTurn turn,ConversationResult result){
   if(currentResponse==null||turn.traceId!=currentResponse.id)return;
   bool same=turn.receiptEpoch==receiptEpoch&&turn.delegateEpoch==delegateEpoch&&
    (turn.agentReceipts?.Length>0||turn.agentPending!=null)&&(DelegationAvailable||RememberTasks)&&ReceiptScopeMatches;
   var selected=ResolveReceipt(turn,result.agentBase);
   var other=ResolveReceipt(turn,result.agentOther);
   string kind=result.agentFollowup;
   TraceDelegate("followup "+kind+" index="+result.agentBase+" v="+(selected?.value.revision??0)+
     " other="+(other?.value.revision??0)+" same="+same);
   if(!same||result.agentBase!=0&&selected==null||result.agentOther!=0&&other==null){
    AddChat("notice","任务或连接已变化，没有沿用刚才的内容。","DSH · 未转交");return;
   }
   if(kind=="revise"){
    if(!string.IsNullOrEmpty(result.agentPick)&&(turn.agentPick!=result.agentPick||result.agentBase!=turn.agentFocus||
       !UniqueExcerpt(selected?.value.result,result.agentPick))){
     AddChat("notice","没能核对你指的那一条。请告诉我序号或原句。","DSH · 未转交");return;
    }
    if(!turn.agentCanRevise||!CanRevise||selected==null||other!=null||selected.value.category!=result.agentProposal||
       selected.edits.Length>6||selected.value.revision>=100000){
     AddChat("notice","没法可靠地接着这版修改。请确认连接，或把想保留的版本和要求作为新任务发来。","DSH · 未转交");
     return;
    }
    // A revision always requires a fresh click, even during automatic delegation.
    ProposeDelegate(turn,result,selected);
    return;
   }
   if(kind is not ("answer" or "progress" or "clarify" or "blocked")||!string.IsNullOrEmpty(result.agentProposal)||
      kind=="answer"&&selected==null||string.IsNullOrWhiteSpace(result.Reply?.text)||result.Reply.text.Length>1200){
    AddChat("notice","这次没能确定要跟进哪一份结果。","DSH · 未转交");return;
   }
   if((kind=="answer"||kind=="progress")&&selected!=null){receiptFocus=selected;SaveTaskFocus();}
   currentResponse.goal="dsh_"+kind;
   // A discussion of an external answer has no capability, tool or memory
   // suggestion path. Only plain text can reach the speech and chat surfaces.
   ShowChatLine(result.Reply.text,kind=="answer"?"桌伴 · 读稿":kind=="progress"?"桌伴 · 任务进度":kind=="clarify"?"桌伴 · 确认版本":"桌伴 · 未转交");
   if(kind=="answer"&&other==null&&UniqueExcerpt(selected.value.result,result.agentPick)&&
      UniqueExcerpt(result.Reply.text,result.agentPick)&&conversation.Count>0&&conversation[^1].text==result.Reply.text){
    pickedText=result.agentPick;pickLine=conversation[^1];
    TraceDelegate("quoted v="+selected.value.revision+" chars="+pickedText.Length);
   }
  }
 }
}
