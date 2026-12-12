using System;
using System.Collections;
using System.IO;
using System.Linq;
using UnityEngine;
namespace Mori {
 public sealed partial class So1MateApp {
  IEnumerator CheckActivityLoop(){
   var dir=Environment.GetEnvironmentVariable("MORI_TEST_PROFILE");
   bool Check(bool pass,string name){
    Debug.Log((pass?"PASS ":"FAIL ")+name+" :: "+mind.State+" "+activity?.phase+" "+ActivityStory());
    if(!pass){
     foreach(var entry in activityJournal)Debug.Log("Activity journal "+JsonUtility.ToJson(entry));
     Application.Quit(1);
    }
    return pass;
   }
   void Snap(string name)=>ScreenCapture.CaptureScreenshot(Path.Combine(dir,name+".png"));
   void Lift(){
    var pos=BackGripOnScreen();liftCheckRunning=true;
    BeginDrag(pos);UpdateDrag(pos+new Vector2(34,-65));
   }
   void Drop(){EndDrag();liftCheckRunning=false;}
   IEnumerator WaitFor(Func<bool> ready,float seconds=5){
    float deadline=Time.realtimeSinceStartup+seconds;
    while(!ready()&&Time.realtimeSinceStartup<deadline)yield return null;
   }
   yield return new WaitForSecondsRealtime(2);
   if(Environment.GetCommandLineArgs().Contains("--qa-activity-legacy")){
    yield return WaitFor(()=>emotionCore.Ready);
    if(!Check(emotionCore.Ready&&!ActivityEnabled,"legacy core handshake"))yield break;
    mind.Autonomous=false;
    mind.Set("Sleep","旧版核心测试",10);yield return new WaitForSecondsRealtime(.3f);
    Lift();yield return new WaitForSecondsRealtime(.3f);Drop();
    yield return new WaitForSecondsRealtime(2);
    if(!Check(emotionCore.Ready&&activityJournal.Count==0&&!dragging&&mind.State!="Sleep","legacy lift without activity events"))yield break;
    Application.Quit();yield break;
   }
   yield return WaitFor(()=>ActivityEnabled);
   if(!Check(ActivityEnabled&&Settings.avatarId=="builtin"&&desktop.HasStartupVirtualDesktop,"workwear + negotiated Core"))yield break;
   Settings.windows=true;Settings.focus=false;Settings.autonomous=true;mind.Quiet=false;mind.Autonomous=false;
   Settings.reactions.Clear();
   var probe=new ResponseRecord{id="qa"};
   RecordTurnEffect(probe,"action","wave","started",segmentId:"s1");
   RecordTurnEffect(probe,"action","wave","completed",segmentId:"s1");
   RecordTurnEffect(probe,"action","wave","started",segmentId:"s2");
   RecordTurnEffect(probe,"action","wave","completed",segmentId:"s1");
   if(!Check(probe.effects.Count==2&&probe.effects[1].state=="started"&&probe.effects[0].id!=probe.effects[1].id,"segment receipts"))yield break;
   DialoguePerformanceTest("qa_dialogue_seat");
   yield return WaitFor(()=>activity?.kind=="window"&&pet.LooksSeated());
   if(!Check(perched&&pet.LooksSeated()&&activity!=null,"real test window + seated rig"))yield break;
   var window=perchedWindow;var id=activity.id;
   DialoguePerformanceTest("qa_peer_left");
   yield return WaitFor(()=>SocialGaze,7);
   if(!Check(SocialGaze,"simulated peer attention"))yield break;
   Snap("01-seated");yield return new WaitForSecondsRealtime(.2f);
   Lift();yield return new WaitForSecondsRealtime(.48f);Snap("02-lifted");
   if(!Check(activity?.phase=="paused"&&activity.peer!=null&&mind.State=="Dragged","lift paused activity"))yield break;
   yield return new WaitForSecondsRealtime(.25f);
   Drop();
   yield return WaitFor(()=>mind.State=="Idle",3);
   if(!Check(!perched&&mind.State=="Idle","land before resume"))yield break;
   var firstGrip=gripId;
   Lift();
   yield return new WaitForSecondsRealtime(.9f);
   if(!Check(activity?.phase=="paused"&&gripId!=firstGrip&&mind.State=="Dragged"&&!perched,"second grip supersedes first"))yield break;
   Drop();
   yield return WaitFor(()=>mind.State=="Idle",3);
   Snap("03-landed");
   yield return WaitFor(()=>activity?.resumed==true&&pet.LooksSeated());
   if(!Check(perchedWindow==window&&pet.LooksSeated()&&activity?.id==id&&activity.resumed&&SocialGaze,"resumed same seat + peer"))yield break;
   Snap("04-resumed");yield return new WaitForSecondsRealtime(.35f);
   BeginChat("你刚才在干嘛？");
   if(!Check(chatReply?.Contains("又坐回")==true&&currentResponse.goal=="recall_activity","chat: "+chatReply))yield break;
   yield return new WaitForSecondsRealtime(.4f);Snap("05-recall");
   yield return new WaitForSecondsRealtime(.45f);
   Lift();yield return new WaitForSecondsRealtime(.4f);
   ShowSeatFixture(window,0);Drop();
   yield return WaitFor(()=>activity==null);
   BeginChat("我揪起你之前你在做什么？");
   if(!Check(!perched&&chatReply?.Contains("没回去")==true,"gone window: "+chatReply))yield break;
   feet=goal=new Vector2(W*.5f,Ground());
   mind.Set("Sleep","打个盹",14);yield return new WaitForSecondsRealtime(.35f);
   Lift();yield return new WaitForSecondsRealtime(.4f);Drop();
   yield return WaitFor(()=>mind.State=="Sleep"&&activity?.resumed==true);
   if(!Check(mind.State=="Sleep"&&mind.Until-Time.time<14&&activity?.resumed==true,"nap remaining seconds "+(mind.Until-Time.time)))yield break;
   Lift();yield return new WaitForSecondsRealtime(.3f);Drop();
   BeginChat("先别动");yield return new WaitForSecondsRealtime(2);
   if(!Check(activity==null&&mind.State=="Idle"&&holdDialoguePose,"stop cancels recovery"))yield break;
   BeginChat("可以动了");
   foreach(var role in new[]{"sit","lie"}){
    var path=Path.Combine(dir,role=="sit"?"地坐·坐下再起身.vrma":"躺下·休息再起身.vrma");
    HandleControl(new ControlRequest{action="motion_import",text=path,restSequence=true});
    yield return WaitFor(()=>GroundRestAction(role)!=null);
    BeginChat(role=="sit"?"坐下":"躺下");
    yield return WaitFor(()=>activity?.kind==role&&motions.Playback?.normalizedTime>.30f);
    if(!Check(activity?.kind==role&&motions.Playback!=null,role+" loaded"))yield break;
    var touch=BackGripOnScreen();BeginDrag(touch);UpdateDrag(touch+Vector2.right);EndDrag();
    if(!Check(motions.Playback!=null&&activity.phase=="running"&&mind.State=="Rest",role+" tap preserves rest"))yield break;
    var t=motions.Playback.normalizedTime;var original=activity.id;
    Lift();yield return new WaitForSecondsRealtime(.38f);Drop();
    yield return WaitFor(()=>activity?.resumed==true);
    if(!Check(activity?.id==original&&activity.resumed&&motions.Playback?.normalizedTime>=t,role+" checkpoint "+t+" -> "+motions.Playback?.normalizedTime))yield break;
    yield return new WaitForSecondsRealtime(.34f);Snap("06-"+role);
    yield return WaitFor(()=>activity==null,20);
    if(!Check(activity==null&&mind.State=="Idle"&&activityJournal.Last().phase=="completed",role+" finished once"))yield break;
   }
   foreach(var entry in activityJournal)Debug.Log("Activity journal "+JsonUtility.ToJson(entry));
   Debug.Log("PASS activity suite");Application.Quit();
  }
 }
}
