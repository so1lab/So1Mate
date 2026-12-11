using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text;

internal static class PeerSpriteBounds {
 [StructLayout(LayoutKind.Sequential)] struct R {public int left,top,right,bottom;}
 [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h,out R rect);
 [DllImport("user32.dll")] static extern bool PrintWindow(IntPtr h,IntPtr dc,uint flags);
 [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h,out uint pid);
 [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetWindowText(IntPtr h,StringBuilder text,int len);
 internal static void Write(long handle){
  try{
   var h=new IntPtr(handle);var title=new StringBuilder(64);GetWindowText(h,title,64);
   uint pid;GetWindowThreadProcessId(h,out pid);
   if(title.ToString()!="dsh-pet 桌宠（桌面模式）")return;
   using(var p=Process.GetProcessById((int)pid)){
    if(!p.MainModule.FileName.EndsWith(@"\.dsh\electron\electron.exe",StringComparison.OrdinalIgnoreCase))return;
   }
   R before,after;if(!GetWindowRect(h,out before))return;
   int w=before.right-before.left,t=before.bottom-before.top;
   if(w<=0||t<=0||(long)w*t>12000000)return;
   using(var bitmap=new Bitmap(w,t,PixelFormat.Format32bppRgb)){
    using(var g=Graphics.FromImage(bitmap)){
     g.Clear(Color.Black);IntPtr dc=g.GetHdc();
     try{if(!PrintWindow(h,dc,2))return;}finally{g.ReleaseHdc(dc);}
    }
    if(!GetWindowRect(h,out after)||after.right-after.left!=w||after.bottom-after.top!=t)return;
    var area=new Rectangle(0,0,w,t);var data=bitmap.LockBits(area,ImageLockMode.ReadOnly,PixelFormat.Format32bppRgb);
    byte[] pixels=new byte[data.Stride*t];try{Marshal.Copy(data.Scan0,pixels,0,pixels.Length);}finally{bitmap.UnlockBits(data);}
    // Largest connected painted region avoids counting disconnected captions or a tray hint.
    const int step=4;int cols=(w+step-1)/step,rows=(t+step-1)/step;
    var mask=new bool[cols*rows];
    for(int y=0;y<t;y+=step)for(int x=0;x<w;x+=step){
     int off=y*w*4+x*4;mask[y/step*cols+x/step]=Math.Max(pixels[off],Math.Max(pixels[off+1],pixels[off+2]))>22;
    }
    int best=0;Rectangle result=Rectangle.Empty;var q=new Queue<int>();
    for(int i=0;i<mask.Length;i++){
     if(!mask[i])continue;
     int l=cols,r=0,top=rows,b=0,count=0;mask[i]=false;q.Enqueue(i);
     while(q.Count>0){int k=q.Dequeue(),x=k%cols,y=k/cols;count++;
      l=Math.Min(l,x);r=Math.Max(r,x);top=Math.Min(top,y);b=Math.Max(b,y);
      for(int dy=-1;dy<=1;dy++)for(int dx=-1;dx<=1;dx++){
       int xx=x+dx,yy=y+dy;if(xx<0||yy<0||xx>=cols||yy>=rows)continue;
       int j=yy*cols+xx;if(mask[j]){mask[j]=false;q.Enqueue(j);}
      }
     }
     if(count>best){best=count;result=Rectangle.FromLTRB(l*step,top*step,Math.Min(w,(r+1)*step),Math.Min(t,(b+1)*step));}
    }
    if(best<15||result.Width<12||result.Height<16||(long)result.Width*result.Height>w*(long)t*.88)return;
    Console.Write("{0} {1} {2} {3}",after.left+result.Left,after.top+result.Top,after.left+result.Right,after.top+result.Bottom);
   }
  }catch(System.ComponentModel.Win32Exception){}catch(ArgumentException){}catch(InvalidOperationException){}catch(ExternalException){} 
 }
}