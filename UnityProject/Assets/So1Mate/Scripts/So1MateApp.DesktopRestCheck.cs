using System;
using System.Collections;
using System.IO;
using UnityEngine;

namespace Mori {
 public sealed partial class So1MateApp {
  IEnumerator CheckDesktopRest(){
   string folder=Environment.GetEnvironmentVariable("SO1PET_REST_QA");
   if(!Directory.Exists(folder)||string.IsNullOrEmpty(Environment.GetEnvironmentVariable("MORI_TEST_PROFILE"))){Application.Quit(1);yield break;}
   yield return new WaitForSecondsRealtime(2);
   Settings.reactions.Clear();Settings.focus=false;mind.Quiet=false;mind.Autonomous=false;
   var clips=new[]{"地坐·坐下再起身","躺下·休息再起身"};
   foreach(var clip in clips)HandleControl(new ControlRequest{action="motion_import",text=Path.Combine(folder,clip+".vrma"),restSequence=true});
   float expiry=Time.realtimeSinceStartup+10;
   while((GroundRestAction("sit")==null||GroundRestAction("lie")==null)&&Time.realtimeSinceStartup<expiry)yield return null;
   bool Check(bool valid,string detail){
    if(valid)Debug.Log("PASS desktop rest: "+detail);
    else{Debug.LogError("FAIL desktop rest: "+detail);Application.Quit(1);}
    return valid;
   }
   if(!Check(GroundRestAction("sit")?.desktopRestRole=="sit"&&GroundRestAction("lie")?.desktopRestRole=="lie","two roles imported"))yield break;
   feet=new Vector2(W*.5f,Ground());goal=feet;controlsVisible=true;OpenQuickActions();
   int sitIndex=Array.FindIndex(quickActions,a=>a.id==GroundRestAction("sit").id);
   if(!Check(sitIndex>=0&&Array.Exists(quickActions,a=>a.id==GroundRestAction("lie").id),"the action ring offers both rest choices"))yield break;
   var button=RingButton(sitIndex).center;
   if(!Check(PressRing(button),"sit button receives a click"))yield break;
   ReleaseRing(button);
   yield return new WaitForSecondsRealtime(1.6f);
   var point=BackGripOnScreen();
   if(!Check(activeDesktopRest==GroundRestAction("sit").id&&motions.Playback!=null&&!motions.LoopingPreview&&mind.State=="Rest",
    "one click sits on the desktop"))yield break;
   BeginDrag(point);UpdateDrag(point+new Vector2(20,-20));
   if(!Check(activeDesktopRest==null&&moved&&mind.State=="Dragged","drag takes over from sitting"))yield break;
   EndDrag(interrupted:true);
   yield return new WaitForSecondsRealtime(1.15f);
   feet=new Vector2(W*.5f,Ground());mind.Set("Idle","测试桌面休息",5);landingUntil=0;
   BeginChat("躺下");
   yield return new WaitForSecondsRealtime(1.9f);
   var h=motions.VisibleHumanoid.GetBoneTransform(HumanBodyBones.Head).position;
   var p=camera3d.WorldToScreenPoint(h);
   if(!Check(activeDesktopRest==GroundRestAction("lie").id&&HitDesktopRestBody(new Vector2(p.x/Scale,(Screen.height-p.y)/Scale)),
    "chat starts lying and the moving head remains clickable"))yield break;
   StartWindowSeat(IntPtr.Zero,"测试窗口",new Rect(feet.x-180,feet.y-120,360,1),feet.x);
   if(!Check(activeDesktopRest==null&&!motions.ManualBusy&&perched&&mind.State=="Perch","window seating takes over instead of playing on a ledge"))yield break;
   if(!Check(!PlayLibraryMotion(GroundRestAction("lie").id),"ground animation is refused on a window ledge"))yield break;
   ClearSeat();feet=new Vector2(W*.5f,Ground());goal=feet;mind.Set("Idle","走完啦",4);mind.Autonomous=true;
   desktopRestAvailableAt=0;walksBeforeRest=2;
   OnDesktopWalkArrived();
   yield return new WaitForSecondsRealtime(1.5f);
   if(!Check(ambientDesktopRest&&activeDesktopRest==GroundRestAction("sit").id,"three completed walks can start a ground break"))yield break;
   SetFocus(true);
   if(!Check(activeDesktopRest==null&&!ambientDesktopRest&&mind.Quiet,"focus interrupts ambient rest"))yield break;
   if(!Check(!StartAmbientRest("lie"),"quiet state suppresses another automatic rest"))yield break;
   feet.x=DesktopEdgeInset*.4f;
   if(!Check(!PlayLibraryMotion(GroundRestAction("lie").id),"lying requires space from the edge"))yield break;
   Application.Quit();
  }
 }
}
