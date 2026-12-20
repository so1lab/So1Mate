using System;
using System.Drawing;
using System.Windows.Forms;

internal sealed partial class ManagerForm {
 internal static Form CreateManual(){
  var form=new Form{Text="守一桌伴 · 使用说明",Icon=AppArtwork.Window,ClientSize=new Size(504,476),
   BackColor=RailPaper,ForeColor=Ink,Font=Face(10),AutoScaleMode=AutoScaleMode.Dpi,
   FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,MinimizeBox=false,
   StartPosition=FormStartPosition.CenterScreen,KeyPreview=true};
  var panel=new Panel{Dock=DockStyle.Fill,BackColor=RailPaper};
  form.Controls.Add(panel);
  FitDialogToScreen(form,panel);
  var names=new[]{"初次见面","聊天与语音","手势互动","个性设置"};
  var pages=new[,]{
   {"先打个招呼","右键点角色，选「聊天」。在脚下输入一句话，按 Enter 发送。想换行就按 Shift + Enter。",
    "把她放到窗边","轻点角色可以摸头。按住左键拖动她，把她放到普通窗口的上沿。想让她下来，右键选「趣味交互 → 下来」。",
    "试试她的小剧场","右键选「趣味交互 → 凑近说」，看她走到屏幕前。想换个动作，打开「动作库」，试完选「停止动作」。"},
   {"先连上对话模型","右键进「管理 → AI 与连接」，选择服务和模型。按提示填写密钥，开启「启用模型对话」，保存设置后点「测试已保存设置」。",
    "像平常聊天一样说","试试「今天有点累，陪我坐一会儿吧」。想看她怎么动，也可以直接说「朝我挥挥手」。在「管理 → 聊天」里可以回看对话。",
    "想用声音聊天？","打开「管理 → 能力与扩展 → 语音交互」。设置听写快捷键，按提示安装识别模型。想听她开口，在语音输出里试听并开启回复。"},
   {"先让她看见你的手","右键选「手势交互」，选择摄像头并允许使用。打开「实时预览」和「张掌唤醒」，单手张开五指约 0.35 秒，等光圈亮起。",
    "用同一只手抓取","拇指和食指分开，对准角色稍停，再捏合。松开两指就能放下。想用食指摸头，先开启「隔空摸头与戳脸」。",
    "试一次弹指","等她站稳，把中指抵住拇指，食指保持分开。用掌心对准角色，光圈变金色后弹开中指。想换手，先把双手移出画面约一秒。"},
   {"换外观，保留熟悉的她","在「管理 → 角色与表情」选择模型或导入 VRM。想保留原来的性格和记忆，应用新外观时选择沿用原角色。",
    "告诉她你们怎么相处","在「管理 → 性格与记忆」里写下称呼和性格。比如「有点嘴硬，喜欢开玩笑，我忙的时候就安静陪着」。",
    "需要专心时","右键选「专注」，让她暂时躲到屏幕边缘。想叫她回来，从系统托盘结束专注。找不到她时，也可以再次双击程序。"}
  };
  Place(panel,TextLabel("使用说明",17,true),20,15,290,36);
  var count=Place(panel,TextLabel("",10,true,Muted),374,20,108,24);
  count.TextAlign=ContentAlignment.MiddleRight;
  var tabs=new PaperButton[names.Length];
  var titles=new Label[3];var body=new Label[3];
  for(int i=0;i<3;i++){
   var card=Place(panel,new PaperCard(Paper,2),18,107+i*102,468,94);
   Place(card,TextLabel("0"+(i+1),10,true,Muted),16,10,34,24);
   titles[i]=Place(card,TextLabel("",11,true),49,9,397,25);
   body[i]=Place(card,TextLabel("",9.5f,false,Muted),16,38,433,48);
  }
  var next=Place(panel,ButtonFor("下一页",()=>{},true),377,429,108,32);
  int active=0;
  Action<int> show=index=>{
   active=index;count.Text=(index+1)+"  /  "+names.Length;
   for(int i=0;i<tabs.Length;i++)tabs[i].Selected=i==index;
   for(int i=0;i<3;i++){titles[i].Text=pages[index,i*2];body[i].Text=pages[index,i*2+1];}
   next.Text=index==names.Length-1?"看完了":"下一页";
   panel.AutoScrollPosition=Point.Empty;
  };
  for(int i=0;i<names.Length;i++){
   int id=i;
   tabs[i]=Place(panel,ButtonFor(names[i],()=>show(id)),18+119*i,59,111,34);
   tabs[i].SectionTab=true;
  }
  Place(panel,TextLabel("右键角色可再次查看   ·   Esc 关闭",9,false,Muted),21,435,335,22);
  next.Click+=(_,__)=>{if(active==names.Length-1)form.Close();else show(active+1);};
  form.KeyDown+=(_,e)=>{if(e.KeyCode==Keys.Escape){e.Handled=true;form.Close();}};
  show(0);
  return form;
 }
}
