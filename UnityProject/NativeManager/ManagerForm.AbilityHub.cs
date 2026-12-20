using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;
using Mori;

internal sealed partial class ManagerForm {
 readonly Panel hubBar=new Panel{Dock=DockStyle.Top,Height=51,Visible=false,BackColor=RailPaper};
 readonly List<PaperButton> hubTabs=new List<PaperButton>();
 readonly List<Action> hubUpdates=new List<Action>();
 Button hubBack;
 int hubDetail=-1,hubOrigin,hubOffset;
 static readonly string[] hubNames={"隔空互动","屏幕视觉","桌面互动","音乐陪伴","专注陪伴","文件管理","应用启动","语音交互","文件演示"};
 static readonly string[] hubHints={"抓取、轻触、弹指和镜像模仿","看局部、看全屏或跟踪目标","坐窗边、找图标、解释指向的按钮","感知播放状态、切歌与恢复播放","全屏时少打扰，识别指定游戏","监听变化，预览文件整理计划","按名字打开你允许的应用","按键听写、角色声音与离线模型"};
 static readonly string[] hubGlyph={"\uE722","\uE7F4","\uE8A7","\uE8D6","\uE708","\uE8B7","\uECAA","\uE720"};
 void BuildHubBar(){
  int x=27;
  foreach(int id in new[]{0,2,1,3}){
   int index=id;
   string text=new[]{"能力中心","扩展管理","语音交互","权限与记录"}[id];
   var tab=ButtonFor(text,()=>ShowHub(index,-1));
   tab.SectionTab=true;tab.Tag=id;
   int width=Math.Max(96,TextRenderer.MeasureText(text,tab.Font).Width+32);
   hubTabs.Add(Place(hubBar,tab,x,6,width,38));x+=width+6;
  }
  hubBack=At(hubBar,"返回中心",x+7,8,BackToHub,false,108);
  hubBar.Paint+=(s,e)=>{using(var pen=new Pen(Line))e.Graphics.DrawLine(pen,0,hubBar.Height-1,hubBar.Width,hubBar.Height-1);};
 }
 void ShowHub(int tab,int detail){
  if(detail>=0&&hubDetail<0){hubOffset=-stack.AutoScrollPosition.Y;hubOrigin=capabilityTab;}
  if(tab==1)extensionTab=0;
  hubDetail=detail;capabilityTab=tab;
  stack.AutoScrollPosition=Point.Empty;SetFeedback("");Render();
 }
 void BackToHub(){
  if(hubDetail==8){ShowHub(0,5);return;}
  ShowHub(hubOrigin,-1);
  stack.AutoScrollPosition=new Point(0,hubOffset);
 }
 void ResetHub(){
  hubUpdates.Clear();
  hubBar.Visible=page==AbilitiesPage;
  if(page!=AbilitiesPage)return;
  foreach(var tab in hubTabs){tab.Selected=(int)tab.Tag==capabilityTab;tab.Invalidate();}
  hubBack.Visible=capabilityTab==0&&hubDetail>=0;
  hubBack.Text=hubDetail==8?"返回文件":hubOrigin==3?"返回权限":"返回中心";
 }
 void UpdateHub(){
  foreach(var update in hubUpdates)update();
 }
 void Capabilities(){
  if(capabilityTab==1){ExtensionsPage();return;}
  if(capabilityTab==2){VoicePage();return;}
  if(capabilityTab==3){Permissions();return;}
  if(hubDetail<0){HubHome();return;}
  heading.Text=hubNames[hubDetail];
  note.Text=hubDetail==8?"仅用于练习，不会整理你的授权目录。":hubHints[hubDetail];
  switch(hubDetail){
   case 0:HandCard();break;
   case 1:VisionCard();VisionExamples();break;
   case 2:WindowCards();PerceptionCard();break;
   case 3:DesktopSourcesPage();break;
   case 4:FocusCard();FocusControls();break;
   case 5:FolderCards();break;
   case 6:DesktopApplicationsCard((state.settings.desktopOperations??new DesktopOperationSettings()).apps??new List<DesktopAppAuthorization>());break;
   case 8:DemoCard();break;
  }
 }
 void FocusControls(){
  var card=Card("专注模式",134);
  focusButton=At(card,"进入专注",20,49,()=>Send("focus",flag:!state.settings.focus),true,104);
  At(card,"管理游戏标记",136,49,()=>ShowHub(0,6),false,132);
  Description(card,"在授权应用中标记游戏。需要开启窗口感知，是否允许打开应用可单独设置。",95,28);
 }
 void VisionExamples(){
  var card=Card("试着问一句",177,true);
  Description(card,"点下方例句填入聊天草稿。发送前可以修改，也可以取消。",44);
  At(card,"看这里，这是什么？",20,78,()=>ExampleDraft("看这里，这是什么？"),true,158);
  At(card,"跟踪我指的这个",190,78,()=>ExampleDraft("跟踪我指的这个"),false,148);
  At(card,"看全屏",350,78,()=>ExampleDraft("看全屏，帮我看看桌面上有什么。"),false,102);
  Description(card,"发送前请移开私密内容。关闭看屏后仍可使用管理页内的指引。",130,30);
 }
 void ExampleDraft(string example){
  chatTab=0;
  managementChatDraft=string.IsNullOrWhiteSpace(managementChatDraft)?example:managementChatDraft+Environment.NewLine+example;
  OpenPage("聊天");
 }
 string HubStatus(int i){
  var s=state.settings;
  var op=s.desktopOperations??new DesktopOperationSettings();
  var obs=state.desktopObservation;
  switch(i){
   case 0:
    if(!s.handEnabled)return "已关闭";
    if(state.handImitation)return "模仿中";
    if(!string.IsNullOrEmpty(state.handLearning))return "校准中";
    var h=state.handStatus??"";
    if(h.Contains("不可用")||h.Contains("未响应")||h.Contains("失败")||h.Contains("没有响应"))return "异常";
    if(h.Contains("暂停"))return "已暂停";
    if(h.Contains("正在启动")||h.Contains("正在查找"))return "准备中";
    if(state.handPreview||state.handPreviewReady)return "使用中";
    return "准备中";
   case 1:return s.disableScreenVision?"已关闭":"需确认";
   case 2:return !s.windows&&!s.icons&&!s.guideExternal?"已关闭":!s.windows&&!s.icons?"待配置":"已就绪";
   case 3:
    if(op.playback&&!op.media)return "待配置";
    if(s.senseMusic&&obs!=null&&obs.playback=="playing")return "播放中";
    return s.senseAudio||s.senseMusic||op.media||op.playback?"已就绪":"已关闭";
   case 4:return s.focus?"专注中":!s.allowFullscreenActivity?"已就绪":"已关闭";
   case 5:
    if(state.folderWatchStatus=="interrupted")return "已中断";
    if(state.folderWatchStatus=="watching")return "监听中";
    return state.capabilityFolder!=null&&!string.IsNullOrEmpty(state.capabilityFolder.path)||op.folder?"已授权":"待配置";
   case 6:return op.apps==null||op.apps.Count==0?"待添加":op.apps.Any(a=>a.enabled)?"已授权":"已关闭";
   default:
    if(state.speechPhase=="error")return "异常";
    if(state.speechPhase=="playing")return "说话中";
    if(state.speechPhase=="listening")return "听写中";
    return hubVoice?"已配置":"已关闭";
  }
 }
 bool hubVoice;
 string voiceScope;
 void ReadVoiceSettings(){
  var voice=VoiceOptions.Load();hubVoice=voice.enabled||voice.speechEnabled;
  voiceScope="听写 "+(voice.enabled?"开":"关")+"  ·  回复时开口 "+(voice.speechEnabled?"开":"关");
 }
 static Color HubInk(string status){
  if(status=="已关闭"||status=="已暂停")return Muted;
  if(status=="异常"||status=="已中断")return Alert;
  if(status.StartsWith("待")||status=="需确认"||status=="准备中")return Color.FromArgb(143,82,12);
  return Color.FromArgb(31,105,84);
 }
 void HubHome(){
  ReadVoiceSettings();
  var top=Card("",91,true);
  top.Paint+=(s,e)=>{if(CompanionPreview.Value!=null)PaintCompanion(e.Graphics,new Rectangle(10,2,70,87));};
  Place(top,TextLabel("一起玩点什么？",14,true),86,13,312,31);
  var line=Place(top,TextLabel("",9,false,Muted),87,50,362,25);
  hubUpdates.Add(()=>{
   int active=0,ready=0;
   for(int i=0;i<8;i++){
    var phase=HubStatus(i);
    if(phase.EndsWith("中")&&phase!="准备中")active++;
    else if(phase=="已就绪"||phase=="已授权"||phase=="已配置")ready++;
   }
   line.Text=active+" 项使用中   ·   "+ready+" 项已配置   ·   点卡片查看用法";
  });
  AtRight(top,"查看权限",143,28,()=>ShowHub(3,-1),true,118);
  for(int i=0;i<8;i+=2){
   var row=new Panel{Height=102,BackColor=Page,Margin=new Padding(0,0,0,9),Width=CardWidth()};
   stack.Controls.Add(row);
   var a=HubTile(row,i);var b=HubTile(row,i+1);
   Action resize=()=>{int width=(row.ClientSize.Width-14)/2;a.SetBounds(0,0,width,row.Height);b.SetBounds(width+10,0,width-4,row.Height);};
   row.SizeChanged+=(s,e)=>resize();resize();
  }
 }
 HubButton HubTile(Panel row,int index){
  var b=new HubButton(index);
  b.Click+=(s,e)=>{if(index==7)ShowHub(2,-1);else ShowHub(0,index);};
  row.Controls.Add(b);
  if(index==2)MarkGuide(b,"desktop_interaction");
  hubUpdates.Add(()=>b.Status=HubStatus(index));
  return b;
 }
 sealed class HubButton:Button {
  readonly int index;
  bool hover;
  string status="";
  public string Status{set{if(status==value)return;status=value;AccessibleDescription=hubHints[index]+"，"+status;Invalidate();}}
  static readonly Font Title=Face(12,true),Detail=Face(9),Badge=Face(8,true),Glyph=new Font("Segoe MDL2 Assets",16);
  public HubButton(int i){
   index=i;Text=AccessibleName=hubNames[i];Cursor=Cursors.Hand;
   SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.ResizeRedraw,true);
   BackColor=Page;FlatStyle=FlatStyle.Flat;FlatAppearance.BorderSize=0;
   MouseEnter+=(s,e)=>{hover=true;Invalidate();};MouseLeave+=(s,e)=>{hover=false;Invalidate();};
  }
  protected override void OnPaint(PaintEventArgs e){
   var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;
   bool active=hover||Focused;
   PaintPanel(g,new RectangleF(1,1,Width-5,Height-6),13,active?RailPaper:Paper,active?Ink:Line,active?1.4f:1,active?3:1);
   int dy=(Height-100)/2;
   var accent=index%3==0?Mint:index%3==1?Sun:Color.FromArgb(255,194,170);
   PaintPanel(g,new RectangleF(16,16+dy,34,34),12,accent,Ink,1,1);
   TextRenderer.DrawText(g,hubGlyph[index],Glyph,new Rectangle(16,16+dy,35,34),Ink,PaintedText|TextFormatFlags.HorizontalCenter);
   TextRenderer.DrawText(g,Text,Title,new Rectangle(65,15+dy,Width-156,37),Ink,PaintedText);
   var tint=HubInk(status);
   using(var brush=new SolidBrush(tint))g.FillEllipse(brush,Width-77,29+dy,7,7);
   TextRenderer.DrawText(g,status,Badge,new Rectangle(Width-67,20+dy,60,28),tint,PaintedText);
   TextRenderer.DrawText(g,hubHints[index],Detail,new Rectangle(15,Height-41,Width-50,26),Muted,PaintedText);
   TextRenderer.DrawText(g,"›",Title,new Rectangle(Width-29,Height-44,22,26),active?Ink:LinkInk,PaintedText);
  }
 }
 void Permissions(){
  ReadVoiceSettings();
  var group=Card("权限一览",426);
  var info=new[]{"本机识别，关闭预览不会关闭摄像头","每次请求单独确认，可能发送画面给模型","窗口边界、图标或控件信息","播放状态、音频设备与控制","全屏安静与专注模式","目录监听与整理分开授权","仅允许打开选中的应用","输入与输出可分别开关"};
  for(int i=0;i<8;i++){
   int id=i,y=46+46*i;
   Place(group,TextLabel(hubNames[id],10,true),19,y+6,91,26);
   var status=Place(group,TextLabel("",9,true),113,y+7,66,26);
   var detail=Place(group,TextLabel(info[id],9,false,Muted),181,y+7,group.Width-299,27);
   detail.Anchor=AnchorStyles.Left|AnchorStyles.Top|AnchorStyles.Right;
   feedbackTip.SetToolTip(detail,info[id]);
   AtRight(group,"管理",104,y,()=>{if(id==7)ShowHub(2,-1);else ShowHub(0,id);},false,82).AccessibleName="管理"+hubNames[id];
   hubUpdates.Add(()=>{
    status.Text=HubStatus(id);status.ForeColor=HubInk(status.Text);
    if(id==0)detail.Text=state.settings.handEnabled?(state.handStatus??info[id]):info[id];
    if(id==1)detail.Text=state.settings.disableScreenVision?"当前不允许请求看屏":info[id];
    if(id==2){
     var s=state.settings;
     detail.Text="窗口 "+(s.windows?"开":"关")+"  ·  图标 "+(s.icons?"开":"关")+"  ·  指认 "+(s.guideExternal?"开":"关");
    }
    if(id==3){
     var music=state.settings.desktopOperations??new DesktopOperationSettings();
     detail.Text="播放感知 "+(state.settings.senseMusic?"开":"关")+"  ·  切歌 "+(music.media?"开":"关")+"  ·  恢复 "+(music.playback?"开":"关");
    }
    if(id==5){
     var op=state.settings.desktopOperations;
     detail.Text="监听目录 "+(state.capabilityFolder!=null&&!string.IsNullOrEmpty(state.capabilityFolder.path)?"已授权":"未授权")+"  ·  整理 "+(op!=null&&op.folder?"已开启":"未开启");
    }
    if(id==6){
     var op=state.settings.desktopOperations;
     detail.Text=op==null||op.apps==null||op.apps.Count==0?info[id]:"允许打开 "+op.apps.Count(a=>a.enabled)+" / "+op.apps.Count+" 个应用";
    }
    if(id==7)detail.Text=voiceScope;
    if(feedbackTip.GetToolTip(detail)!=detail.Text)feedbackTip.SetToolTip(detail,detail.Text);
   });
  }
  var records=Card("待确认与记录",106);
  var pending=Place(records,TextLabel("",9,false,Muted),20,55,records.Width-170,34);
  pending.Anchor=AnchorStyles.Left|AnchorStyles.Top|AnchorStyles.Right;
  var review=AtRight(records,"去聊天",130,42,()=>{chatTab=0;OpenPage("聊天");},true,106);
  hubUpdates.Add(()=>{
   review.Visible=state.operation!=null&&!string.IsNullOrEmpty(state.operation.id);
   pending.Text=review.Visible?"待确认 · "+state.operation.label:"当前没有待确认的操作。下方显示本机能力执行记录。";
  });
  CapabilityPage(null);
  PerceptionCard();
 }
 void HandLessons(){
  var tips=Card("手势练习",258);
  string[] names={"隔空抓取","摸头与戳脸","弹走桌伴","镜像模仿"};
  string[] lines={"两指张开，光点对准角色稍停。捏合移动，分开放下。","先开启「隔空摸头与戳脸」，再用食指横扫头顶或轻点脸颊。","拇指扣中指，食指移开，收起另两指，等金圈亮起再弹开。","点「镜像模仿」，正对镜头稍停，再试侧倾、合掌和举手。"};
  for(int i=0;i<4;i++){
   int y=44+i*51;
   Place(tips,TextLabel(names[i],10,true),78,y+12,109,27);
   var hint=Place(tips,TextLabel(lines[i],9,false,Muted),188,y+7,tips.Width-211,39);
   hint.Anchor=AnchorStyles.Top|AnchorStyles.Left|AnchorStyles.Right;
  }
  tips.Paint+=(s,e)=>{
   var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;
   for(int i=0;i<4;i++){
    var saved=g.Save();g.TranslateTransform(20,46+51*i);
    using(var bg=new SolidBrush(i%2==0?MintPaper:Tint))
    using(var stroke=new Pen(Ink,1.7f){StartCap=LineCap.Round,EndCap=LineCap.Round,LineJoin=LineJoin.Round})
    using(var accent=new Pen(Coral,2.6f){StartCap=LineCap.Round,EndCap=LineCap.Round}){
     g.FillEllipse(bg,0,0,44,44);
     if(i==0){
      g.DrawBezier(stroke,12,34,9,20,6,15,13,18);
      g.DrawLines(stroke,new[]{new Point(13,18),new Point(18,23),new Point(23,10),new Point(27,11),new Point(25,21),new Point(33,24),new Point(31,34)});
      g.DrawLine(accent,10,10,15,13);g.DrawLine(accent,15,7,17,11);
     }else if(i==1){
      g.DrawEllipse(stroke,9,10,26,24);g.DrawLine(stroke,17,20,17,22);g.DrawLine(stroke,26,20,26,22);
      g.DrawArc(stroke,18,22,7,6,20,140);g.DrawEllipse(accent,29,23,6,6);g.DrawLine(accent,33,26,41,26);
     }else if(i==2){
      g.DrawBezier(stroke,11,34,5,17,15,13,22,22);
      g.DrawLines(stroke,new[]{new Point(22,22),new Point(29,11),new Point(32,13),new Point(28,22),new Point(32,26),new Point(29,34)});
      g.DrawLine(accent,18,7,19,13);g.DrawLine(accent,9,12,14,15);g.DrawLine(accent,25,5,24,9);
     }else{
      g.DrawEllipse(stroke,17,10,11,11);g.DrawArc(stroke,13,24,19,17,180,180);
      g.DrawLine(accent,14,26,7,14);g.DrawLine(accent,31,26,37,14);
     }
    }
    g.Restore(saved);
   }
  };
 }
}

