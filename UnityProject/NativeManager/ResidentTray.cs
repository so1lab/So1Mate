using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;
using Mori;

internal sealed partial class ResidentTray : ApplicationContext {
 [DllImport("user32.dll")] static extern bool AllowSetForegroundWindow(int processId);
 readonly NotifyIcon icon;
 readonly ContextMenuStrip menu=new ContextMenuStrip();
 readonly Timer checkOwner=new Timer{Interval=750};
 readonly string pipe;
 readonly int owner;
 bool sending;

 public ResidentTray(string pipe,int owner){
  this.pipe=pipe;this.owner=owner;
  var open=menu.Items.Add("打开桌宠管理");
  open.Click+=(_,__)=>Send("desktop_open_management");
  SetupVoiceMenu();
  menu.Items.Add("找回大肥鱼").Click+=(_,__)=>Send("desktop_recall");
  menu.Items.Add("切换专注").Click+=(_,__)=>Send("desktop_toggle_focus");
  menu.Items.Add(new ToolStripSeparator());
  menu.Items.Add("退出桌宠").Click+=(_,__)=>Send("desktop_quit");
  icon=new NotifyIcon{Icon=AppArtwork.Tray,Text="守一桌伴",ContextMenuStrip=menu,Visible=true};
  icon.DoubleClick+=(_,__)=>Send("desktop_open_management");
  checkOwner.Tick+=(_,__)=>{
   try{using(var process=Process.GetProcessById(owner))if(process.HasExited)ExitThread();}
   catch(ArgumentException){ExitThread();}
  };
  Microsoft.Win32.SystemEvents.SessionSwitch+=SessionSwitch;
  Microsoft.Win32.SystemEvents.PowerModeChanged+=PowerModeChanged;
  checkOwner.Start();
  AnonymousMetrics.Start();
 }

 void SessionSwitch(object sender,Microsoft.Win32.SessionSwitchEventArgs args){
  if(args.Reason==Microsoft.Win32.SessionSwitchReason.SessionLock)SendSession("locked");
  if(args.Reason==Microsoft.Win32.SessionSwitchReason.SessionUnlock)SendSession("unlocked");
 }
 void PowerModeChanged(object sender,Microsoft.Win32.PowerModeChangedEventArgs args){
  if(args.Mode==Microsoft.Win32.PowerModes.Suspend)SendSession("suspended");
  if(args.Mode==Microsoft.Win32.PowerModes.Resume)SendSession("resumed");
 }
 void SendSession(string state){
  try{NativePipe.Request<ControlSnapshot>(pipe,new ControlRequest{action="desktop_session_event",text=state});}
  catch(Exception error){if(!(error is IOException||error is TimeoutException||error is InvalidOperationException))throw;}
 }

 async void Send(string action){
  if(sending)return;
  sending=true;
  if(action=="desktop_open_management")AllowSetForegroundWindow(owner);
  try{
   await Task.Run(()=>NativePipe.Request<ControlSnapshot>(pipe,new ControlRequest{action=action}));
  }catch(Exception error){
   if(!(error is IOException||error is TimeoutException||error is InvalidOperationException))throw;
   if(action!="desktop_quit"&&icon.Visible)icon.ShowBalloonTip(3000,"守一桌伴","桌宠暂时没有响应，可以再试一次。",ToolTipIcon.Info);
  }finally{sending=false;}
 }

 protected override void ExitThreadCore(){
  Microsoft.Win32.SystemEvents.SessionSwitch-=SessionSwitch;
  Microsoft.Win32.SystemEvents.PowerModeChanged-=PowerModeChanged;
  DisposeVoiceMenu();
  checkOwner.Dispose();
  icon.Visible=false;icon.Dispose();menu.Dispose();
  base.ExitThreadCore();
 }
}
