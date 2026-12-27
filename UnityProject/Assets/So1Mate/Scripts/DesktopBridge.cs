using System;
using System.Text;
using System.Runtime.InteropServices;
using UnityEngine;

namespace Mori {
 // Original, small Win32 adapter. It controls only our own window.
 public sealed partial class DesktopBridge {
  public struct WindowTarget {public IntPtr Handle;public string Title;public Rect Bounds;}
  [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left,Top,Right,Bottom; }
  [StructLayout(LayoutKind.Sequential)] struct POINT { public int X,Y; }
  [StructLayout(LayoutKind.Sequential)] struct MARGINS { public int L,R,T,B; }
  [DllImport("user32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)] static extern int GetClassNameW(IntPtr hwnd,StringBuilder name,int capacity);
  [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
  [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
  [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h,out uint processId);
  [DllImport("user32.dll")] static extern bool GetCursorPos(out POINT p);
  [DllImport("user32.dll")] static extern bool ScreenToClient(IntPtr h,ref POINT p);
  [DllImport("user32.dll")] static extern bool ClientToScreen(IntPtr h,ref POINT p);
  [DllImport("user32.dll")] static extern uint GetDpiForWindow(IntPtr h);
  [DllImport("user32.dll")] static extern bool AllowSetForegroundWindow(int processId);
  [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h,out RECT r);
  [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetWindowText(IntPtr h,StringBuilder s,int n);
  [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h,int index);
  [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr h,int index,int value);
  [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h,IntPtr after,int x,int y,int w,int ht,uint flags);
  [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h,int mode);
  [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
  [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
  [DllImport("user32.dll")] static extern bool EnumWindows(WindowVisitor callback, IntPtr data);
  delegate bool WindowVisitor(IntPtr window,IntPtr data);
  [DllImport("user32.dll")] static extern bool SystemParametersInfo(uint action,uint param,out RECT r,uint flags);
  [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);
  [DllImport("dwmapi.dll")] static extern int DwmExtendFrameIntoClientArea(IntPtr h,ref MARGINS m);
  [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h,int attr,out RECT r,int size);
  [DllImport("dwmapi.dll",EntryPoint="DwmGetWindowAttribute")] static extern int DwmGetWindowFlag(IntPtr h,int attr,out int value,int size);
  IntPtr handle;int originalStyle,originalExStyle;RECT originalRect;bool passthrough;
  uint ownProcessId;
  public bool Overlay {get;private set;}
  public Rect WorkArea {get;private set;}
  public WindowTarget LastExternal;
  public int ExcludedProcess {get;set;}
  internal int BroadcastProcess {get;set;}
  public int InputProcess {get;set;}
  public bool Available {get{return Application.platform==RuntimePlatform.WindowsPlayer;}}
  public void Initialize() {
   if(!Available)return;
   using(var process=System.Diagnostics.Process.GetCurrentProcess())ownProcessId=(uint)process.Id;
   LocatePlayerWindow();
   RECT r;SystemParametersInfo(0x30,0,out r,0);WorkArea=new Rect(r.Left,r.Top,r.Right-r.Left,r.Bottom-r.Top);
  }
  // MainWindowHandle omits hidden windows. Match the Unity player in this process.
  bool LocatePlayerWindow(){
   var player=IntPtr.Zero;
   EnumWindows((window,_)=>{
    GetWindowThreadProcessId(window,out uint pid);if(pid!=ownProcessId)return true;
    var name=new StringBuilder(96);GetClassNameW(window,name,name.Capacity);
    if(name.ToString()!="UnityWndClass")return true;
    player=window;return false;
   },IntPtr.Zero);
   if(player==IntPtr.Zero)return false;
   if(handle!=player){
    handle=player;Overlay=false;originalStyle=GetWindowLong(handle,-16);
    originalExStyle=GetWindowLong(handle,-20);GetWindowRect(handle,out originalRect);
   }
   return true;
  }
  public Vector2 Cursor() {
   if(!Available)return Input.mousePosition;
   POINT p;GetCursorPos(out p);ScreenToClient(handle,ref p);return new Vector2(p.X,Screen.height-p.Y);
  }
  public Vector2 ToOverlay(int x,int y) {
   var point=new POINT{X=x,Y=y};ScreenToClient(handle,ref point);return new Vector2(point.X,point.Y);
  }
  public Vector2 ToScreen(int x,int y) {
   var point=new POINT{X=x,Y=y};ClientToScreen(handle,ref point);return new Vector2(point.X,point.Y);
  }
  public int WindowDpi() {
   if(!Available||handle==IntPtr.Zero)return 96;
   try {uint dpi=GetDpiForWindow(handle);return dpi>0?(int)dpi:96;}
   catch(EntryPointNotFoundException){return 96;}
  }
  public void AllowInputFocus(int processId) {if(Available)AllowSetForegroundWindow(processId);}
  public void RefreshWorkArea() {
   if(!Overlay||!SystemParametersInfo(0x30,0,out var area,0))return;
   var next=new Rect(area.Left,area.Top,area.Right-area.Left,area.Bottom-area.Top);
   if(next==WorkArea)return;
   WorkArea=next;
   SetWindowPos(handle,IntPtr.Zero,area.Left,area.Top,area.Right-area.Left,area.Bottom-area.Top,0x0004|0x0010);
  }
  public void FocusWindow(IntPtr window) {if(window!=IntPtr.Zero){if(IsIconic(window))ShowWindow(window,9);SetForegroundWindow(window);}}
  public bool LeftButtonDown(){return !isolatedDesktopInput&&(Available?(GetAsyncKeyState(1)&0x8000)!=0:Input.GetMouseButton(0));}
  internal bool EscapeDown()=>!isolatedDesktopInput&&Available&&(GetAsyncKeyState(27)&0x8000)!=0;
  public bool EmergencyReturn() {return !isolatedDesktopInput&&Available&&(GetAsyncKeyState(0x11)&0x8000)!=0&&(GetAsyncKeyState(0x12)&0x8000)!=0&&(GetAsyncKeyState(0x4D)&0x8000)!=0;}
  public void SetOverlay(bool value) {
   if(!Available||!LocatePlayerWindow())return;
   Overlay=value;passthrough=false;
   if(value){
    RECT area;SystemParametersInfo(0x30,0,out area,0);WorkArea=new Rect(area.Left,area.Top,area.Right-area.Left,area.Bottom-area.Top);
    if(IsIconic(handle))ShowWindow(handle,4);
    SetWindowLong(handle,-16,unchecked((int)0x90000000));
    SetWindowLong(handle,-20,originalExStyle|0x80000);
    MARGINS m=new MARGINS{L=-1,R=-1,T=-1,B=-1};DwmExtendFrameIntoClientArea(handle,ref m);
    SetWindowPos(handle,new IntPtr(-1),area.Left,area.Top,area.Right-area.Left,area.Bottom-area.Top,0x0020|0x0040|0x0010);
    if(!IsWindowVisible(handle))ShowWindow(handle,4);
    Overlay=IsWindowVisible(handle)&&!IsIconic(handle);
   }else{
    MARGINS m=new MARGINS();DwmExtendFrameIntoClientArea(handle,ref m);
    SetWindowLong(handle,-16,originalStyle);SetWindowLong(handle,-20,originalExStyle);
    SetWindowPos(handle,new IntPtr(-2),originalRect.Left,originalRect.Top,originalRect.Right-originalRect.Left,originalRect.Bottom-originalRect.Top,0x0020|0x0040);
   }
  }
  public void HitTest(bool interactive) {
   if(!Available||!Overlay)return;bool next=!interactive;if(next==passthrough)return;passthrough=next;
   int ex=GetWindowLong(handle,-20);SetWindowLong(handle,-20,next?ex|0x20:ex&~0x20);
  }
  public bool RefreshTarget() {
   if(!Available)return false;IntPtr h=GetForegroundWindow();
   if(TryWindowTarget(h,out var current))LastExternal=current;
   if(LastExternal.Handle==IntPtr.Zero)return false;
   if(TryWindowTarget(LastExternal.Handle,out var previous)){LastExternal=previous;return true;}
   LastExternal=default;return false;
  }

  bool TryWindowTarget(IntPtr window,out WindowTarget target){
   target=default;
   if(window==IntPtr.Zero||window==handle)return false;
   GetWindowThreadProcessId(window,out uint processId);
   if(processId==0||processId==ExcludedProcess||processId==BroadcastProcess||processId==InputProcess||
      processId==ownProcessId||(GetWindowLong(window,-20)&0x80)!=0)return false;
   var name=new StringBuilder(256);GetWindowText(window,name,256);
   if(name.Length==0||name.ToString()=="Program Manager"||!QueryWindow(window,out var bounds))return false;
   target=new WindowTarget{Handle=window,Title=name.ToString(),Bounds=bounds};return true;
  }

  internal WindowTarget WindowNearEdge(Func<Rect,bool> accepts){
   if(!Available||!Overlay)return default;
   // The automated ledge scene owns a test HWND. Never snap the test
   // avatar onto a user's overlapping window, even after destroying the fixture.
   if(isolatedDesktopInput&&Environment.GetEnvironmentVariable("SO1MATE_QA_STORY")=="1"){
    if(QueryWindow(TestLedgeWindow,out var rect)&&accepts(rect))
     return new WindowTarget{Handle=TestLedgeWindow,Title="测试窗沿",Bounds=rect};
    return default;
   }
   WindowTarget chosen=default;
   EnumWindows((window,_)=>{
    if(!TryWindowTarget(window,out var target)||!accepts(target.Bounds))return true;
    chosen=target;return false;
   },IntPtr.Zero);
   return chosen;
  }
  internal static uint SeatOwner(IntPtr target){
   if(target==IntPtr.Zero)return 0;
   GetWindowThreadProcessId(target,out var pid);return pid;
  }
  public bool QueryWindow(IntPtr target,out Rect bounds){
   bounds=new Rect();if(!Available||target==IntPtr.Zero||!IsWindowVisible(target)||IsIconic(target))return false;
   if(target!=TestLedgeWindow&&DwmGetWindowFlag(target,14,out int cloaked,sizeof(int))==0&&cloaked!=0)return false;
   RECT r;if(DwmGetWindowAttribute(target,9,out r,Marshal.SizeOf(typeof(RECT)))!=0&&!GetWindowRect(target,out r))return false;
   var topLeft=ToOverlay(r.Left,r.Top);
   var bottomRight=ToOverlay(r.Right,r.Bottom);
   bounds=new Rect(topLeft.x,Screen.height-topLeft.y,bottomRight.x-topLeft.x,bottomRight.y-topLeft.y);
   return bounds.width>0&&bounds.height>0;
  }
  // Query only the DSH desktop pet's render windows. Bounds are in screen pixels.
  internal Vector2[] ReadCompanionWindows(System.Collections.Generic.List<long> handles=null){
   var positions=new System.Collections.Generic.List<Vector2>();
   object service=null;
   try{
    service=Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("AA509086-5CA9-4C25-8F95-589D3C07B48A"),true));
    var desktops=(IVirtualDesktopManager)service;
    bool here=desktops.IsWindowOnCurrentVirtualDesktop(handle,out bool current)==0&&current;
    bool hasId=desktops.GetWindowDesktopId(handle,out var own)==0&&own!=Guid.Empty;
    if(!here&&!hasId)return null;
    bool complete=EnumWindows((window,_)=>{
     if(window==handle||!IsWindowVisible(window)||IsIconic(window))return true;
     var title=new StringBuilder(64);GetWindowText(window,title,title.Capacity);
     if(title.ToString()!="dsh-pet 桌宠（桌面模式）")return true;
     var cls=new StringBuilder(64);GetClassNameW(window,cls,cls.Capacity);
     if(!cls.ToString().StartsWith("Chrome_WidgetWin_",StringComparison.Ordinal))return true;
     GetWindowThreadProcessId(window,out uint pid);
     try{
      using var proc=System.Diagnostics.Process.GetProcessById((int)pid);
      if(!string.Equals(proc.ProcessName,"electron",StringComparison.OrdinalIgnoreCase))return true;
      string path=proc.MainModule.FileName;
      if(!path.EndsWith(@"\.dsh\electron\electron.exe",StringComparison.OrdinalIgnoreCase))return true;
     }catch(Exception ex) when(ex is System.ComponentModel.Win32Exception or ArgumentException or InvalidOperationException){return true;}
     bool same=hasId&&desktops.GetWindowDesktopId(window,out var other)==0&&other==own;
     if(!same&&!(here&&desktops.IsWindowOnCurrentVirtualDesktop(window,out bool visible)==0&&visible))return true;
     if(DwmGetWindowFlag(window,14,out int cloak,sizeof(int))==0&&(here?cloak!=0:(cloak&1)!=0))return true;
     if(GetWindowRect(window,out var r)&&r.Right>r.Left&&r.Bottom>r.Top)
      {positions.Add(new Vector2((r.Left+r.Right)*.5f,(r.Top+r.Bottom)*.5f));handles?.Add(window.ToInt64());}
     return true;
    },IntPtr.Zero);
    return complete?positions.ToArray():null;
   }catch(COMException){return null;}
   finally{if(service!=null)Marshal.ReleaseComObject(service);}
  }
  public void Restore(){if(Overlay)SetOverlay(false);}
 }
}
