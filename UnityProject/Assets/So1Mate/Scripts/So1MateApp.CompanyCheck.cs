using System;
using System.Collections;
using System.Linq;
using UnityEngine;

namespace Mori {
 public sealed partial class So1MateApp {
  IEnumerator CheckMailLift(){
   if(string.IsNullOrEmpty(Environment.GetEnvironmentVariable("MORI_TEST_PROFILE")))yield break;
   while(LatestMailTask()?.status!="running")yield return null;
   liftCheckRunning=true;var grab=feet+new Vector2(0,-90);
   BeginDrag(grab);UpdateDrag(grab+new Vector2(20,-60));
   while(LatestMailTask()?.status=="running")yield return null;
   var run=LatestMailTask();var hud=GetChatHud();
   bool held=dragging&&moved&&mind.State=="Dragged"&&run.response?.completionPosture=="held";
   EndDrag();liftCheckRunning=false;
   bool quiet=GetChatHud().mailId==null&&desktopReply!=run.detail&&speech!=run.detail;
   Debug.Log((held&&quiet?"PASS":"FAIL")+" mail lift: "+run.status+" held="+held+" quiet="+quiet);
  }
  IEnumerator CheckCompany(){
   if(string.IsNullOrEmpty(Environment.GetEnvironmentVariable("MORI_TEST_PROFILE"))){Application.Quit(1);yield break;}
   bool Check(bool ok,string note){if(ok){Debug.Log("PASS company: "+note);return true;}Debug.LogError("FAIL company: "+note);Application.Quit(1);return false;}
   yield return new WaitForSecondsRealtime(2);
   Settings.focus=false;Settings.quietHours=false;mind.Quiet=false;
   StoreUserPreference(null,"称呼","守一",memory.CurrentPersonaId,true);
   BeginChat("我再试最后一次");
   yield return new WaitForSecondsRealtime(1);
   mind.Set("Walk","验证正在自主散步。",30);
   int preferences=memory.Value.memories.Count;
   HandleControl(new ControlRequest{action="chat",text="总算跑通了，别庆祝了，我想歇会儿"});
   float deadline=Time.realtimeSinceStartup+5;
   while(!QuietCompany&&Time.realtimeSinceStartup<deadline)yield return null;
   if(!Check(QuietCompany&&chatReply.Contains("守一")&&chatReply.Contains("跑通了")&&pendingQuestion==null,chatReply??"missing reply"))yield break;
   if(!Check(mind.State=="Look"&&!motions.Walking,"body="+mind.State+" face="+expressionPlayback.ActiveId))yield break;
   if(Environment.GetEnvironmentVariable("SO1PET_TRACKS_QA")=="1"){
    var standing=PlanGestures("陪我聊一会儿");
    perched=true;
    var seat=PlanGestures("陪我聊一会儿");
    if(!Check(DialoguePosture=="seated"&&seat.actions.Any(action=>action.id==DialogueNod)&&seat.actions.All(action=>action.variant?.posture=="ledge")&&
      ApplyChatGesture(seat,null,DialogueNod)&&dialogueNodUntil>Time.time,"seated reply can nod without leaving the seat"))yield break;
    perched=false;dragging=true;
    var held=PlanGestures("陪我聊一会儿");
    if(!Check(DialoguePosture=="held"&&held.actions.Count==0&&held.expressions.Count>0&&
      !ApplyChatGesture(standing,null,DialogueNod)&&!CanStyleBody,"held reply keeps its face channel and rejects a stale standing gesture"))yield break;
    dragging=false;Application.Quit();yield break;
   }
   int count=conversation.Count;
   float start=Time.realtimeSinceStartup;
   Settings.reactions.Add(new ReactionProfile{id="quiet-check",enabled=true,trigger="空闲",line="不该出现的主动招呼"});
   while(Time.realtimeSinceStartup-start<14){
    if(!QuietCompany||FreeToRoam||conversation.Count!=count||speech=="不该出现的主动招呼"||mind.State=="Celebrate"||motions.Walking){
     Check(false,"interrupted quiet commitment");yield break;
    }
    yield return null;
   }
   if(!Check(mind.State=="Idle"&&preferences==memory.Value.memories.Count,"14s quiet; idle, no extra turn, no new preference"))yield break;
   BeginChat("咱们刚才做到哪了？");
   yield return new WaitForSecondsRealtime(.8f);
   if(!Check(QuietCompany&&chatReply.Contains("你刚说已经跑通了"),"recall: "+chatReply))yield break;
   BeginChat("来，继续吧");
   yield return new WaitForSecondsRealtime(.8f);
   if(!Check(!QuietCompany&&chatReply.Contains("继续"),"explicit resume"))yield break;
   BeginChat("我先休息一下");
   yield return new WaitForSecondsRealtime(.8f);
   if(!Check(QuietCompany,"second rest request"))yield break;
   float deadlineReal=quietCompanyUntil[memory.CurrentPersonaId];
   while(Time.realtimeSinceStartup<deadlineReal){
    if(!QuietCompany&&Time.realtimeSinceStartup<deadlineReal-.1f){Check(false,"expired early");yield break;}
    yield return null;
   }
   if(!Check(!QuietCompany,"180s commitment expired on the real clock"))yield break;
   Application.Quit();
  }
 }
}
