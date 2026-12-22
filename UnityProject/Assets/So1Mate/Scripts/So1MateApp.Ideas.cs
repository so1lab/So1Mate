using System;
using System.Collections;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

namespace Mori {
 public sealed partial class So1MateApp {
  CancellationTokenSource planWorker;
  bool SupportsIdeas=>LifeEnabled&&emotionCore.LifeIdeas&&emotionCore.LifeGoals;
  bool IdeasEnabled=>SupportsIdeas&&!Settings.disableIdeas;
  bool ModelIdeas=>IdeasEnabled&&Settings.modelIdeas&&!SelfManagedChat&&hasApiKey&&
   Settings.connection is {enabled:true,provider:"deepseek",includeMemory:true};
  bool IdeaBudget=>Settings.ideaNextUtc<=DateTime.UtcNow.Ticks&&(Settings.ideaDay!=ShareDay||Settings.ideaCount<3);
  bool CanPlanNow=>ModelIdeas&&IdeaBudget&&planWorker==null&&ShareMoment&&ShareDesktop()&&!sharingNow;
  string IdeaStatus(){
   if(!SupportsIdeas)return null;
   if(!IdeasEnabled)return "已关闭组合活动，原有单项活动不变。";
   if(!Settings.modelIdeas)return "仅在本机安排活动，不消耗模型用量。";
   if(!ModelIdeas)return "正在用本地规划。请连接 DeepSeek 并开启使用相关记忆。";
   if(planWorker!=null)return "正在请 DeepSeek 选择合适的活动。";
   return "今日模型规划 "+(Settings.ideaDay==ShareDay?Settings.ideaCount:0)+" / 3 次"+(IdeaBudget?"，有合适的机会才会请求。":"，间隔期间使用本地规划。");
  }
  void CancelPlanning(){
   if(planWorker!=null&&!planWorker.IsCancellationRequested)planWorker.Cancel();
  }
  void ReturnIdea(CoreEvent source,string ticket,string outcome,IdeaProposal proposal=null){
   var ev=Observe("idea",ticket);
   ev.persona=source.persona;ev.avatar=source.avatar;ev.outcome=outcome;ev.proposal=proposal;
   emotionCore.Send(ev,r=>AcceptLifeView(ev,r));
  }
  void PlanLife(CoreEvent e,IdeaOffer offer){
   if(offer==null||offer.ticket!=e.id||!Current(e)||CurrentLifeView?.idea?.id!=e.id)return;
   if(!e.life.canPlan||!CanPlanNow||!CanChooseLife){ReturnIdea(e,e.id,"cancel");return;}
   if(Settings.ideaDay!=ShareDay){Settings.ideaDay=ShareDay;Settings.ideaCount=0;}
   Settings.ideaCount++;Settings.ideaNextUtc=DateTime.UtcNow.AddMinutes(45).Ticks;
   try{memory.Save();}catch(Exception){ReturnIdea(e,e.id,"local");return;}
   var job=new ModelJob{planLife=true,idea=offer,persona=e.persona,directory=profileDirectory,
      context=memory.CurrentPersona.SelfDescription(),avatarRoleNote=memory.Avatar(Settings.avatarId)?.notes?.role,
      profile=Settings.connection};
   StartCoroutine(RequestIdea(e,JsonUtility.ToJson(job),chatRevision));
  }
  IEnumerator RequestIdea(CoreEvent e,string payload,int revision){
   using var source=new CancellationTokenSource();
   planWorker=source;
   string outcome="local";
   IdeaProposal proposal=null;
   bool Safe()=>!source.IsCancellationRequested&&Current(e)&&ModelIdeas&&CurrentLifeView?.idea?.id==e.id&&
    CurrentLifeView.idea.phase=="planning"&&chatRevision==revision&&ShareMoment&&ShareDesktop();
   try{
    string core=WorkerCall.CorePath;
    var task=Task.Run(()=>WorkerCall.Run(core,"--model",payload,15000,source.Token));
    float check=0;
    while(!task.IsCompleted){
     if(Time.unscaledTime>=check){
      if(!Safe())CancelPlanning();
      check=Time.unscaledTime+.25f;
     }
     yield return null;
    }
    if(task.IsFaulted)_=task.Exception;
    if(!Safe()){outcome="cancel";yield break;}
    if(task.IsCanceled||task.IsFaulted)yield break;
    ModelWireResult response=null;
    try{response=JsonUtility.FromJson<ModelWireResult>(task.Result);}catch(ArgumentException){}
    if(response==null||response.version!=1||response.status!=200||!string.IsNullOrEmpty(response.error)||
      string.IsNullOrEmpty(response.reply?.proposal?.aim))yield break;
    proposal=response.reply.proposal;outcome="proposal";
    if(testingIdeas)Debug.Log("IDEAS model "+JsonUtility.ToJson(proposal)+" usage="+response.input+"/"+response.output);
   }finally{
    planWorker=null;
    ReturnIdea(e,e.id,outcome,proposal);
   }
  }
  void StopIdeaBody(){
   var a=living;
   if(a==null||!a.choice.planned)return;
   if(a.choice.kind=="window"&&perched&&perchedWindow==a.window&&!dragging)ReturnGround();
   if(a.choice.kind=="sit"&&ambientDesktopRest&&a.body==activity)InterruptDesktopRest("已结束组合活动");
   if(a.body!=null&&a.body==activity)EndActivity("changed");
   FinishLife("finished","这项安排已停止");
  }
  string ManageIdea(ControlRequest request){
   if(!SupportsIdeas||request.id!=memory.CurrentPersonaId)throw new InvalidOperationException("请刷新角色的生活页。");
   var v=CurrentLifeView?.idea;
   bool running=!string.IsNullOrEmpty(v?.id)&&v.phase!="closed";
   if(request.extra=="drop"){
    if(!running||request.text!=v.id)throw new InvalidOperationException("这个打算已经结束。");
   }else if(request.extra=="enabled")Settings.disableIdeas=!request.flag;
   else if(request.extra=="cloud")Settings.modelIdeas=request.flag;
   else throw new InvalidOperationException("未知的生活设置。");
   if(request.extra!="drop")memory.Save();
   if(request.extra=="drop"||!IdeasEnabled||request.extra=="cloud"&&!request.flag&&v?.phase=="planning"){
    CancelPlanning();
    if(running){ReturnIdea(Observe("idea"),v.id,"drop");StopIdeaBody();}
   }
   return request.extra=="drop"?"已取消这次安排。":IdeaStatus();
  }
 }
}
