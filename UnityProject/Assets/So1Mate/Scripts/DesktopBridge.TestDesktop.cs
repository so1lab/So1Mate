using System;
using System.Runtime.InteropServices;

namespace Mori {
 public sealed partial class DesktopBridge {
  [ComImport, Guid("A5CD92FF-29BE-454C-8D04-D82879FB3F1B"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
  interface IVirtualDesktopManager {
   [PreserveSig] int IsWindowOnCurrentVirtualDesktop(IntPtr window,[MarshalAs(UnmanagedType.Bool)] out bool current);
   [PreserveSig] int GetWindowDesktopId(IntPtr window,out Guid desktopId);
   [PreserveSig] int MoveWindowToDesktop(IntPtr window,ref Guid desktopId);
  }

  bool isolatedDesktopInput;
  internal bool IsolatedContact=>isolatedDesktopInput;
  internal bool HasStartupVirtualDesktop {get;private set;}
  internal bool PlacePlayerOnVirtualDesktop(Guid target,bool isolatedTest=false) {
   if(!Available||!LocatePlayerWindow())return false;
   // Register the player offscreen and with no activation.
   SetWindowLong(handle,-20,(originalExStyle&~0x80)|0x08040000);
   SetWindowPos(handle,IntPtr.Zero,-31000,-31000,0,0,0x0040|0x0010|0x0004|0x0001);
   try {
    if(!MoveIsolatedWindow(handle,target))return false;
    isolatedDesktopInput=isolatedTest;
    HasStartupVirtualDesktop=true;
    UnityEngine.Debug.Log((isolatedTest?"Test player":"Player")+" assigned to virtual desktop "+target);
    return true;
   } catch(COMException error){
    UnityEngine.Debug.LogWarning("Virtual desktop assignment: "+error.Message);return false;
   }
  }

  internal bool VisibleOnUserDesktop(){
   if(!Available||handle==IntPtr.Zero)return false;
   object service=null;
   try{
    service=Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("AA509086-5CA9-4C25-8F95-589D3C07B48A"),true));
    return ((IVirtualDesktopManager)service).IsWindowOnCurrentVirtualDesktop(handle,out bool current)==0&&current;
   }catch(Exception){return false;}
   finally{if(service!=null)Marshal.ReleaseComObject(service);}
  }
  bool MoveIsolatedWindow(IntPtr window,Guid target){
   object service=null;
   try {
    var cls=Type.GetTypeFromCLSID(new Guid("AA509086-5CA9-4C25-8F95-589D3C07B48A"),true);
    service=Activator.CreateInstance(cls);
    var manager=(IVirtualDesktopManager)service;
    for(int attempt=0;attempt<12;attempt++){
     if(manager.MoveWindowToDesktop(window,ref target)==0&&manager.GetWindowDesktopId(window,out var actual)==0&&actual==target)
      return true;
     System.Threading.Thread.Sleep(35);
    }
    return false;
   } finally {if(service!=null)Marshal.ReleaseComObject(service);}
  }
 }
}
