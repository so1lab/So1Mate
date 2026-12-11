using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

internal sealed partial class ManagerForm {
 static string FeedAssets { get { return Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"So1Mate_Data","StreamingAssets","FeedRecommendation"); } }
 static bool FeedAvailable { get { return File.Exists(Path.Combine(FeedAssets,"fangzhou-qr.jpg"))&&File.Exists(Path.Combine(FeedAssets,"dafeiyu-default.png")); } }
 internal static void RunFeed(){
  if(!FeedAvailable){MessageBox.Show("暂时找不到投喂内容。","投喂大肥鱼");return;}
  using(var popup=CreateFeedPopup(FeedAssets))Application.Run(popup);
 }
 void ShowFeedFromSettings(){
  if(!FeedAvailable){
   SetFeedback("暂时找不到算力推荐内容。",true);return;
  }
  using(var popup=CreateFeedPopup(FeedAssets)){
   popup.StartPosition=FormStartPosition.CenterParent;
   popup.ShowInTaskbar=false;
   popup.ShowDialog(this);
  }
  if(!IsDisposed&&Visible)Activate();
 }

 static Form CreateFeedPopup(string assets){
   var popup=new Form{
   Text="投喂大肥鱼",Icon=AppArtwork.Window,ClientSize=new Size(424,581),BackColor=RailPaper,ForeColor=Ink,
   AutoScaleMode=AutoScaleMode.Dpi,FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,MinimizeBox=false,
   StartPosition=FormStartPosition.CenterScreen,Font=Face(10)};
   var qrSource=Image.FromFile(Path.Combine(assets,"fangzhou-qr.jpg"));
   var logo=Image.FromFile(Path.Combine(assets,"dafeiyu-default.png"));
   popup.Disposed+=(_,__)=>{qrSource.Dispose();logo.Dispose();};
   var content=new Panel{Dock=DockStyle.Fill,BackColor=RailPaper};
   popup.Controls.Add(content);
   Place(content,new PictureBox{Image=logo,SizeMode=PictureBoxSizeMode.Zoom},20,16,38,38);
   Place(content,TextLabel("算力推荐",17,true),69,15,310,40);
   var offer=Place(content,new PaperCard(MintPaper,2),18,63,388,144);
   Place(offer,TextLabel("智算方舟",14,true),15,10,350,30);
   Place(offer,TextLabel("国企运营，支持 DeepSeek、GLM 等模型的 Token 套餐",9,false,Ink),15,42,350,25);
   Place(offer,TextLabel("登录免费领",10,false,Ink),15,76,83,28);
   Place(offer,TextLabel("30 万",17,true),98,69,78,38);
   Place(offer,TextLabel("算力点",10,false,Ink),176,76,85,28);
   Place(offer,TextLabel("免费体验，3 天有效",9,false,Muted),15,110,345,23);

   var pricing=Place(content,new PaperCard(Paper,2),18,218,388,94);
   Place(pricing,TextLabel("价格便宜，大肥鱼用着不烧心。",9,false,Ink),15,9,230,24);
   Place(pricing,TextLabel("¥18 / 月起",13,true),250,6,115,30);
   Place(pricing,TextLabel("价格约为官网 API 费用的 1/2 到 1/5",10,true),15,37,350,23);
   Place(pricing,TextLabel("部分用量场景",9,false,Muted),15,64,350,21);

   var contact=Place(content,new PaperCard(Paper,2),18,323,388,214);
   var qr=Place(contact,new PictureBox{BackColor=Color.White,
    AccessibleName="智算方舟推广二维码"},15,27,159,159);
   qr.Paint+=(_,e)=>e.Graphics.DrawImage(qrSource,qr.ClientRectangle,110,354,531,531,GraphicsUnit.Pixel);
   Place(contact,TextLabel("扫码查看套餐",11,true),176,27,190,27);
   Place(contact,TextLabel("守一的推广码 XBnapu5a",9,false,Ink),176,63,190,25);
   Place(contact,ButtonFor("打开智算方舟",OpenFeedOffer,true),176,96,129,33);
   var copy=Place(contact,ButtonFor("复制推广码",()=>{}),176,139,129,32);
   copy.Click+=(_,__)=>{
    try{Clipboard.SetText("XBnapu5a");copy.Text="已复制";}
    catch(System.Runtime.InteropServices.ExternalException){copy.Text="请再试一次";}
   };
   var close=Place(content,ButtonFor("关闭",popup.Close),302,543,104,28);
   popup.CancelButton=close;
   popup.Shown+=(_,__)=>AnonymousMetrics.RecommendationShown();
   return popup;
 }

 static void OpenFeedOffer(){
  const string url="https://fangzhou.sder365.cn/computing/#/h5/package?promote_code=XBnapu5a";
  try{Process.Start(new ProcessStartInfo(url){UseShellExecute=true});}
  catch(System.ComponentModel.Win32Exception){MessageBox.Show("暂时无法打开套餐页面，可扫码查看。","投喂大肥鱼");}
 }
}
