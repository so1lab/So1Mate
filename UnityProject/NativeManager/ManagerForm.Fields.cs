using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

internal sealed partial class ManagerForm {
 static readonly Color FieldFill=Color.FromArgb(255,254,249), FieldFocus=Color.FromArgb(44,116,91),
  FieldReadOnly=Color.FromArgb(246,240,228);
 static bool IsField(Control c){return c is TextBox||c is ComboBox||c is NumericUpDown||c is ListBox;}
 static Color FieldColor(Control c){
  var text=c as TextBox;
  return !c.Enabled||text!=null&&text.ReadOnly?FieldReadOnly:FieldFill;
 }
 static bool SingleLine(Control c){return c is ComboBox||c is NumericUpDown||c is TextBox&&!((TextBox)c).Multiline;}
 static Rectangle FieldBox(Control c){
  var b=c.Bounds;
  if(SingleLine(c)){
   int height=Math.Max(32,c.Height+2);b.Y-=(height-c.Height)/2;b.Height=height;b.Inflate(6,0);
  }else b.Inflate(6,4);
  return b;
 }
 static void SetFieldBounds(Control c,int x,int y,int width,int height){
  var text=c as TextBox;
  var number=c as NumericUpDown;
  var list=c as ListBox;
  if(text!=null)text.BorderStyle=BorderStyle.None;
  if(number!=null)number.BorderStyle=BorderStyle.None;
  if(list!=null)list.BorderStyle=BorderStyle.None;
  int inset=c is ComboBox?2:4;
  c.SetBounds(x+6,y+inset,Math.Max(1,width-12),Math.Max(1,height-2*inset));
  if(SingleLine(c))c.Top=y+Math.Max(0,(32-c.Height)/2);
 }
 static void StyleField(Control c){
  EventHandler refresh=(s,e)=>{
   if(c.IsDisposed||c.Parent==null)return;
   c.BackColor=FieldColor(c);
   c.Parent.Invalidate(Rectangle.Inflate(FieldBox(c),2,2));c.Invalidate();
  };
  var parent=c.Parent;
  var previous=FieldBox(c);
  EventHandler moved=(s,e)=>{
   if(parent.IsDisposed||c.IsDisposed)return;
   var current=FieldBox(c);
   parent.Invalidate(Rectangle.Inflate(Rectangle.Union(previous,current),2,2));
   previous=current;
  };
  c.SizeChanged+=moved;c.LocationChanged+=moved;c.VisibleChanged+=moved;
  MouseEventHandler hit=(s,e)=>{
   if(e.Button!=MouseButtons.Left||!c.Visible||!c.Enabled||!FieldBox(c).Contains(e.Location))return;
   c.Focus();var combo=c as ComboBox;if(combo!=null)combo.DroppedDown=true;
  };
  parent.MouseDown+=hit;c.Disposed+=(s,e)=>parent.MouseDown-=hit;
  if(!(c.Parent is PaperCard)){
   var host=c.Parent;
   PaintEventHandler outline=(s,e)=>{
    if(c.Visible)PaintPanel(e.Graphics,FieldBox(c),7,FieldColor(c),c.ContainsFocus?FieldFocus:Line,c.ContainsFocus?1.8f:1f,0);
   };
   host.Paint+=outline;c.Disposed+=(s,e)=>host.Paint-=outline;
  }
  c.Enter+=refresh;c.Leave+=refresh;c.EnabledChanged+=refresh;
  var t=c as TextBox;if(t!=null)t.ReadOnlyChanged+=refresh;
  c.BackColor=FieldColor(c);
 }

 static void Chevron(Graphics g,int x,int y,bool up,Color color,int radius){
  var smoothing=g.SmoothingMode;g.SmoothingMode=SmoothingMode.AntiAlias;
  using(var pen=new Pen(color,1.6f)){
   pen.StartCap=pen.EndCap=LineCap.Round;
   int sign=up?-1:1;
   g.DrawLines(pen,new[]{new Point(x-radius,y-sign),new Point(x,y+sign*2),new Point(x+radius,y-sign)});
  }
  g.SmoothingMode=smoothing;
 }
 sealed class PaperChoice:ComboBox {
  protected override void WndProc(ref Message m){
   base.WndProc(ref m);
   const int paint=15,printClient=0x318,print=0x317;
   if(!IsHandleCreated||Width<24||Height<8||(m.Msg!=paint&&m.Msg!=printClient&&m.Msg!=print))return;
   using(var g=m.Msg==paint?Graphics.FromHwnd(Handle):m.WParam!=IntPtr.Zero?Graphics.FromHdc(m.WParam):null){
    if(g==null)return;
    int w=SystemInformation.VerticalScrollBarWidth+2;
    using(var brush=new SolidBrush(BackColor)){
     g.FillRectangle(brush,Width-w,0,w,Height);
     using(var pen=new Pen(BackColor,1))g.DrawRectangle(pen,0,0,Width-1,Height-1);
    }
    Chevron(g,Width-w/2,Height/2,DroppedDown,Enabled?FieldFocus:Muted,4);
   }
  }
  protected override void OnDropDown(EventArgs e){base.OnDropDown(e);Invalidate();}
  protected override void OnDropDownClosed(EventArgs e){base.OnDropDownClosed(e);Invalidate();}
 }
 sealed class PaperNumber:NumericUpDown{
  public PaperNumber(){
   foreach(Control part in Controls){
    if(part is TextBox)continue;
    part.Paint+=(s,e)=>{
     var b=((Control)s).ClientRectangle;
     using(var brush=new SolidBrush(Enabled?MintPaper:FieldReadOnly))e.Graphics.FillRectangle(brush,b);
     Chevron(e.Graphics,b.Width/2,b.Height/4,true,Enabled?FieldFocus:Muted,3);
     Chevron(e.Graphics,b.Width/2,3*b.Height/4,false,Enabled?FieldFocus:Muted,3);
    };
   }
  }
 }
 sealed class PaperToggle:CheckBox{
  bool hover;
  public PaperToggle(){SetStyle(ControlStyles.UserPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.ResizeRedraw,true);Cursor=Cursors.Hand;}
  protected override void OnMouseEnter(EventArgs e){base.OnMouseEnter(e);hover=true;Invalidate();}
  protected override void OnMouseLeave(EventArgs e){base.OnMouseLeave(e);hover=false;Invalidate();}
  protected override void OnPaint(PaintEventArgs e){
   e.Graphics.Clear(BackColor);
   int y=(Height-16)/2;
   PaintPanel(e.Graphics,new RectangleF(1,y,27,15),8,Checked?FieldFocus:RailPaper,hover?FieldFocus:Checked?FieldFocus:Line,1,0);
   using(var fill=new SolidBrush(Checked?FieldFill:Muted)){
    e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;
    e.Graphics.FillEllipse(fill,Checked?15:4,y+3,9,9);
   }
   var text=new Rectangle(34,0,Math.Max(1,Width-34),Height);
   TextRenderer.DrawText(e.Graphics,Text,Font,text,Enabled?Ink:Muted,PaintedText);
   if(Focused&&ShowFocusCues)ControlPaint.DrawFocusRectangle(e.Graphics,ClientRectangle);
  }
 }
}
