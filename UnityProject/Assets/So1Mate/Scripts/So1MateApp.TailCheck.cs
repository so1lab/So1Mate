using System;
using System.Collections;
using System.Globalization;
using System.IO;
using UnityEngine;

namespace Mori {
 public sealed partial class So1MateApp {
  IEnumerator CheckTails() {
   string report=Environment.GetEnvironmentVariable("MORI_TAIL_QA");
   if(string.IsNullOrEmpty(report)||string.IsNullOrEmpty(Environment.GetEnvironmentVariable("MORI_TEST_PROFILE"))) {
    Debug.LogError("Tail verification requires a capture directory and isolated profile.");Application.Quit(1);yield break;
   }
   Directory.CreateDirectory(report);
   yield return new WaitForSeconds(1.2f);
   mind.Autonomous=false;Settings.reactions.Clear();speechUntil=0;
   if(pet.Tail==null){Debug.LogError("Default model has no tail binding.");Application.Quit(1);yield break;}

   bool failed=false;
   using(var measurements=new StreamWriter(Path.Combine(report,"tail-motion.csv"))) {
    measurements.WriteLine("clip,seconds,pivot_degrees,step_degrees,tip_degrees,tip_step_degrees,lowest_above_floor");
    for(int clip=0;clip<=DesktopMotions.Labels.Length;clip++) {
     bool custom=clip==DesktopMotions.Labels.Length;
     string name=custom?"imported-fallback":DesktopMotions.BuiltInId(clip);
     string source=custom?Path.Combine(Application.streamingAssetsPath,"So1MateMotions","VRMA_KayKit_Interact.vrma"):null;
     bool loadFailed=false;
     motions.Play(custom?-1:clip,_=>loadFailed=true,customPath:source,repetitionsOverride:1);
     float started=Time.time;
     yield return new WaitForEndOfFrame();
     var tail=motions.VisibleTail;
     if(loadFailed||!motions.Busy||tail==null||tail==pet.Tail){Debug.LogError("Tail not bound in playback: "+name);failed=true;continue;}
     var startPivot=tail.Pivot.localRotation;
     var lastPivot=startPivot;
     var startTip=pet.Root.InverseTransformVector(tail.Tip.position-tail.Pivot.position);
     var lastTip=startTip;
     float rotation=0,highestStep=0,tipAngle=0,highestTipStep=0,minFloor=float.PositiveInfinity;
     int frames=0;
     bool capture=name is "Walk_Loop" or "KayKit_Jump_Full_Short" or "KayKit_Sit_Floor_Idle" or "KayKit_Lie_Down" or "Dance_Loop";
     int captureFrame=0;
     while(motions.Busy&&Time.time-started<10) {
      float time=Time.time-started;
      var currentPivot=tail.Pivot.localRotation;
      float pivot=Quaternion.Angle(startPivot,currentPivot);
      float step=Quaternion.Angle(lastPivot,currentPivot);lastPivot=currentPivot;
      var currentTip=pet.Root.InverseTransformVector(tail.Tip.position-tail.Pivot.position);
      float angle=Vector3.Angle(startTip,currentTip);
      float tipStep=Vector3.Angle(lastTip,currentTip);lastTip=currentTip;
      float floor=tail.LowestJoint-pet.Root.position.y;
      rotation=Mathf.Max(rotation,pivot);highestStep=Mathf.Max(highestStep,step);tipAngle=Mathf.Max(tipAngle,angle);minFloor=Mathf.Min(minFloor,floor);frames++;
      highestTipStep=Mathf.Max(highestTipStep,tipStep);
      measurements.WriteLine(FormattableString.Invariant($"{name},{time:F4},{pivot:F3},{step:F3},{angle:F3},{tipStep:F3},{floor:F5}"));
      float captureAt=name=="KayKit_Lie_Down"?.7f+captureFrame*1.05f:.19f+captureFrame*.23f;
      if(capture&&captureFrame<3&&time>captureAt) {
       ScreenCapture.CaptureScreenshot(Path.Combine(report,name+"-"+captureFrame+".png"));captureFrame++;
      }
      yield return new WaitForEndOfFrame();
     }
     var message=string.Format(CultureInfo.InvariantCulture,"{0}: {1} frames, pivot {2:F1}°, step {3:F1}°, tip {4:F1}°, tip step {5:F1}°, floor {6:F3}",name,frames,rotation,highestStep,tipAngle,highestTipStep,minFloor);
     if(frames<8||rotation<3||tipAngle<3||highestStep>45||highestTipStep>60||minFloor<-.045f||motions.Busy){Debug.LogError("FAIL: "+message);failed=true;}
     else Debug.Log("PASS: "+message);
     if(motions.Busy)motions.Stop();
     yield return new WaitForSeconds(.31f);
    }
   }

   motions.Play(1,_=>{},repetitionsOverride:1);
   yield return new WaitForSeconds(.39f);yield return new WaitForEndOfFrame();
   var previous=motions.VisibleTail.Pivot.localRotation;
   motions.Play(4,_=>{});
   yield return null;yield return new WaitForEndOfFrame();
   if(!motions.Blending||Quaternion.Angle(previous,motions.VisibleTail.Pivot.localRotation)>22){
    Debug.LogError("FAIL: tail changed abruptly when switching between active motions");failed=true;
   } else Debug.Log("PASS: tail blends between two active motions");
   motions.Stop();yield return new WaitForSeconds(.32f);

   mind.Set("Walk","验证自动散步的尾巴。",10);
   goal=feet+new Vector2(feet.x>W*.5f?-150:150,0);
   float startX=feet.x;
   yield return new WaitForSeconds(.24f);
   var walkingTail=motions.VisibleTail;
   var walkStart=walkingTail?.Pivot.localRotation??Quaternion.identity;
   float walkChange=0,until=Time.time+1.1f;
   while(Time.time<until&&motions.Walking&&walkingTail!=null){
    walkChange=Mathf.Max(walkChange,Quaternion.Angle(walkStart,walkingTail.Pivot.localRotation));
    yield return new WaitForEndOfFrame();
   }
   if(walkChange<5||Mathf.Abs(feet.x-startX)<10){Debug.LogError("FAIL: automatic walk tail");failed=true;}
   else Debug.Log("PASS: automatic walk tail "+walkChange.ToString("F1",CultureInfo.InvariantCulture)+"°");
   mind.Set("Idle","完成尾巴验证。",5);
   yield return null;yield return null;
   if(!motions.Blending||motions.VisibleTail!=pet.Tail){Debug.LogError("FAIL: tail did not return through the visible pose blend");failed=true;}
   else Debug.Log("PASS: tail returns through the visible pose blend");
   if(!failed)Debug.Log("All tail motion checks passed.");
   Application.Quit(failed?1:0);
  }
 }
}
