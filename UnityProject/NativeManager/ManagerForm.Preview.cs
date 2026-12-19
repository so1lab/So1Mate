using System;
using System.Drawing;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Forms;
using Mori;

internal sealed partial class ManagerForm {
 static readonly Color PreviewStage=Color.FromArgb(232,246,235);
 

 void AddAvatarPreview(Panel card,Func<ControlRequest> read,Action<ExpressionProfile[]> catalog=null,int y=59,Action<AvatarPreviewFrame> onFrame=null) {
  var frame=Place(card,new PaperCard(PreviewStage,2),card.Width-219,y,195,229);
  frame.Anchor=AnchorStyles.Top|AnchorStyles.Right;
  var picture=Place(frame,new PictureBox{BackColor=PreviewStage,SizeMode=PictureBoxSizeMode.Zoom,AccessibleName="当前角色的 3D 预览"},8,8,174,207);
  var status=TextLabel("正在加载 3D 预览…",9,false,Muted);
  status.TextAlign=ContentAlignment.MiddleCenter;
  Place(frame,status,12,90,163,46);
  picture.Visible=false;
  var clock=new System.Windows.Forms.Timer{Interval=230};
  clock.Tick+=async (_,__)=>await RefreshPortrait(picture,status,read,catalog,onFrame);
  card.Disposed+=(_,__)=>{clock.Dispose();if(picture.Image!=null)picture.Image.Dispose();};
  clock.Start();
 }

 async Task RefreshPortrait(PictureBox picture,Label status,Func<ControlRequest> read,Action<ExpressionProfile[]> catalog,Action<AvatarPreviewFrame> onFrame) {
  if(picture.IsDisposed||!Visible||WindowState==FormWindowState.Minimized||!transport.Wait(0))return;
  try {
   var request=read();
   var frame=await Task.Run(()=>NativePipe.Request<AvatarPreviewFrame>(pipe,request));
   if(picture.IsDisposed||IsDisposed)return;
   var latest=read();
   if(latest.id!=request.id||latest.value!=request.value||latest.second!=request.second||latest.third!=request.third||
      latest.extra!=request.extra||latest.expression!=request.expression||latest.expressionWeight!=request.expressionWeight||latest.closeUp!=request.closeUp)return;
   if(frame!=null&&!string.IsNullOrEmpty(frame.image)) {
    using(var stream=new MemoryStream(Convert.FromBase64String(frame.image)))
    using(var decoded=Image.FromStream(stream)) {
     var old=picture.Image;
     picture.Image=new Bitmap(decoded);
     if(old!=null)old.Dispose();
    }
    status.Visible=false;picture.Visible=true;
    if(onFrame!=null)onFrame(frame);
    if(request.flag&&catalog!=null)catalog(frame.expressions==null?new ExpressionProfile[0]:frame.expressions.ToArray());
   } else if(picture.Image==null) {
    status.Text=(frame==null?null:frame.notice)??"正在连接桌宠…";status.Visible=true;
   }
  } catch(Exception error) {
   if(!(error is IOException||error is TimeoutException||error is ArgumentException||error is FormatException||error is InvalidOperationException))throw;
   if(!picture.IsDisposed&&picture.Image==null)status.Text="预览暂时不可用，正在重试…";
  } finally {transport.Release();}
 }

 void AddBubblePreview(Panel card) {
  var scenario=Choice(card,"状态",20,59,158,new[]{"查看目录","等待确认","显示结果"},null);
  var sample=Place(card,new PaperCard(Tint,0){AccessibleName="桌面气泡示例"},199,43,card.Width-219,117);
  sample.Anchor=AnchorStyles.Top|AnchorStyles.Left|AnchorStyles.Right;
  sample.Paint+=(s,e)=>PaintBubblePreview(e.Graphics,sample.ClientRectangle,scenario.SelectedIndex);
  scenario.SelectedIndexChanged+=(s,e)=>sample.Invalidate();
 }

 static void PaintBubblePreview(Graphics graphics,Rectangle bounds,int scenario) {
  const TextFormatFlags centered=PaintedText|TextFormatFlags.HorizontalCenter;
  if(scenario==0) {
   var badge=new Rectangle((bounds.Width-132)/2,(bounds.Height-32)/2,132,29);
   PaintPanel(graphics,badge,14,Paper,Ink,1,0);
   using(var brush=new SolidBrush(Mint))graphics.FillEllipse(brush,badge.X+12,badge.Y+11,7,7);
   TextRenderer.DrawText(graphics,"正在查看目录",PreviewCopy,new Rectangle(badge.X+25,badge.Y,100,badge.Height),Ink,PaintedText);
   return;
  }
  var bubble=new Rectangle(12,10,Math.Min(bounds.Width-28,340),94);
  PaintPanel(graphics,bubble,13,Paper,Line,1,0);
  bool wait=scenario==1;
  TextRenderer.DrawText(graphics,wait?"目录检查完成":"目录检查结果",PreviewHeading,
   new Rectangle(bubble.X+12,bubble.Y+7,bubble.Width-24,22),FieldFocus,PaintedText);
  TextRenderer.DrawText(graphics,wait?"现在要听结果吗？":"我查看了演示收件区，看到 3 份演示便签。",PreviewCopy,
   new Rectangle(bubble.X+12,bubble.Y+31,bubble.Width-24,22),Ink,PaintedText);
  if(!wait)return;
  var report=new Rectangle(bubble.Right-145,bubble.Bottom-32,75,23);
  var dismiss=new Rectangle(bubble.Right-65,report.Y,53,23);
  PaintPanel(graphics,report,7,Mint,Mint,1,0);
  PaintPanel(graphics,dismiss,7,Tint,Tint,1,0);
  TextRenderer.DrawText(graphics,"现在汇报",PreviewCopy,report,Ink,centered);
  TextRenderer.DrawText(graphics,"先收起",PreviewCopy,dismiss,Ink,centered);
 }

 static readonly Font PreviewHeading=Face(9,true),PreviewCopy=Face(9);
}
