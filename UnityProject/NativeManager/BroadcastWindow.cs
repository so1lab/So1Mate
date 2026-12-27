using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.IO.MemoryMappedFiles;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Mori;

// A normal, opaque top-level window for OBS Window Capture. No desktop sampling, layered window or topmost flag.
internal sealed partial class BroadcastWindow : Form {
 const int N=BroadcastFrame.Side;
 readonly Timer timer=new Timer{Interval=15};
 readonly JavaScriptSerializer json=new JavaScriptSerializer();
 readonly MemoryMappedViewAccessor source;
 readonly Process owner;
 readonly byte[] raw=new byte[BroadcastFrame.Bytes];
 readonly Bitmap avatar=new Bitmap(N,N,PixelFormat.Format32bppArgb);
 Bitmap scene;
 string loaded;
 int last;
 BroadcastFrame frame;
 static readonly Color Navy=C(0x20364A),Cream=C(0xFFFAF0),Teal=C(0x147466);
 static Color C(int x){return Color.FromArgb(x>>16,(x>>8)&255,x&255);}
 internal static void Run(string token,string pid){
  int id;Guid guid;
  if(!Guid.TryParseExact(token,"N",out guid)||!int.TryParse(pid,out id))return;
  try{
   using(var owner=Process.GetProcessById(id))
   using(var map=MemoryMappedFile.OpenExisting(@"Local\So1MateLive-"+token,MemoryMappedFileRights.Read))
   using(var data=map.CreateViewAccessor(0,BroadcastFrame.Offset+BroadcastFrame.Bytes,MemoryMappedFileAccess.Read))
   using(var view=new BroadcastWindow(owner,data))Application.Run(view);
  }catch(Exception ex){Trace.WriteLine(ex.GetType().Name);}
 }
 [ComImport,Guid("A5CD92FF-29BE-454C-8D04-D82879FB3F1B"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
 interface IVirtualDesktopManager{
  [PreserveSig]int Current(IntPtr window,out bool current);
  [PreserveSig]int Desktop(IntPtr window,out Guid desktop);
  [PreserveSig]int Move(IntPtr window,ref Guid desktop);
 }
 protected override bool ShowWithoutActivation{get{return true;}}
 protected override void OnHandleCreated(EventArgs e){
  base.OnHandleCreated(e);
  try{
   var service=(IVirtualDesktopManager)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("AA509086-5CA9-4C25-8F95-589D3C07B48A")));
   Guid target;
   try{
    if(Guid.TryParse(Environment.GetEnvironmentVariable("SO1PET_TEST_DESKTOP"),out target)||
       (owner.MainWindowHandle!=IntPtr.Zero&&service.Desktop(owner.MainWindowHandle,out target)==0))service.Move(Handle,ref target);
   }finally{Marshal.ReleaseComObject(service);}
  }catch(COMException){}
 }
 BroadcastWindow(Process parent,MemoryMappedViewAccessor data){
  owner=parent;source=data;
  Text="守一桌伴 · 直播画面";
  Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);
  AutoScaleMode=AutoScaleMode.None;StartPosition=FormStartPosition.CenterScreen;
  DoubleBuffered=true;ResizeRedraw=true;BackColor=Color.Black;
  MinimumSize=new Size(496,309);
  var bounds=Screen.PrimaryScreen.WorkingArea;
  int unit=Math.Min(120,Math.Min((bounds.Width-32)/16,(bounds.Height-72)/9));
  ClientSize=new Size(16*unit,9*unit);
  timer.Tick+=delegate{ReadFrame();};timer.Start();
 }
 protected override void Dispose(bool disposing){
  if(disposing){timer.Dispose();avatar.Dispose();if(scene!=null)scene.Dispose();}
  base.Dispose(disposing);
 }
 internal static void CheckPicture(string path){
  if(new FileInfo(path).Length>33554432)throw new InvalidDataException();
  using(var img=Image.FromFile(path)){
   if((long)img.Width*img.Height>24000000||(img.RawFormat.Guid!=ImageFormat.Png.Guid&&img.RawFormat.Guid!=ImageFormat.Jpeg.Guid))throw new InvalidDataException();
  }
 }
 void Background(BroadcastLayout l){
  string key=l.background+"|"+l.image;
  if(key==loaded)return;
  loaded=key;
  if(scene!=null){scene.Dispose();scene=null;}
  if(l.background==1)return;
  if(l.background==2){
   try{
    CheckPicture(l.image);
    using(var src=Image.FromFile(l.image))scene=new Bitmap(src);
    return;
   }catch(Exception){}
  }
  using(var input=typeof(BroadcastWindow).Assembly.GetManifestResourceStream("So1Mate.Live.png"))
  using(var src=Image.FromStream(input))scene=new Bitmap(src);
 }
 void ReadFrame(){
  int version=source.ReadInt32(0);
  if(version<0||owner.HasExited){Close();return;}
  if(version==last||(version&1)!=0||WindowState==FormWindowState.Minimized)return;
  System.Threading.Thread.MemoryBarrier();
  int len=source.ReadInt32(4);
  if(len<2||len>BroadcastFrame.Offset-8)return;
  byte[] buffer=new byte[len];source.ReadArray(8,buffer,0,len);
  source.ReadArray(BroadcastFrame.Offset,raw,0,raw.Length);
  System.Threading.Thread.MemoryBarrier();
  if(source.ReadInt32(0)!=version)return;
  var packet=json.Deserialize<BroadcastFrame>(Encoding.UTF8.GetString(buffer));
  if(packet==null||packet.layout==null)return;
  FitCanvas(packet.layout);
  Background(packet.layout);
  var rect=new Rectangle(0,0,N,N);
  var bmp=avatar.LockBits(rect,ImageLockMode.WriteOnly,PixelFormat.Format32bppArgb);
  try{Marshal.Copy(raw,0,bmp.Scan0,raw.Length);}finally{avatar.UnlockBits(bmp);}
  last=version;frame=packet;Invalidate();
 }
 // Sea room furniture is drawn in programme coordinates, independently of the camera.
 static void Brand(Graphics g){
  using(var b=new SolidBrush(Color.FromArgb(55,12,65,105)))g.FillEllipse(b,61,58,58,24);
  using(var p=new Pen(Color.White,5)){
   g.DrawArc(p,65,37,42,27,186,126);
   g.DrawLine(p,115,36,115,49);g.DrawLine(p,108,42,122,42);
  }
  g.FillEllipse(Brushes.White,66,52,48,24);
  g.FillPolygon(Brushes.White,new[]{new Point(73,64),new Point(51,52),new Point(55,63),new Point(51,76)});
  g.FillEllipse(Brushes.SteelBlue,99,58,6,6);
  Label(g,"守一桌伴",132,22,185,71,41,Navy,true);
  Label(g,"守一桌伴",130,19,185,71,41,Color.White,true);
  using(var p=new Pen(C(0xFFDB78),5))g.DrawLine(p,326,42,316,75);
  Label(g,"So1Mate",344,26,212,67,34,Navy,true);
  Label(g,"So1Mate",342,23,212,67,34,Color.White,true);
 }
 static void Furniture(Graphics g,float x,bool rice){
  var state=g.Save();g.TranslateTransform(x,984);
  using(var shadow=new SolidBrush(Color.FromArgb(40,90,50,30)))g.FillEllipse(shadow,-100,-6,207,36);
  if(rice){
   g.TranslateTransform(0,-80);
   using(var p=new Pen(Navy,6)){
    g.FillEllipse(Brushes.FloralWhite,-66,-89,132,147);g.DrawArc(p,-66,-89,132,147,180,180);
    for(int i=0;i<5;i++)Tile(g,-42+i*18,-62-i%2*9,10,5,2,C(0xE4BB80));
    Tile(g,-36,75,72,20,7,Cream,true);
    using(var b=new SolidBrush(C(0x83DFD5)))g.FillPie(b,-77,-112,154,196,0,180);
    g.FillEllipse(Brushes.FloralWhite,-37,11,74,32);g.FillEllipse(Brushes.SteelBlue,13,21,8,8);
    g.DrawArc(p,-77,-112,154,196,0,180);g.DrawLine(p,-77,-14,77,-14);
   }
  }else{
   Tile(g,-8,-115,16,118,7,Navy);
   using(var pen=new Pen(Navy,7)){
    g.FillEllipse(Brushes.FloralWhite,-73,-15,146,31);g.DrawEllipse(pen,-73,-15,146,31);
    g.TranslateTransform(0,-155);g.RotateTransform(-26);
    using(var b=new SolidBrush(Navy)){
     g.DrawArc(pen,-75,-78,150,157,0,180);
     g.FillEllipse(b,-88,-15,27,27);g.FillEllipse(b,61,-15,27,27);
    }
    Tile(g,-57,-114,114,180,56,Navy);Tile(g,-50,-106,100,163,49,Cream);
    Tile(g,-41,-97,82,103,40,C(0x78D9C9));
    for(int i=0;i<3;i++)Tile(g,-26,-73+20*i,52,7,3,Navy);
    Tile(g,-13,17,26,26,13,Navy);Tile(g,-7,23,14,14,7,C(0xFFC969));
   }
  }
  g.Restore(state);
 }
 static void Medal(Graphics g,BroadcastFrame f,float x){
  if(String.IsNullOrEmpty(f.goal))return;
  string tag=!String.IsNullOrEmpty(f.label)?f.label:f.streak;
  float w=65+f.goal.Length*34+(String.IsNullOrEmpty(tag)?0:tag.Length*33+33);
  x=Clamp(x-w/2,24,1896-w);
  Tile(g,x,33,w,73,23,Navy);
  g.FillPolygon(Brushes.Gold,new[]{new PointF(x+17,58),new PointF(x+28,67),new PointF(x+36,52),new PointF(x+45,67),new PointF(x+56,58),new PointF(x+50,81),new PointF(x+23,81)});
  Label(g,f.goal,x+63,32,34*f.goal.Length+6,72,31,Cream);
  if(!String.IsNullOrEmpty(tag))Label(g,tag,x+75+34*f.goal.Length,32,w-86-34*f.goal.Length,72,30,C(0xFFDA7C));
 }
 static string Balanced(string line){
  if(line.Length<=17)return line;
  int middle=line.Length/2;
  for(int i=0;i<=4;i++)foreach(int split in new[]{middle+i,middle-i})
   if("，。！？、；…".Contains(line[split-1]))return line.Insert(split,"\n");
  if("，。！？、；…”。".Contains(line[middle]))middle++;
  if(char.IsLowSurrogate(line[middle]))middle++;
  return line.Insert(middle,"\n");
 }
 static void Pointer(Graphics g,BroadcastFrame f,float bx,float by,float b,float cx,float ground,float scale,bool reverse){
  bool blast=f.state=="lost"&&f.burst>0&&f.burst<1;
  int index=blast?f.last:f.aim;
  if(index<0||index>=25)return;
  float tx=bx+(49+60*(index%5))*b,ty=by+(119+60*(index/5))*b;
  if(blast){
   float r=30+127*f.burst;
   using(var p=new Pen(Color.FromArgb((int)(255*(1-f.burst)),255,171,57),11*(1-f.burst))){
    g.DrawEllipse(p,tx-r,ty-r,2*r,2*r);
    for(int i=0;i<13;i++){
     float x=(float)Math.Cos(i*6.283/13),y=(float)Math.Sin(i*6.283/13);
     g.DrawLine(p,tx+x*r*1.15f,ty+y*r*1.15f,tx+x*r*1.47f,ty+y*r*1.47f);
    }
   }
   return;
  }
  if(f.tipY<=0)return;
  float sx=cx+(reverse?-1:1)*scale*f.tipX,sy=ground-(22+f.tipY)*scale;
  float dx=tx-sx,dy=ty-sy,len=(float)Math.Sqrt(dx*dx+dy*dy);
  if(len<12||len>1550)return;
  float start=10+f.press*5;
  using(var edge=new SolidBrush(Color.FromArgb(196,25,63,81)))
  using(var light=new SolidBrush(C(0xFFDB76))){
   for(float i=0;i<len-33;i+=21){
    float x=sx+i*dx/len,y=sy+i*dy/len,rad=i==0?start:4;
    if(i>0&&x>=bx&&x<=bx+338*b&&y>=by&&y<=by+444*b)break;
    g.FillEllipse(edge,x-rad-2,y-rad-2,2*rad+4,2*rad+4);
    g.FillEllipse(light,x-rad,y-rad,2*rad,2*rad);
   }
  }
 }
 static void LowerThird(Graphics g,BroadcastFrame f,float center,float ground,bool close){
  float w=824,x=Clamp(center-w/2,34,1890-w);
  bool quote=(f.speaker=="模拟弹幕"||f.speaker=="观众弹幕");
  if(f.first>=0){
   int a=f.votesA,b=f.votesB,n=a+b;
   float y=792;
   Tile(g,x+4,y+7,w,174,24,Navy);Tile(g,x,y,w,174,24,Cream,true);
   string prompt=f.pick>=0?"准备落子  ·  "+(f.pick==f.first?"A":"B"):f.seconds==0?"正在核对选择":"发弹幕选 A 或 B";
   Label(g,prompt,x+23,y+6,510,72,38,Navy,true);
   string status=f.seconds>0?"剩 "+f.seconds+" 秒":n==0?"无人投票":a==b?"平票":(a>b?"A":"B")+" 领先";
   Label(g,status,x+587,y+6,214,72,34,C(0xBB432C));
   float len=w-56,split=n==0?len/2:len*a/n;
   Tile(g,x+28,y+83,len,67,18,C(0xFFE2A1));
   if(split>0)Tile(g,x+28,y+83,split,67,18,C(0x83E0CE));
   Label(g,"A    "+a+" 票",x+46,y+81,240,66,33,Navy,true);
   Label(g,"B    "+b+" 票",x+w-250,y+81,227,66,33,Navy);
   return;
  }
  if(f.layout.hideCaptions||String.IsNullOrEmpty(f.caption))return;
  bool context=!String.IsNullOrEmpty(f.aside);
  string head=context?f.aside:quote?f.caption:"";
  if(!close){
   float y=117;
   Tile(g,x,y,w,164,23,Cream,true);
   Label(g,Balanced(f.caption),x+20,y+6,w-40,148,38,Navy);
   return;
  }
  if(head.Length>0){
   float h=head.Length>19?94:64;
   Tile(g,x+9,826-h, w-18,h,18,C(0xD9F6ED),true);
   Label(g,"弹幕",x+24,825-h,94,h,26,Teal);
   Label(g,head,x+122,825-h,w-154,h,head.Length>19?29:32,Navy,true);
  }
  if(!quote){
   int size=f.caption.Length<=17?43:40;
   float h=f.caption.Length<=17?91:146;
   Tile(g,x+3,845,w,h,25,C(0x122D40));Tile(g,x,839,w,h,25,Navy);
   Label(g,Balanced(f.caption),x+18,838,w-36,h,size,Cream);
  }
 }


 protected override void OnPaint(PaintEventArgs e){
  var f=frame;if(f==null)return;
  var l=f.layout;var g=e.Graphics;
  if(l.portrait){
   int cw=ClientSize.Width,ch=ClientSize.Height;
   // Rotate the output, not the model or its targeting coordinates. Undo with OBS Ctrl+R.
   if(l.rotateForObs){
    g.TranslateTransform(0,ch);g.RotateTransform(-90);
    cw=ClientSize.Height;ch=ClientSize.Width;
   }
   float scaleY=Math.Min(cw/1080f,ch/1920f);
   if(scaleY<=0)return;
   g.TranslateTransform((cw-1080*scaleY)/2,(ch-1920*scaleY)/2);
   g.ScaleTransform(scaleY,scaleY);g.SetClip(new Rectangle(0,0,1080,1920));
   g.SmoothingMode=SmoothingMode.AntiAlias;g.InterpolationMode=InterpolationMode.Bilinear;
   g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
   Portrait(g,f);return;
  }
  float k=Math.Min(ClientSize.Width/1920f,ClientSize.Height/1080f);
  if(k<=0)return;
  g.TranslateTransform((ClientSize.Width-1920*k)/2,(ClientSize.Height-1080*k)/2);
  g.ScaleTransform(k,k);g.SetClip(new Rectangle(0,0,1920,1080));
  g.SmoothingMode=SmoothingMode.AntiAlias;g.InterpolationMode=InterpolationMode.Bilinear;
  g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
  if(scene==null)g.FillRectangle(Brushes.Lime,0,0,1920,1080);
  else{
   float cover=Math.Max(1920f/scene.Width,1080f/scene.Height);
   if(cover==1&&k==1&&scene.Width==1920&&scene.Height==1080)g.DrawImageUnscaled(scene,0,0);
   else g.DrawImage(scene,(1920-scene.Width*cover)/2,(1080-scene.Height*cover)/2,scene.Width*cover,scene.Height*cover);
  }
  float z=l.size/100f,cx=Clamp(19.2f*l.x,225*z,1920-225*z),cy=Clamp(10.8f*l.y,624*z,1080-20*z);
  float b=l.boardSize*.0172f;
  float bx=Clamp(19.2f*l.boardX-169*b,14,1898-338*b);
  float by=Clamp(10.8f*l.boardY-222*b,12,1056-444*b);
  bool game=!l.hideBoard&&f.cells!=null&&f.cells.Length==25;
  bool studio=l.background==0&&!l.fixedCamera&&!l.hideBoard;
  if(l.background==0)Brand(g);
  float zoom=Math.Max(1,f.zoom),near=Clamp((zoom-1.36f)/.91f,0,1);
  if(studio){
   b=Math.Min(2.05f,l.boardSize*.0196f);
   bx=Clamp(19.2f*l.boardX-169*b-115,24,1890-338*b);
   by=Clamp(10.8f*l.boardY-222*b+16,123,1059-444*b);
   float rightSpace=1920-bx-338*b;
   bool right=rightSpace>=bx;
   cx=Clamp(19.2f*l.x+(right?124:-124),right?bx+338*b+442:450,right?1472:bx-442);
   if(!right)cx=Math.Max(448,Math.Min(cx,bx-442));
   if(!game&&near==0)cx=19.2f*l.x;
  }
  float size=z*zoom;
  if(studio)size=Clamp(zoom*(1+(z-1)*.55f),.76f,3.24f);
  float scale=size*f.depth;
  float room=l.background==0?Math.Max(0,cy-905):118*z;
  float ground=cy-Math.Min(room,115*z)*Clamp((1-f.depth)*1.88f,0,1);
  float top=Clamp(250-39*size+(l.y-93)*3.5f,99,280);
  if(studio)ground=ground*(1-near)+(top+561*size)*near;
  float lift=Clamp(f.lift*2.45f*z,0,Math.Max(0,ground-585*scale));
  if(l.background!=1&&near<.22f){
   using(var brush=new SolidBrush(Color.FromArgb(lift>15?32:56,80,55,47)))
    g.FillEllipse(brush,cx-111*scale,ground-12*scale,222*scale,26*scale);
  }
  float w=N*scale/Math.Max(.8f,f.optical);
  float baseY=Bottom(f,ground,lift,scale,w);
  bool reverse=game&&(f.boardRight!=(bx+169*b>cx));
  float left=cx+(reverse?1:-1)*w/2,rightEdge=2*cx-left;
  if(studio&&game&&cx>bx+169*b&&bx+338*b<860){
   var bowl=g.Save();g.TranslateTransform(920,210);g.ScaleTransform(.8f,.8f);
   Furniture(g,0,true);g.Restore(bowl);
  }
  g.DrawImage(avatar,new[]{new PointF(left,baseY),new PointF(rightEdge,baseY),new PointF(left,baseY-w)});
  if(game){
   var mat=g.Save();g.TranslateTransform(bx,by);g.ScaleTransform(b,b);
   Board(g,f);g.Restore(mat);
  }
  if(studio){
   bool toRight=cx>bx+169*b;
   if(game){
    Medal(g,f,toRight?1624:641);
    if(!String.IsNullOrEmpty(f.label)&&!String.IsNullOrEmpty(f.streak)&&bx>40&&bx<440){
     Tile(g,586,35,205,66,23,Navy);
     Label(g,f.streak,590,34,197,66,27,C(0xFFDD92));
    }
   }
   if(game)Pointer(g,f,bx,by,b,cx,ground,scale,reverse);
   if(game){
    float mic=toRight?1813:109;
    Furniture(g,mic,false);

   }
   if(game)LowerThird(g,f,cx+(toRight?-30:30),ground,f.shot!="flight");
   return;
  }
  if(!l.hideCaptions&&!string.IsNullOrWhiteSpace(f.caption)){
   float x=Clamp(cx-282,20,1336),y=Clamp(cy-600*z-224,22,885);
   if(game&&x<bx+338*b&&x+564>bx&&y+170>by&&y<by+444*b)
    x=Clamp(bx+169*b<cx?bx+338*b+26:bx-590,20,1336);
   int font=f.caption.Length>32?26:33;
   if(l.background==0&&x<911&&y<163){
    if(!game||bx>900)x=932;
    else y=168;
   }
   int h=f.caption.Length>16?178:128;
   Tile(g,x+4,y+6,564,h,27,Navy);
   Tile(g,x,y,564,h,27,(f.speaker=="模拟弹幕"||f.speaker=="观众弹幕")?C(0xE0F6F1):Cream,true);
   string header=String.IsNullOrEmpty(f.aside)?f.speaker:"弹幕  ·  "+f.aside;
   Label(g,header,x+21,y+7,522,42,header.Length>28?14:header.Length>21?18:24,Teal,true);
   Label(g,f.caption,x+20,y+44,524,h-49,font,Navy,true);
  }
 }
 static float Clamp(float v,float lo,float hi){return Math.Max(lo,Math.Min(hi,v));}
 static void Tile(Graphics g,float x,float y,float w,float h,float r,Color fill,bool outline=false){
  float d=Math.Min(2*r,Math.Min(w,h));
  if(d<=0)return;
  using(var p=new GraphicsPath()){
   p.AddArc(x,y,d,d,180,90);p.AddArc(x+w-d,y,d,d,270,90);
   p.AddArc(x+w-d,y+h-d,d,d,0,90);p.AddArc(x,y+h-d,d,d,90,90);p.CloseFigure();
   using(var b=new SolidBrush(fill))g.FillPath(b,p);
   if(outline)using(var pen=new Pen(Navy,w>400?3:2))g.DrawPath(pen,p);
  }
 }
 static void Label(Graphics g,string s,float x,float y,float w,float h,float sz,Color color,bool left=false){
  using(var font=new Font("Microsoft YaHei UI",sz,FontStyle.Bold,GraphicsUnit.Pixel))
  using(var brush=new SolidBrush(color))
  using(var fmt=new StringFormat{LineAlignment=StringAlignment.Center,Alignment=left?StringAlignment.Near:StringAlignment.Center,Trimming=StringTrimming.EllipsisCharacter})
   g.DrawString(s,font,brush,new RectangleF(x,y,w,h),fmt);
 }
 float Bottom(BroadcastFrame f,float ground,float lift,float scale,float w){
  float baseY=ground-lift-(f.focus+22)*scale+w/2;
  if(f.shot=="flight"){
   // Bottom-up BGRA. Anchor the first solid scanline, ignoring isolated antialiasing specks.
   int sole=-1;
   for(int row=0;row<N/2&&sole<0;row++){
    int hits=0;
    for(int i=(row*N)*4+3,end=i+4*N;i<end;i+=4)
     if(raw[i]>104&&++hits>=4){sole=row;break;}
   }
   if(sole>=0)baseY=ground-lift+sole*w/N;
  }
  return baseY;
 }
 static void Grid(Graphics g,BroadcastFrame f){
  Tile(g,17,88,304,304,14,C(0xE6DFD2));
  for(int i=0;i<25;i++){
   int x=21+i%5*60,y=92+i/5*60;char c=f.cells[i];
   bool target=i==f.aim,flag=c=='?'&&(f.state=="won"||f.flags!=null&&f.flags.Contains(i)),mine=c=='!'||c=='*';
   var fill=C(target?0xFFCB63:c=='!'?0xEF6048:mine?0xFFCEB9:flag?0xFFEDC5:c=='?'?0x366682:i==f.last?0xCBF2DB:0xFFFDF7);
   Tile(g,x,y+2,56,54,8,c=='?'&&!flag?Navy:C(0xD1C7B3));Tile(g,x,y,56,54,8,fill);
   if(i==f.first||i==f.second){
    Tile(g,x,y,56,54,8,C(i==f.first?0x9AE9D8:0xFFCB63),true);
    Label(g,i==f.first?"A":"B",x,y,56,54,25,Navy);
    if(f.pick==i)using(var p=new Pen(Navy,3))g.DrawRectangle(p,x+4,y+4,48,46);
   }else if(flag){
    Tile(g,x+21,y+13,3,28,1,Navy);Tile(g,x+16,y+40,20,3,1,Navy);Tile(g,x+24,y+14,15,13,2,C(0xEF6048));
   }else if(target){
    Tile(g,x+15,y+14,26,26,13,Navy);Tile(g,x+17,y+16,22,22,11,fill);Tile(g,x+24,y+23,8,8,4,Navy);
   }else if(mine){
    var col=c=='!'?Cream:Navy;
    Tile(g,x+26,y+10,4,33,2,col);Tile(g,x+12,y+25,32,4,2,col);Tile(g,x+16,y+15,24,24,12,col);Tile(g,x+21,y+19,6,6,3,fill);
   }else if(c>'0'&&c<='8')Label(g,c.ToString(),x,y,56,54,25,C(c=='1'?0x2465B0:c=='2'?0x147466:c=='3'?0xD74D34:0x8553B4));
  }
 }
 static void Board(Graphics g,BroadcastFrame f){
  int n=f.cells.Count(char.IsDigit);
  Tile(g,3,5,338,444,21,Navy);Tile(g,0,0,338,444,21,Cream,true);
  Tile(g,18,17,26,26,8,Navy);
  for(int i=0;i<4;i++)Tile(g,23+9*(i%2),22+9*(i/2),7,7,2,C(i==2?0xFF9069:0x8FE1C4));
  Label(g,"扫雷",49,9,54,41,20,Navy);Label(g,"第 "+f.round+" 局",108,10,84,40,14,C(0x69787C));
  Tile(g,245,16,75,27,13,C(0xF3EBDD));Label(g,"雷区  5",245,15,75,27,13,Navy);
  Tile(g,18,55,302,23,9,C(0xF1E9D9));Tile(g,18,55,302*n/20f,23,9,C(0xA5E5D1));
  Label(g,"已翻开   "+n+" / 20",18,54,302,23,13,Navy);Grid(g,f);
  if(f.layout.background==0&&!f.layout.fixedCamera&&f.first>=0){
   Label(g,f.pick>=0?f.poll:"同样的风险，选哪格？",18,394,302,43,16,Teal,true);return;
  }
  Label(g,String.IsNullOrEmpty(f.poll)?f.status:f.poll,21,394,195,43,16,f.state=="lost"?C(0xC03928):Teal,true);
  if(f.first>=0){
   Tile(g,216,399,104,32,15,C(0xF2EAD9));Label(g,"A "+f.votesA+"   B "+f.votesB,216,398,104,32,14,Navy);return;
  }
  Tile(g,216,399,104,32,15,C(0xF2EAD9));Label(g,"第 "+(f.step+(f.state=="playing"?1:0))+" 步",216,398,104,32,14,Navy);
 }
}