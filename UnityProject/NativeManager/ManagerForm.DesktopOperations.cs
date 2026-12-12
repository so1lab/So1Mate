using System;
using System.Drawing;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Windows.Forms;
using Mori;

internal sealed partial class ManagerForm {
 void DesktopOperationCards(){
  var config=state.settings.desktopOperations??new DesktopOperationSettings();
  var card=Card("电脑操作权限",184);
  DesktopOperationToggle(card,"允许切歌","music",config.media,44);
  Description(card,"使用当前 Windows 媒体播放器切换上一首或下一首。",73);
  var folder=DesktopOperationToggle(card,"整理指定文件夹","organize",config.folder,108);
  folder.Enabled=!string.IsNullOrEmpty(config.folderPath);
  var scope=Description(card,string.IsNullOrEmpty(config.folderPath)?"尚未授权整理目录":"当前目录 · "+config.folderPath,138,36);
  scope.AutoEllipsis=true;
  At(card,"选择目录",264,105,PickDesktopOrganizationFolder,false,102);
  At(card,"预览整理",376,105,()=>Send("capability_run",id:"mori.windows.folder.organize"),false,102).Enabled=config.folder;
  DesktopApplicationsCard(config.apps??new List<DesktopAppAuthorization>());
 }

 CheckBox DesktopOperationToggle(Panel parent,string label,string id,bool value,int top){
  var toggle=Toggle(parent,label,value,20,top,230);
  toggle.CheckedChanged+=(sender,args)=>Send("desktop_operation_settings",id:id,flag:toggle.Checked);
  return toggle;
 }

 string selectedDesktopApp;

 void DesktopApplicationsCard(List<DesktopAppAuthorization> apps){
  var card=Card("授权应用",289);
  Description(card,"在聊天中用列表里的名称打开应用。每个应用可单独授权。",43);
  At(card,"添加应用",card.Width-124,28,PickDesktopApplication,true,102).Anchor=AnchorStyles.Top|AnchorStyles.Right;
  var list=LibraryList(card,"已添加的应用",20,77,card.Width-42,95,29);
  list.Anchor=AnchorStyles.Top|AnchorStyles.Left|AnchorStyles.Right;
  list.Items.AddRange(apps.Select(app=>(object)(app.name+(app.enabled?"   · 已开启":"   · 已关闭"))).ToArray());
  var scope=Description(card,"还没有添加应用。",177,24);
  scope.AutoEllipsis=true;
  var access=Toggle(card,"允许打开",false,20,209,130);
  var game=Toggle(card,"识别为游戏",false,365,209,157);
  Description(card,"游戏标记需开启窗口感知，仅在本机匹配前台应用。与允许打开相互独立。",246,28);
  DesktopAppAuthorization selected=null;
  bool changing=false;
  game.CheckedChanged+=(sender,args)=>{
   if(!changing&&selected!=null)Send("desktop_app_game",id:selected.id,flag:game.Checked);
  };
  access.CheckedChanged+=(sender,args)=>{
   if(!changing&&selected!=null)Send("desktop_app_toggle",id:selected.id,flag:access.Checked);
  };
  var rename=At(card,"改名",169,202,()=>{
   if(selected==null)return;
   var name=DesktopAppLabelDialog(selected.name);
   if(name!=null)Send("desktop_app_name",id:selected.id,text:name);
  },false,77);
  var remove=At(card,"移除",259,202,()=>{
   if(selected!=null)Send("desktop_app_remove",id:selected.id);
  },false,77);
  Action update=()=>{
   changing=true;
   selected=list.SelectedIndex<0?null:apps[list.SelectedIndex];
   selectedDesktopApp=selected==null?null:selected.id;
   scope.Text=selected==null?"还没有添加应用。":selected.path;
   access.Enabled=rename.Enabled=remove.Enabled=selected!=null;
   game.Enabled=selected!=null;
   game.Checked=selected!=null&&selected.gameContext;
   access.Checked=selected!=null&&selected.enabled;
   changing=false;
  };
  list.SelectedIndexChanged+=(sender,args)=>update();
  if(apps.Count>0)list.SelectedIndex=Math.Max(0,apps.FindIndex(item=>item.id==selectedDesktopApp));
  else update();
 }

 void PickDesktopApplication(){
  string path;
  using(var picker=new OpenFileDialog{Title="选择可以打开的 Windows 应用",Filter="Windows 应用 (*.exe)|*.exe",CheckFileExists=true,RestoreDirectory=true}){
   if(picker.ShowDialog(this)!=DialogResult.OK)return;
   path=picker.FileName;
  }
  var name=DesktopAppLabelDialog(Path.GetFileNameWithoutExtension(path));
  if(name!=null)Send(new ControlRequest{action="desktop_app_add",text=path,description=name,flag=true});
 }

 string DesktopAppLabelDialog(string value){
  using(var dialog=new Form{Text="聊天中的应用名称",StartPosition=FormStartPosition.CenterParent,ClientSize=new Size(380,135),
    FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,MinimizeBox=false,ShowInTaskbar=false,BackColor=BackColor,Font=Font})
  using(var label=new Label{Text="用你平时会说的名字，例如「记事本」。",Location=new Point(16,15),AutoSize=true,ForeColor=Ink})
  using(var input=new TextBox{Text=value,Location=new Point(16,47),Width=347,MaxLength=48})
  using(var cancel=new Button{Text="返回",Location=new Point(189,88),Width=80,DialogResult=DialogResult.Cancel})
  using(var apply=new Button{Text="保存",Location=new Point(283,88),Width=80,DialogResult=DialogResult.OK}){
   dialog.Controls.Add(label);dialog.Controls.Add(input);dialog.Controls.Add(cancel);dialog.Controls.Add(apply);
   dialog.AcceptButton=apply;dialog.CancelButton=cancel;
   input.SelectAll();
   return dialog.ShowDialog(this)==DialogResult.OK?input.Text.Trim():null;
  }
 }

 void PickDesktopOrganizationFolder(){
  using(var picker=new FolderBrowserDialog{Description="选择允许桌宠整理的本机文件夹",ShowNewFolderButton=false})
   if(picker.ShowDialog(this)==DialogResult.OK)Send("desktop_operation_settings",id:"organize",text:picker.SelectedPath,flag:true);
 }

 void ReviewOrRunOperation(){
  var operation=state==null?null:state.operation;
  if(operation==null||IsDisposed||reviewingOrganization)return;
  if(string.IsNullOrEmpty(operation.plan)){Send("chat_take_operation",id:operation.receiptId);return;}
  reviewingOrganization=true;
  try{
   using(var dialog=new Form{Text="确认整理计划",StartPosition=FormStartPosition.CenterParent,
     ClientSize=new Size(660,445),MinimumSize=new Size(520,340),MaximizeBox=false,MinimizeBox=false,ShowInTaskbar=false,BackColor=BackColor,Font=Font})
   using(var preview=new TextBox{Multiline=true,ReadOnly=true,ScrollBars=ScrollBars.Vertical,WordWrap=true,
     Dock=DockStyle.Fill,BackColor=SystemColors.Window,ForeColor=Ink,Text=operation.plan.Replace("\n",Environment.NewLine)})
   using(var buttons=new FlowLayoutPanel{Dock=DockStyle.Bottom,Height=51,FlowDirection=FlowDirection.RightToLeft,Padding=new Padding(10)})
   using(var apply=new Button{Text="确认移动",DialogResult=DialogResult.OK,AutoSize=true})
   using(var cancel=new Button{Text="返回",DialogResult=DialogResult.Cancel,AutoSize=true}){
    buttons.Controls.Add(apply);buttons.Controls.Add(cancel);
    dialog.Controls.Add(preview);dialog.Controls.Add(buttons);
    dialog.CancelButton=cancel;
    preview.TabIndex=0;
    if(dialog.ShowDialog(this)==DialogResult.OK)Send("chat_take_operation",id:operation.receiptId);
   }
  }finally{reviewingOrganization=false;}
 }

 bool reviewingOrganization;
}

