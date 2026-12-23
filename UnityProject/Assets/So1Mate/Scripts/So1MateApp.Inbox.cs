using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEngine;

namespace Mori {
 public sealed partial class So1MateApp {
  // Only the Unity thread admits input. Requests never share cancellation tokens or
  // user-visible text with an attachment, connection check or screen capture.
  const int MaxQueuedInputs=8,MaxMergedLength=8000;
  sealed class PendingInput {
   internal string persona,text,root;
   internal ListeningReceipt hearing;
   internal int count;
   internal float readyAt;
   internal ResponseRecord owner;
  }
  PendingInput pendingInput;
  readonly Queue<PendingInput> waitingInputs=new();
  bool drainingInput;
  bool ClearInputQueue(){
   bool any=waitingInputs.Count!=0||pendingInput!=null;
   if(pendingInput!=null){
    pendingInput.owner.status="cancelled";
    if(session.Active==null){modelStatusLive.pending=false;modelStatusLive.phase="已取消";}
   }
   pendingInput=null;waitingInputs.Clear();return any;
  }
  void AcceptDuringRequest(string text,ListeningReceipt hearing=null){
   var active=session.Active;
   bool plain=active!=null&&!active.Test&&!active.AfterChoice&&active.screens==null&&
    !active.Prompt.StartsWith(AttachmentMarker,StringComparison.Ordinal)&&active.traceId==currentResponse?.id&&
    currentResponse!=null&&string.IsNullOrEmpty(currentResponse.operationId);
   var batch=pendingInput;
   if(batch==null&&(!plain||waitingInputs.Count!=0)){
    if(waitingInputs.Count>=MaxQueuedInputs)throw new InvalidOperationException("待回复的消息已满，内容已保留，请稍后重发。");
    waitingInputs.Enqueue(new PendingInput{persona=memory.CurrentPersonaId,text=text,hearing=hearing});
    modelStatusLive.phase="已排队 "+waitingInputs.Count+" 条";return;
   }
   batch??=new PendingInput{persona=memory.CurrentPersonaId,text=active.Prompt,count=active.inputCount,
    root=currentResponse.traceId??currentResponse.id,owner=currentResponse};
   if(batch.count>=MaxQueuedInputs||batch.text.Length+text.Length+1>MaxMergedLength)
    throw new InvalidOperationException("这组补充内容较长，已保留草稿。等这次回复后再发。");
   // Invalidate first. A late result must never advance history or trigger a tool.
   if(active!=null)session.Cancel();
   batch.owner.status="superseded";
   var parent=batch.owner.id;
   AddChat("user",text,"你");
   currentResponse.parentId=parent;currentResponse.traceId=batch.root;
   currentResponse.batchId=batch.root;currentResponse.inputRevision=batch.count+1;
   batch.owner=currentResponse;batch.text+="\n"+text;batch.count++;batch.hearing=hearing;
   batch.readyAt=Time.realtimeSinceStartup+.24f;pendingInput=batch;
   modelStatusLive.pending=true;modelStatusLive.phase="合并 "+batch.count+" 条消息";
   modelStatusLive.detail="一起处理刚才的补充，未提交的旧回复已作废。";
  }

  void TickInbox(){
   if(modelStatusLive==null||memory==null)return;
   if(pendingInput!=null){
    var item=pendingInput;
    if(item.persona!=memory.CurrentPersonaId||item.owner!=currentResponse){ClearInputQueue();return;}
    if(Time.realtimeSinceStartup<item.readyAt)return;
    pendingInput=null;modelStatusLive.pending=false;
    try{BeginModelRequest(item.text,false,inputCount:item.count,hearing:item.hearing);}
    catch(InvalidOperationException error){modelStatusLive.phase="发送失败";AddChat("notice",error.Message,"本机");}
   }else if(waitingInputs.Count>0&&!modelStatusLive.pending&&stage==null&&pendingQuestion==null&&
      pendingTurnCue==null&&desktopLayoutOwner==null&&Time.unscaledTime>=desktopReplyUntil){
    var item=waitingInputs.Dequeue();
    if(item.persona!=memory.CurrentPersonaId)return;
    drainingInput=true;
    try{BeginChat(item.text,hearing:item.hearing);}
    catch(InvalidOperationException error){AddChat("notice",error.Message,"本机");}
    finally{drainingInput=false;}
   }
   FlushReports();
  }

  // A quiet operation remains queryable in the capability journal. It never needs
  // an assistant message or a second request to the connector to be remembered.
  sealed class DeferredReport {
   internal string id;
   internal float expires;
  }
  readonly List<DeferredReport> deferredReports=new();
  bool OwnQuery(CapabilityRun r)=>r?.response!=null&&r.response.personaId==memory.CurrentPersonaId&&
   r.source is ("chat" or "model")&&(r.toolId==MailUnreadTool||r.toolId==FolderCapability.Id);

  bool ReportSurfaceBusy=>dragging||carrying||settlingGrip!=null||mind.State=="Fall"||Time.time<landingUntil||
   nearScene!=null||encore!=null||ProtestVisible||stage!=null||pendingTurnCue!=null||pendingShareText!=null||
   pendingQuestion!=null||desktopExpanded||desktopLayoutOwner!=null||modelStatusLive?.pending==true||
   waitingInputs.Count!=0||Settings.focus||QuietCompany||desktopSession is "locked" or "suspended";
  bool CanDeliver(CapabilityRun run)=>!ReportSurfaceBusy&&
   (currentResponse==run.response||Time.unscaledTime>=desktopReplyUntil);
  void DeferOrReport(CapabilityRun run){
   if(run.response==null||run.response.personaId!=memory.CurrentPersonaId||run.response.delivery=="quiet")return;
   if(IsDesktopMail(run)&&mailExplicitOpen){DeliverResult(run);return;}
   if(CanDeliver(run)){DeliverResult(run);return;}
   if(deferredReports.Any(x=>x.id==run.id))return;
   if(deferredReports.Count>=MaxCapabilityJobs)deferredReports.RemoveAt(0);
   deferredReports.Add(new DeferredReport{id=run.id,expires=Time.realtimeSinceStartup+30});
  }
  void ConsumeReport(CapabilityRun run){
   if(CapabilityJournal.Pending(run))return;
   deferredReports.RemoveAll(x=>x.id==run.id);
   if(desktopMailTaskId==run.id){desktopMailTaskId=null;mailExplicitOpen=false;}
  }
  void DeliverResult(CapabilityRun run){
   // Mail already has a dedicated HUD. Do not send the same text to a second bubble.
   if(IsDesktopMail(run))ShowMailTask(run);
   AddChat("assistant",run.detail,"能力结果 · "+run.name,run.response,IsDesktopMail(run));
  }
  void FlushReports(){
   if(deferredReports.Count==0)return;
   for(int i=0;i<deferredReports.Count;i++){
    var item=deferredReports[i];
    var run=capabilityJournal?.Find(item.id);
    if(run?.response==null||run.response.personaId!=memory.CurrentPersonaId||run.response.delivery=="quiet"||
       Time.realtimeSinceStartup>=item.expires){deferredReports.RemoveAt(i--);continue;}
    if(!CanDeliver(run))return;
    deferredReports.RemoveAt(i);
    if(IsCapabilityAuthorized(run,false))DeliverResult(run);
    return;
   }
  }
  void QuietQueries(){
   foreach(var job in capabilityJobs)
    if(OwnQuery(job.run)&&CapabilityJournal.Pending(job.run))Silence(job.run);
   foreach(var item in deferredReports){
    var run=capabilityJournal?.Find(item.id);
    if(OwnQuery(run))Silence(run);
   }
   var task=memory.Value.task;
   if(task?.personaId==memory.CurrentPersonaId&&task.phase is ("checking" or "waiting")&&!task.reportOnRequest){
    task.reportOnRequest=true;memory.Save();
   }
  }
  string StopQuery(CapabilityJob job){
   bool dispatched=job.run.status=="running";
   string answer=dispatched?"已停止等待这次查询，无法确认执行方是否已经停止。":"已取消这次查询，没有开始执行。";
   FinishCapability(job,dispatched?"interrupted":"cancelled",answer);
   if(desktopMailTaskId==job.run.id)desktopMailTaskId=null;
   return answer;
  }
  void Silence(CapabilityRun run){
   if(run.response.delivery=="quiet")return;
   run.response.delivery="quiet";
   if(run.response.plan!=null)run.response.plan.delivery="quiet";
   if(run.id==desktopMailTaskId)mailExplicitOpen=false;
   chatHistoryDirty=Settings.saveLocalConversation;chatRevision++;
  }
  // Only unambiguous, standalone control requests bypass normal conversation.
  static readonly Regex QueryControl=new Regex(
   @"^(?:请|麻烦)?(?:你)?(?:把)?(?<target>邮箱|邮件|未读邮件|文件夹|目录)?(?:的)?(?:查询|检查)?(?:先|暂时)?(?:继续(?:查|检查|查询)[，, ]*)?(?:(?<quiet>(?:查完|结果)?(?:先|暂时)?(?:别|不要|不用)(?:再)?(?:告诉我|提醒我|汇报|念出来|播报|说出来|打扰我))|(?<cancel>(?:(?:别|不要|不用)(?:再)?(?:查|检查|查询)|取消(?:这次)?(?:检查|查询)|停止(?:检查|查询))))(?<object>邮件|邮箱|未读邮件|文件夹|目录)?(?:了|吧)?[。！!]*$",
   RegexOptions.CultureInvariant,TimeSpan.FromMilliseconds(30));
  bool TryTaskDirective(string text){
   if(text.Length>60)return false;
   Match m;
   try{m=QueryControl.Match(text);}catch(RegexMatchTimeoutException){return false;}
   if(!m.Success)return false;
   string scope=m.Groups["target"].Value+m.Groups["object"].Value;
   bool mail=scope.Contains("邮"),folder=scope.Contains("文件夹")||scope.Contains("目录");
   var jobs=capabilityJobs.Where(j=>OwnQuery(j.run)&&(!mail||IsDesktopMail(j.run))&&
    (!folder||j.run.toolId==FolderCapability.Id)).ToList();
   bool quiet=m.Groups["quiet"].Success;
   var ready=quiet?deferredReports.Select(x=>capabilityJournal.Find(x.id)).Where(r=>OwnQuery(r)&&
    (!mail||IsDesktopMail(r))&&(!folder||r.toolId==FolderCapability.Id)).ToList():new List<CapabilityRun>();
   if(jobs.Count+ready.Count==0)return false;
   string answer;
   if(jobs.Count+ready.Count!=1)answer="有多项查询在处理。你说的是邮箱还是文件夹？";
   else if(quiet){
    var run=ready.Count==1?ready[0]:jobs[0].run;
    Silence(run);answer="结果先留着，等你问。";
   }else answer=StopQuery(jobs[0]);
   // Keep the owner of an unrelated, still-generating answer intact.
   var saved=currentResponse;
   bool busy=modelStatusLive.pending||stage!=null||pendingTurnCue!=null||pendingShareText!=null;
   AddChat("user",text,"你",silent:busy);
   if(jobs.Count+ready.Count==1)currentResponse.relatedOperationId=ready.Count==1?ready[0].id:jobs[0].run.id;
   AddChat("assistant",answer,"本机 · 查询控制",currentResponse,busy);
   if(busy)currentResponse=saved;
   return true;
  }
 }
}