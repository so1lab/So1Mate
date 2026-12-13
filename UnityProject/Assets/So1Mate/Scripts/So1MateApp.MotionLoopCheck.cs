using System;
using System.Collections;
using System.IO;
using UnityEngine;

namespace Mori {
 public sealed partial class So1MateApp {
  IEnumerator CheckMotionLoops() {
   if(string.IsNullOrEmpty(Environment.GetEnvironmentVariable("MORI_TEST_PROFILE"))) {
    Debug.LogError("Motion loop test requires an isolated profile.");Application.Quit(1);yield break;
   }
   yield return new WaitForSeconds(1.2f);
   mind.Autonomous=false;Settings.reactions.Clear();
   bool Check(bool pass,string title) {
    if(pass){Debug.Log("PASS: "+title);return true;}
    Debug.LogError("FAIL: "+title);Application.Quit(1);return false;
   }

   controlsVisible=true;ringPage=RingPage.Main;ActivateRingButton(0);ActivateRingButton(1);
   float until=Time.realtimeSinceStartup+10;
   while(motions.Playback==null&&Time.realtimeSinceStartup<until)yield return null;
   var walking=motions.Playback;
   if(!Check(motions.LoopingPreview&&walking!=null&&walking.wrapMode==WrapMode.Loop,"right-click action library starts an authored loop"))yield break;
   yield return new WaitForSeconds(walking.length*3.2f/walking.speed);
   if(!Check(motions.LoopingPreview&&motions.Playback==walking&&motions.VisibleTail!=pet.Tail,
    "the preview continues past its previous three repetitions"))yield break;
   var grip=feet+new Vector2(0,-104);
   BeginDrag(grip);UpdateDrag(grip+Vector2.right*2);EndDrag();
   if(!Check(motions.LoopingPreview&&motions.Playback==walking,"a light click on the pet leaves its loop running"))yield break;
   controlsVisible=true;ringPage=RingPage.Main;ActivateRingButton(4);
   if(!Check(motions.LoopingPreview&&motions.Playback==walking,"opening management from the ring keeps the loop running"))yield break;
   controlsVisible=true;ringPage=RingPage.Main;ActivateRingButton(1);
   if(!Check(motions.LoopingPreview&&motions.Playback==walking,"opening desktop chat from the ring keeps the loop running"))yield break;
   var submit=DesktopEditorRequest(new ControlRequest{action="desktop_editor_send",id=desktopEditorSession,text="可以动了"});
   if(!Check(submit.submitted&&!motions.Busy&&motions.Blending&&previewMotionId==null&&chatReply=="好，我在。",
    "desktop send interrupts the action with an exit blend and continues the conversation"))yield break;
   SuspendDesktopEditor();

   HandleControl(new ControlRequest{action="motion_play",id=DesktopMotions.BuiltInId(1)});
   until=Time.realtimeSinceStartup+7;
   while(motions.Playback==null&&Time.realtimeSinceStartup<until)yield return null;
   walking=motions.Playback;
   if(!Check(motions.LoopingPreview&&walking!=null,"preview can be restarted after chat"))yield break;

   string lie=DesktopMotions.BuiltInId(12);
   HandleControl(new ControlRequest{action="motion_play",id=lie});
   until=Time.realtimeSinceStartup+7;
   while((motions.Playback==null||motions.Playback==walking)&&Time.realtimeSinceStartup<until)yield return null;
   if(!Check(motions.LoopingPreview&&motions.Playback!=null&&motions.Playback!=walking&&motions.Blending,
    "manager preview replaces the active loop with a transition"))yield break;
   var lying=motions.Playback;
   until=Time.realtimeSinceStartup+lying.length/lying.speed+2;
   while(lying.normalizedTime<.97f&&Time.realtimeSinceStartup<until)yield return null;
   yield return new WaitForSeconds(.45f);
   if(!Check(motions.LoopingPreview&&lying.normalizedTime>=.97f,"lying preview holds its final pose before the repeat"))yield break;
   yield return ObserveLoopRestart();
   if(!Check(observedLoopRestart&&motions.LoopingPreview&&motions.Playback==lying,
    "lying preview blends from the held tail and pose into another cycle"))yield break;
   controlsVisible=true;ringPage=RingPage.Actions;ActivateRingButton(VisibleActions+3);
   if(!Check(!motions.Busy&&motions.Blending&&motions.VisibleTail==pet.Tail,"action library stop returns to the normal pose"))yield break;

   string clip=Environment.GetEnvironmentVariable("MORI_LOOP_CLIP");
   if(!File.Exists(clip))clip=Path.Combine(Application.streamingAssetsPath,"So1MateMotions","VRMA_KayKit_Interact.vrma");
   int count=memory.Value.actions.Count;
   HandleControl(new ControlRequest{action="motion_import",text=clip});
   until=Time.realtimeSinceStartup+12;
   while(memory.Value.actions.Count==count&&Time.realtimeSinceStartup<until)yield return null;
   if(!Check(memory.Value.actions.Count==count+1,"a local VRMA can be imported for loop preview"))yield break;
   var action=memory.Value.actions[count];
   HandleControl(new ControlRequest{action="motion_save",id=action.id,text=action.label,value=2,second=1,enabled=true});
   HandleControl(new ControlRequest{action="motion_play",id=action.id});
   yield return ObserveLoopRestart();
   if(!Check(observedLoopRestart&&motions.LoopingPreview,"the imported VRMA repeats with its tail enabled"))yield break;
   HandleControl(new ControlRequest{action="stop_motion"});
   if(!Check(!motions.Busy&&motions.Blending,"manager stop ends the imported loop"))yield break;

   if(!Check(TryPlay(DesktopMotions.BuiltInId(4),"单次对话验收",ActionPlayback.Once),"one-off playback starts"))yield break;
   yield return new WaitForSeconds(3);
   if(!Check(!motions.Busy&&!motions.LoopingPreview,"one-off conversation playback ends on its own"))yield break;
   HandleControl(new ControlRequest{action="motion_play",id=DesktopMotions.BuiltInId(1)});
   yield return new WaitForSeconds(.4f);
   var pickup=feet+new Vector2(0,-104);
   BeginDrag(pickup);UpdateDrag(pickup+new Vector2(0,-36));
   if(!Check(!motions.Busy&&moved&&mind.State=="Dragged","deliberately lifting the pet still stops the loop"))yield break;
   EndDrag();
   Debug.Log("Manual motion loop checks passed.");
   Application.Quit();
  }

  bool observedLoopRestart;
  IEnumerator ObserveLoopRestart() {
   observedLoopRestart=false;
   float until=Time.realtimeSinceStartup+12;
   while(motions.Playback==null&&Time.realtimeSinceStartup<until)yield return null;
   var state=motions.Playback;
   if(state==null)yield break;
   float phase=state.normalizedTime;
   until=Time.realtimeSinceStartup+state.length/state.speed+3;
   while(motions.Busy&&motions.Playback==state&&Time.realtimeSinceStartup<until) {
    yield return new WaitForEndOfFrame();
    float sample=state.normalizedTime;
    if(phase>.9f&&sample<.2f) {
     observedLoopRestart=motions.Blending&&motions.VisibleTail!=null&&motions.VisibleTail!=pet.Tail;
     yield break;
    }
    phase=sample;
   }
  }
 }
}
