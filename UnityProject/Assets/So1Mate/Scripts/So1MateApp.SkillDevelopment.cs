using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Newtonsoft.Json;
using UnityEngine;

namespace Mori {
 public sealed partial class So1MateApp {
  sealed class BuildStep {
   public DelegateTicket ticket;
   public Task<SkillReport> task;
   public SkillReport result;
   public bool activating;
   public float until;
  }
  BuildStep devPending,skillPreview;
  bool devBusy=>devPending!=null;
  DateTime skillFocusStart;
  string skillFocusOwner;
  readonly Queue<SkillRequest> skillEvents=new();
  Task<SkillReport> skillDelivery;
  string skillKitPath;
  static Task<SkillReport> SkillCall(SkillRequest r){
   string exe=WorkerCall.CorePath;
   string input=JsonConvert.SerializeObject(r);
   return Task.Run(()=>{
    try{
     var result=JsonConvert.DeserializeObject<SkillReport>(WorkerCall.Run(exe,"--skill-v1",input,18000));
     if(result?.version==1)return result;
    }catch{}
    return new SkillReport{status="failed",detail="开发组件不可用或已超时。"};
   });
  }
  void SkillEvent(string topic,int value,string id,string owner){
   if(owner!=memory.CurrentPersonaId||string.IsNullOrEmpty(id)||string.IsNullOrEmpty(profileDirectory))return;
   skillKitPath??=Path.Combine(profileDirectory,"SkillLab-v1");
   if(!Directory.Exists(skillKitPath))return;
   if(skillEvents.Count>=128){Activity(Harness,"技能数据","已跳过","事件队列已满。");return;}
   skillEvents.Enqueue(new SkillRequest{version=1,op="event",directory=profileDirectory,persona=owner,
    at=DateTime.UtcNow.Ticks,topic=topic,value=value,eventId=id});
  }
  void SkillFocus(bool start){
   if(start){skillFocusStart=DateTime.UtcNow;skillFocusOwner=memory.CurrentPersonaId;return;}
   if(skillFocusStart==default)return;
   int minutes=(int)(DateTime.UtcNow-skillFocusStart).TotalMinutes;
   if(minutes>=1)SkillEvent("focus",Math.Min(1440,minutes),Guid.NewGuid().ToString("N"),skillFocusOwner);
   skillFocusStart=default;
  }
  void DevProgress(DelegateTicket t,string msg){
   Complete(t.receipt,"技能开发",msg);
   if(t.owner==currentResponse&&t.persona==memory.CurrentPersonaId)SetDesktopReply(msg,"DSH · 开发",2,true);
   TraceDelegate("skill "+msg);
  }
  void EndSkill(DelegateTicket t,string phase,string msg,bool show=true,ConversationReply performance=null){
   Complete(t.receipt,phase=="completed"?"已启用":phase=="cancelled"?"已取消":"未启用",msg);
   t.owner.status=phase;
   TraceDelegate("skill end "+phase+" "+msg);
   if(!show||t.persona!=memory.CurrentPersonaId||t.owner!=currentResponse)return;
   if(performance!=null&&!string.IsNullOrWhiteSpace(performance.text)&&!Settings.focus&&!mind.Quiet&&!QuietCompany&&!holdDialoguePose&&!carrying&&!dragging&&!ListeningNow){
    var plan=PlanGestures("");
    var target=widgets.Find(x=>x.owner==t.persona&&x.id==t.skill.id&&!x.close);
    if(target!=null)WatchWidget(target,t.owner.id);
    session.UseDisplayedReply(performance.text);
    speechDirective=null;
    ResolveDelivery(performance,plan,"",performance.text,true,true);
    DeliverModelLine(performance.text,"DSH · 技能",SelectDialogueAction(plan,performance),SelectDialogueExpression(plan,performance),plan,null,false);
    return;
   }
   session.UseDisplayedReply(msg);
   AddChat("notice",msg,"DSH · 技能",t.owner);
  }
  void ReceiveCode(DelegateTicket t,string status,string text,bool truncated){
   if(!CurrentDraft(t)||pendingQuestion!=null){EndSkill(t,"cancelled","已换对话或会话，未启用。",false);return;}
   if(status!="completed"||truncated||!devLink){EndSkill(t,"failed","未收到完整源码，开发已停止。");return;}
   DevProgress(t,"正在编译第 "+t.attempt+" 版并独立验收");
   devPending=new BuildStep{ticket=t,task=SkillCall(new SkillRequest{version=1,op="test",directory=profileDirectory,
    persona=t.persona,recipe=t.skill,code=text,attempt=t.attempt})};
  }
  void TickDevelopment(){
   TickWidgets();
   if(skillDelivery?.IsCompleted==true){
    var result=skillDelivery.Result;
    if(agentCheck)Debug.Log("P17 event "+result.status+" "+result.detail);
    if(result.status=="failed")Activity(Harness,"技能数据","未执行",result.detail);
    skillDelivery=null;
   }
   if(skillDelivery==null&&skillEvents.Count>0)skillDelivery=SkillCall(skillEvents.Dequeue());
   if(skillPreview!=null&&(!CurrentDraft(skillPreview.ticket)||Time.realtimeSinceStartup>=skillPreview.until)){ClearQuestion();return;}
   var w=devPending;if(w==null)return;
   var t=w.ticket;
   if(!w.activating&&(!CurrentDraft(t)||!devLink||pendingQuestion!=null)){AbortDevelopment();return;}
   if(!w.task.IsCompleted)return;
   if(w.result==null){w.result=w.task.Result;w.until=Time.realtimeSinceStartup+16;}
   var v=w.result;
   if(v.status=="retry"&&!w.activating&&t.attempt<3&&v.prompt?.Length<=5200){
    if(!delegateReady&&Time.realtimeSinceStartup<w.until)return;
    devPending=null;
    if(!delegateReady){EndSkill(t,"failed","开发会话忙，已停止修复。");return;}
    Complete(t.receipt,"需要修复",v.detail);
    t.attempt++;t.pulled=false;t.prompt=v.prompt;
    TraceDelegate("skill repair "+v.detail);
    QueueDelegate(t,false);return;
   }
   devPending=null;
   if(w.activating){if(v.status=="active"&&t.persona==memory.CurrentPersonaId)WidgetWindow(t.skill,"open");EndSkill(t,v.status=="active"?"completed":"failed",v.detail,true,v.status=="active"?v.performance:null);return;}
   if(v.status!="verified"||v.id!=t.skill.id||v.count!=t.skill.checks.Length||string.IsNullOrEmpty(v.token)){
    EndSkill(t,"failed",v.detail??"核验未通过。");return;
   }
   ClearQuestion();
   pendingQuestion=new PetQuestion{id=Guid.NewGuid().ToString("N"),prompt=v.detail,options=new[]{"启用技能","放弃"}};
   questionBody=v.detail;pagedReply=null;desktopExpanded=false;
   if(desktopEditing&&editorQuestionId==null)editorQuestionId=pendingQuestion.id;
   w.until=Time.realtimeSinceStartup+120;skillPreview=w;t.owner.status="awaiting_confirmation";
   Complete(t.receipt,"待确认","已通过独立复核，尚未启用。");
   AddChat("notice",v.detail,"DSH · 验收",t.owner,true);session.UseDisplayedReply(v.detail);
  }
  void DismissSkill(){
   var w=skillPreview;skillPreview=null;
   if(w==null)return;
   if(editorQuestionId==pendingQuestion?.id)editorQuestionId=null;
   EndSkill(w.ticket,"cancelled","已放弃，技能未启用。",false);
  }
  void AbortDevelopment(){
   if(skillPreview!=null)ClearQuestion();
   if(devPending==null||devPending.activating)return;
   var t=devPending.ticket;devPending=null;
   EndSkill(t,"cancelled","开发已中断，未启用。",false);
  }
  void AnswerSkill(string option){
   var w=skillPreview;skillPreview=null;var t=w.ticket;
   ClearQuestion();editorQuestionId=null;desktopReplyUntil=0;
   if(option!="first"||!CurrentDraft(t)||!devLink||Time.realtimeSinceStartup>=w.until){
    EndSkill(t,"cancelled","已放弃，技能未启用。");return;
   }
   DevProgress(t,"正在复查要启用的版本");
   devPending=new BuildStep{ticket=t,activating=true,task=SkillCall(new SkillRequest{version=1,op="activate",
    directory=profileDirectory,persona=t.persona,id=w.result.id,token=w.result.token})};
  }
 }
}
