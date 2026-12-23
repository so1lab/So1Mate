using System;
using System.Collections;
using System.IO;
using UnityEngine;

namespace Mori {
 public sealed partial class So1MateApp {
  IEnumerator CheckFocusEdge(){
   var output=Environment.GetEnvironmentVariable("SO1PET_FOCUS_QA");
   if(string.IsNullOrEmpty(output)||string.IsNullOrEmpty(Environment.GetEnvironmentVariable("MORI_TEST_PROFILE"))){Application.Quit(1);yield break;}
   Directory.CreateDirectory(output);
   yield return new WaitForSecondsRealtime(2);
   mind.Autonomous=false;Settings.reactions.Clear();
   bool Check(bool value,string label){
    if(value)Debug.Log("PASS focus edge: "+label);
    else{Debug.LogError("FAIL focus edge: "+label);Application.Quit(1);}
    return value;
   }
   Vector2 Point(float inset)=>new Vector2(FocusSideX(inset),FocusEdgeMarker(13).center.y);
   feet=new Vector2(W*.22f,Ground());
   SetFocus(true);
   if(!Check(Settings.focus&&focusEdgePhase==FocusEdgePhase.Approach&&!DesktopChatVisible,"focus moves to the edge and clears the chat HUD"))yield break;
   float until=Time.unscaledTime+1.5f;
   while(!motions.Walking&&Time.unscaledTime<until)yield return null;
   if(!Check(requestedFocusJog&&motions.Walking&&(motions.IsTrot||motions.Playback.clip.length<1.05f),"focus approaches with its jogging clip"))yield break;
   yield return new WaitForSecondsRealtime(.22f);
   yield return new WaitForEndOfFrame();
   SaveOverlayPreview(Path.Combine(output,"jog.png"),feet.x-90,Ground()-FocusBodyHeight-40,feet.x+90,Ground()+9);
   until=Time.unscaledTime+5;
   while((focusEdgePhase!=FocusEdgePhase.Tucked||FocusEdgeDistance(feet.x)>-FocusBodyHeight*.5f)&&Time.unscaledTime<until){
    focusPeekUntil=0;yield return null;
   }
   if(!Check(focusEdgePhase==FocusEdgePhase.Tucked&&focusEdgeSide<0&&FocusEdgeDistance(feet.x)<0,"nearest edge receives the tucked pet"))yield break;
   yield return new WaitForEndOfFrame();
   SaveOverlayPreview(Path.Combine(output,"tucked.png"),0,Ground()-FocusBodyHeight-20,120,Ground()+8);

   until=Time.unscaledTime+.45f;
   while(Time.unscaledTime<until){TickFocusEdge(Point(16));yield return null;}
   if(!Check(focusPeek>.8f&&Settings.focus&&!DesktopChatVisible,"hover reveals without ending focus"))yield break;
   yield return new WaitForEndOfFrame();
   SaveOverlayPreview(Path.Combine(output,"peek.png"),0,Ground()-FocusBodyHeight-20,130,Ground()+8);

   until=Time.unscaledTime+.38f;
   while(Time.unscaledTime<until){focusPeekUntil=0;TickFocusEdge(Point(180));yield return null;}
   if(!Check(focusPeek<.1f&&Settings.focus,"moving away retracts the peek"))yield break;
   until=Time.unscaledTime+.38f;
   while(Time.unscaledTime<until){TickFocusEdge(Point(16));yield return null;}
   var marker=Point(7);
   if(!Check(TryPressFocusEdge(marker),"glowing edge is a valid grip"))yield break;
   UpdateDrag(Point(75));EndDrag();
   if(!Check(Settings.focus&&!dragging&&focusEdgePhase==FocusEdgePhase.Tucked,"short pull tucks back and retains focus"))yield break;
   yield return new WaitForSecondsRealtime(.42f);
   until=Time.unscaledTime+.42f;
   while(Time.unscaledTime<until){TickFocusEdge(Point(14));yield return null;}
   if(!Check(TryPressFocusEdge(marker),"edge is usable again after short pull"))yield break;
   var far=Point(FocusPullThreshold+50)+Vector2.up*-90;
   UpdateDrag(far);feet.y=Ground()-65;EndDrag();
   if(!Check(Settings.focus&&focusEdgePhase==FocusEdgePhase.Landing,"long pull keeps focus until landing"))yield break;
   until=Time.unscaledTime+3;
   while(Settings.focus&&Time.unscaledTime<until)yield return null;
   if(!Check(!Settings.focus&&focusEdgePhase==FocusEdgePhase.None&&DesktopChatVisible&&Mathf.Abs(feet.y-Ground())<2,"release lands and ends focus"))yield break;

   feet=new Vector2(W*.84f,Ground());
   SetFocus(true);
   until=Time.unscaledTime+4;
   while(focusEdgePhase!=FocusEdgePhase.Tucked&&Time.unscaledTime<until)yield return null;
   if(!Check(focusEdgeSide>0&&focusEdgePhase==FocusEdgePhase.Tucked,"right edge is selected from the right side"))yield break;
   HandleControl(new ControlRequest{action="desktop_toggle_focus"});
   until=Time.unscaledTime+4;
   while(focusEdgePhase!=FocusEdgePhase.None&&Time.unscaledTime<until)yield return null;
   if(!Check(!Settings.focus&&focusEdgePhase==FocusEdgePhase.None&&FocusEdgeDistance(feet.x)>=FocusSafeInset-.1f,"tray toggle walks out safely from the right edge"))yield break;
   Application.Quit();
  }
 }
}
