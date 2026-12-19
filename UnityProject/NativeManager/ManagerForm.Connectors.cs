using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using Mori;

internal sealed partial class ManagerForm {
 void StartConnectorBinding(string sample){
  string id="mori."+sample;
  if(InstalledExtensions.Any(item=>item.manifest.id==id&&item.managedBinding))OpenConnectorBinding(id);
  else InspectAndInstall(new ControlRequest{action="extension_inspect",id=sample},true);
 }

 async void OpenConnectorBinding(string id){
  var current=await ExtensionRequest<ConnectorStatus>(new ControlRequest{action="connector_status",id=id});
  if(current==null||IsDisposed)return;
  if(!current.ok&&string.IsNullOrEmpty(current.phase)){SetFeedback(current.detail,true);return;}
  using(var dialog=ConnectorDialog(id,current))dialog.ShowDialog(this);
  if(!IsDisposed)await Exchange(new ControlRequest{action="snapshot"},true);
 }

 Form ConnectorDialog(string id,ConnectorStatus current){
  bool qq=id=="mori.qq";
  string title=qq?"绑定 QQ 机器人":"绑定邮箱";
  var form=new Form{Text=title,Icon=AppArtwork.Window,ClientSize=new Size(554,qq?478:419),FormBorderStyle=FormBorderStyle.FixedDialog,
   MaximizeBox=false,MinimizeBox=false,ShowInTaskbar=false,StartPosition=FormStartPosition.CenterParent,BackColor=Paper,Font=Face(10)};
  var body=new Panel{Dock=DockStyle.Fill,BackColor=Paper};
  form.Controls.Add(body);
  FitDialogToScreen(form,body);
  Place(body,TextLabel(title,20,true,Ink),24,15,490,42);
  Description(body,qq?"在 QQ 开放平台创建机器人，再填写它的 AppID 和 AppSecret。":
   "填写邮箱地址及 IMAP 应用授权码。验证时只查询收件箱未读数。",63,36);
  var account=Input(body,qq?"机器人 AppID":"邮箱地址",current.account,24,108,334);
  var password=Input(body,qq?"AppSecret":"应用授权码","",24,171,334,true);
  password.AccessibleDescription="已绑定时保留原账号和端口可以留空。";
  Place(body,TextLabel("已有绑定可留空",8.5f,false,Muted),396,198,130,24);
  var port=Number(body,qq?"本机回调端口":"TLS 端口",current.port,1,65535,396,qq?108:234,129);
  var host=qq?null:Input(body,"IMAP 服务器",current.host??"imap.qq.com",24,234,334);
  var panel=new PaperCard(MintPaper,2);
  int panelY=qq?236:300;
  Place(body,panel,24,panelY,505,qq?174:60);
  var status=Place(panel,TextLabel("",9,false,Ink),12,8,475,qq?51:45);
  status.AccessibleName="连接状态";
  TextBox callback=null;
  Button copy=null;
  if(qq){
   callback=Input(panel,"本机回调地址","",12,65,479);
   callback.ReadOnly=true;
   Place(panel,TextLabel("将公网 HTTPS 代理转发到这个地址，并在 QQ 后台订阅事件。",8.5f,false,Muted),12,130,386,34);
   copy=At(panel,"复制",402,127,()=>{
    if(!string.IsNullOrEmpty(callback.Text))Clipboard.SetText(callback.Text);
   },false,88);
  }
  int buttonsY=qq?424:373;
  var verify=At(body,"验证并绑定",24,buttonsY,()=>{},true,132);
  var unbind=At(body,"解除绑定",168,buttonsY,()=>{},false,106);
  At(body,"完成",424,buttonsY,()=>form.Close(),false,105);
  form.AcceptButton=verify;
  var timer=new Timer{Interval=750};
  bool waiting=false,sending=false,validationError=false;
  EventHandler edited=(_,__)=>validationError=false;
  account.TextChanged+=edited;
  password.TextChanged+=edited;
  port.ValueChanged+=edited;
  if(host!=null)host.TextChanged+=edited;
  Action<ConnectorStatus> render=value=>{
   if(value==null||form.IsDisposed)return;
   status.Text=value.detail;
   status.ForeColor=value.ok&&value.phase!="error"?Ink:Alert;
   verify.Enabled=!value.pending;
   unbind.Enabled=value.configured&&!value.pending;
   if(callback!=null){callback.Text=value.callback??"";copy.Enabled=!string.IsNullOrEmpty(value.callback);}
  };
  render(current);
  timer.Tick+=async (_,__)=>{
   if(sending||form.IsDisposed||validationError)return;
   sending=true;
   try{
    var result=await ExtensionRequest<ConnectorStatus>(new ControlRequest{action="connector_status",id=id});
    if(result==null||form.IsDisposed)return;
    render(result);
    if(waiting&&!result.pending){
     if(result.ok&&result.configured)password.Clear();
     waiting=false;
    }
   }finally{sending=false;}
  };
  verify.Click+=async (_,__)=>{
   if(sending)return;
   sending=true;verify.Enabled=false;unbind.Enabled=false;
   try {
    var formData=new ConnectorInput{account=account.Text,host=host==null?null:host.Text,port=(int)port.Value,secret=password.Text};
    var result=await ExtensionRequest<ConnectorStatus>(new ControlRequest{action="connector_bind",id=id,connector=formData});
    if(form.IsDisposed)return;
    render(result);
    waiting=result!=null&&result.pending;
    validationError=result==null||(!result.ok&&!result.pending);
    if(result==null){status.Text="桌宠暂时没有响应，请重试。";verify.Enabled=true;}
   }finally{sending=false;}
  };
  unbind.Click+=async (_,__)=>{
   if(sending||MessageBox.Show(form,"解除绑定并删除保存的账号凭据？","解除绑定",
      MessageBoxButtons.OKCancel,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.OK)return;
   sending=true;
   validationError=false;
   try{
    render(await ExtensionRequest<ConnectorStatus>(new ControlRequest{action="connector_unbind",id=id}));
    if(!form.IsDisposed)password.Clear();
   }finally{sending=false;}
  };
  form.Shown+=(_,__)=>timer.Start();
  form.FormClosed+=(_,__)=>{timer.Stop();password.Clear();};
  form.Disposed+=(_,__)=>timer.Dispose();
  return form;
 }
}
