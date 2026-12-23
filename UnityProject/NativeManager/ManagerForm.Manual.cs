using System;
using System.Drawing;
using System.Windows.Forms;

internal sealed partial class ManagerForm {
 internal static Form CreateManual(){
  var form=new Form{Text="守一桌伴 · 使用说明",Icon=AppArtwork.Window,ClientSize=new Size(548,552),
   BackColor=RailPaper,ForeColor=Ink,Font=Face(10),AutoScaleMode=AutoScaleMode.Dpi,
   FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,MinimizeBox=false,
   StartPosition=FormStartPosition.CenterScreen,KeyPreview=true};
  var panel=new Panel{Dock=DockStyle.Fill,BackColor=RailPaper};
  form.Controls.Add(panel);
  FitDialogToScreen(form,panel);
  var pages=new[,]{
   {"初次见面",
    "跟她说第一句话","右键角色，选「聊天」，在脚下打字。按 Enter 发送，Shift + Enter 换行。试试问她「你刚刚在做什么？」",
    "把她放到窗沿","轻点角色可以摸头。按住左键把她提起来，拖到普通窗口上沿再松开。想让她落地，右键选「趣味交互 → 下来」。",
    "试试凑近说","右键选「趣味交互 → 凑近说」，看她走到屏幕前。也可以打开「动作库」挑一个动作，试完后右键选「停止动作」。"},
   {"聊天与连接",
    "开启模型对话","右键选「管理 → AI 与连接」。选好服务和模型，按提示填写密钥，打开「启用模型对话」，点「保存设置」。",
    "确认能聊上","点「测试已保存设置」。失败时先核对服务地址、模型 ID 和密钥，改完重新保存再测。离线也可以拖动角色、试播动作。",
    "接着上一句聊","试试说「朝我挥挥手」，再问「刚才做了什么」。长回复会分段显示，想回看前文，打开「管理 → 聊天」。"},
   {"语音输入",
    "先试麦克风","在「管理 → 能力与扩展 → 语音交互」开启听写，点「测试音量」。没反应时检查麦克风选择和 Windows 权限。",
    "按键说话，核对后发送","默认按 Ctrl + Alt + 空格开始听写，聊天框内也可按 F8。文字会显示在输入框，按 Enter 发送。想松键就停，选「按住说话」。",
    "选识别模型和后端","在「离线语音模型」下载安装 X-ASR 或轻量版。短句推荐 CPU。NVIDIA 显卡可试「GPU 优先」，失败会切回 CPU。"},
   {"语音输出",
    "让她开口回答","在「管理 → 能力与扩展 → 语音交互」找到「语音输出」。选「小星」，点「试听声音」，听到声音后打开「回复时开口」。",
    "第一次没声音？","查看「语音输出」下方的状态。预热时请稍等。若提示缺少 Base 少女声线包，需先安装对应语音包。听写模型只负责转文字。",
    "打游戏时想省显存","「模型驻留」平时选「智能释放」。显存紧张可选「节省显存」，下次说话会重新加载。经常聊天且显存充足可以选「始终常驻」。"},
   {"手势交互",
    "张掌唤醒","右键选「手势交互」，选好摄像头，打开使用权限和「实时预览」。开启「张掌唤醒」后，单手张开五指，停约半秒等光圈亮起。",
    "食指抓取，中指弹飞","用掌心对准站稳的角色。抓取时先分开拇指和食指，再捏住，松开就放下。弹指时用中指抵住拇指，食指分开，等光圈变金色再弹开中指。",
    "总是抓不住？","在「个性化手势校准」里分别练习抓取和弹指，每项做三次。想换手，先把双手移出画面约一秒。摸头和戳脸有单独的开关。"},
   {"镜像模仿",
    "让她跟着你动","右键选「手势交互」，开启摄像头和「实时预览」，点「镜像模仿」。脸和双肩入镜，正对镜头稍停，再慢慢歪头、侧倾或抬手。",
    "手指没跟上？","让手腕和指尖都留在画面内，先分开双手再试。模型需要有手指骨骼。模仿期间抓取和弹指暂停，点「结束模仿」即可恢复。",
    "切换追踪方式","结束模仿后可试「GPU 辅助追踪」，旁边会显示实际后端。关闭预览后仍能用手势。要停止识别，请关掉「允许使用摄像头」。"},
   {"角色与记忆",
    "换外观，保留原来的记忆","在「管理 → 角色与表情」导入 VRM。应用时，在「外观归属」里选择沿用原角色的性格与记忆。想从头认识她，选「作为新角色」。",
    "告诉她你喜欢怎样相处","在「管理 → 性格与记忆」设置称呼和性格。例如「有点嘴硬，喜欢开玩笑，我忙的时候就安静陪着」。记错的事也可以在这里修改。",
    "想安静一会儿","右键选「专注」，她会躲到屏幕边缘。想叫她回来，在系统托盘结束专注。平时找不到她，也可以再次双击程序。"},
   {"显示与性能",
    "看电脑忙不忙","打开「管理 → 显示与性能 → 本机资源」。CPU、GPU 和显存显示整台电脑的用量，游戏也会计入。读不到显卡数据时会显示横线。",
    "降低空闲占用","在「帧率与同步」调低「空闲渲染上限」，点「应用显示设置」。想跟随屏幕刷新率就选「垂直同步」。这里的帧率只控制角色渲染。",
    "分清说话慢和声音卡","「最近合成首包」只计生成第一段音频的时间，不含等模型回复的时间。如果「缓冲中断」次数不断增加，可关掉高负载程序再试听。"}
  };
  Place(panel,TextLabel("使用说明",17,true),20,12,300,36);
  var count=Place(panel,TextLabel("",10,true,Muted),368,17,157,26);
  count.TextAlign=ContentAlignment.MiddleRight;
  var tabs=new PaperButton[pages.GetLength(0)];
  var titles=new Label[3];var body=new Label[3];
  for(int i=0;i<3;i++){
   var card=Place(panel,new PaperCard(Paper,2),18,138+i*120,512,111);
   Place(card,TextLabel("0"+(i+1),10,true,Muted),16,9,34,24);
   titles[i]=Place(card,TextLabel("",11,true),49,8,443,26);
   body[i]=Place(card,TextLabel("",9.5f,false,Muted),16,37,475,64);
  }
  int active=0;
  var previous=Place(panel,ButtonFor("上一页",()=>{}),314,505,102,33);
  var next=Place(panel,ButtonFor("下一页",()=>{},true),426,505,104,33);
  previous.TabIndex=tabs.Length;next.TabIndex=tabs.Length+1;
  Action<int> show=index=>{
   if(index<0||index>=tabs.Length)return;
   active=index;count.Text=(index+1)+"  /  "+tabs.Length;
   for(int i=0;i<tabs.Length;i++)tabs[i].Selected=i==index;
   for(int i=0;i<3;i++){titles[i].Text=pages[index,i*2+1];body[i].Text=pages[index,i*2+2];}
   previous.Enabled=index>0;
   next.Text=index==tabs.Length-1?"看完了":"下一页";
   panel.AutoScrollPosition=Point.Empty;
  };
  for(int i=0;i<tabs.Length;i++){
   int id=i;
   tabs[i]=Place(panel,ButtonFor(pages[i,0],()=>show(id)),18+130*(i%4),52+38*(i/4),122,34);
   tabs[i].SectionTab=true;tabs[i].TabIndex=i;
  }
  Place(panel,TextLabel("左右键翻页   ·   Esc 关闭",9,false,Muted),21,511,270,22);
  previous.Click+=(_,__)=>show(active-1);
  next.Click+=(_,__)=>{if(active==tabs.Length-1)form.Close();else show(active+1);};
  foreach(Control control in panel.Controls)
   if(control is Button)control.PreviewKeyDown+=(_,e)=>{
    if(e.KeyCode==Keys.Left||e.KeyCode==Keys.Right)e.IsInputKey=true;
   };
  form.KeyDown+=(_,e)=>{
   if(e.KeyCode==Keys.Escape)form.Close();
   else if(e.KeyCode==Keys.Left||e.KeyCode==Keys.Right)show(active+(e.KeyCode==Keys.Left?-1:1));
   else return;
   e.SuppressKeyPress=true;
  };
  show(0);
  return form;
 }
}
