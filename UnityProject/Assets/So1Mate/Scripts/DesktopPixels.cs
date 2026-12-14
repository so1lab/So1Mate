using System;
using System.Runtime.InteropServices;
using UnityEngine;

namespace Mori {
 // One image per physical monitor. Do not stitch gaps or discard the taskbar.
 internal static class DesktopPixels {
  [StructLayout(LayoutKind.Sequential)]
  struct Header {
   public int size,width,height;
   public ushort planes,bits;
   public int compression,bytes,xppm,yppm,used,important;
  }
  [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr window);
  [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr window,IntPtr dc);
  [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
  [DllImport("gdi32.dll")] static extern IntPtr CreateDIBSection(IntPtr dc,ref Header info,uint usage,out IntPtr pixels,IntPtr section,uint offset);
  [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc,IntPtr obj);
  [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
  [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr obj);
  [DllImport("gdi32.dll")] static extern bool BitBlt(IntPtr dst,int x,int y,int w,int h,IntPtr src,int sx,int sy,uint op);
  [DllImport("gdi32.dll")] static extern bool StretchBlt(IntPtr dst,int x,int y,int w,int h,IntPtr src,int sx,int sy,int sw,int sh,uint op);
  [DllImport("gdi32.dll")] static extern int SetStretchBltMode(IntPtr dc,int mode);
  [DllImport("gdi32.dll")] static extern bool GdiFlush();

  internal static ScreenFrame[] Read(DesktopMonitor[] monitors){
   if(monitors==null||monitors.Length<1||monitors.Length>8)throw new InvalidOperationException("全屏视觉需要 1 至 8 块可用显示器。");
   var frames=new ScreenFrame[monitors.Length];
   int budget=16*1024*1024;
   var screen=GetDC(IntPtr.Zero);
   if(screen==IntPtr.Zero)throw new InvalidOperationException("Windows 当前无法读取屏幕。");
   try{
    for(int i=0;i<frames.Length;i++){
     var m=monitors[i];int w=m.right-m.left,h=m.bottom-m.top;
     if(w<=0||h<=0)throw new InvalidOperationException("显示器尺寸异常，请重试。");
     string data=ReadRect(screen,m.left,m.top,w,h);
     if((budget-=data.Length)<0)throw new InvalidOperationException("全部屏幕图片超过 12 MiB，本次未发送。");
     frames[i]=new ScreenFrame{left=m.left,top=m.top,width=w,height=h,primary=m.primary,jpeg=data};
    }
    return frames;
   }finally{ReleaseDC(IntPtr.Zero,screen);}
  }

  // Positive DIB height and Unity textures both start at bottom left.
  internal static string ReadRect(IntPtr source,int left,int top,int width,int height){
   double ratio=Math.Min(1,3840.0/Math.Max(width,height));
   int w=Math.Max(1,(int)Math.Round(width*ratio)),h=Math.Max(1,(int)Math.Round(height*ratio));
   var header=new Header{size=40,width=w,height=h,planes=1,bits=32};
   IntPtr dc=CreateCompatibleDC(source),bmp=IntPtr.Zero,old=IntPtr.Zero;
   Texture2D texture=null;
   try{
    if(dc==IntPtr.Zero)throw new InvalidOperationException();
    bmp=CreateDIBSection(dc,ref header,0,out var pixels,IntPtr.Zero,0);
    if(bmp==IntPtr.Zero||pixels==IntPtr.Zero)throw new InvalidOperationException();
    old=SelectObject(dc,bmp);
    if(old==IntPtr.Zero||old==new IntPtr(-1))throw new InvalidOperationException();
    const uint CopyLayers=0x40CC0020;
    if(ratio<1)SetStretchBltMode(dc,4);
    bool copied=ratio==1?BitBlt(dc,0,0,w,h,source,left,top,CopyLayers):
      StretchBlt(dc,0,0,w,h,source,left,top,width,height,CopyLayers);
    if(!copied||!GdiFlush())throw new InvalidOperationException("Windows 无法获取完整屏幕，请稍后再试。");
    bool visible=false;
    for(int i=0;i<w*h;i+=131)if((Marshal.ReadInt32(pixels,i*4)&0xffffff)!=0){visible=true;break;}
    if(!visible)throw new InvalidOperationException("有屏幕是全黑的，可能处于锁屏或受保护状态，本次未发送。");
    texture=new Texture2D(w,h,TextureFormat.BGRA32,false);
    texture.LoadRawTextureData(pixels,w*h*4);
    var jpeg=ImageConversion.EncodeToJPG(texture,91);
    if(jpeg==null||jpeg.Length==0)throw new InvalidOperationException("全屏图像编码失败。");
    return Convert.ToBase64String(jpeg);
   }finally{
    if(old!=IntPtr.Zero&&old!=new IntPtr(-1))SelectObject(dc,old);
    if(bmp!=IntPtr.Zero)DeleteObject(bmp);
    if(dc!=IntPtr.Zero)DeleteDC(dc);
    if(texture!=null)UnityEngine.Object.Destroy(texture);
   }
  }
 }
}
