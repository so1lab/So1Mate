using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

internal sealed partial class ManagerForm {
 static readonly Color Ink=Color.FromArgb(43,30,22), Muted=Color.FromArgb(115,90,72),
  Page=Color.FromArgb(255,242,221), Paper=Color.FromArgb(255,251,242), RailPaper=Color.FromArgb(255,247,233),
  Tint=Color.FromArgb(252,237,214), Line=Color.FromArgb(216,190,163), Coral=Color.FromArgb(255,125,97),
  Mint=Color.FromArgb(171,229,204), MintPaper=Color.FromArgb(225,244,230),
  Sun=Color.FromArgb(255,213,117), LinkInk=Color.FromArgb(127,56,37), Alert=Color.FromArgb(151,58,44);
 static readonly Font NavigationGlyph=new Font("Segoe MDL2 Assets",10.5f,FontStyle.Regular,GraphicsUnit.Point);
 [DllImport("user32.dll")] static extern bool AllowSetForegroundWindow(int processId);
 const TextFormatFlags PaintedText=TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine|TextFormatFlags.EndEllipsis|
  TextFormatFlags.NoPrefix|TextFormatFlags.PreserveGraphicsClipping|TextFormatFlags.PreserveGraphicsTranslateTransform;
 static readonly string[] PageGlyphs={"\uE80F","\uE8BD","\uE77B","\uE768","\uE7F4","\uE8BC","\uE713","\uE968","\uE74C"};
 static readonly Lazy<Bitmap> CompanionPreview=new Lazy<Bitmap>(()=>{
  using(var stream=typeof(ManagerForm).Assembly.GetManifestResourceStream("MoriManager.CompanionPreview.png")) {
   if(stream==null)return null;
   using(var image=Image.FromStream(stream))return new Bitmap(image);
  }
 });

 static void PaintCompanion(Graphics graphics,Rectangle bounds) {
  var destination=new Rectangle(bounds.Left+6,bounds.Top+5,bounds.Width-15,bounds.Height-13);
  var state=graphics.Save();
  using(var frame=Rounded(destination,7))graphics.SetClip(frame,CombineMode.Intersect);
  graphics.InterpolationMode=InterpolationMode.HighQualityBicubic;
  var image=CompanionPreview.Value;
  float scale=Math.Min((float)destination.Width/image.Width,(float)destination.Height/image.Height);
  float w=image.Width*scale,h=image.Height*scale;
  graphics.DrawImage(image,destination.X+(destination.Width-w)/2,destination.Y+(destination.Height-h)/2,w,h);
  graphics.Restore(state);
  graphics.Restore(state);
 }

 [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd,int attribute,ref int value,int bytes);
 [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
 [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr window,uint flags);
 [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr window,uint direction);
 [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr window,int index);
 [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr window,out uint processId);
 [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr window);
 [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr window,out WindowRect rect);
 [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr window,IntPtr after,int x,int y,int width,int height,uint flags);
 [StructLayout(LayoutKind.Sequential)]
 struct WindowRect {public int Left,Top,Right,Bottom;}
 const int ExtendedWindowStyle=-20, TopmostStyle=0x8;
 void UpdateWindowLayer() {
  if(!IsHandleCreated)return;
  IntPtr foreground=GetForegroundWindow();
  // File pickers and confirmations count as part of the same foreground management window.
  const uint rootOwner=3;
  bool active=(state==null||String.IsNullOrEmpty(state.guideHighlight))&&Visible&&WindowState!=FormWindowState.Minimized&&
   (foreground==Handle||(foreground!=IntPtr.Zero&&GetAncestor(foreground,rootOwner)==Handle));
  if(TopMost!=active)TopMost=active;
  // A desktop overlay can move itself to the top after this window was already activated.
  if(foreground==Handle&&active)RaiseAboveFloatingWindows();
 }

 void RaiseAboveFloatingWindows() {
  const uint previousWindow=3;
  const uint keepBoundsAndFocus=0x0001|0x0002|0x0010;
  uint processId;
  GetWindowThreadProcessId(Handle,out processId);
  var client=RectangleToScreen(ClientRectangle);
  for(IntPtr window=GetWindow(Handle,previousWindow);window!=IntPtr.Zero;window=GetWindow(window,previousWindow)) {
   if((GetWindowLong(window,ExtendedWindowStyle)&TopmostStyle)==0||!IsWindowVisible(window))continue;
   uint otherProcess;
   if(GetWindowThreadProcessId(window,out otherProcess)==0||otherProcess==processId)continue;
   WindowRect rect;
   if(GetWindowRect(window,out rect)&&client.IntersectsWith(Rectangle.FromLTRB(rect.Left,rect.Top,rect.Right,rect.Bottom))) {
    SetWindowPos(Handle,new IntPtr(-1),0,0,0,0,keepBoundsAndFocus);
    return;
   }
  }
 }

 protected override void OnHandleCreated(EventArgs e) {
  base.OnHandleCreated(e);
  int back=ColorTranslator.ToWin32(RailPaper),fore=ColorTranslator.ToWin32(Ink);
  DwmSetWindowAttribute(Handle,35,ref back,sizeof(int));
  DwmSetWindowAttribute(Handle,36,ref fore,sizeof(int));
 }

 sealed class PaperStack : FlowLayoutPanel {
  public PaperStack(){DoubleBuffered=true;}
  protected override void OnPaintBackground(PaintEventArgs e) {
   base.OnPaintBackground(e);
   int pitch=Math.Max(10,(int)Math.Round(16*e.Graphics.DpiX/96f));
   var rect=e.ClipRectangle;
   using(var dot=new SolidBrush(Color.FromArgb(47,147,107,74))) {
    for(int y=rect.Top/pitch*pitch+3;y<rect.Bottom;y+=pitch)
     for(int x=rect.Left/pitch*pitch+3;x<rect.Right;x+=pitch)
      e.Graphics.FillEllipse(dot,x,y,1.6f,1.6f);
   }
  }
 }

 sealed class PaperCard : Panel {
  readonly int shadow;
  public PaperCard(Color fill,int shadow=3) {
   this.shadow=shadow;
   SetStyle(ControlStyles.ResizeRedraw,true);
   DoubleBuffered=true;BackColor=fill;
  }
  protected override void OnPaintBackground(PaintEventArgs e) {
   using(var brush=new SolidBrush(Parent==null?Page:Parent.BackColor))e.Graphics.FillRectangle(brush,e.ClipRectangle);
   var rect=new RectangleF(1,1,Width-shadow-3,Height-shadow-3);
   if(rect.Width<1||rect.Height<1)return;
   PaintPanel(e.Graphics,rect,13,BackColor,shadow>1?Ink:Line,shadow>1?1.35f:1f,shadow);
   foreach(Control field in Controls){
    if(!field.Visible||!IsField(field))continue;
    var box=FieldBox(field);
    if(!box.IntersectsWith(e.ClipRectangle))continue;
    PaintPanel(e.Graphics,box,7,FieldColor(field),field.ContainsFocus?FieldFocus:Line,field.ContainsFocus?1.8f:1f,0);
   }
  }
 }

 sealed class PaperButton : Button {
  bool hovered,pressed,selected;
  public bool Primary,Navigation,SectionTab,MintAction;
  public string Glyph;
  public bool Selected {get{return selected;} set {if(selected==value)return;selected=value;Invalidate();}}
  public PaperButton() {
   SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|
    ControlStyles.OptimizedDoubleBuffer|ControlStyles.ResizeRedraw,true);
   ForeColor=Ink;FlatStyle=FlatStyle.Flat;FlatAppearance.BorderSize=0;
  }
  protected override void OnMouseEnter(EventArgs e){base.OnMouseEnter(e);hovered=true;Invalidate();}
  protected override void OnMouseLeave(EventArgs e){base.OnMouseLeave(e);hovered=pressed=false;Invalidate();}
  protected override void OnMouseDown(MouseEventArgs e){base.OnMouseDown(e);if(e.Button==MouseButtons.Left){pressed=true;Invalidate();}}
  protected override void OnMouseUp(MouseEventArgs e){base.OnMouseUp(e);pressed=false;Invalidate();}
  protected override void OnGotFocus(EventArgs e){base.OnGotFocus(e);Invalidate();}
  protected override void OnLostFocus(EventArgs e){base.OnLostFocus(e);pressed=false;Invalidate();}
  protected override void OnPaint(PaintEventArgs e) {
   // Clear every invalidated pixel locally, including corners and unselected navigation items.
   using(var brush=new SolidBrush(BackColor))e.Graphics.FillRectangle(brush,e.ClipRectangle);
   int offset=Enabled&&pressed?1:0;
   bool marked=selected;
   Color background=!Enabled?RailPaper:marked?Sun:Primary?(hovered?Color.FromArgb(255,148,124):Coral):MintAction?(hovered?Mint:MintPaper):hovered?Tint:Navigation?Tint:Paper;
   var face=new RectangleF(1+offset,1+offset,Width-5,Height-5);
   if(face.Width<1||face.Height<1)return;
   if(SectionTab){
    if(hovered||marked){
     var tabFace=new RectangleF(1,1,Width-3,Height-6);
     PaintPanel(e.Graphics,tabFace,7,marked?MintPaper:RailPaper,marked?Mint:Line,1,0);
    }
    if(marked)using(var underline=new SolidBrush(Ink))e.Graphics.FillRectangle(underline,10,Height-3,Width-20,2);
    TextRenderer.DrawText(e.Graphics,Text,Font,Rectangle.Round(face),marked?Ink:Muted,PaintedText|TextFormatFlags.HorizontalCenter);
    if(Focused&&ShowFocusCues)ControlPaint.DrawFocusRectangle(e.Graphics,new Rectangle(4,3,Width-9,Height-10));
    return;
   }
   if(!Navigation||marked||hovered||Focused) {
    int shadow=Enabled&&(Primary||marked)?pressed?1:2:0;
    PaintPanel(e.Graphics,face,8,background,Enabled&&(Primary||marked)?Ink:hovered?FieldFocus:Line,marked?1.5f:1.15f,shadow);
   }
   Color textColor=!Enabled?Muted:Navigation&&!marked?Muted:Ink;
   if(Navigation) {
    TextRenderer.DrawText(e.Graphics,Glyph??"",NavigationGlyph,new Rectangle(10+offset,0,24,Height-3),textColor,PaintedText|TextFormatFlags.HorizontalCenter);
    var caption=new Rectangle(39+offset,0,Width-47,Height-3);
    TextRenderer.DrawText(e.Graphics,Text,Font,caption,textColor,PaintedText);
   } else TextRenderer.DrawText(e.Graphics,Text,Font,Rectangle.Round(face),textColor,PaintedText|TextFormatFlags.HorizontalCenter);
   if(Focused&&ShowFocusCues)ControlPaint.DrawFocusRectangle(e.Graphics,new Rectangle(5,5,Width-13,Height-13),Ink,background);
  }
 }

 static void PaintPanel(Graphics graphics,RectangleF face,float radius,Color fill,Color outline,float stroke,int shadow) {
  var old=graphics.SmoothingMode;graphics.SmoothingMode=SmoothingMode.AntiAlias;
  if(shadow>0) {
   var offset=face;offset.Offset(shadow,shadow);
   using(var geometry=Rounded(offset,radius))
   using(var brush=new SolidBrush(Ink))graphics.FillPath(brush,geometry);
  }
  using(var geometry=Rounded(face,radius))
  using(var brush=new SolidBrush(fill))
  using(var pen=new Pen(outline,stroke)) {
   graphics.FillPath(brush,geometry);graphics.DrawPath(pen,geometry);
  }
  graphics.SmoothingMode=old;
 }

 static GraphicsPath Rounded(RectangleF rect,float radius) {
  float diameter=Math.Min(radius*2,Math.Min(rect.Width,rect.Height));
  var path=new GraphicsPath();
  path.AddArc(rect.Left,rect.Top,diameter,diameter,180,90);
  path.AddArc(rect.Right-diameter,rect.Top,diameter,diameter,270,90);
  path.AddArc(rect.Right-diameter,rect.Bottom-diameter,diameter,diameter,0,90);
  path.AddArc(rect.Left,rect.Bottom-diameter,diameter,diameter,90,90);
  path.CloseFigure();return path;
 }

 static void AddThemeList(ListBox list,int height) {
  // Fit whole rows into the native client area, leaving at most a few blank pixels.
  list.IntegralHeight=false;
  int available=list.ClientSize.Height;
  int rows=Math.Max(1,Math.Min(available/(list.Font.Height+4),(available+height/2)/height));
  list.DrawMode=DrawMode.OwnerDrawFixed;
  list.ItemHeight=Math.Max(list.Font.Height+4,available/rows);
  list.DrawItem+=(s,e)=>{
   bool selected=(e.State&DrawItemState.Selected)!=0;
   using(var brush=new SolidBrush(selected?MintPaper:FieldColor((Control)s)))e.Graphics.FillRectangle(brush,e.Bounds);
   if(e.Index<0)return;
   if(selected)using(var accent=new SolidBrush(FieldFocus))e.Graphics.FillRectangle(accent,e.Bounds.Left,e.Bounds.Top+4,3,e.Bounds.Height-8);
   var text=new Rectangle(e.Bounds.X+9,e.Bounds.Y,e.Bounds.Width-16,e.Bounds.Height);
   TextRenderer.DrawText(e.Graphics,list.GetItemText(list.Items[e.Index]),list.Font,text,Ink,PaintedText);
   if((e.State&DrawItemState.Focus)!=0)ControlPaint.DrawFocusRectangle(e.Graphics,e.Bounds,Ink,selected?Sun:Paper);
  };
 }

 static void AddThemeChoices(ComboBox choices) {
  choices.ForeColor=Ink;choices.BackColor=FieldFill;choices.FlatStyle=FlatStyle.Flat;
  if(choices.DropDownStyle!=ComboBoxStyle.DropDownList)return;
  choices.DrawMode=DrawMode.OwnerDrawFixed;
  choices.ItemHeight=Math.Max(21,choices.Font.Height+4);
  choices.DrawItem+=(s,e)=>{
   bool selected=(e.State&DrawItemState.Selected)!=0&&(e.State&DrawItemState.ComboBoxEdit)==0;
   using(var brush=new SolidBrush(selected?MintPaper:FieldColor((Control)s)))e.Graphics.FillRectangle(brush,e.Bounds);
   if(e.Index<0)return;
   var box=new Rectangle(e.Bounds.X+5,e.Bounds.Y,e.Bounds.Width-10,e.Bounds.Height);
   TextRenderer.DrawText(e.Graphics,choices.GetItemText(choices.Items[e.Index]),choices.Font,box,choices.Enabled?Ink:Muted,PaintedText);
   if((e.State&DrawItemState.Focus)!=0)ControlPaint.DrawFocusRectangle(e.Graphics,e.Bounds,Ink,selected?Sun:Paper);
  };
 }
}
