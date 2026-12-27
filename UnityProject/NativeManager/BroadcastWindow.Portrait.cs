using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;
using Mori;

internal sealed partial class BroadcastWindow {
 // Resize only on a format change. Keep the same HWND and title for OBS.
 int formatKey=-1;
 void FitCanvas(BroadcastLayout l){
  int key=l.portrait?(l.rotateForObs?2:1):0;
  if(formatKey==key)return;
  formatKey=key;
  if(WindowState!=FormWindowState.Normal)WindowState=FormWindowState.Normal;
  var area=Screen.FromControl(this).WorkingArea;
  MinimumSize=Size.Empty;
  MaximumSize=Size.Empty;
  FormBorderStyle=l.portrait?FormBorderStyle.FixedSingle:FormBorderStyle.Sizable;
  MaximizeBox=!l.portrait;
  int x=key==1?9:16,y=key==1?16:9;
  int unit=Math.Max(24,Math.Min(120,Math.Min((area.Width-36)/x,(area.Height-84)/y)));
  var target=new Size(x*unit,y*unit);
  if(l.portrait)MaximumSize=SizeFromClientSize(target);
  MinimumSize=l.portrait?SizeFromClientSize(target):new Size(496,309);
  ClientSize=target;
  Location=new Point(area.Left+Math.Max(0,(area.Width-Width)/2),area.Top+Math.Max(0,(area.Height-Height)/2));
 }
 // A single GDI client at 9:16. No platform controls or guide artwork in the captured window.
 static void PlaceProp(Graphics g,float x,float bottom,float size,bool rice){
  var s=g.Save();g.TranslateTransform(x,bottom);g.ScaleTransform(size,size);
  g.TranslateTransform(0,-1004);Furniture(g,0,rice);g.Restore(s);
 }
 static void VerticalGoal(Graphics g,BroadcastFrame f){
  var s=g.Save();
  g.TranslateTransform(116,166);g.ScaleTransform(.55f,.55f);
  Brand(g);g.Restore(s);
  string tag=String.IsNullOrEmpty(f.label)?f.streak:f.label;
  string goal=String.IsNullOrEmpty(f.goal)?"桌伴扫雷":f.goal;
  // The comment plus a two-line reply can start at y=410. Keep all badges above that.
  s=g.Save();
  g.TranslateTransform(0,-33);g.ScaleTransform(1,.92f);
  Tile(g,141,293,235,tag.Length==0?68:116,22,Navy);
  g.FillPolygon(Brushes.Gold,new[]{new Point(160,317),new Point(173,327),new Point(182,311),new Point(192,327),new Point(204,317),new Point(199,344),new Point(165,344)});
  Label(g,goal,207,295,161,61,32,Cream);
  if(tag.Length>0)Label(g,tag,146,350,225,49,Math.Min(33,207f/Math.Max(1,tag.Length)),C(0xFFDF87));
  if(!String.IsNullOrEmpty(f.label)&&!String.IsNullOrEmpty(f.streak)){
   Tile(g,143,421,211,52,22,Cream,true);Label(g,f.streak,145,420,207,52,29,Navy);
  }
  g.Restore(s);
 }
 static string TwoLines(string s,int splitAt){
  if(String.IsNullOrEmpty(s)||s.Length<=splitAt)return s;
  int split=(s.Length+1)/2;
  for(int i=0;i<=3;i++){
   foreach(int ix in new[]{split+i,split-i}){
    if(ix<=0||ix>=s.Length||Math.Max(ix,s.Length-ix)>splitAt)continue;
    if("，。？！；…、".Contains(s[ix-1]))return s.Insert(ix,"\n");
   }
  }
  if("，。？！；…、”.！".Contains(s[split])||char.IsLowSurrogate(s[split]))split++;
  return s.Insert(split,"\n");
 }
 static void VerticalWords(Graphics g,BroadcastFrame f,float bottom){
  const float x=135,w=721;
  if(f.first>=0){
   float y=bottom-150;
   Tile(g,x+3,y+6,w,150,26,Navy);
   Tile(g,x,y,w,150,26,Cream,true);
   string prompt=f.pick>=0?"准备落子  ·  "+(f.pick==f.first?"A":"B"):f.seconds>0?"发弹幕选 A 或 B":"正在核对选择";
   int a=f.votesA,b=f.votesB,n=a+b;
   string state=f.seconds>0?"剩 "+f.seconds+" 秒":n==0?"无人投票":a==b?"平票":(a>b?"A":"B")+" 领先";
   Label(g,prompt,x+21,y+3,461,67,39,Navy,true);
   Label(g,state,x+495,y+3,221,67,36,C(0xAD422B));
   float length=w-44;
   Tile(g,x+22,y+71,length,62,19,C(0xFFDE85));
   Tile(g,x+22,y+71,n==0?length/2:length*a/n,62,19,C(0x8AE4CC));
   Label(g,"A   "+a+" 票",x+27,y+66,215,69,37,Navy);
   Label(g,"B   "+b+" 票",x+w-241,y+66,215,69,37,Navy);
   return;
  }
  if(f.layout.hideCaptions||String.IsNullOrEmpty(f.caption))return;
  bool reading=(f.speaker=="模拟弹幕"||f.speaker=="观众弹幕");
  string text=reading?"":f.caption;
  string head=reading?f.caption:f.aside;
  if(text.Length>0){
   int h=text.Length>15?119:78;
   Tile(g,x,bottom-h,w,h,24,Navy);
   Label(g,TwoLines(text,15),x+12,bottom-h-2,w-24,h,44,Cream);
   bottom-=h+7;
  }
  if(!String.IsNullOrEmpty(head)){
   int h=head.Length>18?88:58;
   Tile(g,x+12,bottom-h,w-24,h,20,C(0xDEF8EB),true);
   Label(g,"弹幕",x+21,bottom-h-1,92,h,29,Teal);
   Label(g,TwoLines(head,18),x+116,bottom-h-1,w-148,h,31,Navy,true);
  }
 }
 void Portrait(Graphics g,BroadcastFrame f){
  var l=f.layout;
  bool game=!l.hideBoard&&f.cells!=null&&f.cells.Length==25;
  bool sea=l.background==0;
  if(scene==null)g.FillRectangle(Brushes.Lime,0,0,1080,1920);
  else if(!sea||game){
   float cover=Math.Max(1080f/scene.Width,1920f/scene.Height);
   g.DrawImage(scene,(1080-scene.Width*cover)*(sea?.745f:.5f),(1920-scene.Height*cover)/2,scene.Width*cover,scene.Height*cover);
   using(var shade=new LinearGradientBrush(new Rectangle(0,1180,1080,742),Color.FromArgb(0,10,32,57),Color.FromArgb(163,10,32,57),90f))
    g.FillRectangle(shade,0,1180,1080,740);
  }
  // Reserve 727 px (or 819 px) below the board and 205 px on the right.
  float limit=l.moreRoom?1084:1176;
  float slot=l.moreRoom?433:502;
  float side=slot*Clamp(l.boardSize/100f,.82f,1);
  float x=Clamp(493-side/2+(l.boardX-31)*3,143,845-side);
  float y=limit-side-Clamp((53-l.boardY)*2,0,slot-side);
  float b=side/304f,bx=x-17*b,by=y-88*b;
  float ceiling=game?limit-slot:1250;
  float z=Clamp(l.size/100f,.75f,1.15f);
  float zoom=Math.Max(1,f.zoom);

  float near=Clamp((zoom-1.36f)/1.04f,0,1);
  float scale=game?.79f*z:1.59f*z;
  float cx=game?Clamp(603+(l.x-65)*2,567,643):Clamp(510+(l.x-65)*5,340,679);
  if(game)scale+=near*(Clamp((1.42f+.36f*(zoom-2.45f))*(.7f+.3f*z),1.31f,1.75f)-scale);
  float floor=ceiling-64;
  float stand=game?floor-30*(1-f.depth):Clamp(1120+(l.y-93)*5,1010,1160);
  if(!game)scale=Math.Min(scale,(stand-168)/561);
  float top=Clamp(178+(l.y-93)*1.2f,166,188);
  if(game){
   // The lower edge must clear six to seven rows of comments even after a tall phone crops the sides.
   float cap=l.moreRoom?1.35f:1.46f;
   scale=Math.Min(scale,cap);
   scale=Math.Min(scale,Math.Min(.85f,(floor-163)/561f)*(1-near)+cap*near);
  }
  float ground=stand*(1-near)+(top+561*scale)*near;
  scale*=f.depth;
  float lift=Clamp(f.lift*1.28f,0,Math.Max(0,ground-220-565*scale));
  bool reverse=game&&f.boardRight;
  var saved=g.Save();
  g.SetClip(new RectangleF(0,0,1080,game?ceiling:1920),CombineMode.Intersect);
  if(!game&&sea&&scene!=null){
   // Fit the ocean down to the character's feet and extend the wooden sill.
   float horizon=stand-26;
   float slice=scene.Height*.806f, width=scene.Height*1080f/1920f;
   float start=(scene.Width-width)*.745f;
   g.DrawImage(scene,new RectangleF(0,0,1080,horizon+1),new RectangleF(start,0,width,slice),GraphicsUnit.Pixel);
   g.DrawImage(scene,new RectangleF(0,horizon,1080,1920-horizon),new RectangleF(start,slice,width,scene.Height-slice),GraphicsUnit.Pixel);
  }
  if(game&&sea){
   using(var glow=new LinearGradientBrush(new Rectangle(0,(int)floor-10,1080,92),C(0xFFE4BB),C(0xE9AF74),90f))
    g.FillRectangle(glow,0,floor-10,1080,90);
   Tile(g,0,floor-12,1080,6,0,C(0xFFF0CF));
  }
  if(near<.3f&&scene!=null)using(var shadow=new SolidBrush(Color.FromArgb(58,61,46,42)))
   g.FillEllipse(shadow,cx-115*scale,stand-10*scale,230*scale,24*scale);
  float wide=N*scale/Math.Max(.8f,f.optical);
  float sy=Bottom(f,ground,lift,scale,wide);
  float left=cx+(reverse?1:-1)*wide/2;
  g.DrawImage(avatar,new[]{new PointF(left,sy),new PointF(2*cx-left,sy),new PointF(left,sy-wide)});
  if(sea&&game){
   PlaceProp(g,225,floor+14,.78f,true);
   PlaceProp(g,896,floor+17,.68f,false);
  }
  g.Restore(saved);
  if(sea&&!game){
   PlaceProp(g,152,stand+23,.89f,true);
   PlaceProp(g,925,stand+26,.85f,false);
   using(var shade=new LinearGradientBrush(new Rectangle(0,1210,1080,712),Color.FromArgb(0,10,32,57),Color.FromArgb(150,10,32,57),90f))
    g.FillRectangle(shade,0,1210,1080,710);
   var s=g.Save();g.TranslateTransform(109,212);g.ScaleTransform(.71f,.71f);Brand(g);g.Restore(s);
  }
  if(game){
   VerticalGoal(g,f);
   Tile(g,x-11,y-11,side+27,side+28,33,Navy);
   Tile(g,x-14,y-14,side+28,side+28,33,Cream,true);
   var mat=g.Save();g.TranslateTransform(bx,by);g.ScaleTransform(b,b);
   Grid(g,f);g.Restore(mat);
   Pointer(g,f,bx,by,b,cx,ground-lift,scale,reverse);
  }
  bool speaking=!l.hideCaptions&&!String.IsNullOrEmpty(f.caption);
  if(game&&!speaking&&f.first<0){
   float yy=ceiling-83;
   Tile(g,136,yy,720,61,21,Navy);
   Label(g,"扫雷  ·  第 "+f.round+" 局",146,yy-1,245,62,33,Cream);
   string note=String.IsNullOrEmpty(f.poll)?f.status:f.poll;
   Label(g,note,389,yy-1,316,62,note!=null&&note.Length>9?27:31,C(0x97F2D9));
   Label(g,f.cells.Count(char.IsDigit)+" / 20",704,yy-1,155,62,34,Cream);
  }else VerticalWords(g,f,ceiling-27);
 }
}
