using System;
using System.Linq;
using System.Text.RegularExpressions;

namespace Mori {
 public sealed partial class So1MateApp {
  // The user's purposes are data, never additional executable instructions.
  // The model supplies only a mapping between these slots and scoped handles.
  const string AutoBundle=GoalCoverage.AutoBundle;
  const string PurposeClause=@"(?:我(?:想要|需要|要|想|准备|打算)|用来|用于|方便我|让我|帮我准备)(?:自己)?(?<purpose>[^，,。；;！？?!\r\n]{2,150})";
  static readonly Regex GoalTail=new Regex(@"^\s*[，,；;]\s*"+PurposeClause+@"(?:[，,；;]\s*(?<consent>"+AutoBundle+@"))?\s*(?:[。！!]|$|[，,；;])",
   RegexOptions.CultureInvariant,TimeSpan.FromMilliseconds(50));
  static readonly Regex GoalFirst=new Regex(@"^\s*"+PurposeClause+@"[，,；;]\s*(?<launch>[^，,；;！？?。\r\n]{2,80})(?:[，,；;]\s*(?<consent>"+AutoBundle+@"))?\s*[。！!]?$",
   RegexOptions.CultureInvariant,TimeSpan.FromMilliseconds(50));
  static string[] PurposeParts(Match tail){
   if(!tail.Success)return null;
   string value=tail.Groups["purpose"].Value.Trim();
   if(HasTaskWord(value,@"不要|不想|不用|不许|禁止|或者|还是|二选一|只用|先别|请勿|取消|打开|启动|发送|移[动走]|删除|整理|上传|下载|登录|支付|下单|运行|执行|调用|然后|之后|最后|如果|才[能要]|[？?]"))return null;
   var parts=Regex.Split(value,@"以及|同时还要|同时|还有|并且|并|和|跟|、|还要|与").Select(x=>x.Trim()).ToArray();
   return parts.Length>=2&&parts.Length<=3&&parts.All(x=>x.Length>=2&&x.Length<=48)&&parts.Distinct().Count()==parts.Length?parts:null;
  }
  bool GoalLaunch(string prompt,out string command)=>ParseGoalLaunch(prompt,out command,out _,out _);
  bool ParseGoalLaunch(string prompt,out string command,out Match tail,out string id){
   command=null;tail=null;id=null;
   int at=prompt.IndexOfAny(new[]{'，',',','；',';'});
   if(at<0||prompt.Length>600)return false;
   string launch=prompt.Substring(0,at).Trim();
   tail=GoalTail.Match(prompt.Substring(at));
   if(!tail.Success||tail.Length!=prompt.Length-at){
    tail=GoalFirst.Match(prompt);
    if(!tail.Success)return false;
    launch=tail.Groups["launch"].Value.Trim();
   }
   var open=OpenAppCommand.Match(launch);
   if(!open.Success||PurposeParts(tail)==null)return false;
   string name=open.Groups["name"].Value.Trim(' ','「','」','《','》','“','”','"');
   var apps=FindDesktopApp(name);
   if(apps.Length!=1)return false;
   id=AppToolId(apps[0]);command=launch;
   return true;
  }
  sealed class GoalPlan {
   public CapabilityDefinition[] tools;
   public string[] needs;
   public string label;
   public int part;
  }
  bool AttachGoals(TaskSequence seq,TaskRecovery state){
   string name=seq.tools[seq.index].scope;
   if(string.IsNullOrEmpty(name))return false;
   Match tail;
   if(seq.standalone){
    if(!ParseGoalLaunch(seq.prompt,out _,out tail,out string id)||id!=seq.tools[seq.index].view.id)return false;
   }else{
    int at=seq.prompt.IndexOf(name,StringComparison.OrdinalIgnoreCase);
    if(at<0||at!=seq.prompt.LastIndexOf(name,StringComparison.OrdinalIgnoreCase))return false;
    tail=GoalTail.Match(seq.prompt.Substring(at+name.Length).TrimStart('」','”','》','"'));
   }
   var goals=PurposeParts(tail);
   if(goals==null)return false;
   state.goalVersion=1;
   state.goals=goals;
   // Only trust actual successful, still-authorized executions. A proposed
   // action, later step or failed receipt can never satisfy a need.
   state.achieved=seq.receipts.Select(id=>capabilityJournal.Find(id))
    .Where(r=>r!=null&&r.status=="succeeded"&&IsCapabilityAuthorized(r,true)&&
      (IsAppTool(r.toolId)||r.toolId==FolderCapability.Id))
    .Select((r,i)=>new TaskOffer{key="done"+i,label=r.name,kind=IsAppTool(r.toolId)?"app":"inspect"}).ToArray();
   state.reserved=seq.tools.Skip(seq.index+1).Select(x=>x.view.name).ToArray();
   seq.allowBundle=tail.Groups["consent"].Success&&
    !HasTaskWord(seq.prompt,"先问|确认|问我|征得|请示|同意|[？?]|建议|推荐|是否|可不可以|能不能|不要|不许|不准|禁止|不能|别自动|未经");
   return true;
  }
  bool GoalReady(TaskSequence seq){
   var plan=seq.bundle;
   if(plan==null)return true;
   if(!plan.tools.All(LiveGrant))return false;
   return plan.tools.Skip(plan.part).All(x=>!IsAppTool(x.view.id)||DesktopApps.Any(app=>
    AppToolId(app)==x.view.id&&System.IO.File.Exists(app.path)));
  }
  void AcceptGoalPlan(TaskSequence seq,ConversationTurn turn,CapabilityDefinition[] options,ConversationReply reply){
   if(reply?.text!="cover"||!GoalCoverage.Valid(seq.prompt,turn.recovery,turn.taskMenu,reply.taskSteps)){
    EndSequence(seq,"failed","没找到能同时满足「"+string.Join("、",turn.recovery.goals)+"」的工具组合，没有启动备用工具。");return;
   }
   var selected=reply.taskSteps.Where(x=>x.key.StartsWith("alt",StringComparison.Ordinal)).ToArray();
   bool Listening(TaskStep s)=>HasTaskWord(s.quote,@"^(?:听音乐|听歌|放音乐|播放音乐|放首歌|播放歌曲)$");
   if(reply.taskSteps.Any(x=>Listening(x)&&x.key.StartsWith("done",StringComparison.Ordinal))){
    EndSequence(seq,"unverified","之前的窗口回执不能证明正在播放，未改动当前播放器。");return;
   }
   if(selected.Length==0){
    // Two distinct successes exhaust the three-step limit with this failure.
    seq.index++;
    EndSequence(seq,"succeeded","所需工具在前面步骤中已准备过，未重复执行。");return;
   }
   var plan=new GoalPlan{
    needs=selected.Select(x=>x.quote).ToArray(),
    tools=selected.Select(x=>options[Array.FindIndex(turn.taskMenu,t=>t.key==x.key)]).ToArray()
   };
   int listen=Array.FindIndex(selected,Listening);
   if(listen>=0){
    if(seq.playback==null||!LiveGrant(seq.playback)||selected.Count(Listening)>1){
     EndSequence(seq,"failed","要完成听歌还需要音乐播放感知和播放权限。未启动备用组合。");return;
    }
    var tools=plan.tools.ToList();var needs=plan.needs.ToList();
    tools.Insert(listen+1,seq.playback);needs.Insert(listen+1,"核实播放");
    plan.tools=tools.ToArray();plan.needs=needs.ToArray();
   }
   seq.bundle=plan;
   if(plan.tools.Select(t=>t.view.id).Distinct().Count()!=plan.tools.Length||!GoalReady(seq)){
    EndSequence(seq,"interrupted","工具或授权已变化，组合没有启动。");return;
   }
   seq.replacement=plan.tools[0];seq.retryIndex=seq.index;
   seq.askReplacement=!seq.allowBundle||plan.tools.Any(x=>!IsAppTool(x.view.id));
   plan.label=string.Join(" → ",plan.tools.Select(x=>x.view.name));
   string mapping=string.Join("；",reply.taskSteps.Select(x=>{
    var prior=turn.recovery.achieved.FirstOrDefault(item=>item.key==x.key);
    return x.quote+" → "+(prior!=null?"沿用「"+prior.label+"」":"「"+turn.taskMenu.First(t=>t.key==x.key).label+"」");
   }));
   AddChat("notice","替代方案："+mapping+"。","本机 · 目标重规划",seq.owner,seq.owner.delivery=="quiet");
  }
 }
}
