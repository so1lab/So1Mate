using System;
using System.Drawing;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Windows.Forms;
using Mori;

internal sealed partial class ManagerForm {
 Label handLive,handCompute;
 CheckBox handGpu;
 ComboBox handChoice;
 CheckBox handSwitch,handGuard,handFingerTouch;
 Button handRefresh,handMirror,handImitate;
 bool updatingHand;
 Label lessonHelp;
 readonly Button[] lessonStart=new Button[2],lessonReset=new Button[2];
 readonly Label[] lessonLabels=new Label[2];
 static readonly string[] lessonIds={"flick","grab"};
 static readonly string[] lessonNames={"弹指","隔空抓取"};
 void HandCard(){
  var card=Card("摄像头与互动模式",389);
  handChoice=Choice(card,"摄像头",20,42,260,new string[0],null);
  handRefresh=At(card,"刷新设备",293,64,()=>Send("hand_devices"),false,96);
  handSwitch=Toggle(card,"允许使用摄像头",state.settings.handEnabled,405,66,174);
  handLive=Description(card,"",105,26);
  handGuard=Toggle(card,"张掌唤醒   单手张开五指，亮圈后互动，收手自动待机",state.settings.handRequireV,20,204,548);
  handGuard.CheckedChanged+=(sender,args)=>{
   if(!updatingHand)Send("hand_guard",flag:handGuard.Checked);
  };
  handMirror=At(card,"实时预览",20,141,()=>Send("hand_preview",flag:!state.handPreview),true,112);
  handImitate=At(card,"镜像模仿",144,141,()=>Send("hand_imitate",flag:!state.handImitation),false,112);
  Description(card,"关闭预览会退出模仿，普通手势仍可用。关闭摄像头才会停止识别。",181,22);
  handFingerTouch=Toggle(card,"隔空摸头与戳脸   关闭后仍可弹指、抓取和跟随食指",state.settings.handFingerTouch,20,244,548);
  handFingerTouch.CheckedChanged+=(sender,args)=>{
   if(!updatingHand)Send("hand_finger_touch",flag:handFingerTouch.Checked);
  };
  Description(card,"仅在本机识别，不保存画面。专注或锁屏时暂停，镜像模仿仅本次有效。",335,28);
  handGpu=Toggle(card,"GPU 辅助追踪",state.settings.handGpu,20,283,161);
  handGpu.CheckedChanged+=(sender,args)=>{
   if(!updatingHand)Send("hand_backend",flag:handGpu.Checked);
  };
  handCompute=Description(card,"",287,28);
  handCompute.Width-=176;handCompute.Left+=176;
  HandLessons();
  handSwitch.CheckedChanged+=(sender,args)=>{
   if(!updatingHand)Send("hand_control",text:handChoice.Text,flag:handSwitch.Checked);
  };
  var learn=Card("个性化手势校准",224);
  Description(learn,"任选一项，在镜头前做三次。无需对准角色，仅在本机保存参数。",43,25);
  for(int i=0;i<lessonIds.Length;i++){
   int row=i,y=77+i*45;
   lessonLabels[i]=Description(learn,"",y+4,26);
   lessonLabels[i].Width=238;lessonLabels[i].Anchor=AnchorStyles.Left|AnchorStyles.Top;
   lessonStart[i]=At(learn,"开始校准",267,y,()=>{
    Send("hand_calibrate",id:state.handLearning==lessonIds[row]?"cancel":lessonIds[row]);
   },true,116);
   lessonReset[i]=At(learn,"恢复默认",396,y,()=>{
    if(MessageBox.Show(this,"仅清除「"+lessonNames[row]+"」的校准记录，其他手势会保留。","恢复默认",MessageBoxButtons.OKCancel,MessageBoxIcon.Question)==DialogResult.OK)
     Send("hand_calibrate",id:lessonIds[row],flag:true);
   },false,106);
  }
  lessonHelp=Description(learn,"",171,42);
  UpdateHandsUI();
 }
 void UpdateHandsUI(){
  if(handLive==null||handLive.IsDisposed)return;
  var active=state.settings.handEnabled;
  var devices=state.handDevices??new string[0];
  if(active&&devices.Length==0)devices=new[]{state.settings.handCamera};
  if(!handChoice.Items.Cast<string>().SequenceEqual(devices)){
   handChoice.Items.Clear();
   handChoice.Items.AddRange(devices);
   if(devices.Length>0)handChoice.SelectedIndex=Math.Max(0,Array.IndexOf(devices,state.settings.handCamera));
  }
  updatingHand=true;
  handGpu.Checked=state.settings.handGpu;
  handSwitch.Checked=active;
  handGuard.Checked=state.settings.handRequireV;
  handFingerTouch.Checked=state.settings.handFingerTouch;
  updatingHand=false;
  handSwitch.Enabled=active||devices.Length>0;
  handMirror.Enabled=active&&state.handPreviewReady;
  handMirror.Text=state.handPreview?"关闭预览":"实时预览";
  handRefresh.Enabled=handChoice.Enabled=!active;
  ((PaperButton)handRefresh).Primary=!active&&devices.Length==0;
  if(feedbackTip.GetToolTip(handChoice)!=handChoice.Text)feedbackTip.SetToolTip(handChoice,handChoice.Text);
  bool busy=!string.IsNullOrEmpty(state.handLearning)||state.handImitation;
  handImitate.Enabled=state.handImitation||(!busy&&active&&state.handPreviewReady);
  handImitate.Text=state.handImitation?"结束模仿":"镜像模仿";
  handGuard.Enabled=handGpu.Enabled=!busy;
  string back=state.handBackend??"";
  string detail=!state.settings.handGpu?"CPU · 手势和镜像模仿":!active?"DirectML · 不可用时自动切回 CPU":
   back==""?"等待摄像头启动":back=="gpu"?"GPU · 手部追踪":back=="cpu"?"GPU 不可用 · 已回退 CPU":
   back=="wait"?"等待手掌入镜":string.Join("   ",back.Split('/').Select((b,i)=>(i==0?"手部 ":"身体 ")+(b=="gpu"?"GPU":b=="cpu"?"CPU":"等待入镜")));
  if(handCompute.Text!=detail)handCompute.Text=detail;
  bool[] trained={state.settings.handFlickTouch>0,state.settings.handGrabClose>0};
  for(int i=0;i<lessonIds.Length;i++){
   bool current=state.handLearning==lessonIds[i];
   lessonLabels[i].Text=lessonNames[i]+"    ·    "+(current?"学习中":trained[i]?"已校准":"默认参数");
   lessonStart[i].Text=current?"取消校准":trained[i]?"重新校准":"开始校准";
   lessonStart[i].Enabled=current||(!busy&&active&&state.handPreviewReady);
   lessonReset[i].Enabled=!busy&&trained[i];
  }
  lessonHelp.Text=!string.IsNullOrEmpty(state.handLesson)?state.handLesson:
   active?"校准时会打开实时预览，跟着提示做即可。":"请先在上方开启摄像头手势。";
  var status=!active&&devices.Length==0&&state.handStatus=="摄像头已关闭"?"先刷新设备，选择摄像头后开启。":state.handStatus;
  if(handLive.Text!=status){handLive.Text=status;feedbackTip.SetToolTip(handLive,status);}
 }
 void MediaControlCard(){
  var config=state.settings.desktopOperations??new DesktopOperationSettings();
  var card=Card("音乐控制",164);
  DesktopOperationToggle(card,"允许切歌","music",config.media,44);
  DesktopOperationToggle(card,"允许播放或恢复音乐","playback",config.playback,75);
  Description(card,"开启音乐播放感知后可验证切歌和播放状态。恢复播放需要同时开启两项权限。",106,36);
 }
 void OrganizationCard(){
  var config=state.settings.desktopOperations??new DesktopOperationSettings();
  var card=Card("整理文件",176);
  Description(card,"只整理下面选定的目录。先预览移动计划，确认后才执行。",44);
  var folder=DesktopOperationToggle(card,"整理指定文件夹","organize",config.folder,81);
  folder.Enabled=!string.IsNullOrEmpty(config.folderPath);
  var scope=Description(card,string.IsNullOrEmpty(config.folderPath)?"尚未授权整理目录":"当前目录 · "+config.folderPath,121,40);
  scope.AutoEllipsis=true;
  At(card,"选择目录",264,78,PickDesktopOrganizationFolder,false,102);
  At(card,"预览整理",376,78,()=>Send("capability_run",id:"mori.windows.folder.organize"),false,102).Enabled=config.folder;
  feedbackTip.SetToolTip(scope,config.folderPath??"");
 }

 CheckBox DesktopOperationToggle(Panel parent,string label,string id,bool value,int top){
  var toggle=Toggle(parent,label,value,20,top,230);
  toggle.CheckedChanged+=(sender,args)=>Send("desktop_operation_settings",id:id,flag:toggle.Checked);
  return toggle;
 }

 string selectedDesktopApp;

 void DesktopApplicationsCard(List<DesktopAppAuthorization> apps){
  var card=Card("授权应用",apps.Count==0?141:289);
  Description(card,"在聊天中用列表里的名称打开应用。每个应用可单独授权。",44).Width=card.Width-160;
  At(card,"添加应用",card.Width-124,28,PickDesktopApplication,true,102).Anchor=AnchorStyles.Top|AnchorStyles.Right;
  if(apps.Count==0){
   Description(card,"还没有授权应用。添加后可以设置聊天时使用的名称，并单独允许打开。",92,36);
   return;
  }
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
   feedbackTip.SetToolTip(scope,scope.Text);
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
  using(var cancel=new Button{Text="返回",Location=new Point(189,88),Size=new Size(80,32),DialogResult=DialogResult.Cancel})
  using(var apply=new Button{Text="保存",Location=new Point(283,88),Size=new Size(80,32),DialogResult=DialogResult.OK}){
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
   using(var dialog=new Form{Text="核对整理清单",StartPosition=FormStartPosition.CenterParent,
     ClientSize=new Size(660,445),MinimumSize=new Size(520,340),MaximizeBox=false,MinimizeBox=false,ShowInTaskbar=false,BackColor=BackColor,Font=Font})
   using(var preview=new TextBox{Multiline=true,ReadOnly=true,ScrollBars=ScrollBars.Vertical,WordWrap=true,
     Dock=DockStyle.Fill,BackColor=SystemColors.Window,ForeColor=Ink,Text=operation.plan.Replace("\n",Environment.NewLine)})
   using(var buttons=new FlowLayoutPanel{Dock=DockStyle.Bottom,Height=64,FlowDirection=FlowDirection.RightToLeft,Padding=new Padding(10)})
   using(var apply=new Button{Text="确认移动",DialogResult=DialogResult.OK,AutoSize=true})
   using(var cancel=new Button{Text="稍后再看",DialogResult=DialogResult.Cancel,AutoSize=true})
   using(var decline=new Button{Text="取消整理",DialogResult=DialogResult.No,AutoSize=true}){
    buttons.Controls.Add(apply);buttons.Controls.Add(cancel);buttons.Controls.Add(decline);
    dialog.Controls.Add(preview);dialog.Controls.Add(buttons);
    dialog.CancelButton=cancel;
    preview.TabIndex=0;
    var decision=dialog.ShowDialog(this);
    if(decision==DialogResult.OK)Send("chat_take_operation",id:operation.receiptId,extra:operation.reviewId);
    else if(decision==DialogResult.No)Send("capability_cancel",id:operation.receiptId);
   }
  }finally{reviewingOrganization=false;}
 }

 bool reviewingOrganization;
}

