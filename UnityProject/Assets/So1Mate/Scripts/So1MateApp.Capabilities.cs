using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Mori {
 public sealed partial class So1MateApp {
  const int MaxCapabilityJobs=8;
  const string FolderProvider="host";
  const string FolderLabel="检查授权文件夹";
  const string FolderDescription="检查用户授权的一个文件夹的顶层，统计新增文件。不接收路径参数。";

  sealed class CapabilityDefinition {
   public CapabilityView view;
   public string shortId,grantId,scope;
  }

  sealed class CapabilityJob {
   public TaskSequence recovery;
   public CapabilityRun run;
   public DateTime deadline;
   public string lease,workerId;
   public Task<FolderCapability.Result> scan;
   public CancellationTokenSource cancellation;
   public DesktopFileOperations.Plan organization;
   public string confirmedReview,persona;
   public Delegation workflow;
   public Task<DesktopFileOperations.Outcome> organizing;
   public Task<DesktopOperationResult> desktopTask;
   public DesktopOperationResult evidence;
   public string decision;
   public bool checkingMusic;
  }

  CapabilityJournal capabilityJournal;
  Task<FolderCapability.Result> folderWorker;
  readonly Dictionary<string,DateTime> capabilityConnections=new Dictionary<string,DateTime>(StringComparer.Ordinal);
  readonly List<CapabilityJob> capabilityJobs=new List<CapabilityJob>();

  IEnumerable<CapabilityDefinition> CapabilityCatalog() {
   if(capabilityJournal==null)yield break;
   var folder=capabilityJournal.Folder;
   bool isConfigured=!string.IsNullOrEmpty(folder.path);
   yield return new CapabilityDefinition{grantId=folder.grantId,view=new CapabilityView{
    id=FolderCapability.Id,provider=FolderProvider,name=FolderLabel,description=FolderDescription,
    approved=isConfigured,available=isConfigured&&capabilityJournal.Available}};
   foreach(var item in DesktopToolCatalog())yield return item;
   foreach(var entry in extensions.Entries) {
    bool connected=entry.enabled&&entry.tokenHash!=null&&capabilityConnections.TryGetValue(entry.Id,out var expires)&&expires>DateTime.UtcNow;
    string grant=entry.tokenHash==null?null:ExtensionCatalog.Hash(entry.manifest.version+"|"+entry.tokenHash);
    foreach(var tool in entry.manifest.tools){
     bool approved=entry.approvedTools.Contains(tool.id);
     yield return new CapabilityDefinition{shortId=tool.id,grantId=grant,view=new CapabilityView{
      id="plugin."+entry.Id+"."+tool.id,provider=entry.Id,name=tool.name,description=tool.description,
      approved=approved,available=approved&&connected&&capabilityJournal.Available}};
    }
   }
  }

  CapabilityDefinition FindCapability(string id)=>CapabilityCatalog().FirstOrDefault(item=>item.view.id==id);

  string CapabilityControl(ControlRequest request) {
   if(capabilityJournal?.Available!=true)throw new InvalidOperationException(capabilityJournal?.Notice??"能力档案尚未就绪。");
   switch(request.action){
    case "capability_folder":
     var previous=capabilityJournal.Folder;
     if(string.IsNullOrWhiteSpace(request.text)) {
      capabilityJournal.ConfigureFolder(new CapabilityFolder());
      StopFolderWatch();
      CancelCapabilityJobs(job=>job.run.provider==FolderProvider,"文件夹授权已撤回。");
      return "已撤回文件夹授权。";
     }
     string path=FolderCapability.LocalPath(request.text);
     bool same=string.Equals(previous.path,path,StringComparison.OrdinalIgnoreCase);
     capabilityJournal.ConfigureFolder(new CapabilityFolder{path=path,
      grantId=same?previous.grantId:Guid.NewGuid().ToString("N"),baseline=same?previous.baseline:null,afterFocus=request.flag});
     if(!same)StopFolderWatch();
     if(!same)CancelCapabilityJobs(job=>job.run.provider==FolderProvider,"用户更换了授权文件夹。");
     else if(!request.flag)CancelCapabilityJobs(job=>job.run.provider==FolderProvider&&job.run.source=="focus","已关闭专注后自动检查。");
     return "文件夹授权已保存。";
    case "capability_approve":
     extensions.ApproveTool(request.id,request.text,request.flag);
     if(!request.flag)CancelCapabilityJobs(job=>job.run.toolId=="plugin."+request.id+"."+request.text,"能力授权已撤回。");
     return request.flag?"已授权桌宠使用这项能力。":"已撤回能力授权。";
    case "capability_run":
     var run=StartCapability(request.id,"manual",false,request.extra);
     if(run.toolId==OrganizeTool){
      if(run.status=="awaiting_confirmation"){operationSuggestion=OrganizeSuggestion(run);organizeReviewRequest++;}
      return run.status=="awaiting_confirmation"?"已生成整理计划。":run.detail;
     }
     return "已发起「"+run.name+"」，可在执行记录里查看进度。";
    case "capability_cancel":
     var job=capabilityJobs.Find(item=>item.run.id==request.id)??throw new InvalidOperationException("这次执行已结束。");
     if(CancelRunningOrganization(job))return "已请求停止整理，正在核对实际移动数量。";
     if(job.run.toolId==FolderCapability.Id||job.run.toolId==MailUnreadTool)return StopQuery(job);
     FinishCapability(job,"cancelled","用户取消了执行。");
     return "已取消这次执行。";
    default:throw new ArgumentException("无法识别这项能力操作。");
   }
  }

  CapabilityRun StartCapability(string id,string source,bool ask,string requestKey=null,string offeredGrant=null,string replaces=null,bool grouped=false) {
   if(capabilityJournal?.Available!=true)throw new InvalidOperationException(capabilityJournal?.Notice??"能力档案尚未就绪。");
   var tool=FindCapability(id);
   if(!string.IsNullOrEmpty(requestKey)){
    ExtensionCatalog.ValidateText(requestKey,64,true);
    var replay=capabilityJournal.Runs.FirstOrDefault(run=>run.source==source&&run.requestKey==requestKey);
    if(replay!=null){
     if(replay.toolId!=id||replay.grantId!=tool?.grantId||replay.replaces!=replaces)
      throw new ArgumentException("请求键已用于不同能力或授权范围，请发起新请求。");
     return replay;
    }
   }
   if(tool?.view.available!=true||offeredGrant!=null&&tool.grantId!=offeredGrant)
    throw new InvalidOperationException("能力未授权、连接离线或授权范围已经改变。");
   if(id==FolderCapability.Id&&folderWorker?.IsCompleted==false)
    throw new InvalidOperationException("上一次检查还在结束，请稍后再试。");
   if(capabilityJobs.Count>=MaxCapabilityJobs||capabilityJobs.Any(job=>job.run.toolId==id||
      job.run.provider==tool.view.provider&&job.run.status=="running"))
    throw new InvalidOperationException("这项能力还有一项执行在处理。");
   var organization=id==OrganizeTool?DesktopFileOperations.Preview(DesktopOperations.folderPath):null;
   if(organization!=null)ask=organization.moves.Length>0;
   var now=DateTime.UtcNow;
   var run=new CapabilityRun{id=Guid.NewGuid().ToString("N"),toolId=id,provider=tool.view.provider,name=tool.view.name,
    source=source,scope=tool.scope??(id==FolderCapability.Id?Path.GetFileName(capabilityJournal.Folder.path):extensions.Find(tool.view.provider)?.manifest.name),
    grantId=tool.grantId,requestKey=requestKey??Guid.NewGuid().ToString("N"),createdAt=now.ToString("o"),updatedAt=now.ToString("o"),
    status=ask?"awaiting_confirmation":organization!=null?"succeeded":"queued",detail=organization?.Display()??(ask?"等待用户确认。":"等待能力执行。")};
   if(replaces!=null){
    run.replaces=replaces;
    run.executionRoute=grouped?(id==FolderCapability.Id?"goal_inspect":id==PlayTool?"goal_play":"goal_app"):id==FolderCapability.Id?"local_scan":"alternate_app";
    if(run.executionRoute=="local_scan")run.name="本机只读清点";
   }
   var flow=organization==null?null:new Delegation(run.id,"organize",AdaptiveSteps);
   run.delegation=flow?.state;
   if(organization!=null&&!ask)Delegation.End(run.delegation,"empty","no_candidates");
   if(source is "model" or "chat"&&currentResponse!=null){
    run.response=currentResponse;
    if(flow!=null)run.response.delegation=run.delegation;
    if((QuietCompany||holdDialoguePose)&&OwnQuery(run))Silence(run);
    run.response.operationId=run.id;run.response.goal=id;run.response.status=run.status;
    RecordTurnEffect(run.response,"operation",run.id,run.status,run.detail);
   }
   capabilityJournal.Record(run);
   ShowMailTask(run);
   if(CapabilityJournal.Pending(run))capabilityJobs.Add(new CapabilityJob{run=run,organization=organization,workflow=flow,persona=memory.CurrentPersonaId,deadline=now.AddSeconds(ask?(organization==null?90:240):35)});
   return run;
  }

  bool IsCapabilityAuthorized(CapabilityRun run,bool requireAvailable) {
   var tool=FindCapability(run.toolId);
   return tool!=null&&tool.view.approved&&tool.grantId==run.grantId&&(!requireAvailable||tool.view.available);
  }

  void ConfirmCapability(string id,string reviewId=null) {
   var job=capabilityJobs.Find(item=>item.run.id==id&&item.run.status=="awaiting_confirmation");
   if(job==null||job.deadline<=DateTime.UtcNow||!SameOwner(job)||!IsCapabilityAuthorized(job.run,true))
    throw new InvalidOperationException("这项能力的提议已过期、离线或撤销授权。");
   if(job.organization!=null){
    if(reviewId!=ReviewKey(job.run))throw new InvalidOperationException("整理计划已变化，请重新核对当前清单。");
    job.confirmedReview=reviewId;job.workflow.state.phase="confirmed";job.workflow.state.reason=null;
   }
   UpdateCapability(job,"queued","用户已确认，等待执行。");
   job.deadline=DateTime.UtcNow.AddSeconds(35);
  }

  void DismissCapabilitySuggestion(){
   var suggested=operationSuggestion;
   operationSuggestion=null;
   if(suggested?.receiptId!=null){
    var job=capabilityJobs.Find(item=>item.run.id==suggested.receiptId&&item.run.status=="awaiting_confirmation");
    if(job!=null)FinishCapability(job,"cancelled","用户收起了操作建议。");
   }
  }

  void UpdateCapability(CapabilityJob job,string status,string detail,string[] baseline=null,string completionKey=null){
   var next=job.run.Copy();
   next.status=status;next.detail=detail;next.updatedAt=CapabilityJournal.Now();next.completionKey=completionKey;
   if(next.response!=null){
    RecordTurnEffect(next.response,"operation",next.id,status,detail);
    next.response.status=status;next.response.detail=detail;chatHistoryDirty=Settings.saveLocalConversation;chatRevision++;
    if(!CapabilityJournal.Pending(next)){
     next.response.completionPosture=DialoguePosture;
     // Silent delivery does not prove a pose was held.
    }
   }
   capabilityJournal.Record(next,baseline);
   job.run=next;
   if(SameOwner(job)&&!CapabilityJournal.Pending(next))LastOperation(next);
   ShowMailTask(next);
  }

  void FinishCapability(CapabilityJob job,string status,string detail,string[] baseline=null,string completionKey=null){
   if(job.workflow!=null)Delegation.End(job.workflow.state,status,status=="succeeded"?null:status,status=="succeeded");
   try {UpdateCapability(job,status,detail,baseline,completionKey);PromoteFailure(job);}
   finally {
    job.cancellation?.Cancel();
    job.cancellation?.Dispose();
    capabilityJobs.Remove(job);
    if(operationSuggestion?.receiptId==job.run.id){operationSuggestion=null;chatRevision++;}
   }
  }

  void CancelCapabilityJobs(Predicate<CapabilityJob> match,string detail) {
   foreach(var job in capabilityJobs.FindAll(match)){
    if(CancelRunningOrganization(job))continue;
    try{FinishCapability(job,"cancelled",detail);}
    catch(IOException){UnityEngine.Debug.LogWarning("Capability receipt storage unavailable.");}
   }
  }

  void ResetCapabilityProvider(string id,string reason){
   capabilityConnections.Remove(id);
   CancelCapabilityJobs(job=>job.run.provider==id,reason);
  }

  void OnCapabilityFocusEnded(){
   if(capabilityJournal?.Available!=true||!capabilityJournal.Folder.afterFocus||
      capabilityJobs.Any(job=>job.run.toolId==FolderCapability.Id))return;
   try {StartCapability(FolderCapability.Id,"focus",false);}
   catch(Exception error)when(error is ArgumentException or InvalidOperationException or IOException){}
  }

  void TickCapabilities(){
   if(capabilityJournal==null||capabilityJobs.Count==0)return;
   var now=DateTime.UtcNow;
   for(int i=capabilityJobs.Count-1;i>=0;i--){
    var job=capabilityJobs[i];
    try {
     if(job.organizing!=null){PollOrganization(job,now);continue;}
      if((job.organization!=null||IsSequenceRun(job.run))&&!SameOwner(job)){FinishCapability(job,"cancelled","角色已切换，原任务已失效。");continue;}
     if(!capabilityJournal.Available){FinishCapability(job,"failed","记录存储不可用。");continue;}
     if(job.deadline<=now){FinishCapability(job,"timed_out","等待确认或执行超时。");continue;}
     if(job.run.provider==DesktopToolsProvider){TickDesktopTool(job);continue;}
     if(job.run.provider!=FolderProvider)continue;
     if(job.run.grantId!=capabilityJournal.Folder.grantId){FinishCapability(job,"cancelled","文件夹授权已撤回。");continue;}
     if(job.run.status=="queued"){
      var scope=capabilityJournal.Folder;
      UpdateCapability(job,"running","正在检查授权文件夹。");
      job.cancellation=new CancellationTokenSource();
      var token=job.cancellation.Token;
      string path=Path.Combine(Path.GetDirectoryName(ManagerPath),"So1MateCapability.exe");
      string payload=JsonConvert.SerializeObject(scope);
      if(job.run.executionRoute=="local_scan"){
       folderWorker=job.scan=Task.Run(()=>FolderCapability.Scan(scope,token),token);
      }else if(!File.Exists(path)){
       job.run.observation="reader_unavailable";
       FinishCapability(job,"failed","独立检查组件不可用。");continue;
      }else folderWorker=job.scan=Task.Run(()=>JsonConvert.DeserializeObject<FolderCapability.Result>(WorkerCall.Run(path,"",payload,30000,token)),token);
     }else if(job.scan?.IsCompleted==true&&UnityEngine.Time.realtimeSinceStartup>=qaReceiptAfter){
      if(job.scan.Status!=TaskStatus.RanToCompletion){
       _=job.scan.Exception;
       if(job.scan.IsFaulted&&job.run.executionRoute==null&&!job.cancellation.IsCancellationRequested)
        job.run.observation="reader_unavailable";
       FinishCapability(job,"failed","本机检查未完成。");continue;
      }
      var result=job.scan.Result;
      if(result==null){FinishCapability(job,"failed","检查结果不完整。");continue;}
      if(result.error!=null){FinishCapability(job,"failed",result.error);ReportCapability(job.run,result.error,false);continue;}
      string detail=result.first?"已建立检查基线，共 "+result.total+" 个文件。":
       result.added>0?"新增 "+result.added+" 个文件，共 "+result.total+" 个。":"没有新增文件，共 "+result.total+" 个。";
      job.run.observation=result.first?"baseline":result.added>0?"added":"unchanged";
      FinishCapability(job,"succeeded",detail,result.baseline);
      ReportCapability(job.run,detail,result.added>0);
     }
    }catch(IOException){
     if(capabilityJobs.Contains(job)){job.cancellation?.Cancel();job.cancellation?.Dispose();capabilityJobs.Remove(job);}
    }
   }
  }

  void ReportCapability(CapabilityRun run,string detail,bool highlight) {
   if(IsSequenceRun(run))return;
   if(run.source is "chat" or "model"){
    DeferOrReport(run);
   }else if(highlight&&run.source=="focus"){
    QueuePresentation(run.provider,"专注后检查","attentive",null,null,detail,true);
   }
  }

  JToken PollCapability(JObject args,ExtensionCatalog.Entry extension) {
   Need(extension,"tools.provide");
   string worker=RpcText(args,"workerId",64,true);
   capabilityConnections[extension.Id]=DateTime.UtcNow.AddSeconds(12);
   if(capabilityJournal?.Available!=true)throw new RpcFault(-32005,"Capability journal unavailable");
   var active=capabilityJobs.Find(job=>job.run.provider==extension.Id&&job.run.status=="running");
   if(active!=null)return active.workerId==worker&&active.deadline>DateTime.UtcNow&&IsCapabilityAuthorized(active.run,false)
    ?CapabilityLease(active):JObject.FromObject(new {job=(object)null});
   var next=capabilityJobs.FirstOrDefault(job=>job.run.provider==extension.Id&&job.run.status=="queued"&&
    job.deadline>DateTime.UtcNow&&IsCapabilityAuthorized(job.run,false));
   if(next==null)return JObject.FromObject(new {job=(object)null});
   var lease=Guid.NewGuid().ToString("N");
   UpdateCapability(next,"running","已交给本机连接包执行。");
   next.lease=lease;next.workerId=worker;
   return CapabilityLease(next);
  }

  JToken CapabilityLease(CapabilityJob job)=>JObject.FromObject(new{job=new{id=job.run.id,
   toolId=FindCapability(job.run.toolId).shortId,lease=job.lease,arguments=new JObject(),deadlineUtc=job.deadline.ToString("o")}});

  JToken CompleteCapability(JObject args,ExtensionCatalog.Entry extension){
   Need(extension,"tools.provide");
   if(capabilityJournal?.Available!=true)throw new RpcFault(-32005,"Capability journal unavailable");
   string id=RpcText(args,"operationId",32,true),lease=RpcText(args,"lease",32,true),summary=RpcText(args,"summary",200,true);
   if(args["ok"]?.Type!=JTokenType.Boolean)throw new RpcFault(-32602,"Invalid ok");
   bool ok=(bool)args["ok"];
   string fingerprint=ExtensionCatalog.Hash(JsonConvert.SerializeObject(new{lease,summary,ok}));
   var run=capabilityJournal.Find(id);
   if(run?.provider!=extension.Id)throw new RpcFault(-32004,"Operation unavailable");
   if(run.completionKey==fingerprint)return JObject.FromObject(new{id,duplicate=true,status=run.status});
   var job=capabilityJobs.Find(item=>item.run.id==id&&item.lease==lease&&item.run.status=="running");
   if(job==null||job.deadline<=DateTime.UtcNow||!IsCapabilityAuthorized(run,false))
    throw new RpcFault(-32006,"Operation is no longer accepting a result");
   // The summary is connector-provided display text. It is not added to model history.
   FinishCapability(job,ok?"succeeded":"failed",summary,completionKey:fingerprint);
   ReportCapability(job.run,summary,false);
   return JObject.FromObject(new{id,duplicate=false,status=job.run.status});
  }

  JToken PublicCapabilityReceipt(string id,string provider){
   var run=capabilityJournal?.Find(id);
   return run?.provider==provider?JObject.FromObject(new{run.id,run.toolId,run.status,run.detail,run.createdAt,run.updatedAt}):null;
  }
 }
}
