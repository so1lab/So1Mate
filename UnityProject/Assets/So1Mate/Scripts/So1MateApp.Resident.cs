using System;
using System.IO;
using System.Threading;
using UnityEngine;
using Process=System.Diagnostics.Process;
using ProcessStartInfo=System.Diagnostics.ProcessStartInfo;

namespace Mori {
 public sealed partial class So1MateApp {
  const string ResidentName=@"Local\MoriLab.MoriPet.Public.Desktop";
  EventWaitHandle residentActivate;
  Mutex appInstance;
  Process trayProcess;

  bool ClaimDesktopInstance(){
   var name=bundledViviPath==null?ResidentName:@"Local\So1Lab.So1Mate.Distribution";
   residentActivate=new EventWaitHandle(false,EventResetMode.AutoReset,name+".Activate");
   appInstance=new Mutex(true,name,out bool first);
   if(first)return true;
   residentActivate.Set();
   residentActivate.Dispose();residentActivate=null;
   appInstance.Dispose();appInstance=null;
   Application.Quit();
   return false;
  }

  void StartDesktopTray(){
   if(residentActivate==null||!File.Exists(ManagerPath))return;
   try {
    management??=new ManagementPipe();
    trayProcess=Process.Start(new ProcessStartInfo(ManagerPath,"--tray "+management.Name+" "+Process.GetCurrentProcess().Id){
     UseShellExecute=false,CreateNoWindow=true
    });
   } catch(Exception error)when(error is IOException or InvalidOperationException or System.ComponentModel.Win32Exception){
    Debug.LogWarning("Desktop tray: "+error.GetType().Name);
   }
  }

  void CheckDesktopActivation(){
   if(residentActivate?.WaitOne(0)!=true)return;
   RecallDesktop();
   OpenManagement();
  }

  void RecallDesktop(){
   CancelEncore();
   LeaveRoom();
   controlsVisible=false;ringPage=RingPage.Main;
   desktop.SetOverlay(true);overlay=desktop.Overlay;
   if(!overlay||dragging||TaskBusy)return;
   if(Settings.focus&&FocusEdgeHidesChat){SetFocus(false);return;}
   feet.x=W*.78f;goal=feet;
   if(perched||placedHigh||Mathf.Abs(feet.y-Ground())>2)ReturnGround();
   desktopEngagedUntil=Time.unscaledTime+5;
  }

  void StopResidentEntry(){
   trayProcess?.Dispose();
   residentActivate?.Dispose();
   if(appInstance!=null){appInstance.ReleaseMutex();appInstance.Dispose();}
  }
 }
}
