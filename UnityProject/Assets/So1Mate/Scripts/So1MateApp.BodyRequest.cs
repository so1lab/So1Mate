using System.Collections;
using System.Linq;
using UnityEngine;

namespace Mori {
 public sealed partial class So1MateApp {
  GestureHint AvailablePerformance(GesturePlan plan){
   var avatar=memory.Avatar(Settings.avatarId);
   return plan.actions.Where(h=>h.variant?.intent!=null&&CatalogState(h.variant,false,avatar)=="ready")
    .OrderBy(h=>h.id==lastChatMotion).ThenBy(h=>h.id=="gesture.nod").FirstOrDefault();
  }
  bool HandleBodyRequest(ConversationReply reply,GesturePlan plan,string prompt,string source){
   if(plan==null||plan.avatarRevision!=gestureAvatarRevision)return false;
   var owner=currentResponse;
   owner.requestPosture=CatalogPosture;
   switch(reply.bodyRequest){
    case "recall_activity":
     owner.goal="回顾实际经历";
     return false;
    case "inventory":
     owner.goal="查询当前角色动作目录";
     int ready=plan.actions.Count;
     PublishBodyResult($"动作库共有 {memory.Value.actions.Count} 个动作。现在这个姿态可以直接选 {ready} 个版本。窗沿坐姿目录有 {CatalogEntries("ledge").Count()} 个版本。","本机 · 角色能力目录");
     return true;
    case "recall_move":
     owner.goal="查询并报告上次实际位移";
     var last=conversation.LastOrDefault(line=>line.role=="assistant"&&line.personaId==memory.CurrentPersonaId&&
      !string.IsNullOrEmpty(line.response?.movement))?.response;
     if(last==null&&HasExperience){owner.goal="回顾实际经历";return false;}
     if(last!=null)RecordTurnEffect(owner,"lookup",last.id,"succeeded",last.movementResult);
     bool advanced=last!=null&&Mathf.Abs(last.moveToX-last.moveFromX)>=1;
     string result=last?.movementResult switch{
      "arrived"=>"刚才已经走到目标位置了。",
      "interrupted"=>(advanced?"我走了一段，":"我还没迈开，")+(last.movementReason=="lifted"?"就被你揪起来了，没走到目标位置。":"中途停了，还没到目标位置。"),
      "started"=>"还在走，尚未到达。","skipped"=>"刚才没有走开。",_=>"这段对话里还没有实际移动的记录。"};
     PublishBodyResult(result,"本机 · 移动回执");return true;
    case "move":
     owner.goal="按要求移动到目标位置";
     var id=string.IsNullOrWhiteSpace(reply.moveDirection)?reply.moveId:"move."+reply.moveDirection;
     if(motions.ManualBusy&&activeDialogueClip!=null&&!plan.still)motions.Stop("转入本轮位移");
     var named=plan.moves.Find(m=>m.id==id);
     if(named==null&&id is (MoveLeft or MoveRight or MoveAway or MoveCloser)&&TryWalkTarget(id,Mouse.x,null,false,out float x))
      named=new DialogueWalkOption{id=id,target=x};
     bool walking=!plan.still&&!plan.cue.KeepPosition&&!StayPut.IsMatch(prompt)&&named!=null&&StartDialogueWalk(named,owner);
     if(!walking)SetDialogueWalkReceipt(owner,string.IsNullOrWhiteSpace(id)?"move":id,"skipped",feet.x,feet.x);
     PublishBodyResult(walking?"好，我这就动身。":"我现在没法从这个位置走过去。","本机 · 对话移动");return true;
    case "perform":
     if(RequestedActionSentence(prompt)!=0||!string.IsNullOrWhiteSpace(reply.actionAnchor)||(reply.performance?.segments?.Length>1&&!string.IsNullOrEmpty(reply.performance.actionSegmentId)&&reply.performance.actionSegmentId!=reply.performance.segments[0]?.id))return false;
     owner.goal="执行用户请求的身体动作";
     var contract=owner.pendingBody;
     var required=contract?.successCondition=="perform_intent"?contract.requestedTarget:null;
     var hint=plan.actions.Find(h=>h.id==reply.actionId&&(string.IsNullOrEmpty(required)||h.variant?.intent==required||h.role==required));
     if(hint==null)hint=ResolveCatalogMotion(plan,required??reply.actionIntent,null,true);
     if(hint==null&&reply.actionId!=null){
      var requested=plan.unavailableActions.Find(h=>h.id==reply.actionId&&h.variant?.posture==CatalogPosture);
      if(requested!=null&&requested.state!="excluded_by_user"&&(string.IsNullOrEmpty(required)||requested.variant.intent==required||requested.role==required)&&!plan.still&&CatalogState(requested.variant,true,memory.Avatar(Settings.avatarId))=="ready"){
       requested.requested=true;plan.actions.Add(requested);hint=requested;
      }
     }
     if(hint==null&&contract?.substitution=="any_ready"&&!plan.still)hint=AvailablePerformance(plan);
     if(hint!=null){AttachTurnPlan(owner,BuildTurnPlan("（"+hint.label+"）",action:hint.id));owner.plan.actionIntent=hint.variant.intent;}
     if(hint==null||plan.still||!ApplyChatGesture(plan,SelectDialogueExpression(plan,reply),hint.id)){
      SetGestureReceipt(owner,"skipped","no_ready_variant");
      PublishBodyResult("现在这个姿态下，我没能开始这段表演。","本机 · 动作回执");return true;
     }
     StartCoroutine(ReportBodyStart(owner,hint.label));return true;
    default:return false;
   }
  }

  void PublishBodyResult(string text,string source){
   session.UseDisplayedReply(text);
   ShowChatLine(text,source);
  }

  IEnumerator ReportBodyStart(ResponseRecord owner,string label){
   float deadline=Time.unscaledTime+4;
   while(owner==currentResponse&&owner.actionResult=="loading"&&Time.unscaledTime<deadline)yield return null;
   if(owner!=currentResponse)yield break;
   PublishBodyResult(owner.actionResult is "started" or "completed"?"（"+label+"）":"这次动作没能播出来。","本机 · 动作回执");
  }
 }
}
