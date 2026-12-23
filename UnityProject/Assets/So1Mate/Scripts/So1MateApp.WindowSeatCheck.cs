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

  // Isolated window and floor seating checks. A front view can hide a fin behind the shoes.
  void CaptureSeatPose(string folder,string name,CompanionTail rig,float angle){
   const int size=440;
   var cam=new GameObject("Seat inspection").AddComponent<Camera>();
   cam.CopyFrom(camera3d);cam.enabled=false;cam.clearFlags=CameraClearFlags.SolidColor;
   cam.backgroundColor=new Color(.83f,.91f,.95f);cam.orthographic=true;
   var target=new RenderTexture(size,size,24,RenderTextureFormat.ARGB32){antiAliasing=4};
   var image=new Texture2D(size,size,TextureFormat.RGB24,false);
   var previous=RenderTexture.active;
   try{
    cam.targetTexture=target;cam.aspect=1;
    float scale=pet.Root.lossyScale.y;
    cam.orthographicSize=scale*1.65f;
    var center=rig.Pivot.position+Vector3.up*(.48f*scale);
    var rot=Quaternion.Euler(angle==0?0:5,angle,0);
    cam.transform.SetPositionAndRotation(center-rot*Vector3.forward*10,rot);
    cam.Render();RenderTexture.active=target;
    image.ReadPixels(new Rect(0,0,size,size),0,0,false);
    System.IO.File.WriteAllBytes(System.IO.Path.Combine(folder,name+".png"),image.EncodeToPNG());
    Vector3 delta=(rig.Tip.position-rig.Pivot.position)/scale;
    Debug.Log($"SEAT {name} tip={delta:F3} projected={Vector3.ProjectOnPlane(delta,Vector3.forward).magnitude:F3} lowest={(rig.LowestJoint-rig.Pivot.position.y)/scale:F3} reach={rig.WorldReach/scale:F3}");
   }finally{RenderTexture.active=previous;cam.targetTexture=null;target.Release();Destroy(target);Destroy(image);Destroy(cam.gameObject);}
  }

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
   if(!string.IsNullOrEmpty(capture)){
    ScreenCapture.CaptureScreenshot(capture);
    if(pet.Tail!=null){
     var folder=Environment.GetEnvironmentVariable("MORI_TEST_PROFILE");
     yield return new WaitForEndOfFrame();
     CaptureSeatPose(folder,"seat-front",pet.Tail,0);
     CaptureSeatPose(folder,"seat-side",pet.Tail,88);
     CaptureSeatPose(folder,"seat-back",pet.Tail,150);
     float until=Time.time+1.35f,minimumSide=float.PositiveInfinity;
     float side=Mathf.Sign(pet.Tail.Tip.position.x-pet.Tail.Pivot.position.x);
     while(Time.time<until){
      yield return new WaitForEndOfFrame();
      var lateral=(pet.Tail.Tip.position.x-pet.Tail.Pivot.position.x)*side;
      minimumSide=Mathf.Min(minimumSide,lateral/Mathf.Max(.0001f,pet.Tail.WorldReach));
     }
     Debug.Log($"SEAT minimum lateral reach={minimumSide:F3}");
     if(Settings.avatarId=="builtin"&&!Check(minimumSide>.43f,"Seated tail stays to one side of the boots"))yield break;
     yield return new WaitForEndOfFrame();
     CaptureSeatPose(folder,"seat-later",pet.Tail,0);
    }
   }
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
