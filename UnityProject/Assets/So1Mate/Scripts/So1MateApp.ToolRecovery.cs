using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Text.RegularExpressions;
using UnityEngine;

namespace Mori {
 public sealed partial class So1MateApp {
  // One recovery plan per sequence. A successful predecessor is never
  // resubmitted, even on a late callback.
  static readonly Regex FlexibleApp=new Regex(
   @"(?:可以|允许|你可以|就|直接|自动|自己|你自己|帮我)*(?:换|改用|改成|选|找)(?:一个|个|用|其他|别的|另一个|其他的)?(?:同类|同用途|功能相同|功能类似|同功能)(?:的)?(?:应用|软件|程序|工具)?",
   RegexOptions.CultureInvariant,TimeSpan.FromMilliseconds(50));
  static bool ForbidRecovery(string text)=>HasTaskWord(text,@"(?:别|不要|不许|不准|不用|禁止|不可以|不能|不想|无需|没让|没叫|未经|不同意|拒绝).{0,12}(?:换|改用|备用|代替|替代|其他|别的|找|选)|只(?:许|能|准|用|打开|启动)|(?:失败|不行|打不开|无法启动).{0,6}(?:停|取消|结束|算了)|不允许");
  static bool AutoSubstitute(TaskSequence seq){
   // Tie permission to the failed target, never to another app in this turn.
   if(HasTaskWord(seq.prompt,"先问|确认|问我|征得|请示|同意|[？?]|建议|推荐|告诉我|可不可以|能不能|是否"))return false;
   string name=seq.tools[seq.index].scope;
   if(string.IsNullOrEmpty(name))return false;
   int pos=seq.prompt.IndexOf(name,StringComparison.OrdinalIgnoreCase);
   if(pos<0)return false;
   string rest=seq.prompt.Substring(pos+name.Length);
   var pref=FlexibleApp.Match(rest);
   return pref.Success&&HasTaskWord(rest.Substring(0,pref.Index),@"^[」”》"" ，,;；]*(?:如果|要是|若)?(?:打不开|不行|启动失败|失败|无法启动)?[，, ]*$")&&
    HasTaskWord(rest.Substring(pref.Index+pref.Length),@"^(?:[，,；;。！!]|$)");
  }
  bool RecoveryEnabled=>emotionCore?.Ready==true&&emotionCore.Recovery&&!SelfManagedChat&&
   Settings.connection is {enabled:true,provider:"deepseek"}&&hasApiKey;
  bool SequenceGrants(TaskSequence seq)=>seq.tools.All(LiveGrant)&&(seq.replacement==null||
   LiveGrant(seq.replacement)&&RecoveryCurrent(seq)&&GoalReady(seq));
  bool RecoveryCurrent(TaskSequence seq)=>seq==taskSequence&&seq.stop==null&&!seq.discard&&
   currentResponse==seq.owner&&memory.CurrentPersonaId==seq.owner.personaId&&seq.deadline>DateTime.UtcNow&&
   RecoveryEnabled&&seq.connection==ModelConnection.PipeScope(profileDirectory,memory.CurrentPersonaId,Settings.connection)&&
   capabilityJournal?.Available==true&&seq.tools.All(LiveGrant);
  void CaptureRecoveryScope(TaskSequence seq,string prompt){
   if(!RecoveryEnabled||string.IsNullOrWhiteSpace(prompt)||prompt.Length>600||ForbidRecovery(prompt))return;
   seq.prompt=prompt;
   var play=FindCapability(PlayTool);
   if(play?.view.available==true&&!seq.tools.Any(x=>x.view.id==PlayTool))seq.playback=play;
   seq.connection=ModelConnection.PipeScope(profileDirectory,memory.CurrentPersonaId,Settings.connection);
   seq.reserves=seq.tools.Any(x=>IsAppTool(x.view.id))?
    CapabilityCatalog().Where(x=>(IsAppTool(x.view.id)||x.view.id==FolderCapability.Id)&&x.view.available&&x.view.approved&&
     !string.IsNullOrEmpty(x.grantId)&&!seq.tools.Any(y=>y.view.id==x.view.id)).ToArray():Array.Empty<CapabilityDefinition>();
  }
  // Keep verification and recovery under one owner right from dispatch.
  void ObserveSingle(CapabilityRun run,string prompt){
   if(!RecoveryEnabled||taskSequence!=null||run?.response==null||run.response!=currentResponse||
      run.status!="queued"||!IsAppTool(run.toolId)&&!MediaTool(run.toolId)&&run.toolId!=FolderCapability.Id)return;
   var job=capabilityJobs.Find(x=>x.run.id==run.id);
   var tool=FindCapability(run.toolId);
   if(job==null||tool==null)return;
   var seq=new TaskSequence{standalone=true,owner=run.response,steps=new[]{new TaskStep{when="success"}},
    tools=new[]{tool},active=run.id,deadline=job.deadline};
   CaptureRecoveryScope(seq,prompt);
   seq.receipts.Add(run.id);
   if(IsAppTool(run.toolId)||MediaTool(run.toolId)){
    lastSequence=null;taskSequence=seq;
   }else if(seq.prompt!=null)job.recovery=seq;
  }
  void PromoteFailure(CapabilityJob job){
   var seq=job.recovery;
   if(seq!=null&&taskSequence==null&&job.run.status=="failed"&&(job.run.observation is "app_missing" or "reader_unavailable"||job.run.verification=="recoverable")&&
      seq.owner==currentResponse&&operationSuggestion==null)taskSequence=seq;
  }
  static void CancelRecovery(TaskSequence seq){
   var pending=seq.planning;seq.planning=null;
   if(pending!=null){pending.Cancel();pending.Dispose();}
  }
  bool TryRecoverStep(TaskSequence seq,CapabilityRun failed){
   if(seq.failedRun!=null||seq.prompt==null||failed.status!="failed"||failed.response!=seq.owner||
      failed.toolId!=seq.tools[seq.index].view.id||failed.grantId!=seq.tools[seq.index].grantId||
      !RecoveryCurrent(seq)||operationSuggestion!=null)return false;
   bool folder=failed.toolId==FolderCapability.Id&&failed.observation=="reader_unavailable";
   if(!folder&&(!IsAppTool(failed.toolId)||failed.observation!="app_missing"&&
      !(failed.observation=="app_exited"&&failed.verification=="recoverable")))return false;
   var state=new TaskRecovery{failure=failed.observation,failedLabel=failed.name,request=failed.id,
    completed=seq.index,remaining=seq.steps.Length-seq.index-1};
   bool goals=!folder&&AttachGoals(seq,state);
   if(goals&&!emotionCore.GoalRecovery)return false;
   bool inspect=goals&&state.goals.Any(GoalCoverage.Inspect);
   var options=folder?new[]{seq.tools[seq.index]}:seq.reserves.Where(option=>LiveGrant(option)&&
    (option.view.id==FolderCapability.Id?inspect:DesktopApps.Any(app=>AppToolId(app)==option.view.id&&File.Exists(app.path)))&&
    !seq.receipts.Any(id=>capabilityJournal.Find(id)?.toolId==option.view.id)).Take(16).ToArray();
   if(options.Length==0)return false;
   seq.failedRun=failed.id;seq.planning=new CancellationTokenSource();
   seq.recoveryDeadline=DateTime.UtcNow.AddSeconds(14);
   seq.owner.status="replanning";
   string line=failed.name+"未完成，正在检查可用的替代工具。";
   AddChat("notice",line,"本机 · 重新规划",seq.owner,seq.owner.delivery=="quiet");
   var turn=new ConversationTurn("",seq.prompt,false,Array.Empty<ConversationMessage>(),seq.planning.Token,false){
    traceId=Guid.NewGuid().ToString("N"),parentId=seq.owner.id,batchId=seq.owner.batchId,
    taskMenu=options.Select((item,i)=>new TaskOffer{key="alt"+i,kind=folder?"local_scan":item.view.id==FolderCapability.Id?"inspect":"app",
     label=folder?"同目录本机只读清点":item.view.name}).ToArray(),
    recovery=state
   };
   // This request has its own cancellation token, no chat history and no
   // playback channel. Only a validated handle can leave this callback.
   var backend=new ModelConnection(()=>profileDirectory,()=>memory.CurrentPersonaId);
   StartCoroutine(backend.Ask(Settings.connection,turn,result=>{
    if(turn.Cancellation.IsCancellationRequested||taskSequence!=seq||seq.failedRun!=turn.recovery.request||seq.planning==null)return;
    seq.planning.Dispose();seq.planning=null;
    if(!RecoveryCurrent(seq)||seq.recoveryDeadline<=DateTime.UtcNow||operationSuggestion!=null||
       capabilityJournal.Find(seq.failedRun)?.status!="failed"){
     EndSequence(seq,"interrupted","任务或授权已变化，没有启用备用工具。");return;
    }
    if(goals&&result.Error==null){
     AcceptGoalPlan(seq,turn,options,result.Reply);return;
    }
    int n=Array.FindIndex(turn.taskMenu,x=>x.key==result.Reply?.text);
    if(result.Error!=null||n<0||!LiveGrant(options[n])){
     EndSequence(seq,"failed",result.Error!=null?"替代方案核对失败，后续未执行。":"没有确认到用途相符的替代工具，后续未执行。");return;
    }
    seq.replacement=options[n];seq.retryIndex=seq.index;
    seq.askReplacement=!folder&&!AutoSubstitute(seq);
    // The next host tick repeats every grant and owner check before dispatch.
   }));
   return true;
  }
 }
}
