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

  // One reusable DIB per approved session. Never encode subsequent frames.
  internal sealed class LocalReader : IDisposable {
   IntPtr dc,bmp,old,pixels;
   readonly int width,height;
   internal readonly int[] buffer;
   internal LocalReader(int w,int h){
    if(w<1||h<1||w>960||h>640)throw new ArgumentOutOfRangeException();
    width=w;height=h;buffer=new int[w*h];
    var header=new Header{size=40,width=w,height=-h,planes=1,bits=32};
    try{
     dc=CreateCompatibleDC(IntPtr.Zero);
     if(dc==IntPtr.Zero)throw new InvalidOperationException("无法准备本地追踪。");
     bmp=CreateDIBSection(dc,ref header,0,out pixels,IntPtr.Zero,0);
     if(bmp==IntPtr.Zero||pixels==IntPtr.Zero)throw new InvalidOperationException("无法准备追踪画面。");
     old=SelectObject(dc,bmp);
     if(old==IntPtr.Zero||old==new IntPtr(-1))throw new InvalidOperationException("无法准备画面缓存。");
    }catch{Dispose();throw;}
   }
   internal void Read(int x,int y){
    var src=GetDC(IntPtr.Zero);
    if(src==IntPtr.Zero)throw new InvalidOperationException("无法读取追踪画面。");
    try{
     if(!BitBlt(dc,0,0,width,height,src,x,y,0x00CC0020)||!GdiFlush())throw new InvalidOperationException("追踪画面不可用。");
     Marshal.Copy(pixels,buffer,0,buffer.Length);
    }finally{ReleaseDC(IntPtr.Zero,src);}
   }
   public void Dispose(){
    if(dc==IntPtr.Zero)return;
    if(old!=IntPtr.Zero&&old!=new IntPtr(-1))SelectObject(dc,old);
    if(bmp!=IntPtr.Zero)DeleteObject(bmp);
    DeleteDC(dc);dc=IntPtr.Zero;
   }
  }

  internal static ScreenFrame ReadLocal(int x,int y,int w,int h,int markerX,int markerY,int[] seed=null){
   if(w<1||h<1||w>960||h>640)throw new InvalidOperationException("局部范围无效。");
   var screen=GetDC(IntPtr.Zero);
   if(screen==IntPtr.Zero)throw new InvalidOperationException("Windows 当前无法读取画面。");
   try{
    return new ScreenFrame{width=w,height=h,localPatch=true,locate=markerX<0,anchorX=markerX,anchorY=markerY,
     jpeg=ReadRect(screen,x,y,w,h,markerX,markerY,seed)};
   }finally{ReleaseDC(IntPtr.Zero,screen);}
  }

  // Positive DIB height and Unity textures both start at bottom left.
  internal static string ReadRect(IntPtr source,int left,int top,int width,int height,int markerX=-1,int markerY=-1,int[] seed=null){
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
    if(seed!=null){
     if(seed.Length!=w*h)throw new ArgumentException();
     for(int y=0;y<h;y++)Marshal.Copy(IntPtr.Add(pixels,y*w*4),seed,(h-1-y)*w,w);
    }
    if(markerX>=0&&markerY>=0){
     // Add pointers OUTSIDE the source pixels. Keep even a small digit at
     // the cursor unobscured. DIB and Texture2D both use a bottom-up origin.
     const int pad=16;
     int stride=w+pad*2,rows=h+pad*2;
     var framed=new int[stride*rows];
     Array.Fill(framed,0x143148);
     for(int y=0;y<h;y++)Marshal.Copy(IntPtr.Add(pixels,y*w*4),framed,(y+pad)*stride+pad,w);
     for(int n=0;n<13;n++){
      int radius=(13-n)*2/3;
      for(int t=-radius;t<=radius;t++){
       int x=pad+markerX+t,y=pad+h-1-markerY+t;
       framed[(n+2)*stride+x]=framed[(rows-3-n)*stride+x]=0x2BEAF1;
       framed[y*stride+n+2]=framed[y*stride+stride-3-n]=0x2BEAF1;
      }
     }
     texture=new Texture2D(stride,rows,TextureFormat.BGRA32,false);
     texture.SetPixelData(framed,0);
    }else{
     texture=new Texture2D(w,h,TextureFormat.BGRA32,false);
     texture.LoadRawTextureData(pixels,w*h*4);
    }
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
