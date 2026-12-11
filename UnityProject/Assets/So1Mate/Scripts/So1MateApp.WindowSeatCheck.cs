using System;
using System.Collections;
using System.Diagnostics;
using System.Runtime.InteropServices;
using UnityEngine;
using Debug=UnityEngine.Debug;

namespace Mori {
 public sealed partial class So1MateApp {
  [DllImport("user32.dll", EntryPoint="SetWindowPos")]
  static extern bool MoveSeatFixture(IntPtr window,IntPtr after,int x,int y,int width,int height,uint flags);
  [DllImport("user32.dll", EntryPoint="ShowWindow")]
  static extern bool ShowSeatFixture(IntPtr window,int mode);

  IEnumerator CheckWindowSeat(){
   if(string.IsNullOrEmpty(Environment.GetEnvironmentVariable("MORI_TEST_PROFILE"))||
      string.IsNullOrEmpty(Environment.GetEnvironmentVariable("MORI_MANAGER_QA"))){
    Debug.LogError("Window seat test requires an isolated profile and fixture flag.");Application.Quit(1);yield break;
   }
   yield return new WaitForSeconds(1.5f);
   Settings.windows=true;mind.Autonomous=false;
   string model=Environment.GetEnvironmentVariable("MORI_SEAT_TEST_AVATAR");
   if(!string.IsNullOrEmpty(model)){
    ImportAvatar(model);
    float until=Time.time+20;
    while(avatarLoading&&Time.time<until)yield return null;
    if(Settings.avatarId=="builtin"||avatarLoading){Debug.LogError("Test avatar did not load.");Application.Quit(1);yield break;}
    mind.Autonomous=false;
   }
   var origin=desktop.WorkArea;
   int x=Mathf.RoundToInt(origin.x+origin.width*.38f),y=Mathf.RoundToInt(origin.y+origin.height*.45f);
   using var fixture=Process.Start(new ProcessStartInfo(ManagerPath,"--qa-layer-window "+x+" "+y){UseShellExecute=false});
   bool Check(bool pass,string message){
    if(pass){Debug.Log("PASS: "+message);return true;}
    Debug.LogError("FAIL: "+message);fixture?.CloseMainWindow();Application.Quit(1);return false;
   }
   float ready=Time.time+6;
   IntPtr window=IntPtr.Zero;
   while(fixture!=null&&!fixture.HasExited&&Time.time<ready){
    fixture.Refresh();window=fixture.MainWindowHandle;
    if(window!=IntPtr.Zero)break;
    yield return null;
   }
   Rect edge=default;
   if(!Check(desktop.QueryWindow(window,out var bounds)&&TrySeatEdge(bounds,out edge),"Native target has a usable edge"))yield break;
   feet=new Vector2(edge.center.x,edge.y-12);
   dragging=moved=true;
   EndDrag();
   if(!Check(perched&&perchedWindow==window&&mind.State=="Perch","Dropping near the real window snaps to its edge"))yield break;
   if(!Check(Vector2.Distance(feet,goal)>1,"Drop begins an animated approach before contact"))yield break;
   yield return new WaitForSeconds(.85f);
   if(!Check(pet.LooksSeated()&&Vector2.Distance(feet,goal)<1,"Both knees bend into the seat and hips reach the edge"))yield break;
   if(!Check(DesktopInputRect(false).y>feet.y+24,"The chat input clears the seated legs"))yield break;
   var capture=Environment.GetEnvironmentVariable("MORI_SEAT_CAPTURE");
   if(!string.IsNullOrEmpty(capture))ScreenCapture.CaptureScreenshot(capture);
   var grip=feet+new Vector2(0,-75);
   BeginDrag(grip);UpdateDrag(grip+Vector2.right*2);EndDrag();
   if(!Check(perched&&mind.State=="Perch","A light click preserves the sitting pose"))yield break;
   Vector2 before=feet;
   MoveSeatFixture(window,IntPtr.Zero,x+95,y+65,320,150,0x0014);
   yield return new WaitForSeconds(.30f);
   if(!Check(perched&&feet.x>before.x+20&&feet.y>before.y+15,"Moving and resizing the native window carries the seat"))yield break;
   ShowSeatFixture(window,6);
   yield return new WaitForSeconds(1.5f);
   if(!Check(!perched&&mind.State=="Idle"&&Mathf.Abs(feet.y-Ground())<1,"Minimizing releases to a safe desktop contact"))yield break;
   ShowSeatFixture(window,9);
   yield return new WaitForSeconds(.35f);
   if(!Check(desktop.QueryWindow(window,out bounds)&&TrySeatEdge(bounds,out edge),"Restored window is available again"))yield break;
   StartWindowSeat(window,"测试窗口",edge,edge.center.x);
   yield return new WaitForSeconds(.75f);
   ReturnGround();
   yield return new WaitForSeconds(.09f);
   if(!Check(!perched&&mind.State=="Fall"&&feet.y<edge.y,"Manual dismount pushes upward before falling"))yield break;
   yield return new WaitForSeconds(1.5f);
   StartWindowSeat(window,"测试窗口",edge,edge.center.x);
   yield return new WaitForSeconds(.65f);
   fixture.CloseMainWindow();
   yield return new WaitForSeconds(1.5f);
   if(!Check(!perched&&mind.State=="Idle"&&Mathf.Abs(feet.y-Ground())<1,"Closing the window releases to a safe desktop contact"))yield break;
   Application.Quit();
  }
 }
}
