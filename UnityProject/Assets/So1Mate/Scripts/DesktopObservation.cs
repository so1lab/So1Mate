using System;
using System.Collections.Generic;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using UnityEngine;

namespace Mori {
 public sealed partial class DesktopBridge {
  [StructLayout(LayoutKind.Sequential)] struct MonitorInfo {
   public int size; public RECT bounds,work; public uint flags;
  }
  [StructLayout(LayoutKind.Sequential)] struct PowerStatus {
   public byte ac,flags,percent,saver; public uint seconds,fullSeconds;
  }
  delegate bool MonitorVisitor(IntPtr monitor,IntPtr context,IntPtr bounds,IntPtr data);
  [DllImport("user32.dll")] static extern bool EnumDisplayMonitors(IntPtr dc,IntPtr clip,MonitorVisitor visitor,IntPtr data);
  [DllImport("user32.dll",EntryPoint="GetMonitorInfoW")] static extern bool GetMonitorInfo(IntPtr monitor,ref MonitorInfo info);
  [DllImport("user32.dll")] static extern IntPtr MonitorFromWindow(IntPtr window,uint flags);
  [DllImport("kernel32.dll")] static extern bool GetSystemPowerStatus(out PowerStatus status);

  internal DesktopMonitor[] ReadMonitors(){
   var monitors=new List<DesktopMonitor>();
   if(!Available)return monitors.ToArray();
   EnumDisplayMonitors(IntPtr.Zero,IntPtr.Zero,(monitor,_,__,___)=>{
    var info=new MonitorInfo{size=Marshal.SizeOf(typeof(MonitorInfo))};
    if(GetMonitorInfo(monitor,ref info))monitors.Add(new DesktopMonitor{
     left=info.bounds.Left,top=info.bounds.Top,right=info.bounds.Right,bottom=info.bounds.Bottom,
     workLeft=info.work.Left,workTop=info.work.Top,workRight=info.work.Right,workBottom=info.work.Bottom,
     primary=(info.flags&1)!=0});
    return true;
   },IntPtr.Zero);
   return monitors.ToArray();
  }

  internal bool ForegroundIsMarkedGame(List<DesktopAppAuthorization> apps){
   if(!Available||isolatedDesktopInput||apps==null||!apps.Exists(a=>a.gameContext)||!QueryWindow(handle,out _))return false;
   var front=GetForegroundWindow();
   var pid=SeatOwner(front);
   if(pid==0||pid==ownProcessId||!QueryWindow(front,out _))return false;
   try{
    using(var process=System.Diagnostics.Process.GetProcessById((int)pid)){
     var path=process.MainModule?.FileName;
     return !string.IsNullOrEmpty(path)&&apps.Exists(a=>a.gameContext&&string.Equals(a.path,path,StringComparison.OrdinalIgnoreCase));
    }
   }catch(Exception ex)when(ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception or NotSupportedException or UnauthorizedAccessException){return false;}
  }

  internal bool ForegroundSurface(out bool coversMonitor){
   coversMonitor=false;
   if(!Available)return false;
   var window=GetForegroundWindow();
   if(!TryWindowTarget(window,out _))return false;
   var monitor=MonitorFromWindow(window,2);
   var info=new MonitorInfo{size=Marshal.SizeOf(typeof(MonitorInfo))};
   if(GetMonitorInfo(monitor,ref info)&&
     (DwmGetWindowAttribute(window,9,out var edge,Marshal.SizeOf(typeof(RECT)))==0||GetWindowRect(window,out edge))){
    var bounds=info.bounds;
    coversMonitor=edge.Left<=bounds.Left+2&&edge.Top<=bounds.Top+2&&edge.Right>=bounds.Right-2&&edge.Bottom>=bounds.Bottom-2;
   }
   return true;
  }

  internal void ReadPower(DesktopObservation observation){
   if(!Available||!GetSystemPowerStatus(out var status))return;
   observation.power=status.ac==1?"ac":status.ac==0?"battery":"unknown";
   if((status.flags&128)==0&&status.percent<=100)observation.batteryPercent=status.percent;
  }
 }

 public sealed partial class So1MateApp {
  DesktopObservation desktopObservation;
  DesktopMonitor[] desktopMonitors=Array.Empty<DesktopMonitor>();
  string desktopSession="unknown";
  float nextDesktopObservation,nextDesktopResources;
  bool DesktopObservationQuiet=>desktopSession is "locked" or "suspended"||!Settings.allowFullscreenActivity&&desktopObservation?.fullscreen==true;

  void TickDesktopObservation(){
   float now=Time.unscaledTime;
   if(!desktop.Available||now<nextDesktopObservation)return;
   nextDesktopObservation=now+.5f;
   var previous=desktopObservation;
   var observation=new DesktopObservation{
    observedUtc=DateTime.UtcNow.ToString("o"),session=desktopSession,petFocus=Settings.focus,
    posture=DialoguePosture,editing=desktopEditing,reading=desktopExpanded||now<desktopReplyUntil&&GetChatHud().panel.Contains(Mouse),
    pointer=dragging?"held":now<entryUntil?"near":"away",seated=perched,
    network=previous?.network??"unknown",power=previous?.power??"unknown",batteryPercent=previous?.batteryPercent??-1};
   observation.windowAvailable=desktop.ForegroundSurface(out observation.fullscreen);
   var sample=new LastInput{size=8};
   if(GetLastInputInfo(ref sample))observation.idleSeconds=(int)(unchecked((uint)Environment.TickCount-sample.tick)/1000);
   if(previous==null||now>=nextDesktopResources){
    nextDesktopResources=now+2;
    desktopMonitors=desktop.ReadMonitors();
    desktop.ReadPower(observation);
    try{observation.network=NetworkInterface.GetIsNetworkAvailable()?"available":"unavailable";}
    catch(NetworkInformationException){observation.network="unknown";}
   }
   TickDesktopSources(observation,now);
   observation.monitorCount=desktopMonitors.Length;
   desktopObservation=observation;
  }
 }
}
