using System;
using System.Collections.Generic;
using System.Linq;
using System.Collections;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using Newtonsoft.Json;

namespace Mori {
 public sealed partial class So1MateApp {
  // Only the manager form is launched. It cannot select an operation, skill,
  // storage directory or owner. Its pipe carries button input and view data.
  sealed class WidgetPort {
   public Process child;
   public string id,owner;
   public Task<string> input;
   public Task<SkillReport> output;
   public bool close,running;
   public string kind;
   public float touched;
   public WidgetExchange command;
   public string issuing;
   public void Touch(){touched=UnityEngine.Time.realtimeSinceStartup;}
   public void Send(string line){
    child.StandardInput.WriteLine(line);
    child.StandardInput.Flush();
   }
  }
  sealed class WidgetClick { public int value,revision; public string note,request,ack; public int[] visible,options; }
  sealed class WidgetExchange {
   public string key=Guid.NewGuid().ToString("N");
   public WidgetOrder order;
   public SkillReport delivered;
   public string answer;
   public ConversationReply confirmed;
   public ConversationTurn turn;
  }
  WidgetPort RecentWidget()=>widgets.Where(p=>!p.close&&p.owner==memory.CurrentPersonaId&&!p.child.HasExited&&
    UnityEngine.Time.realtimeSinceStartup-p.touched<240).OrderByDescending(p=>p.touched).FirstOrDefault();
  bool TimerCanReceiveStop(string prompt){
   // Explicit stop-body commands always retain the immediate interrupt path.
   return ChatBackendAvailable&&Settings.connection.provider=="deepseek"&&
    DialogueInterruption.IsOnlyStop(prompt)&&!System.Text.RegularExpressions.Regex.IsMatch(prompt,"动|说话")&&
    RecentWidget() is {kind:"timer",running:true};
  }
  IEnumerator DispatchWidget(ConversationTurn turn,ConversationResult result,Action done){
   var o=result.order;var persona=memory.CurrentPersonaId;
   var exchange=new WidgetExchange{order=o,turn=turn};
   var port=widgets.Find(p=>!p.close&&!p.child.HasExited&&p.owner==persona&&p.id==o.id);
   bool Current()=>session.Active==turn&&!turn.Cancellation.IsCancellationRequested&&currentResponse?.id==turn.traceId&&memory.CurrentPersonaId==persona;
   if(!Current())yield break;
   if(port==null&&o.verb=="read"){
    var query=SkillCall(new SkillRequest{version=1,op="inspect",order=o,directory=profileDirectory,persona=persona,id=o.id});
    while(!query.IsCompleted&&Current())yield return null;
    if(!Current())yield break;
    exchange.answer=query.Result.detail;
    if(query.Result.status=="read")exchange.confirmed=query.Result.performance;
   }else{
    if(port==null){
     WidgetWindow(new SkillRecipe{id=o.id,source=o.kind},"open");
     port=widgets.Find(p=>!p.close&&!p.child.HasExited&&p.owner==persona&&p.id==o.id);
    }
    if(port!=null&&port.command==null){
     port.command=exchange;
     WatchWidget(port,turn.traceId);
     try{port.Send("request "+exchange.key+" "+o.verb);}catch{port.close=true;}
     float end=UnityEngine.Time.realtimeSinceStartup+12;
     while(Current()&&port.command==exchange&&widgets.Contains(port)&&exchange.answer==null&&UnityEngine.Time.realtimeSinceStartup<end)yield return null;
     if(port.command==exchange)port.command=null;
    }
   }
   if(!Current())yield break;
   string line=exchange.answer??"没有拿到窗口的确认，先别当成已经办好了。";
   if(exchange.confirmed!=null&&!string.IsNullOrWhiteSpace(exchange.confirmed.text)){
    result.Reply=exchange.confirmed;line=result.Reply.text;
    if(port!=null)WatchWidget(port,turn.traceId);
   }else result.Reply.text=line;
   if(agentCheck)UnityEngine.Debug.Log("P19 outcome "+o.verb+" focus="+o.subject+" confirmed="+(exchange.confirmed!=null)+" cue="+result.Reply.performanceCue+" mode="+result.Reply.participation);
   if(result.History?.Length>0&&result.History[^1].role=="assistant")result.History[^1].content=line;
   result.Speech=exchange.confirmed!=null||o.voice?.mode=="silent"?o.voice:null;
   if(agentCheck)UnityEngine.Debug.Log("P18 widget "+o.verb+" ack="+(exchange.answer!=null)+" "+line);
   done();
  }
  WidgetPort workWindow;
  string workOwner;
  float workUntil,workBlend;
  UnityEngine.Vector2 workPoint;
  void WatchWidget(WidgetPort port,string owner){
   workWindow=port;workOwner=owner;workUntil=UnityEngine.Time.unscaledTime+1.45f;
  }
  void TaskGaze(ref UnityEngine.Vector2 gaze){
   bool live=workOwner!=null&&currentResponse?.id==workOwner&&UnityEngine.Time.unscaledTime<workUntil&&
    !dragging&&!carrying&&!ListeningNow&&!holdDialoguePose&&!Settings.focus&&!mind.Quiet&&!QuietCompany&&
    guidance==null&&!motions.ManualBusy&&!expressionPlayback.Manual&&!Flicking;
   if(live&&workWindow!=null){
    live=false;
    try{
     if(!workWindow.close&&!workWindow.child.HasExited&&workWindow.owner==memory.CurrentPersonaId){
      var handle=workWindow.child.MainWindowHandle;
      if(handle==IntPtr.Zero)workWindow.child.Refresh();
      if(GuideVisible(handle)&&!GuideMinimized(handle)&&GuideBounds(handle,out var b)){
       workPoint=desktop.ToOverlay((b.l+b.r)/2,(b.t+b.b)/2)/Scale;live=true;
      }
     }
    }catch(InvalidOperationException){}
   }else if(live){
    live=ProbeBox(out var target)&&probe?.reading?.kind=="selection";
    if(live)workPoint=target.center;
   }
   if(!live&&workOwner!=currentResponse?.id||dragging||carrying||Settings.focus||holdDialoguePose){workBlend=0;return;}
   if(live&&workBlend==0&&agentCheck)UnityEngine.Debug.Log("P19 gaze "+(workWindow==null?"selection":"window")+" target="+workPoint);
   workBlend=UnityEngine.Mathf.MoveTowards(workBlend,live?1:0,UnityEngine.Time.unscaledDeltaTime*(live?5:3));
   if(workBlend<=0)return;
   var delta=workPoint-DesktopHead();
   var targetGaze=new UnityEngine.Vector2(delta.x,-delta.y)/208;
   gaze=UnityEngine.Vector2.Lerp(gaze,UnityEngine.Vector2.ClampMagnitude(targetGaze,.85f),workBlend);
  }
  readonly List<WidgetPort> widgets=new();
  void WidgetWindow(SkillRecipe recipe,string action){
   if(recipe.source is not ("notes" or "timer")||recipe.id==null||recipe.id.Length!=32)return;
   try{
    var existing=widgets.Find(p=>p.id==recipe.id&&p.owner==memory.CurrentPersonaId&&!p.close&&!p.child.HasExited);
    if(action=="close"){if(existing!=null)existing.close=true;return;}
    if(action!="open")return;
    if(existing!=null){existing.Send("raise");return;}
    using var me=Process.GetCurrentProcess();
    var child=Process.Start(new ProcessStartInfo(ManagerPath,"--widget "+me.Id){
     UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,RedirectStandardOutput=true,
     StandardOutputEncoding=new UTF8Encoding(false)
    });
    var port=new WidgetPort{owner=memory.CurrentPersonaId,id=recipe.id,child=child,kind=recipe.source};port.Touch();
    widgets.Add(port);
    port.input=child.StandardOutput.ReadLineAsync();
   }catch{Say("未能打开小组件，请检查桌面管理程序。",5);}
  }
  void TickWidgets(){
   for(int i=widgets.Count-1;i>=0;i--){
    var port=widgets[i];
    try{
     if(!port.close&&port.owner==memory.CurrentPersonaId&&!port.child.HasExited){
      if(port.output!=null){
       if(!port.output.IsCompleted)continue;
       var state=port.output.Result;port.output=null;
       if(port.issuing!=null){
        var cmd=port.command;
        if(cmd!=null&&cmd.key==port.issuing){
         if(state.status=="widget"){state.receipt=cmd.key;cmd.delivered=state;}
         else cmd.answer=state.detail;
        }
        port.issuing=null;
       }
       if(state.status=="widget")port.running=state.kind=="timer"&&state.values[0]==1;
       if(state.notify&&state.status=="widget"){
        Activity(Harness,state.title,"到点",state.detail);
        if(!Settings.focus&&!mind.Quiet&&pendingQuestion==null&&!modelStatusLive.pending&&!desktopEditing)Say(state.detail,5);
       }
       port.Send(Convert.ToBase64String(Encoding.UTF8.GetBytes(JsonConvert.SerializeObject(state))));
       port.input=port.child.StandardOutput.ReadLineAsync();
       continue;
      }
      if(!port.input.IsCompleted)continue;
      string request=port.input.Result;
      if(request!=null&&request.Length<48000){
       var c=JsonConvert.DeserializeObject<WidgetClick>(Encoding.UTF8.GetString(Convert.FromBase64String(request)));
       var cmd=port.command;
       if(!string.IsNullOrEmpty(c.ack)){
        var delivered=cmd?.delivered;
        if(cmd?.key==c.ack&&delivered!=null&&c.revision==delivered.revision&&
           c.visible!=null&&delivered.values.SequenceEqual(c.visible)&&c.options!=null&&delivered.options.SequenceEqual(c.options)){
         port.Touch();cmd.answer=delivered.detail;cmd.confirmed=delivered.performance;
        }
        port.input=port.child.StandardOutput.ReadLineAsync();continue;
       }
       bool drive=!string.IsNullOrEmpty(c.request);
       if(drive&&(cmd?.key!=c.request||cmd.turn!=session.Active||cmd.turn.Cancellation.IsCancellationRequested||cmd.delivered!=null)){
        port.Send(Convert.ToBase64String(Encoding.UTF8.GetBytes(JsonConvert.SerializeObject(new SkillReport{version=1,status="failed",detail="对话已变化，未执行。"}))));
        port.input=port.child.StandardOutput.ReadLineAsync();continue;
       }
       if(c.value!=0)port.Touch();
       port.issuing=drive?c.request:null;
       port.output=SkillCall(new SkillRequest{version=1,op=drive?"drive":"widget",order=drive?cmd.order:null,directory=profileDirectory,persona=port.owner,
        id=port.id,value=c.value,revision=c.revision,note=c.note});
       continue;
      }
     }
    }catch{Activity(Harness,"小组件","连接中断","请重新打开技能。");}
    widgets.RemoveAt(i);
    try{port.child.StandardInput.Close();port.child.Dispose();}catch{}
   }
  }
 }
}