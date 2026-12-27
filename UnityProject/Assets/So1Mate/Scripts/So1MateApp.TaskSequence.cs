using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace Mori {
 public sealed partial class So1MateApp {
  // The Core chooses order and predicates. Only this process holds grants
  // and observes completion. A sequence is never replayed after a restart.
  sealed class TaskSequence {
   public bool discard;
   public ResponseRecord owner;
   public TaskStep[] steps;
   public CapabilityDefinition[] tools;
   public int index;
   public string active,stop;
   public DateTime deadline;
   public readonly List<string> receipts=new();
   public string ending;
   public string prompt,failedRun;
   public CapabilityDefinition[] reserves;
   public CapabilityDefinition replacement;
   public CapabilityDefinition playback;
   public int retryIndex=-1;
   public bool askReplacement,standalone;
   public GoalPlan bundle;
   public bool allowBundle;
   public System.Threading.CancellationTokenSource planning;
   public string connection;
   public DateTime recoveryDeadline;
  }
  TaskSequence taskSequence,lastSequence;
  bool IsSequenceRun(CapabilityRun run)=>run!=null&&taskSequence!=null&&taskSequence.active==run.id;
  static bool HasTaskWord(string text,string pattern)=>Regex.IsMatch(text,pattern,RegexOptions.CultureInvariant,TimeSpan.FromMilliseconds(50));
  static bool WantsPlayback(string text)=>!string.IsNullOrEmpty(text)&&HasTaskWord(text,@"播放音乐|恢复播放|继续播放|开始播放|播放歌曲|放点音乐|放首歌")&&
   !HasTaskWord(text,@"(?:不要|不用|别|停止|暂停|不许|禁止|怎么|如何|不能|不想).{0,8}(?:播放|放点|放首)|[?？]");
  bool IsCompoundRequest(string prompt){
   if(string.IsNullOrWhiteSpace(prompt)||prompt.StartsWith(AttachmentMarker,StringComparison.Ordinal))return false;
   if(GoalLaunch(prompt,out _))return false;
   // The sequence planner owns real desktop targets. Verbs such as "open"
   // and "organize" alone don't imply use of a Windows capability.
   if(Settings.connection?.agentRuntime=="dsh"&&!IsUnreadRequest(prompt)&&!WantsPlayback(prompt)&&
      !HasTaskWord(prompt,"文件夹|目录|新增文件|分类移动|移动计划|邮箱|邮件|切歌|换歌|换一首|下一首|上一首|换首|切一首|启动应用|打开应用|插件|扩展")&&
      !DesktopApps.Any(a=>AppLabels(a).Any(label=>!string.IsNullOrWhiteSpace(label)&&
       prompt.IndexOf(label,StringComparison.OrdinalIgnoreCase)>=0))&&
      !(extensions?.Entries.Any(e=>e.enabled&&e.manifest.tools?.Any(t=>!string.IsNullOrEmpty(t.name)&&
       prompt.Contains(t.name))==true)??false))return false;
   // This is only a routing hint, never approval to execute anything.
   int kinds=0;
   if(HasTaskWord(prompt,"文件夹|目录|新增文件")&&(!HasTaskWord(prompt,"整理|归类|分类移动")||
    HasTaskWord(prompt,"检查|清点|查看|统计|新增|扫一遍|看看|查查")))kinds++;
   // Distinguish organizing ideas from a filesystem plan. Keep ambiguous compound requests on the permission path.
   bool writing=HasTaskWord(prompt,"知识库|笔记|思路|技巧|成文|学习|经验|提纲|话术|方法|要点|网页|总结")&&
    !HasTaskWord(prompt,"文件|目录|桌面|下载|磁盘|硬盘|照片|演示整理|分类移动");
   if(!writing&&HasTaskWord(prompt,"整理|归类|分类移动"))kinds++;
   if(HasTaskWord(prompt,"邮件|邮箱|未读"))kinds++;
   if(HasTaskWord(prompt,"切歌|换歌|换一首|下一首|上一首|换首|切一首"))kinds++;
   if(WantsPlayback(prompt))kinds++;
   if(HasTaskWord(prompt,"打开|启动|开启应用|拉起|调出|叫出来"))kinds++;
   if(HasTaskWord(prompt,"插件|扩展")||extensions!=null&&extensions.Entries.Any(e=>e.enabled&&e.manifest.tools?.Any(t=>
    !string.IsNullOrEmpty(t.name)&&prompt.Contains(t.name))==true))kinds++;
   bool joined=HasTaskWord(prompt,"然后|接着|之后|顺便|完了?再|再帮|最后|并且|同时|接下来|如果|要是|若有|新增.{0,6}就|没有.{0,6}就|先.{1,100}再|[，,；;、\\n]|以及");
   return kinds>=2&&(joined||HasTaskWord(prompt,"再|并|和|还要|也帮|接下来|完|后就|随后"))||
     kinds>0&&joined&&Regex.Matches(prompt,"打开|启动(?!失败)|查看|检查|整理|查询|上一首|下一首|切歌|清点|查查|统计|预览|换首|调用").Count>=2||
    kinds>0&&HasTaskWord(prompt,"打开|启动")&&DesktopApps.Count(a=>!string.IsNullOrEmpty(a.name)&&prompt.Contains(a.name))>1;
  }
  CapabilityDefinition[] SequenceCatalog(string text)=>CapabilityCatalog().Where(x=>x.view.available&&x.view.approved&&
   !string.IsNullOrEmpty(x.grantId)&&(!IsAppTool(x.view.id)||DesktopApps.Any(a=>AppToolId(a)==x.view.id&&
    AppLabels(a).Any(label=>!string.IsNullOrWhiteSpace(label)&&text.IndexOf(label,StringComparison.OrdinalIgnoreCase)>=0))))
   .OrderByDescending(x=>IsDesktopTool(x.view.id)||x.view.id==FolderCapability.Id||x.view.id==MailUnreadTool||text.Contains(x.view.name)).Take(16).ToArray();
  static TaskOffer SequenceOffer(CapabilityDefinition tool,int n)=>new TaskOffer{key="t"+n,label=tool.view.name,kind=tool.view.id switch{
    FolderCapability.Id=>"inspect",OrganizeTool=>"organize",MailUnreadTool=>"mail",NextTrackTool=>"next",PreviousTrackTool=>"previous",PlayTool=>"play",
   _=>IsAppTool(tool.view.id)?"app":"plugin"}};
  bool ValidSequenceTarget(CapabilityDefinition tool,string words){
   var id=tool.view.id;
   if(IsAppTool(id))return RequestedAppTool(words)==id;
   return id switch{
    NextTrackTool=>HasTaskWord(words,"下一首|切歌|换歌|换一首|换首|切一首|跳过"),
    PreviousTrackTool=>words.Contains("上一首"),
    PlayTool=>WantsPlayback(words)||words=="播放",
    OrganizeTool=>HasTaskWord(words,"整理|归类|分类|移动计划"),
    FolderCapability.Id=>HasTaskWord(words,"目录|文件夹|新增文件"),
    MailUnreadTool=>HasTaskWord(words,"邮件|邮箱|未读"),
    _=>true // third-party tools always require a separate user confirmation
   };
  }
  bool LiveGrant(CapabilityDefinition original){
   var live=FindCapability(original.view.id);
   return live?.view.available==true&&live.view.approved&&!string.IsNullOrEmpty(original.grantId)&&
    live.grantId==original.grantId&&live.view.name==original.view.name;
  }
  string ValidateSequence(ConversationTurn turn,CapabilityDefinition[] offered,TaskStep[] steps,out CapabilityDefinition[] chosen){
   chosen=null;
   const string unclear="没能确认全部步骤和条件，我还没执行。请明确要做哪些操作以及先后顺序。";
   if(taskSequence!=null||operationSuggestion!=null)return "另一项任务还在处理，这组没有启动。";
   if(WantsPlayback(turn.Prompt)&&!offered.Any(x=>x.view.id==PlayTool))
    return "请先在「能力与扩展」开启音乐播放感知和允许播放或恢复音乐。这组还未执行。";
   if(steps==null||steps.Length<2||steps.Length>3||turn.taskMenu.Length!=offered.Length){
    if(HasTaskWord(turn.Prompt,"邮件|邮箱|未读")&&!offered.Any(x=>x.view.id==MailUnreadTool))
     return "未读邮件查询没有授权或连接离线，整组都还没执行。";
    return unclear;
   }
   var list=new List<CapabilityDefinition>();
   int pos=0;
   foreach(var step in steps){
    if(step==null||string.IsNullOrWhiteSpace(step.quote)||step.quote.Length>140)return unclear;
    int at=turn.Prompt.IndexOf(step.quote,pos,StringComparison.Ordinal);
    if(at<0)return unclear;
    pos=at+step.quote.Length;
    int i=Array.FindIndex(turn.taskMenu,t=>t.key==step.key);
    if(i<0||list.Contains(offered[i])||!ValidSequenceTarget(offered[i],step.quote))return unclear;
    if(!LiveGrant(offered[i]))return "授权或连接已变化，整组都还没有执行。";
    if(step.when!="success"&&(step.when is not ("added" or "unchanged")||list.LastOrDefault()?.view.id!=FolderCapability.Id))return unclear;
    if(list.LastOrDefault()?.view.id==OrganizeTool)return unclear;
    list.Add(offered[i]);
   }
   if(!TaskConditions.Consistent(turn.Prompt,steps.FirstOrDefault(s=>s.when!="success")?.when))return unclear;
   if(WantsPlayback(turn.Prompt)!=list.Any(x=>x.view.id==PlayTool))return unclear;
   if(list.Any(x=>MediaTool(x.view.id))&&HasTaskWord(turn.Prompt,"打开|启动")&&
      !list.TakeWhile(x=>!MediaTool(x.view.id)).Any(x=>IsAppTool(x.view.id)))return unclear;
   if(list.Any(x=>IsAppTool(x.view.id))&&!HasTaskWord(turn.Prompt,"打开|启动|开启|拉起|调出|叫出来"))return unclear;
   if(list.Any(x=>x.view.id==FolderCapability.Id)&&list.Any(x=>x.view.id==OrganizeTool)&&
    !string.Equals(capabilityJournal.Folder.path,DesktopOperations.folderPath,StringComparison.OrdinalIgnoreCase))
    return "检查和整理授权给了不同目录，没执行。请先核对两个目录。";
   string intent=Regex.Replace(turn.Prompt,@"(?:不要|不用|请勿|不许|别|禁止|不准)换(?:其他|别的|同类)(?:应用|软件|工具|程序)(?=[，,；;。]|$)","");
   if(HasTaskWord(intent,@"(?:不要|不用|请勿|不许|别|禁止|不准).{0,8}(?:执行|查|整理|归类|打开|启动|切歌|换歌|下一首|上一首)|假设|举例|如何|教程|怎么做|怎么才能|能不能教|否则|假如|只整理新增"))return unclear;
   chosen=list.ToArray();return null;
  }
  void StartTaskSequence(ConversationTurn turn,CapabilityDefinition[] offered,TaskStep[] steps){
   var problem=ValidateSequence(turn,offered,steps,out var chosen);
   if(problem!=null){
    currentResponse.status="not_started";currentResponse.goal="tool_plan";currentResponse.detail=problem;
    session.UseDisplayedReply(problem);ShowChatLine(problem,"本机 · 任务");return;
   }
   var seq=taskSequence=new TaskSequence{owner=currentResponse,tools=chosen,steps=steps,deadline=DateTime.UtcNow.AddMinutes(6)};
   CaptureRecoveryScope(seq,turn.Prompt);
   string plan=string.Join(" → ",chosen.Select((tool,i)=>(steps[i].when=="added"?"有新增才":steps[i].when=="unchanged"?"没有新增才":"")+
    (tool.view.id==OrganizeTool?"预览整理清单":tool.view.name)));
   string message="计划："+plan+"。可说「取消任务」。";
   currentResponse.goal="tool_plan";currentResponse.status="queued";
   session.UseDisplayedReply("已接收多步任务，执行状态以本机回执为准。");
   AddChat("notice",message,"本机 · 分步执行",seq.owner,seq.owner.delivery=="quiet");
   TickTaskSequence();
  }
  string SequenceSummary(TaskSequence seq){
   var lines=new List<string>();
   foreach(string id in seq.receipts){
    var run=capabilityJournal.Find(id);
    if(run==null||!IsCapabilityAuthorized(run,false)){lines.Add("一项回执已失效或撤权。");continue;}
    string detail=run.toolId==OrganizeTool&&run.status=="awaiting_confirmation"?"正在等你确认清单，尚未移动。":Limit(run.detail,150);
    bool alternate=!string.IsNullOrEmpty(run.replaces);
    if(alternate&&seq.bundle!=null){
     int part=Array.FindIndex(seq.bundle.tools,x=>x.view.id==run.toolId);
     lines.Add((part<0?"替代工具":seq.bundle.needs[part])+"："+detail);
    }else if(alternate&&IsAppTool(run.toolId)&&run.status=="succeeded")
     lines.Add("备用应用："+detail);
    else lines.Add((alternate?"备用工具 · ":"")+(IsAppTool(run.toolId)&&run.status=="succeeded"?detail:run.name+"："+detail));
   }
   if(!string.IsNullOrEmpty(seq.ending))lines.Add(seq.ending);
   else if(seq.planning!=null)lines.Add("正在核对可替代的工具。");
   else if(taskSequence==seq&&seq.active==null&&seq.index<seq.tools.Length)lines.Add("下一步："+(seq.replacement??seq.tools[seq.index]).view.name);
   return string.Join("\n",lines);
  }
  void EndSequence(TaskSequence seq,string status,string reason){
   CancelRecovery(seq);
   seq.ending=reason;taskSequence=null;
   if(seq.discard)return;
   lastSequence=seq;
   seq.owner.status=status;seq.owner.goal="tool_plan";
   seq.owner.detail="共 "+seq.steps.Length+" 步，已完成 "+seq.index+" 步。";
   chatHistoryDirty=Settings.saveLocalConversation;chatRevision++;
   if(seq.owner.personaId!=memory.CurrentPersonaId)return;
   if(!seq.standalone&&currentResponse==seq.owner)session.UseDisplayedReply(seq.owner.detail+"任务状态："+status+"。具体结果以本机回执为准。");
   AddChat("assistant",SequenceSummary(seq),"能力结果 · 分步任务",seq.owner,
    seq.owner!=currentResponse||ReportSurfaceBusy||seq.owner.delivery=="quiet");
  }
  void StopSequence(TaskSequence seq,string reason){
   seq.stop=reason;
   CancelRecovery(seq);
   var job=capabilityJobs.Find(x=>x.run.id==seq.active);
   if(job==null)return;
   if(job.organizing!=null){job.cancellation.Cancel();return;}
   if(job.run.status=="running"&&job.scan==null&&job.desktopTask==null&&job.evidence==null)return;
   FinishCapability(job,"cancelled",reason);
  }
  bool HandleSequenceControl(string text){
   string cmd=text.TrimEnd('。','！','？','!','?');
   if(cmd is "取消任务" or "停止任务" or "取消这组任务" or "后面的不用做了" or "不要继续执行了"){
    if(session.Active?.taskMenu!=null){CancelModelRequest(false);ClearQuestion();AddChat("user",text,"你");ShowChatLine("已取消规划，没有发起操作。","本机 · 任务");return true;}
    if(taskSequence==null)return false;
    StopSequence(taskSequence,"任务已取消，不再启动后续步骤。");
    AddChat("user",text,"你");ShowChatLine("已停止后续步骤。已发出的操作以回执为准。","本机 · 任务");return true;
   }
   var seq=taskSequence??lastSequence;
   if(seq==null||seq.owner.personaId!=memory.CurrentPersonaId||!HasTaskWord(cmd,@"^(?:刚才|上次|这次|那组|这组|刚刚|之前|我的|的|那|帮我|看看|请|说说|一下)*(?:任务|几步|那几件事|几件事|分步任务)(?:的|都|现在|做到|执行|办得|进度|结果|状态|怎么样|哪一步|做完|完成|办完|了|吗|呢|怎样|如何|还剩|几步|到|哪|到哪)+$"))return false;
   string summary=SequenceSummary(seq);
   if(taskSequence==null)AddChat("user",text,"你");
   else AddChat("notice",text,"你",seq.owner,true);
   AddChat("assistant",summary,"能力结果 · 分步任务",taskSequence==null?currentResponse:seq.owner);
   return true;
  }
  void TickTaskSequence(){
   var seq=taskSequence;if(seq==null)return;
   try{
    if(seq.stop==null&&seq.active!=null&&capabilityJobs.Any(j=>j.run.id==seq.active&&j.run.status is "queued" or "awaiting_confirmation")&&
       !SequenceGrants(seq))StopSequence(seq,seq.bundle!=null&&!GoalReady(seq)?"组合中的工具不可用或授权已变化，未继续执行。":"授权或连接已改变，剩余未执行。");
    if(seq.stop==null&&(currentResponse!=seq.owner||seq.owner.personaId!=memory.CurrentPersonaId||
       DateTime.UtcNow>=seq.deadline||capabilityJournal?.Available!=true))
     StopSequence(seq,"对话、角色或可用状态改变，后续未执行。");
    if(seq.planning!=null){
     if(!RecoveryCurrent(seq)||DateTime.UtcNow>=seq.recoveryDeadline)
      EndSequence(seq,"interrupted","替代方案已过期或授权发生变化，后续未执行。");
     return;
    }
    if(seq.active!=null){
     var run=capabilityJournal.Find(seq.active);
     if(run==null||CapabilityJournal.Pending(run)&&!capabilityJobs.Any(j=>j.run.id==seq.active)){
      EndSequence(seq,"interrupted","没有可核对的回执，停止后续步骤。");return;
     }
     if(CapabilityJournal.Pending(run))return;
     seq.active=null;
     if(run.status!="succeeded"){
      if(TryRecoverStep(seq,run))return;
      EndSequence(seq,run.status,seq.bundle!=null&&seq.index==seq.retryIndex?
       "组合已停止，完成 "+seq.bundle.part+"/"+seq.bundle.tools.Length+" 项，未再启动其他工具。":
       seq.index+1==seq.steps.Length?null:run.status=="unverified"?"结果尚未确认，后续步骤没有执行。":"本步未完成，后续步骤没有执行。");return;
     }
     if(seq.bundle!=null&&seq.index==seq.retryIndex&&++seq.bundle.part<seq.bundle.tools.Length){
      seq.replacement=seq.bundle.tools[seq.bundle.part];
      seq.askReplacement=false;
      return;
     }
     seq.index++;
     if(seq.index==seq.steps.Length){EndSequence(seq,"succeeded",null);return;}
     if(seq.stop!=null){EndSequence(seq,"cancelled",seq.stop);return;}
     var condition=seq.steps[seq.index].when;
     if(condition!="success"&&condition!=run.observation){
      EndSequence(seq,"skipped",run.observation=="baseline"?"这次只建立了基线，无法判断新增，后续未执行。":"未满足条件，后续未执行。");return;
     }
     return; // one frame to accept cancellation before dispatching the next tool
    }
    if(seq.stop!=null){EndSequence(seq,"cancelled",seq.stop);return;}
    if(operationSuggestion!=null||!SequenceGrants(seq)){
     EndSequence(seq,"interrupted","授权、确认或连接状态有变化，剩余未执行。");return;
    }
    bool replacement=seq.index==seq.retryIndex;
    var tool=replacement?seq.replacement:seq.tools[seq.index];
    string id=tool.view.id;
    bool ask=replacement?seq.askReplacement:!IsDesktopTool(id)&&id!=FolderCapability.Id;
    bool grouped=replacement&&seq.bundle!=null;
    var receipt=StartCapability(id,"model",ask,
     "seq-"+seq.owner.id+"-"+seq.index+(grouped?"-g"+seq.bundle.part:replacement?"-alt":""),tool.grantId,replacement?seq.failedRun:null,grouped);
    seq.active=receipt.id;seq.receipts.Add(receipt.id);
    if(receipt.status=="awaiting_confirmation"){
     operationSuggestion=id==OrganizeTool?OrganizeSuggestion(receipt):new OperationSuggestion{id=id,receiptId=receipt.id,label=grouped?seq.bundle.label:receipt.name+" · "+receipt.scope};
     string message=grouped?seq.tools[seq.index].scope+" 没有正常打开。要按这个方案执行吗？\n"+seq.bundle.label:
      replacement?seq.tools[seq.index].scope+" 没有正常打开。改用「"+receipt.scope+"」吗？":
      "第 "+(seq.index+1)+"/"+seq.steps.Length+" 步，"+(id==OrganizeTool?"请先查看整理清单，确认前不会移动文件。":"请确认是否执行「"+receipt.name+"」。");
     AddChat("assistant",message,"本机 · 待确认",seq.owner);
    }
   }catch(Exception ex)when(ex is IOException or InvalidOperationException or ArgumentException or UnauthorizedAccessException){
    EndSequence(seq,"interrupted","当前步骤无法启动或核实，剩余未执行。");
   }
  }
 }
}
