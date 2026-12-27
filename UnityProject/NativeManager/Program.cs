using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Web.Script.Serialization;
using System.Windows.Automation;
using System.Windows.Forms;
using Mori;

[assembly: System.Reflection.AssemblyProduct("守一桌伴 / So1Mate")]
internal static class Program {
 [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
 [DllImport("user32.dll")] static extern bool SetProcessDpiAwarenessContext(IntPtr context);
 static void ConfigureDpi(string[] args){
  // Only the fixed-grid Forms UI uses logical 96-DPI units. Keep probes, tray and
  // the desktop composer in physical screen coordinates shared with Unity.
  if(args.Length>0&&(args[0]=="--feed"||args[0]=="--manual"||args[0]=="--widget"||!args[0].StartsWith("--",StringComparison.Ordinal))){
   try{
    const int unawareGdiScaled=-5,unaware=-1;
    if(SetProcessDpiAwarenessContext(new IntPtr(unawareGdiScaled))||
       SetProcessDpiAwarenessContext(new IntPtr(unaware)))return;
   }catch(EntryPointNotFoundException){return;}
  }
  SetProcessDPIAware();
 }
 [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr parent,IntPtr after,string className,string title);
 [DllImport("user32.dll")] static extern bool EnumWindows(WindowVisitor visitor,IntPtr state);
 delegate bool WindowVisitor(IntPtr window,IntPtr state);

 [STAThread] static void Main(string[] args) {
  ConfigureDpi(args);
  if(args.Length==2&&args[0]=="--widget"){
   Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
   SkillWindow.Run(args[1]);return;
  }
  if(args.Length==3&&args[0]=="--broadcast"){
   Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
   BroadcastWindow.Run(args[1],args[2]);return;
  }
  if(args.Length==1&&args[0]=="--guide-probe"){GuideProbe.Run();return;}
  int x,y;
  if(args.Length==3&&args[0]=="--qa-layer-window"&&!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("MORI_MANAGER_QA"))&&
     int.TryParse(args[1],out x)&&int.TryParse(args[2],out y)) {
   Application.Run(new LayerTestWindow(x,y));
   return;
  }
  if(args.Length==1&&args[0]=="--desktop-icons") {WriteIcons();return;}
  long hwnd;if(args.Length==2&&args[0]=="--peer-sprite"&&long.TryParse(args[1],out hwnd)){PeerSpriteBounds.Write(hwnd);return;}
  if(args.Length==1&&args[0]=="--manual"){
   Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
   using(var form=ManagerForm.CreateManual())Application.Run(form);
   return;
  }
  if(args.Length==1&&args[0]=="--feed"){
   Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
   ManagerForm.RunFeed();return;
  }
  int trayOwner;
  if(args.Length==3&&args[0]=="--tray"&&int.TryParse(args[2],out trayOwner)){
   Application.EnableVisualStyles();
   Application.Run(new ResidentTray(args[1],trayOwner));
   return;
  }
  if((args.Length==3||args.Length==4)&&args[0]=="--desktop-input") {
   Application.EnableVisualStyles();
   Application.SetCompatibleTextRenderingDefault(false);
   DesktopInputForm.Run(args[1],args[2],args.Length==4?args[3]:null);return;
  }
  int owner;
  if((args.Length!=2&&args.Length!=3)||!int.TryParse(args[1],out owner))return;
  Application.EnableVisualStyles();
  Application.SetCompatibleTextRenderingDefault(false);
  Application.Run(new ManagerForm(args[0],owner,args.Length==3?args[2]:null));
 }

 static void WriteIcons() {
  var icons=new DesktopIcons{status="unavailable"};
  try {
   IntPtr folder=IntPtr.Zero;
   EnumWindows((window,_)=>{
    var desktop=FindWindowEx(window,IntPtr.Zero,"SHELLDLL_DefView",null);
    if(desktop==IntPtr.Zero)return true;
    folder=FindWindowEx(desktop,IntPtr.Zero,"SysListView32",null);
    return folder==IntPtr.Zero;
   },IntPtr.Zero);
   if(folder!=IntPtr.Zero) {
    var desktop=AutomationElement.FromHandle(folder);
    var children=desktop.FindAll(TreeScope.Children,new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.ListItem));
    for(int i=0;i<children.Count;i++) {
     var item=children[i].Current;var bounds=item.BoundingRectangle;
     if(bounds.IsEmpty||bounds.Width<=0||bounds.Height<=0||item.IsOffscreen)continue;
     if(icons.items.Count==128){icons.truncated=true;break;}
     if(string.IsNullOrWhiteSpace(item.Name))continue;
     icons.items.Add(new DesktopIcon{name=item.Name,x=(int)(bounds.Left+bounds.Width*.5),y=(int)(bounds.Top+bounds.Height*.5)});
    }
    icons.status="available";
   }
  } catch(ElementNotAvailableException) {} catch(COMException) {} catch(InvalidOperationException) {}
  using(var writer=new StreamWriter(Console.OpenStandardOutput(),new UTF8Encoding(false)))
   writer.Write(new JavaScriptSerializer().Serialize(icons));
 }
}
