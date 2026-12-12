using System;
using System.Collections;
using System.IO;
using UnityEngine;

namespace Mori {
 public sealed partial class So1MateApp {
  bool? contactCheckNear;
  IEnumerator CheckContact(){
   var folder=Environment.GetEnvironmentVariable("MORI_TEST_PROFILE");
   bool Check(bool ok,string name){
    Debug.Log((ok?"CONTACT PASS ":"CONTACT FAIL ")+name+" state="+mind.State+" cue="+contactBeat?.kind+
     " strength="+contactBeat?.weight+" face="+contactBeat?.face+" hips="+pet.LooksLikeHandsOnHips());
    if(!ok)Application.Quit(1);
    return ok;
   }
   void Shot(string label)=>ScreenCapture.CaptureScreenshot(Path.Combine(folder,label+".png"));
   IEnumerator Wait(Func<bool> ready,float seconds=3){
    float until=Time.time+seconds;
    while(!ready()&&Time.time<until)yield return null;
   }
   IEnumerator Move(int dx,float seconds){
    liftCheckRunning=true;
    var pos=BackGripOnScreen();
    BeginDrag(pos);
    float start=Time.time;
    while(Time.time-start<seconds){
     UpdateDrag(pos+new Vector2(dx,-110)*Mathf.Clamp01((Time.time-start)/.19f));
     yield return null;
    }
    if(seconds>2){
     Shot("held");
     Check(pet.HasHangingPose(),"held posture and tail");
    }
    EndDrag();liftCheckRunning=false;
    yield return Wait(()=>gripId==lastCoreReaction);
   }
   contactCheckNear=false;
   yield return new WaitForSecondsRealtime(2.5f);
   if(!Check(desktop.HasStartupVirtualDesktop&&emotionCore.ContactCues&&Settings.avatarId=="builtin"&&conversation.Count==0,"desktop1 workwear + contact core"))yield break;
   Settings.windows=false;
   bool Quiet()=>conversation.Count==0&&string.IsNullOrEmpty(desktopReply)&&speechUntil<=0;
   contactCheckNear=true;
   yield return Wait(()=>contactBeat?.rendered==true);
   if(!Check(Quiet()&&contactBeat?.kind=="notice","pointer dwell"))yield break;
   contactCheckNear=false;
   mind.Autonomous=false;
   var point=BackGripOnScreen();
   BeginDrag(point);EndDrag();
   yield return Wait(()=>contactBeat?.rendered==true);
   yield return new WaitForSecondsRealtime(.3f);
   if(!Check(Quiet()&&contactBeat?.kind=="nuzzle"&&mind.State=="Idle","gentle tap"))yield break;
   Shot("tap");
   yield return Move(-95,.55f);
   if(!Check(Quiet()&&contactBeat?.kind=="balance","ordinary landing"))yield break;
   yield return Move(100,.56f);
   if(!Check(Quiet()&&contactBeat?.kind=="puzzled","repeated landing"))yield break;
   yield return new WaitForSecondsRealtime(.38f);Shot("puzzled");
   yield return Move(-110,.56f);
   yield return new WaitForSecondsRealtime(.49f);
   if(!Check(Quiet()&&contactBeat?.kind=="pout"&&contactBeat.face!=null&&pet.LooksLikeHandsOnHips(),"pout and hands on hips"))yield break;
   Shot("pout");
   yield return Move(92,2.66f);
   if(!Check(Quiet()&&contactBeat?.kind=="pout","no speech after long pickup"))yield break;
   mind.Set("Sleep","test",30);
   yield return new WaitForSecondsRealtime(.35f);
   yield return Move(-90,.5f);
   if(!Check(Quiet()&&contactBeat?.kind=="sleepy","sleepy on landing"))yield break;
   yield return Wait(()=>mind.State=="Sleep"&&activity?.resumed==true);
   if(!Check(Quiet()&&mind.State=="Sleep"&&activity?.resumed==true,"nap resumed without bubble"))yield break;
   BeginChat("先别动");
   int before=conversation.Count;var bubble=desktopReply;
   BeginDrag(BackGripOnScreen());EndDrag();
   yield return new WaitForSecondsRealtime(.35f);
   if(!Check(holdDialoguePose&&contactBeat==null&&conversation.Count==before&&desktopReply==bubble,"stop retained, previous message preserved"))yield break;
   Debug.Log("CONTACT COMPLETE");Application.Quit();
  }
 }
}
