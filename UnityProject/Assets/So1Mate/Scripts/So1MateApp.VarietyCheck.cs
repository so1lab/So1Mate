using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
namespace Mori {
 public sealed partial class So1MateApp {
  IEnumerator CheckVariety(){
   bool ok=true;
   void Check(bool pass,string note){ok&=pass;Debug.Log("VARIETY "+(pass?"PASS ":"FAIL ")+note);}
   yield return new WaitForSecondsRealtime(3);
   for(int i=0;i<150&&avatarLoading;i++)yield return new WaitForSecondsRealtime(.1f);
   Settings.focus=false;Settings.quietHours=false;Settings.windows=false;mind.Quiet=false;
   nextDesktopObservation=float.PositiveInfinity;qaPeerTargets=Array.Empty<Vector2>();peerLookUntil=0;
   mind.Autonomous=false;Settings.connection.desktopBubble=true;
   yield return new WaitForSecondsRealtime(1.2f);
   // Freeze the foreground observation for this isolated test, independent of the user's game.
   desktopObservation??=new DesktopObservation();
   Settings.allowFullscreenActivity=false;
   desktopObservation.fullscreen=true;
   Check(!CanStyleBody&&LifeQuiet&&PlanGestures("聊聊").actions.Count==0,"full-screen quiet");
   desktopObservation.fullscreen=false;
   yield return null;
   float readyAt=Time.unscaledTime+8;
   while(!CanStyleBody&&Time.unscaledTime<readyAt)yield return null;
   Debug.Log($"VARIETY state posture={DialoguePosture} loading={avatarLoading} face={CanStyleFace} body={CanStyleBody} task={TaskBusy} controls={controlsVisible} quiet={QuietCompany} obs={DesktopObservationQuiet} motion={motions.Busy} high={placedHigh} core={LifeEnabled} time={Time.time} landing={landingUntil}");
   var all=memory.Value.actions;
   var initial=PlanGestures("聊聊");
   Debug.Log("VARIETY states "+string.Join(" ",initial.unavailableActions.GroupBy(h=>h.state).Select(g=>g.Key+"="+g.Count()))+" ready="+initial.actions.Count);
   var available=initial.actions.Where(h=>h.variant?.adapter=="vrma"&&!h.requested).ToArray();
   Debug.Log("VARIETY COUNTS "+JsonUtility.ToJson(new VarietyCounts{
    total=all.Count,local=all.Count(x=>x.localMotion),extensions=all.Count(x=>x.autonomous),
    eligible=available.Length,tagged=available.Count(x=>RoleVocabulary.Authored(x.variant)),tags=available.SelectMany(x=>x.cues).Distinct().Count(),
    auto=all.Count(x=>x.chatMode=="auto"),context=all.Count(x=>x.chatMode=="context")}));
   Check(!all.Any(x=>x.autonomous),"no extension grant");
   var cross=all.FirstOrDefault(a=>a.label=="抱臂别过脸");
   if(cross!=null){
    Check(cross.localMotion&&available.Any(h=>h.id==cross.id&&HasCue(h,"sour")),"local + chat");
    var sample=new ActionProfile{id=cross.id,label=cross.label,chatMode="request",chatModeCustomized=true};
    memory.PrepareLocalMotion(sample);
    Check(!sample.localMotion&&sample.chatMode=="request","explicit request-only respected");
    sample.localMotionConfigured=true;sample.chatMode="auto";sample.catalogIntent="decline";
    memory.PrepareLocalMotion(sample);
    Check(!sample.localMotion,"local opt-out persists");
   }
   Check(!all.Any(x=>x.localMotion&&(x.danceTail||x.restSequence||x.chatMode=="off")),"no dance or rest sequences");
   mind.Autonomous=true;mind.Set("Idle","QA",25);
   var test=new LifeSession{source=Observe("life"),choice=new LifeChoice{kind="company",motive="company",seconds=25},
    stamp=mind.Until,start=Time.time,until=Time.time+25,entry=new AutonomousExperience{kind="company"}};
   Debug.Log($"VARIETY ambient now={PresentationNow.AutomaticReaction} blocked={LifeEngaged}/{LifeQuiet} company={CanPerform} face={CanStyleFace} gaze={SocialGaze}");
   living=test;TryCompanyGesture(test);
   float deadline=Time.time+7;
   while(test.ambientClip&&Time.time<deadline)yield return null;
   Check(test.entry.action!=null&&!motions.Busy,"company "+test.entry.action);
   TryCompanyGesture(test);Check(!test.ambientClip,"idle cooldown");
   if(living==test)FinishLife("completed","已完成");
   mind.Autonomous=false;
   var chosen=new HashSet<string>();
   bool bundled=all.All(x=>DesktopMotions.BuiltInIndex(x.id)>=0);
   var probes=bundled?new[]{"explain","listen","startle","celebrate"}:new[]{"sour","shy","explain","celebrate","sour","idea","decline","explain","tease","celebrate"};
   foreach(var cue in probes){
    deadline=Time.time+9;
    while((motions.Busy||Time.time<nextChatMotion)&&Time.time<deadline)yield return null;
    yield return new WaitForSecondsRealtime(.35f);
    string prompt="聊聊";
    AddChat("user",prompt,"QA");
    var plan=PlanGestures(prompt);
    var reply=new ConversationReply{participation="act",performanceCue=cue,company="keep",text="嗯。"};
    ResolveDelivery(reply,plan,prompt,reply.text,true,true);
    var clip=Lookup(plan.actions,reply.actionId);
    if(clip==null){Check(false,cue+" no clip "+currentResponse.presentationReason);continue;}
    var owner=currentResponse;
    ShowChatLine(reply.text,"QA");
    bool accepted=ApplyChatGesture(plan,reply.expression,clip.id,owner);
    deadline=Time.time+10;
    while(motions.Busy&&Time.time<deadline)yield return null;
    chosen.Add(clip.id);
    Check(accepted&&owner.actionResult=="completed",cue+" => "+clip.label+" / "+reply.expression+" / "+owner.actionResult);
   }
   Check(chosen.Count>=(bundled?probes.Length:8),"distinct "+chosen.Count+"/"+probes.Length);
   holdDialoguePose=true;
   Check(PickMove(PlanGestures("聊聊"),"sour")==null,"stillness");
   Debug.Log("VARIETY DONE "+ok);Application.Quit(ok?0:1);
  }
  [Serializable] sealed class VarietyCounts{public int total,local,extensions,eligible,tagged,tags,auto,context;}
 }
}
