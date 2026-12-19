using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Mori {
 // Snapshot belongs to the originating response/journal. Handles, permissions and
 // cancellation tokens belong to the running host and are never restored from it.
 internal sealed class Delegation {
  internal readonly DelegationProgress state;
  internal readonly bool adaptive;
  internal Delegation(string id,string goal,bool adaptive){
   this.adaptive=adaptive;
   state=new DelegationProgress{id=id,goal=goal,step=1,revision=1,phase=goal=="organize"?"review":"locate"};
  }
  internal bool RetryRead(){
   if(!adaptive||state.readRetries!=0||state.step>=3)return false;
   state.readRetries++;return true;
  }
  internal bool Advance(string phase){
   if(state.step>=3||state.verified)return false;
   state.step++;state.phase=phase;return true;
  }
  internal static void End(DelegationProgress p,string phase,string reason=null,bool verified=false){
   if(p==null)return;
   p.phase=phase;p.verified=verified;p.reason=reason;
  }
 }

 public sealed partial class So1MateApp {
  [Serializable] sealed class ReceiptHint {public string key,tool,state;public bool verified;}
  CapabilityRun[] LookupCandidates(){
   if(LastDeniedOperation()!=null||capabilityJournal==null)return Array.Empty<CapabilityRun>();
   return capabilityJournal.Runs.Where(r=>r.response!=null&&r.response.personaId==memory.CurrentPersonaId&&
    (OwnQuery(r)||r.toolId==OrganizeTool)&&IsCapabilityAuthorized(r,false)).Take(4).ToArray();
  }
  void AnswerFromReceipt(ConversationTurn turn,string key){
   // The model can only select an index from the snapshot it received. The
   // result and current permission are read again here, after inference.
   int index=-1;
   for(int i=0;i<turn.receiptKeys.Length;i++)if(key=="r"+i){index=i;break;}
   var run=index<0?null:capabilityJournal?.Find(turn.receiptKeys[index]);
   string answer="我还没确认你指的是哪次操作。";
   if(run?.response!=null&&run.response.personaId==memory.CurrentPersonaId&&IsCapabilityAuthorized(run,false)){
    currentResponse.goal="operation_lookup";currentResponse.relatedOperationId=run.id;
    RecordTurnEffect(currentResponse,"lookup",run.id,run.status,run.detail);
    ConsumeReport(run);
    answer=run.status=="awaiting_confirmation"?"这项操作还在等你确认。":
     run.status=="queued"?"已经确认，还没开始执行。":
     run.status=="running"?"还在处理，结果没核对完。":run.detail;
   }
   session.UseDisplayedReply(run==null?"操作未定位。":"本机操作回执 "+run.status);
   ShowChatLine(answer,"本机 · 执行回执");
  }
  bool AdaptiveSteps=>emotionCore!=null&&emotionCore.Ready&&emotionCore.BoundedSteps;
  static string ReviewKey(CapabilityRun run)=>run.id+"/"+run.delegation.revision;
  bool SameOwner(CapabilityJob job)=>job.persona==memory.CurrentPersonaId;
  bool CancelRunningOrganization(CapabilityJob job){
   if(job.organizing==null)return false;
   job.cancellation.Cancel();return true;
  }
  void SubmitOrganization(CapabilityJob job){
   if(!SameOwner(job)||job.confirmedReview!=ReviewKey(job.run)||!job.workflow.Advance("recheck")){
    FinishCapability(job,"cancelled","计划或角色已变化，未移动文件。");return;
   }
   UpdateCapability(job,"running","正在核对已确认的清单，按清单移动后会核验结果。");
   var plan=job.organization;
   job.cancellation=new CancellationTokenSource();
   var token=job.cancellation.Token;
   job.organizing=Task.Run(()=>DesktopFileOperations.RecheckAndApply(plan,token));
  }
  void PollOrganization(CapabilityJob job,DateTime now){
   bool authorized=IsCapabilityAuthorized(job.run,true);
   if(!authorized||now>=job.deadline||!SameOwner(job)||!capabilityJournal.Available)job.cancellation.Cancel();
   if(!job.organizing.IsCompleted)return;
   var worker=job.organizing;job.organizing=null;
   if(worker.Status!=TaskStatus.RanToCompletion){
    _=worker.Exception;
    FinishCapability(job,"interrupted","整理结果未能核实。请先检查文件夹，不会自动再次移动。");return;
   }
   var outcome=worker.Result;
   if(outcome.replacement!=null){
    var plan=outcome.replacement;
    bool allow=authorized&&!job.cancellation.IsCancellationRequested&&job.workflow.adaptive&&
     job.workflow.state.revision==1&&plan.moves.Length>0&&operationSuggestion==null;
    if(allow){
     job.cancellation.Dispose();job.cancellation=null;
     job.confirmedReview=null;job.organization=plan;
     var p=job.workflow.state;
     p.revision++;p.step=1;p.phase="review";p.reason="inventory_changed";
     job.deadline=now.AddSeconds(240);
     UpdateCapability(job,"awaiting_confirmation","目录有变化，旧确认已失效。尚未移动文件，请核对新清单。\n"+plan.Display());
     operationSuggestion=OrganizeSuggestion(job.run);organizeReviewRequest++;chatRevision++;
     managerNotice="整理清单已更新，请重新确认。";
     if(job.run.response==currentResponse&&currentResponse!=null&&CanDeliver(job.run))
      AddChat("notice",managerNotice,"本机 · 整理计划",job.run.response);
     return;
    }
    FinishCapability(job,"cancelled",plan.moves.Length==0?"目录已变化，没有可移动的项目。":"目录或授权有变化，未移动文件。请重新预览。");
   }else{
    job.workflow.Advance("verify");
    var result=outcome.result;
    FinishCapability(job,outcome.verified?"succeeded":result.partial?"partial":outcome.cancelled?"cancelled":"failed",result.detail);
   }
   if(authorized&&SameOwner(job)){
    managerNotice=job.run.detail;ReportCapability(job.run,job.run.detail,false);
   }
  }
 }
}
