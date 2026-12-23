using System;
using System.Collections;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;

namespace Mori {
 internal sealed class ModelConnection : IConversationBackend {
  readonly Func<string> directory,persona;
  internal static string PipeScope(string home,string identity,ModelProfile profile)=>
   home+"\n"+identity+"\n"+JsonUtility.ToJson(profile);
  public ModelConnection(Func<string> directory,Func<string> persona){this.directory=directory;this.persona=persona;}
  public IEnumerator Ask(ModelProfile profile,ConversationTurn turn,Action<ConversationResult> finished){
   var timer=System.Diagnostics.Stopwatch.StartNew();
   bool vision=turn.screens!=null;
   var job=new ModelJob{speechProtocol=1,traceId=turn.traceId,turnId=turn.traceId,batchId=turn.batchId,inputRevision=turn.inputCount,parentId=turn.parentId,vision=vision,screens=turn.screens,performanceV2=turn.performanceV2,profile=profile,prompt=turn.Prompt,context=turn.Context,history=turn.History,test=turn.Test,afterChoice=turn.AfterChoice,
    attachment=turn.Prompt.StartsWith("【用户提供的附件资料】",StringComparison.Ordinal),directory=directory(),persona=persona()};
   job.hearing=turn.hearing;
   job.agentDelegate=turn.delegateSession!=null;
   job.agentReceipts=turn.agentReceipts;
   job.agentLastStatus=turn.agentLastStatus;job.agentIssue=turn.agentIssue;job.agentPending=turn.agentPending;
   job.agentPick=turn.agentPick;
   job.agentFocus=turn.agentFocus;
   job.agentCanRevise=turn.agentCanRevise;
   job.growthState=turn.growthState;job.growthAvatar=turn.growthAvatar;
   job.taskMenu=turn.taskMenu;job.selfChoices=turn.selfChoices;job.aesthetic=turn.aesthetic;job.valueLedger=turn.valueLedger;job.relationshipLedger=turn.relationshipLedger;job.promiseLedger=turn.promiseLedger;job.world=turn.world;
   job.recovery=turn.recovery;
   if(vision&&profile.includeMemory){
    job.personaDescription=turn.personaDescription;job.avatarRoleNote=turn.avatarRoleNote;
   }
   var frames=turn.Progress==null?null:new System.Collections.Concurrent.ConcurrentQueue<string>();
   if(frames!=null){job.liveProtocol=1;job.prepareAudio=turn.prepareAudio;}
   string payload=JsonUtility.ToJson(job);
   if(job.agentDelegate&&Environment.GetEnvironmentVariable("SO1MATE_QA_DELEGATE")!=null){
    var serialized=Newtonsoft.Json.Linq.JObject.Parse(payload);
    Debug.Log("DSH TASK wire delegate="+serialized["agentDelegate"]+" revision="+serialized["inputRevision"]+
      " idea="+serialized["idea"]?.Type+" recovery="+serialized["recovery"]?.Type);
   }
   job.screens=null;turn.screens=null;
   string core=WorkerCall.CorePath;
   bool pipe=turn.useModelPipe&&job.liveProtocol==1&&job.performanceV2&&job.prepareAudio&&!vision&&
    !job.test&&!job.attachment&&!job.afterChoice&&profile?.provider=="deepseek"&&!string.IsNullOrWhiteSpace(job.turnId);
   string scope=PipeScope(job.directory,job.persona,profile);
   var task=System.Threading.Tasks.Task.Run(()=>WorkerCall.RunModel(core,vision?"--vision":"--model",payload,turn.Test?35000:50000,
    turn.Cancellation,frames==null?null:frames.Enqueue,scope,pipe?job.turnId:null));
   void DrainProgress(){
    while(frames!=null&&!turn.Cancellation.IsCancellationRequested&&frames.TryDequeue(out var line)){
     ModelProgress frame;
     try{frame=JsonUtility.FromJson<ModelProgress>(line);}catch(ArgumentException){continue;}
     if(frame?.version==1&&frame.turn==turn.traceId&&frame.revision==turn.inputCount)turn.Progress(frame);
    }
   }
   while(!task.IsCompleted){
    DrainProgress();
    yield return null;
   }
   var result=new ConversationResult{Milliseconds=(int)timer.ElapsedMilliseconds};
   if(task.IsFaulted){_=task.Exception;result.Error="模型执行组件未能完成请求，请检查本地服务或重试。";}
   if(turn.Cancellation.IsCancellationRequested||task.IsCanceled)yield break;
   if(result.Error==null){
    try{
     var wire=JsonUtility.FromJson<ModelWireResult>(task.Result);
     if(turn.hearing!=null&&Environment.GetEnvironmentVariable("SO1MATE_QA_LISTEN")!=null)
      Debug.Log($"HEARING applied={turn.hearing.first}/{turn.hearing.last} withdrawn={turn.hearing.withdrawn} core={wire?.hearingCheck}");
     if(wire==null||wire.version!=1)result.Error="模型执行组件返回了不兼容的结果。";
     else if(!string.IsNullOrEmpty(wire.error))result.Error=wire.error;
     else if(vision&&(wire.status==400||wire.status==422||wire.status==413))result.Error="服务未接受图片（HTTP "+wire.status+"）。请检查模型是否支持图片以及图片大小。";
     else if(wire.status!=200)result.Error=Explain(wire.status,null);
     else if(vision&&!wire.visionRead)result.Error="当前核心未确认处理图片，请更新核心。";
     else {
      result.agentFollowup=wire.agentFollowup;result.agentBase=wire.agentBase;result.agentOther=wire.agentOther;
      result.agentPick=wire.agentPick;
      result.agentAutoSafe=wire.agentAutoSafe;result.agentProposal=wire.agentProposal;result.Reply=wire.reply;result.Speech=wire.speech;result.Input=wire.input;result.Output=wire.output;result.History=wire.history;
     }
    }catch(ArgumentException){result.Error="模型执行组件返回了无效结果。";}
   }
   // The final frame may arrive in the same render interval as the plan.
   // Let a confirmed plan adopt it instead of starting synthesis from zero.
   if(result.Error==null&&result.Reply!=null&&result.Speech?.mode=="allow")DrainProgress();
   if(!turn.Cancellation.IsCancellationRequested)finished(result);
  }

  static string Explain(long code,string error) {
   return code switch {
    400 or 422=>"HTTP "+code+"：请求格式或模型参数不受支持。请核对模型 ID 和接口类型。",
    401 or 403=>"HTTP "+code+"：身份验证未通过。请检查当前地址对应的 API 密钥和模型权限。",
    402=>"HTTP 402：服务余额或额度不足，请到服务平台查看。",
    404=>"HTTP 404：未找到接口或模型。请核对 Base URL、/v1 路径和模型 ID。",
    408 or 504=>"HTTP "+code+"：服务等待超时。可以稍后重试。",
    429=>"HTTP 429：触发服务限流或额度限制。稍等后重试。",
    >=500=>"HTTP "+code+"：模型服务暂不可用，可以稍后重试。",
    >=300 and <400=>"接口要求跳转。请填写直接提供 Chat Completions 的最终 API 地址。",
    >0=>"HTTP "+code+"：服务未完成请求。",
    _ when (error??"").IndexOf("timeout",StringComparison.OrdinalIgnoreCase)>=0=>"连接等待超时。请检查模型运行状态后重试。",
    _=>"无法连接到模型服务。请检查地址、网络或本机服务是否启动。"
   };
  }
 }
}
