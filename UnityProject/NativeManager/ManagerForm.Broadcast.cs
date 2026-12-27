using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;
using Mori;

internal sealed partial class ManagerForm {
 Button liveOpen,liveClose,liveMines;
 Label liveState,roomState;
 Button roomLink,roomPair,roomPause,roomText,roomMute,roomTime,roomStop,roomFans,roomForget;

 BroadcastLayout liveDraft;

 void UpdateBroadcastUI(){
  if(liveState==null||liveState.IsDisposed||state==null)return;
  if(roomState!=null&&!roomState.IsDisposed){
   roomState.Text=state.roomState??"";
   roomLink.Text=state.roomLinked?"断开入口":"开启本机入口";
   roomText.Text=state.roomText?"关闭选读":"允许选读";
   roomPause.Text=state.roomPause?"继续互动":"暂停接管";
   roomMute.Text=state.roomMute?"恢复语音":"游戏静音";
   roomTime.Text="投票 "+state.roomSeconds+" 秒";
   roomPause.Enabled=roomMute.Enabled=roomTime.Enabled=roomLink.Enabled=roomStop.Enabled=state.broadcasting;
   roomFans.Text=state.roomFans?"关闭跨场记忆":"开启跨场记忆";
   roomFans.Enabled=state.broadcasting&&state.roomText;
   roomText.Enabled=roomPair.Enabled=state.broadcasting&&state.roomLinked;
  }
  string status=state.broadcasting?"直播窗口已打开":"直播窗口已关闭";
  if(liveState.Text!=status)liveState.Text=status;
  liveState.ForeColor=state.broadcasting?Color.FromArgb(28,118,93):Muted;
  string toggle=state.broadcasting?"应用到直播":"打开直播窗口";
  if(liveOpen.Text!=toggle)liveOpen.Text=toggle;
  liveClose.Visible=state.broadcasting;
  string mines=state.arcadePlaying?"收起扫雷":"开始扫雷";
  if(liveMines.Text!=mines)liveMines.Text=mines;
 }
 void BroadcastPage(){
  var model=liveDraft??state.broadcast??new BroadcastLayout();
  var top=Card("独立直播窗口",180,true);
  liveState=Place(top,TextLabel("",10,true),196,12,260,26);
  Description(top,"OBS 添加「窗口采集」，选择「守一桌伴 · 直播画面」，勾选客户区。请勿最小化直播窗口。",47,24);
  Description(top,"只显示角色、扫雷棋盘和游戏字幕。角色动作与桌面同步，窗口不会自动推流或采集声音。",72,23);
  var feedback=Description(top,"首次扫雷请先在「能力与扩展」中安装并启用桌伴扫雷。",143,24);
  var room=Card("观众互动与接管",302);
  roomState=Description(room,"",45,24);
  Description(room,"仅接收本机适配器消息，不会自动连接抖音。配对码仅限本场，请勿外传。",72,24);
  Func<Button,string,System.Threading.Tasks.Task> manage=async (btn,op)=>{
   if(op=="room_text"&&!state.roomText&&MessageBox.Show(this,"允许将通过筛选的观众留言提交给当前对话模型并展示在直播画面？请先确认已取得相应授权。","启用弹幕选读",MessageBoxButtons.OKCancel,MessageBoxIcon.Question)!=DialogResult.OK)return;
   if(op=="room_fans"&&!state.roomFans&&MessageBox.Show(this,"仅限已授权的稳定匿名标识。公开互动在本机加密保存，相关片段可发给当前模型并在直播中提及。请确认观众已知情同意。","开启本场跨场记忆",MessageBoxButtons.OKCancel,MessageBoxIcon.Question)!=DialogResult.OK)return;
   if(op=="room_forget"&&MessageBox.Show(this,"将清空本机当前档案内所有直播间的常客记录并关闭跨场记忆，无法恢复。","清空常客记录",MessageBoxButtons.OKCancel,MessageBoxIcon.Warning)!=DialogResult.OK)return;
   await SaveFrom(btn,feedback,new ControlRequest{action=op});
   UpdateBroadcastUI();
  };
  roomLink=At(room,"开启本机入口",20,103,async ()=>await manage(roomLink,"room_link"),false,126);
  roomPair=At(room,"复制配对码",157,103,async ()=>await manage(roomPair,"room_pair"),false,116);
  roomText=At(room,"允许选读",284,103,async ()=>await manage(roomText,"room_text"),false,106);
  roomTime=At(room,"投票 12 秒",401,103,async ()=>await manage(roomTime,"room_time"),false,116);
  roomPause=At(room,"暂停接管",20,145,async ()=>await manage(roomPause,"room_pause"),false,126);
  roomMute=At(room,"游戏静音",157,145,async ()=>await manage(roomMute,"room_mute"),false,116);
  roomStop=At(room,"紧急关闭直播窗口",284,145,async ()=>await manage(roomStop,"room_stop"),true,175);
  Description(room,"接管会暂停棋局并清空待播留言。关闭窗口不会替你停止 OBS 推流。",186,26);
  roomFans=At(room,"开启跨场记忆",20,217,async ()=>await manage(roomFans,"room_fans"),false,142);
  roomForget=At(room,"清空常客记录",173,217,async ()=>await manage(roomForget,"room_forget"),false,142);
  Description(room,"需先允许选读。本机加密保存公开对答和投票，读取时淘汰超过 90 天的记录。",257,26);
  var output=Card("OBS 画幅与留白",175);
  string[] formats={"横屏  16∶9","竖屏  9∶16"};
  var format=Choice(output,"输出画幅",20,46,164,formats,formats[model.portrait?1:0]);
  string[] clearances={"标准留白","多留评论区"};
  var safe=Choice(output,"抖音竖屏",197,46,155,clearances,clearances[model.moreRoom?1:0]);
  var sideways=Toggle(output,"横放采集（高清）",model.rotateForObs,365,67,213);
  var hint=Description(output,"",113,50);
  var scene=Card("画面与背景",150);
  var options=new[]{"海风放送室","纯色绿幕","本机图片"};
  string path=model.image??"";
  var bg=Choice(scene,"背景",20,48,155,options,options[model.background]);
  var name=Place(scene,TextLabel("",9,false,Muted),324,68,scene.Width-346,34);
  name.AutoEllipsis=true;name.Anchor=AnchorStyles.Top|AnchorStyles.Left|AnchorStyles.Right;
  var show=Toggle(scene,"显示扫雷棋盘",!model.hideBoard,20,111,166);
  var sub=Toggle(scene,"显示游戏字幕",!model.hideCaptions,199,111,172);
  var autoLens=Toggle(scene,"节目运镜",!model.fixedCamera,382,111,145);
  var layout=Card("直播布局",280);
  var size=Number(layout,"角色大小 (%)",model.size,45,145,20,46,144);
  var x=Number(layout,"角色水平 (%)",model.x,0,100,182,46,144);
  var y=Number(layout,"脚底垂直 (%)",model.y,0,100,344,46,154);
  var board=Number(layout,"棋盘大小 (%)",model.boardSize,50,125,20,112,144);
  var bx=Number(layout,"棋盘水平 (%)",model.boardX,0,100,182,112,144);
  var by=Number(layout,"棋盘垂直 (%)",model.boardY,0,100,344,112,154);
  var layoutHint=Description(layout,"",176,36);
  Func<BroadcastLayout> read=()=>new BroadcastLayout{portrait=format.SelectedIndex==1,moreRoom=safe.SelectedIndex==1,rotateForObs=sideways.Checked,size=(int)size.Value,x=(int)x.Value,y=(int)y.Value,
    boardSize=(int)board.Value,boardX=(int)bx.Value,boardY=(int)by.Value,background=bg.SelectedIndex,
    image=bg.SelectedIndex==2?path:"",hideBoard=!show.Checked,hideCaptions=!sub.Checked,fixedCamera=!autoLens.Checked};
  Action update=()=>{
   name.Text=bg.SelectedIndex==0?"守一桌伴 / So1Mate":bg.SelectedIndex==1?"可在 OBS 中添加色度键":string.IsNullOrEmpty(path)?"选择 PNG 或 JPG":Path.GetFileName(path);
   bool vertical=format.SelectedIndex==1;
   safe.Enabled=sideways.Enabled=vertical;
   layoutHint.Text=vertical?"竖屏会限制位置与尺寸，让棋盘、表情和字幕留在可见区域内。":"海风放送室的扫雷镜头会自动取景。关闭节目运镜可固定全身构图。";
   hint.Text=vertical?(sideways.Checked?"OBS 顺时针旋转 90°。":"窗口自动适配屏幕。")+"画布设为 1080 × 1920，按 Ctrl+F 适配。"+Environment.NewLine+
    (safe.SelectedIndex==1?"底部预留约 42%，适合评论较多的直播间。":"底部预留约 38%，为头像栏和右侧按钮留白。")+"开播前请用手机确认。":"横屏沿用原有构图。OBS 建议 1920 × 1080，切换画幅后请重新适配来源。";
   autoLens.Enabled=bg.SelectedIndex==0&&show.Checked;
   board.Enabled=bx.Enabled=by.Enabled=show.Checked;
  };
  EventHandler change=(sender,e)=>{update();liveDraft=read();feedback.Text="布局有更改，请点应用或保存。";feedback.ForeColor=Muted;};
  foreach(var field in new[]{size,x,y,board,bx,by})field.ValueChanged+=change;
  format.SelectedIndexChanged+=change;safe.SelectedIndexChanged+=change;sideways.CheckedChanged+=change;
  bg.SelectedIndexChanged+=change;show.CheckedChanged+=change;sub.CheckedChanged+=change;autoLens.CheckedChanged+=change;
  At(scene,"选择图片…",192,69,()=>{
   using(var f=new OpenFileDialog{Filter="图片|*.png;*.jpg;*.jpeg",RestoreDirectory=true}){
    if(f.ShowDialog(this)!=DialogResult.OK)return;
    try{BroadcastWindow.CheckPicture(f.FileName);}
    catch{feedback.Text="请使用有效的 PNG 或 JPG，最大 32 MB、2400 万像素。";feedback.ForeColor=Alert;return;}
    path=f.FileName;bg.SelectedIndex=2;change(null,null);
   }
  },false,114);
  Func<Button,string,System.Threading.Tasks.Task> save=async (button,action)=>{
   var draft=liveDraft=read();
   if(await SaveFrom(button,feedback,new ControlRequest{action=action,flag=true,broadcast=draft})&&ReferenceEquals(liveDraft,draft))liveDraft=null;
   UpdateBroadcastUI();
  };
  liveOpen=At(top,"打开直播窗口",20,103,async ()=>await save(liveOpen,"broadcast_open"),true,140);
  liveMines=At(top,"开始扫雷",174,103,async ()=>{await SaveFrom(liveMines,feedback,new ControlRequest{action="broadcast_mines"});UpdateBroadcastUI();},false,110);
  liveClose=At(top,"关闭直播窗口",298,103,async ()=>{await SaveFrom(liveClose,feedback,new ControlRequest{action="broadcast_close"});UpdateBroadcastUI();},false,137);
  Button apply=null;
  apply=At(layout,"保存布局",20,219,async ()=>await save(apply,"broadcast_save"),true,126);
  At(layout,"恢复默认",160,219,()=>{liveDraft=new BroadcastLayout();Render();},false,112);
  Place(layout,TextLabel("仅影响直播画面。",9,false,Muted),289,220,210,30);
  update();UpdateBroadcastUI();
 }
}