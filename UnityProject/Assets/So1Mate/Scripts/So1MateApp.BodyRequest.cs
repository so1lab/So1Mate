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
  bool HandleBodyRequest(ConversationReply reply,GesturePlan plan,string prompt,string source,string spoken=""){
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
     // Keep the spoken line separate from playback evidence. Never promise a completed action.
     string line=GestureLine(spoken);
     if(hint!=null){AttachTurnPlan(owner,BuildTurnPlan(line,action:hint.id));owner.plan.actionIntent=hint.variant.intent;}
     if(hint==null||plan.still||!ApplyChatGesture(plan,RequestedMotionFace(plan,reply,hint.variant.intent),hint.id)){
      var candidates=plan.unavailableActions.Where(h=>h.variant?.intent==required||h.id==reply.actionId).ToArray();
      string reason=plan.still?"asked_to_keep_still":hint!=null?"start_failed":
       candidates.FirstOrDefault(h=>h.variant?.posture==CatalogPosture)?.state??(candidates.Length>0?"posture_or_busy":"no_ready_variant");
      owner.action=hint?.id??required??reply.actionId;
      SetGestureReceipt(owner,"skipped",reason);
      PublishBodyResult(reason switch{
       "asked_to_keep_still"=>"我先保持不动。",
       "manual_only" or "by_request"=>"这个动作现在没开放给我在聊天里用。",
       "missing"=>"这段动作的资源没有加载好。",
       "posture_or_busy"=>"我现在腾不开身做这个动作。",
       "no_ready_variant"=>"我还没有能做这个动作的版本。",
       _=>"这次没能开始这个动作。"},"本机 · 动作回执");return true;
     }
     StartCoroutine(ReportBodyStart(owner,line,source));return true;
    default:return false;
   }
  }

  void PublishBodyResult(string text,string source){
   session.UseDisplayedReply(text);
   ShowChatLine(text,source);
  }

  static string GestureLine(string spoken){
   var safe=WithoutSelfAction(spoken,out _);
   var clauses=System.Text.RegularExpressions.Regex.Matches(safe,@"[^，。！？；,!?]+[，。！？；,!?]*");
   string line=string.Concat(clauses.Cast<System.Text.RegularExpressions.Match>()
    .Where(m=>!System.Text.RegularExpressions.Regex.IsMatch(m.Value,@"[（(]|已经|做完|演完|完成了|刚刚|刚才|[挥招]手|鞠躬|点头|摇头|摊手|鼓掌")).Select(m=>m.Value)).Trim();
   if(line.Length==0)return "好呀。";
   return line.EndsWith("，")||line.EndsWith(",")?line.TrimEnd('，',',')+"。":line;
  }
  IEnumerator ReportBodyStart(ResponseRecord owner,string line,string source){
   float deadline=Time.unscaledTime+4;
   while(owner==currentResponse&&owner.actionResult=="loading"&&Time.unscaledTime<deadline)yield return null;
   if(owner!=currentResponse)yield break;
   if(owner.actionResult is "started" or "completed")PublishBodyResult(line,source);
   else PublishBodyResult(owner.actionResult=="interrupted"?"刚才被打断了。":"这次动作没能播出来。","本机 · 动作回执");
  }
 }
}
