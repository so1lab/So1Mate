using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Mori;

internal sealed partial class ManagerForm : Form {
 const string RolePage="角色与表情",AbilitiesPage="能力与扩展",MemoryPage="性格与记忆";
 static readonly string[] Pages={"概览","聊天",RolePage,"动作与行为","显示与性能",MemoryPage,AbilitiesPage,"AI 与连接","档案与数据",AboutPageTitle};
 static readonly string[] PageNotes={"查看桌宠状态、待办和最近活动","查看对话记录和待处理的建议","管理角色的外观、表情和档案",
  "试播动作，设定肥鱼在什么情况下主动行动","调整目标帧率、抗锯齿与全局光照","设置角色性格，查看相处约定和记忆","选择互动方式，管理设备、权限和扩展","设置大模型服务、地址与密钥","管理本机备份、历史档案和换机迁移","查看版本与正式更新"};
 readonly string pipe;
 readonly int owner;
 readonly System.Windows.Forms.Timer timer=new System.Windows.Forms.Timer {Interval=550};
 readonly System.Windows.Forms.Timer focusTimer=new System.Windows.Forms.Timer {Interval=100};
 readonly SemaphoreSlim transport=new SemaphoreSlim(1,1);
 readonly Panel rail=new Panel(), body=new Panel();
 readonly Label heading=new Label(), note=new Label(), feedback=new Label();
 readonly ToolTip feedbackTip=new ToolTip();
 readonly FlowLayoutPanel stack=new PaperStack();
 readonly List<PaperButton> nav=new List<PaperButton>();
 ControlSnapshot state;
 Label activity,reason,overviewSkills,taskState,ai,modelState,profileName,recentAction,overviewModel;
 Button focusButton,reportButton,cancelTaskButton,overviewConnection,mailTaskButton;
 ComboBox iconChoice;
 string iconListStamp;
 int memoryTab;
 bool deferFolderReport=true;
 Label filesLive,iconScanLive,folderWatchLive,mediaLive,audioLive;
 Button folderWatchButton;
 Label perceptionDisplay,perceptionWindow,perceptionPerson,perceptionEnvironment,perceptionUpdated;
 ListBox eventList;
 string page="概览",renderedPage,actionId,memoryId,historyId,fingerprint,reactionId,newReactionName;

 public ManagerForm(string pipe,int owner,string verificationPath=null) {
  this.pipe=pipe;this.owner=owner;
  Text="守一桌伴 · 管理";Icon=AppArtwork.Window;ClientSize=new Size(1016,680);
  StartPosition=FormStartPosition.Manual;AutoScaleMode=AutoScaleMode.Dpi;
  var work=Screen.PrimaryScreen.WorkingArea;
  // Keep the caption and scroll bar reachable on small high-DPI work areas.
  int maxWidth=Math.Max(1,work.Width-16),maxHeight=Math.Max(1,work.Height-16);
  MinimumSize=new Size(Math.Min(906,maxWidth),Math.Min(616,maxHeight));
  Size=new Size(Math.Min(Width,maxWidth),Math.Min(Height,maxHeight));
  Location=new Point(work.Left+Math.Max(8,(work.Width-Width)/6),work.Top+Math.Max(8,(work.Height-Height)/2));
  if(verificationPath!=null&&Environment.GetEnvironmentVariable("MORI_FIELDS_QA")=="offscreen"){
   Location=new Point(-16000,-16000);ShowInTaskbar=false;Opacity=0;
  }
  BackColor=Page;ForeColor=Ink;Font=Face(10);DoubleBuffered=true;
  BuildShell();
  Activated+=(_,__)=>{UpdateWindowLayer();CheckVoiceChanges();};
  Resize+=(_,__)=>{if(WindowState==FormWindowState.Minimized)UpdateWindowLayer();};
  focusTimer.Tick+=(_,__)=>UpdateWindowLayer();
  focusTimer.Start();
  bool firstLaunch=Environment.GetEnvironmentVariable("SO1MATE_MEET")=="1";
  if(firstLaunch){Opacity=0;ShowInTaskbar=false;}
  Shown+=async (_,__)=>{
   PlaceMeeting(this);
   if(!firstLaunch&&Environment.GetEnvironmentVariable("SO1PET_TEST_DESKTOP")!=null){await Task.Delay(260);if(IsDisposed)return;PlaceMeeting(this);}
   await Exchange(null,true);
   if(!IsDisposed){
    timer.Start();
    if(firstLaunch){
     if(state!=null&&state.settings.firstMeet!=null&&!state.settings.firstMeet.complete)OpenMeeting(true);
     else {Opacity=1;ShowInTaskbar=true;}
    }
    if(verificationPath!=null)await VerifyWindow(verificationPath);
   }
  };
  timer.Tick+=async (_,__)=>{
   try {using(var p=Process.GetProcessById(owner))if(p.HasExited){Close();return;}}
   catch(ArgumentException){Close();return;}
   SampleHardware();
   await Exchange(null,false);
  };
  FormClosed+=(_,__)=>{CloseVoiceView();if(voiceTransfer!=null)voiceTransfer.Cancel();timer.Dispose();focusTimer.Dispose();feedbackTip.Dispose();};
 }

 static void FitDialogToScreen(Form dialog,Panel content){
  // Preserve the designed content area, even when the taskbar reduces usable height.
  var intended=dialog.ClientSize;
  dialog.Load+=(_,__)=>{
   var work=Screen.FromControl(dialog).WorkingArea;
   if(dialog.Height<=work.Height-12)return;
   content.AutoScroll=true;content.AutoScrollMinSize=intended;
   dialog.SetBounds(Math.Max(work.Left,dialog.Left-SystemInformation.VerticalScrollBarWidth/2),
    work.Top+6,dialog.Width+SystemInformation.VerticalScrollBarWidth,Math.Max(1,work.Height-12));
  };
 }

 static Font Face(float size,bool bold=false){return new Font("Microsoft YaHei UI",size,bold?FontStyle.Bold:FontStyle.Regular,GraphicsUnit.Point);}

 void BuildShell() {
  rail.BackColor=RailPaper;rail.Dock=DockStyle.Left;rail.Size=new Size(202,ClientSize.Height);
  rail.Paint+=(s,e)=>{using(var line=new Pen(Ink))e.Graphics.DrawLine(line,rail.Width-1,0,rail.Width-1,rail.Height);};
  var mark=Place(rail,new PictureBox{Image=AppArtwork.Mark,SizeMode=PictureBoxSizeMode.Zoom,AccessibleName="守一桌伴"},16,18,54,54);
  var brand=Place(rail,TextLabel("守一桌伴",15,true),75,24,108,28);
  var subtitle=Place(rail,TextLabel("桌宠管理",8.5f,false,Muted),76,54,104,21);
  int y=88;
  for(int i=0;i<Pages.Length;i++) {
   string target=Pages[i];
   string group=target=="概览"?"日常":target==RolePage?"角色与表现":target==AbilitiesPage?"连接与权限":null;
   if(group!=null){
    if(i>0)y+=6;
    Place(rail,TextLabel(group,8.5f,true,Muted),23,y,150,18);y+=20;
   }
   var b=ButtonFor(target,()=>OpenPage(target));
   MarkGuide(b,new[]{"home","talk","avatar","motion","display","memory","access","ai","profiles","about"}[i]);
   b.Navigation=true;b.Glyph=PageGlyphs[i];b.Font=Face(10,true);
   feedbackTip.SetToolTip(b,PageNotes[i]);
   nav.Add(Place(rail,b,14,y,173,32));y+=34;
  }
  var profileCard=Place(rail,new PaperCard(MintPaper,2),17,rail.Height-77,168,59);
  profileCard.Anchor=AnchorStyles.Left|AnchorStyles.Bottom;
  var navRows=rail.Controls.Cast<Control>().Where(c=>c!=profileCard&&c.Top>=88).ToDictionary(c=>c,c=>c.Top);
  int normalHeight=nav.Last().Bottom+8;
  Action fitRail=()=>{
   bool compact=rail.Height<normalHeight;
   rail.SuspendLayout();
   rail.AutoScrollPosition=Point.Empty;
   mark.Visible=brand.Visible=subtitle.Visible=!compact;
   profileCard.Visible=rail.Height>=normalHeight+78;
   foreach(var row in navRows){
    row.Key.Top=row.Value-(compact?76:0);
    if(row.Key is Button)row.Key.Width=compact?164:173;
   }
   rail.AutoScroll=rail.Height<normalHeight-76;
   rail.ResumeLayout(true);
  };
  rail.SizeChanged+=(_,__)=>fitRail();fitRail();
  Place(profileCard,TextLabel("当前桌宠",8,false,Muted),12,8,139,17);
  profileName=Place(profileCard,TextLabel("连接中…",10,true),12,26,139,21);
  body.Dock=DockStyle.Fill;body.BackColor=Page;
  var header=new Panel{Size=new Size(ClientSize.Width-rail.Width,88),Dock=DockStyle.Top,BackColor=RailPaper};
  header.Paint+=(s,e)=>{
   using(var line=new Pen(Line))e.Graphics.DrawLine(line,0,header.Height-1,header.Width,header.Height-1);
   using(var accent=new SolidBrush(Coral))e.Graphics.FillRectangle(accent,28,header.Height-4,37,4);
  };
  heading.Font=Face(22,true);heading.ForeColor=Ink;Place(header,heading,26,8,300,43);
  note.Font=Face(9);note.ForeColor=Muted;note.AutoEllipsis=true;
  Place(header,note,29,54,header.Width-60,22);note.Anchor=AnchorStyles.Top|AnchorStyles.Left|AnchorStyles.Right;
  header.SizeChanged+=(_,__)=>heading.Width=Math.Min(300,Math.Max(1,header.Width-376));
  heading.Width=Math.Min(300,Math.Max(1,header.Width-376));
  feedback.Font=Face(9);feedback.ForeColor=LinkInk;feedback.AutoEllipsis=true;
  feedback.TextAlign=ContentAlignment.MiddleRight;
  Place(header,feedback,header.Width-342,16,309,27);feedback.Anchor=AnchorStyles.Top|AnchorStyles.Right;
  stack.BackColor=Page;stack.Dock=DockStyle.Fill;stack.AutoScroll=true;stack.FlowDirection=FlowDirection.TopDown;stack.WrapContents=false;stack.Padding=new Padding(27,0,22,0);
  stack.SizeChanged+=(_,__)=>{
   SizeCards();if(composerLayout!=null)composerLayout();
   if(stack.IsHandleCreated)stack.BeginInvoke(new Action(RefreshCardScroll));
  };
  BuildHubBar();body.Controls.Add(stack);body.Controls.Add(hubBar);body.Controls.Add(header);Controls.Add(body);Controls.Add(rail);
  Action fitHeader=()=>{
   bool compact=CompactHeader;
   header.Height=compact?51:88;heading.Top=compact?2:8;
   feedback.Top=compact?10:16;note.Visible=!compact;
  };
  ClientSizeChanged+=(_,__)=>fitHeader();fitHeader();
  Render();
 }

 void OpenPage(string target) {
  if(page==target&&renderedPage==target){
   if(page==AbilitiesPage)ShowHub(0,-1);
   return;
  }
  if(target==AbilitiesPage)hubDetail=-1;
  page=target;Render();
 }

 const int PageBottomSpace=18;
 bool CompactHeader {get{return ClientSize.Height<650;}}
 int PageTopSpace {get{return CompactHeader?6:17;}}

 void SizeCards() {
  stack.SuspendLayout();
  try{
   int width=CardWidth();
   // FlowLayoutPanel can omit top padding from its native scroll range.
   // Include both page edges in the measured flow, including the tab row.
   for(int i=0;i<stack.Controls.Count;i++){
    var card=stack.Controls[i];
    if(page==AbilitiesPage&&capabilityTab==0&&hubDetail<0&&i>0)
     card.Height=Math.Max(80,Math.Min(110,(stack.Height-PageTopSpace-91-12-27-PageBottomSpace-2)/4));
    card.Width=width;
    var margin=card.Margin;
    margin.Top=i==0?PageTopSpace:0;
    if(i==stack.Controls.Count-1)margin.Bottom=PageBottomSpace;
    card.Margin=margin;
   }
  }finally{stack.ResumeLayout(true);}
 }
 int CardWidth(){return Math.Max(615,stack.Width-stack.Padding.Horizontal-SystemInformation.VerticalScrollBarWidth-8);}

 void RefreshCardScroll(){
  if(stack.IsDisposed||!stack.AutoScroll||!stack.HorizontalScroll.Visible)return;
  // A resize can keep the previous flow width until the scroll layout is reset.
  int offset=-stack.AutoScrollPosition.Y;
  stack.AutoScroll=false;
  stack.AutoScroll=true;
  stack.PerformLayout();
  stack.AutoScrollPosition=new Point(0,offset);
 }

 static Label TextLabel(string text,float size=10,bool bold=false,Color? color=null) {
  return new Label{Text=text,Font=Face(size,bold),ForeColor=color??Ink,AutoEllipsis=true,UseMnemonic=false};
 }
 static PaperButton ButtonFor(string name,Action action,bool primary=false) {
  var b=new PaperButton {Text=name,Font=Face(9,primary),Primary=primary,Cursor=Cursors.Hand,UseMnemonic=false};
  b.Click+=(_,__)=>action();return b;
 }

 void Render() {
  int scroll=renderedPage==page?-stack.AutoScrollPosition.Y:0;
  if(renderedPage!=null&&renderedPage!=page)SetFeedback("");
  renderedPage=page;
  ResetHub();
  stack.SuspendLayout();
  while(stack.Controls.Count>0)stack.Controls[0].Dispose();
  activity=reason=overviewSkills=taskState=ai=modelState=recentAction=overviewModel=overviewGrants=null;
  focusButton=reportButton=cancelTaskButton=overviewConnection=mailTaskButton=null;eventList=null;iconChoice=null;iconListStamp=null;filesLive=null;motionLive=null;
  iconScanLive=folderWatchLive=mediaLive=audioLive=null;folderWatchButton=null;
  perceptionDisplay=perceptionWindow=perceptionPerson=perceptionEnvironment=perceptionUpdated=null;
  CloseVoiceView();
  ClearChatControls();
  ClearExtensionControls();
  ClearDisplayControls();
  expressionLive=null;
  personaTrialLabel=null;personaTrialButton=null;
  heading.Text=page;
  for(int i=0;i<Pages.Length;i++)nav[i].Selected=Pages[i]==page;
  note.Text=PageNotes[Array.IndexOf(Pages,page)];
  if(state==null) {SetFeedback("正在连接桌面上的大肥鱼…");stack.ResumeLayout();return;}
  switch(page) {
   case "概览": Overview();break;
   case "聊天": ChatPage();break;
   case RolePage: RoleWorkspace();break;
   case "动作与行为": Actions();break;
   case "显示与性能": DisplayPage();break;
   case MemoryPage: Memory();break;
   case AbilitiesPage: Capabilities();break;
   case "AI 与连接": AIPage();break;
   case "档案与数据": VaultPage();break;
   case AboutPageTitle: AboutPage();break;
  }
  SizeCards();stack.ResumeLayout();stack.AutoScrollPosition=new Point(0,scroll);UpdateLive();
 }

 void PageTabs(string[] names,int current,Action<int> select){
  var card=new Panel{BackColor=Page,Height=41,Margin=new Padding(0,0,0,9)};
  card.Paint+=(s,e)=>{using(var pen=new Pen(Line))e.Graphics.DrawLine(pen,0,card.Height-1,card.Width-1,card.Height-1);};
  stack.Controls.Add(card);card.Width=CardWidth();
  int x=1;
  for(int i=0;i<names.Length;i++){
   int index=i;
   var button=ButtonFor(names[i],()=>{
    if(index==current)return;
    stack.AutoScrollPosition=Point.Empty;select(index);
   });
   if(page==RolePage&&names[i]=="表情")MarkGuide(button,"faces");
   button.SectionTab=true;button.Selected=index==current;
   int width=Math.Max(76,TextRenderer.MeasureText(names[i],button.Font).Width+35);
   Place(card,button,x,2,width,38);x+=width+4;
  }
 }

 Panel Card(string title,int height,bool featured=false) {
  var card=new PaperCard(featured?MintPaper:Paper,featured?3:1){Height=height,Margin=new Padding(0,0,0,12)};
  stack.Controls.Add(card);card.Width=CardWidth();
  if(!string.IsNullOrWhiteSpace(title)){
   var heading=TextLabel(title,13,true);
   // Labels paint an opaque background. Reserve only the actual heading, not the whole row.
   int width=Math.Min(410,TextRenderer.MeasureText(title,heading.Font).Width+4);
   Place(card,heading,20,12,width,27);
  }
  return card;
 }
 static T Place<T>(Control parent,T control,int x,int y,int w,int h) where T:Control {
  if(control is PaperButton||control is Label||control is CheckBox)control.BackColor=parent.BackColor;
  if(IsField(control)){
   SetFieldBounds(control,x,y,w,h);parent.Controls.Add(control);StyleField(control);
  }else{control.SetBounds(x,y,w,h);parent.Controls.Add(control);}
  return control;
 }
 Label Description(Panel card,string value,int y=45,int height=26,Color? color=null) {
  var label=Place(card,TextLabel(value,9,false,color??Muted),20,y,card.Width-40,height);
  label.Anchor=AnchorStyles.Top|AnchorStyles.Left|AnchorStyles.Right;return label;
 }
 Label Strong(Panel card,string value,int y,Color? color=null) {
  var label=Place(card,TextLabel(value,11,true,color),20,y,card.Width-40,27);
  label.Anchor=AnchorStyles.Top|AnchorStyles.Left|AnchorStyles.Right;return label;
 }
 Button At(Panel card,string name,int x,int y,Action action,bool main=false,int width=112) {
  return Place(card,ButtonFor(name,action,main),x,y,width,33);
 }
 Button AtRight(Panel card,string name,int inset,int y,Action action,bool main=false,int width=112){
  var button=At(card,name,card.Width-inset,y,action,main,width);
  button.Anchor=AnchorStyles.Top|AnchorStyles.Right;return button;
 }
 ListBox LibraryList(Panel card,string name,int x,int y,int width,int height,int rowHeight=30){
  var list=Place(card,new ListBox{Font=Face(10),IntegralHeight=false,BorderStyle=BorderStyle.FixedSingle,
   BackColor=Paper,ForeColor=Ink,AccessibleName=name},x,y,width,height);
  AddThemeList(list,rowHeight);return list;
 }
 static bool Matches(string text,string query){return (text??"").IndexOf(query,StringComparison.CurrentCultureIgnoreCase)>=0;}
 Label FieldLabel(Panel card,string label,int x,int y,int width=150) {
  var caption=TextLabel(label,9,false,Muted);
  return Place(card,caption,x,y,Math.Min(width,TextRenderer.MeasureText(label,caption.Font).Width+4),18);
 }
 TextBox Input(Panel card,string label,string value,int x,int y,int width,bool password=false) {
  FieldLabel(card,label,x,y,width);
  return Place(card,new TextBox{Text=value??"",Font=Face(10),BackColor=Paper,ForeColor=Ink,BorderStyle=BorderStyle.FixedSingle,AccessibleName=label,
   UseSystemPasswordChar=password,MaxLength=password?250:300},x,y+22,width,27);
 }
 CheckBox Toggle(Panel card,string title,bool value,int x,int y,int width=240) {
  return Place(card,new PaperToggle{Text=title,Checked=value,Font=Face(9),ForeColor=Ink,UseMnemonic=false},x,y,width,28);
 }
 ComboBox Choice(Panel card,string label,int x,int y,int width,IEnumerable<string> choices,string selected,bool rightAligned=false) {
  var caption=FieldLabel(card,label,x,y,width);
  var control=new PaperChoice{AccessibleName=label,DropDownStyle=ComboBoxStyle.DropDownList,Font=Face(9),IntegralHeight=false,DropDownHeight=210};
  AddThemeChoices(control);
  Place(card,control,x,y+22,width,32);
  if(rightAligned)caption.Anchor=control.Anchor=AnchorStyles.Top|AnchorStyles.Right;
  foreach(string value in choices)control.Items.Add(value);
  if(control.Items.Count>0)control.SelectedIndex=Math.Max(0,control.Items.IndexOf(selected??""));return control;
 }
 NumericUpDown Number(Panel card,string label,decimal value,decimal min,decimal max,int x,int y,int width,int decimals=0) {
  FieldLabel(card,label,x,y,width);
  return Place(card,new PaperNumber{AccessibleName=label,Minimum=min,Maximum=max,Value=Math.Min(max,Math.Max(min,value)),DecimalPlaces=decimals,Increment=decimals==0?1m:.05m,
   Font=Face(10),BackColor=Paper,ForeColor=Ink,BorderStyle=BorderStyle.FixedSingle},x,y+22,width,30);
 }

 void Overview() {
  var avatar=state.avatars.Find(item=>item.id==state.settings.avatarId);
  var now=Card(avatar==null?state.settings.name:avatar.name,197,true);
  bool hasPreview=state.settings.avatarId=="builtin"&&CompanionPreview.Value!=null;
  int textWidth=now.Width-(hasPreview?180:42);
  activity=Place(now,TextLabel("",24,true),20,49,textWidth,45);
  reason=Place(now,TextLabel("",9,false,Muted),20,98,textWidth,24);
  overviewSkills=Place(now,TextLabel("",9,true),20,126,textWidth,23);
  activity.Anchor=reason.Anchor=overviewSkills.Anchor=AnchorStyles.Top|AnchorStyles.Left|AnchorStyles.Right;
  if(hasPreview) {
   var portrait=Place(now,new PaperCard(Mint,2),now.Width-143,17,119,161);
   portrait.Anchor=AnchorStyles.Top|AnchorStyles.Right;
   portrait.Paint+=(s,e)=>PaintCompanion(e.Graphics,portrait.ClientRectangle);
  }
  MarkGuide(At(now,"去桌面对话",20,151,OpenChatBesidePet,true,112),"quickTalk");
  MarkGuide(At(now,"打开动作库",142,151,()=>{actionTab=0;OpenPage("动作与行为");},false,107),"quickMotion");
  MarkGuide(At(now,RolePage,259,151,()=>OpenPage(RolePage),false,109),"quickAvatar");
  MeetOverview();
  var task=Card("待办与专注",123);
  taskState=Description(task,"",47,27);
  focusButton=At(task,"进入专注",20,75,()=>Send("focus",flag:!state.settings.focus),true);
  MarkGuide(focusButton,"focus");
  reportButton=At(task,"现在汇报",142,75,()=>Send("report"));
  cancelTaskButton=At(task,"取消待办",264,75,()=>Send("cancel"));
  mailTaskButton=At(task,"查看邮箱查询",task.Width-144,75,async ()=>{
   var pending=state.desktopTask;if(pending==null)return;
   WindowState=FormWindowState.Minimized;
   var result=await Exchange(new ControlRequest{action="desktop_task_open",id=pending.id},false);
   if(!IsDisposed&&(result==null||!result.ok))WindowState=FormWindowState.Normal;
  },false,120);
  mailTaskButton.Anchor=AnchorStyles.Right|AnchorStyles.Top;
  var connection=Card("连接与授权",130);
  overviewModel=Place(connection,TextLabel("",9,false,Muted),20,47,connection.Width-179,28);
  overviewModel.Anchor=AnchorStyles.Top|AnchorStyles.Left|AnchorStyles.Right;
  overviewConnection=At(connection,"打开连接设置",connection.Width-143,38,()=>OpenPage("AI 与连接"),false,121);
  MarkGuide(overviewConnection,"quickAI");
  overviewConnection.Anchor=AnchorStyles.Top|AnchorStyles.Right;
  var accounts=At(connection,"账号连接",connection.Width-248,80,()=>OpenExtensionTab(0),false,96);
  accounts.Anchor=AnchorStyles.Top|AnchorStyles.Right;
  var grants=At(connection,"管理授权",connection.Width-143,80,()=>OpenComputerAbilities(),false,121);
  grants.Anchor=AnchorStyles.Top|AnchorStyles.Right;
  overviewGrants=Place(connection,TextLabel("",9,false,Muted),20,83,connection.Width-285,26);
  overviewGrants.Anchor=AnchorStyles.Top|AnchorStyles.Left|AnchorStyles.Right;
  var recent=Card("最近活动",155);
  recentAction=Strong(recent,"",44);
  eventList=Place(recent,new ListBox{IntegralHeight=false,BorderStyle=BorderStyle.None,Font=Face(9),BackColor=Paper,ForeColor=Muted},20,76,recent.Width-42,66);
  AddThemeList(eventList,25);
  eventList.Anchor=AnchorStyles.Top|AnchorStyles.Left|AnchorStyles.Right;
 }

 Label overviewGrants;

 void OpenChatBesidePet(){OpenChatBesidePet(null);}
 async void OpenChatBesidePet(string draft){
  AllowSetForegroundWindow(owner);
  WindowState=FormWindowState.Minimized;
  var reply=await Exchange(new ControlRequest{action="desktop_open_chat",text=draft},false);
  if(!IsDisposed&&(reply==null||!reply.ok)){WindowState=FormWindowState.Normal;Activate();}
 }

 void OpenExtensionTab(int index){
  extensionTab=index;capabilityTab=1;OpenAbilities();
 }
 void OpenComputerAbilities(){
  hubDetail=-1;capabilityTab=0;OpenAbilities();
 }
 void OpenAbilities(){
  stack.AutoScrollPosition=Point.Empty;
  if(page==AbilitiesPage)Render();else OpenPage(AbilitiesPage);
 }

 void Actions() {
  PageTabs(new[]{"动作库","自主行为","角色能力目录"},actionTab,index=>{actionTab=index;Render();});
  if(actionTab==0)ActionLibrary();
  else if(actionTab==2)RoleMotionDirectory();
  else {
   var activityCard=Card("自主活动",107);
   var allow=Toggle(activityCard,"允许原地自主活动",state.settings.autonomous,20,53,225);
   allow.CheckedChanged+=(_,__)=>Send("desktop_autonomy",flag:allow.Checked);
   ReactionEditor();
  }
 }

 void ReactionEditor(){
  var rules=state.settings.reactions??new List<ReactionProfile>();
  if(newReactionName!=null){var created=rules.LastOrDefault(r=>r.name==newReactionName);if(created!=null)reactionId=created.id;newReactionName=null;}
  var saved=rules.Find(r=>r.id==reactionId);
  var rule=saved??new ReactionProfile{name="",line=""};
  var behavior=Card("自主行为",344);
  var ruleSelect=Choice(behavior,"行为",20,44,300,new[]{"新增一条行为"}.Concat(rules.Select(r=>r.name+" · "+r.trigger)),null);
  ruleSelect.SelectedIndex=rules.FindIndex(r=>r.id==reactionId)+1;
  ruleSelect.SelectionChangeCommitted+=(s,e)=>{reactionId=ruleSelect.SelectedIndex<=0?null:rules[ruleSelect.SelectedIndex-1].id;Render();};
  At(behavior,"预览行为",332,62,()=>Send("reaction_preview",id:reactionId)).Enabled=saved!=null;
  At(behavior,"删除",454,62,()=>{if(MessageBox.Show(this,"删除这条行为？",Text,MessageBoxButtons.OKCancel)==DialogResult.OK){string id=reactionId;reactionId=null;Send("reaction_delete",id:id);}},false,76).Enabled=saved!=null;
  var ruleName=Input(behavior,"行为名称",rule.name,20,107,147);
  var trigger=Choice(behavior,"什么时候触发",179,107,109,new[]{"靠近","空闲","任务完成","结束专注"},rule.trigger);
  var faces=CurrentExpressions.ToList();
  var activeFace=faces.Find(e=>e.id==rule.expression||e.label==rule.expression||e.name==rule.expression);
  if(activeFace==null&&!string.IsNullOrEmpty(rule.expression)&&rule.expression!="自然") {
   activeFace=new ExpressionProfile{id=rule.expression,label="当前模型无此表情"};
   faces.Add(activeFace);
  }
  faces.Insert(0,new ExpressionProfile{id="",label="跟随默认"});
  var expression=Choice(behavior,"表情",300,107,107,faces.Select(e=>e.label),null);
  expression.SelectedIndex=activeFace==null?0:faces.IndexOf(activeFace);
  var seconds=Number(behavior,"冷却（秒）",(decimal)rule.cooldown,6,300,419,107,87);
  var freeClips=state.actions.Where(a=>a.localMotion).ToList();
  var clip=Choice(behavior,"动作",20,171,164,new[]{"使用本地探头"}.Concat(freeClips.Select(a=>a.label)),null);
  clip.SelectedIndex=freeClips.FindIndex(a=>a.id==rule.motionId)+1;
  var line=Input(behavior,"台词（可空）",rule.line,196,171,305);
  var enabled=Toggle(behavior,"自动触发",rule.enabled,20,234);
  At(behavior,"保存行为",20,279,()=>{if(reactionId==null)newReactionName=ruleName.Text.Trim();Send(new ControlRequest{action="reaction",reaction=new ReactionProfile{
   id=reactionId,motionId=clip.SelectedIndex>0?freeClips[clip.SelectedIndex-1].id:"",name=ruleName.Text,trigger=trigger.Text,expression=faces[expression.SelectedIndex].id,
   line=line.Text,cooldown=(float)seconds.Value,enabled=enabled.Checked}});},true);
 }

 void Memory() {
  PageTabs(new[]{"性格设定","记忆与知识","她的生活","成长与手记"},memoryTab,index=>{memoryTab=index;Render();});
  if(memoryTab==0)SelfDescriptionPage();else if(memoryTab==2)LifePage();else if(memoryTab==3)DiaryPage();else {CompanionRecordsCard();KnowledgeMemoryPage();}
 }

 sealed class CompanionRows { public string error,archiveStamp; public MemoryItem[] memories; }
 void CompanionRecordsCard(){
  var card=Card("角色长期记忆",106);
  Description(card,"查看当前角色的约定和偏好，更正记错的内容，核对有出入的说法。",49,42);
  AtRight(card,"查看与整理",144,12,()=>ShowCompanionRecords(state.persona.id,state.persona.name));
 }
 string EditCompanionRecord(Form ownerForm,MemoryItem item){
  using(var editor=new Form{Text="更正记忆",Font=Face(10),BackColor=Paper,ForeColor=Ink,ShowInTaskbar=false,
    StartPosition=FormStartPosition.CenterParent,MinimizeBox=false,MaximizeBox=false,
    FormBorderStyle=FormBorderStyle.FixedDialog,ClientSize=new Size(520,242)}){
   var panel=new Panel{Dock=DockStyle.Fill,BackColor=Paper};editor.Controls.Add(panel);
   Place(panel,TextLabel(item.label,10,true),20,16,480,25);
   Place(panel,TextLabel("仅更正这条记忆的内容，保留原事项和责任人。",9,false,Muted),20,45,480,23);
   var text=Place(panel,new TextBox{Text=item.content,Font=Face(10),BackColor=Paper,ForeColor=Ink,
     Multiline=true,ScrollBars=ScrollBars.Vertical,AccessibleName="更正内容"},20,74,480,100);
   var count=Place(panel,TextLabel("",9,false,Muted),20,195,200,26);
   var cancel=At(panel,"取消",264,190,()=>editor.DialogResult=DialogResult.Cancel);
   var save=At(panel,"保存更正",388,190,()=>editor.DialogResult=DialogResult.OK,true);
   editor.CancelButton=cancel;
   Action validate=()=>{
    var value=text.Text.Trim();
    count.Text=value.Length+" / 120 个字符";
    save.Enabled=value.Length>0&&value.Length<=120&&value!=(item.content??"").Trim();
   };
   text.TextChanged+=(_,__)=>validate();validate();
   editor.Shown+=(_,__)=>{text.Focus();text.SelectAll();};
   return editor.ShowDialog(ownerForm)==DialogResult.OK?text.Text.Trim():null;
  }
 }
 async void ShowCompanionRecords(string role,string name){
  var data=await ExtensionRequest<CompanionRows>(new ControlRequest{action="companion_list",text=role});
  if(IsDisposed||data==null)return;
  if(!string.IsNullOrEmpty(data.error)||data.memories==null||string.IsNullOrEmpty(data.archiveStamp)){SetFeedback(data.error??"暂时无法读取角色档案。",true);return;}
  using(var form=new Form{Text=(name??"当前角色")+" · 长期记忆",BackColor=Paper,ForeColor=Ink,Font=Face(10),
    StartPosition=FormStartPosition.CenterParent,ShowInTaskbar=false,MinimizeBox=false,MaximizeBox=false,
    ClientSize=new Size(630,458),FormBorderStyle=FormBorderStyle.FixedDialog}){
   var panel=new Panel{Dock=DockStyle.Fill,BackColor=Paper};form.Controls.Add(panel);
   var status=Place(panel,TextLabel("",10,true),20,12,590,27);
   var list=LibraryList(panel,"角色长期记忆",20,45,590,178,29);
   var detail=Place(panel,new TextBox{ReadOnly=true,Multiline=true,ScrollBars=ScrollBars.Vertical,
    Font=Face(10),BackColor=Paper,ForeColor=Ink,AccessibleName="条目详情"},20,233,590,87);
   Place(panel,TextLabel("待核对的说法确认后才生效。忘记条目会移除相关修订，原聊天仍保留在聊天页，已忘内容不会从旧聊天自动恢复。",9,false,Muted),20,330,590,56);
   Button forget=null,clear=null,edit=null;
   // Management rows carry a Core-approved operation. Never infer eligibility
   // from a localized label, the displayed text or a previous selection.
   list.SelectedIndexChanged+=(_,__)=>{
    int i=list.SelectedIndex;
    var selected=i<0||i>=data.memories.Length?null:data.memories[i];
    forget.Enabled=selected!=null;
    edit.Visible=selected!=null&&(selected.source=="companion_correct"||selected.source=="companion_confirm");
    edit.Text=selected!=null&&selected.source=="companion_confirm"?"确认采用":"更正内容";
    detail.Text=selected==null?"":selected.label+"\r\n"+selected.content;
   };
   Action<string> draw=notice=>{
    list.Items.Clear();detail.Clear();
    foreach(var item in data.memories)list.Items.Add(item.label+"　"+item.content);
    status.Text=notice+(data.memories.Length==0?"当前角色暂无长期记忆。":"当前角色共 "+data.memories.Length+" 条，最近更新的排在前面。");
    clear.Enabled=data.memories.Length>0;forget.Enabled=edit.Visible=false;
    if(clear.Enabled)list.SelectedIndex=0;
   };
   Action<string> apply=async action=>{
    bool all=action=="companion_clear";
    if(!panel.Enabled||(!all&&list.SelectedIndex<0))return;
    var item=all?null:data.memories[list.SelectedIndex];
    string correction=null,notice;
    if(action=="edit"){
     if(item.source=="companion_confirm"){
      if(MessageBox.Show(form,"确认用这条说法替换原来的记录？\n\n"+item.label+"\n"+item.content,
       "确认采用",MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
      notice="已采用新说法。";
     }else if(item.source=="companion_correct"){
      correction=EditCompanionRecord(form,item);
      if(correction==null)return;
      notice="已保存更正。";
     }else return;
     action=item.source;
    }else{
     if(MessageBox.Show(form,(all?"清空当前角色的全部档案条目？\n单独设置的偏好不受影响。":"忘记这条记忆？\n"+item.content)+
      "\n\n相关修订历史将一并删除，无法撤销。原聊天记录仍保留。","请确认",MessageBoxButtons.YesNo,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
     notice=all?"已清空档案。":"已忘记所选条目。";
    }
    panel.Enabled=false;form.ControlBox=false;
    var updated=await ExtensionRequest<CompanionRows>(new ControlRequest{action=action,
      id=all?null:item.id,text=role,extra=data.archiveStamp,description=correction});
    if(form.IsDisposed)return;
    panel.Enabled=true;form.ControlBox=true;
    if(updated==null||!string.IsNullOrEmpty(updated.error)||updated.memories==null||
       string.IsNullOrEmpty(updated.archiveStamp)||updated.archiveStamp==data.archiveStamp){
     MessageBox.Show(form,updated==null?"请重新查看档案。":updated.error??"请重新查看档案。","档案未刷新");form.Close();return;
    }
    data=updated;draw(notice);
   };
   forget=At(panel,"忘记这条",20,401,()=>apply("companion_forget"));
   clear=At(panel,"清空本角色档案",144,401,()=>apply("companion_clear"),false,146);
   edit=At(panel,"更正内容",374,401,()=>apply("edit"));
   At(panel,"完成",498,401,()=>form.Close(),true);
   draw("");form.ShowDialog(this);
  }
 }

 void MemoryTransferCard(){
  var card=Card("换核心时带上记忆",144);
  Description(card,"更换前导出偏好、共同经历和关系。更换后可选择导入，或继续使用当前档案。",41,36);
  At(card,"导出记忆",20,90,async ()=>{
   using(var dialog=new SaveFileDialog{Filter="本地记忆档案 (*.morimemory)|*.morimemory",FileName="桌宠记忆.morimemory",OverwritePrompt=true}){
    if(dialog.ShowDialog(this)==DialogResult.OK)await Perform(new ControlRequest{action="memory_export",text=dialog.FileName});
   }
  });
  At(card,"预览并导入",147,90,async ()=>{
   using(var dialog=new OpenFileDialog{Filter="本地记忆档案 (*.morimemory)|*.morimemory",CheckFileExists=true}){
    if(dialog.ShowDialog(this)!=DialogResult.OK)return;
    var preview=await Exchange(new ControlRequest{action="memory_import_preview",text=dialog.FileName},false);
    if(preview==null||!preview.ok)return;
    var choice=MessageBox.Show(this,preview.notice+Environment.NewLine+Environment.NewLine+"将这些记录交给当前核心？","迁移记忆",MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2);
    await Perform(new ControlRequest{action=choice==DialogResult.Yes?"memory_import_commit":"memory_import_cancel",id=preview.importTicket});
   }
  },true);
 }
 void PersonalityEditor(){
  var settings=state.settings;
  var persona=state.persona;
  var profile=Card("细调",311);
  var tone=Choice(profile,"语气",20,47,110,new[]{"俏皮","温和","简洁"},persona.tone);
  var initiative=Number(profile,"主动程度",(decimal)(persona.initiative*100),0,100,151,47,95);
  var expression=Number(profile,"表现幅度 (%)",(decimal)(persona.expressionStrength*100),15,100,267,47,115);
  Description(profile,"设置主动互动的频率与动作表情的幅度。",116);
  var quiet=Toggle(profile,"安静时段",settings.quietHours,20,207,93);
  var from=Input(profile,"开始",settings.quietFrom,119,186,85);
  var to=Input(profile,"结束",settings.quietTo,215,186,85);
  var status=Description(profile,"安静时段适用于所有角色。",261);
  Button save=null;
  save=At(profile,"保存性格",319,207,async ()=>await SaveFrom(save,status,new ControlRequest{action="personality",id=persona.id,second=(float)expression.Value/100,text=state.persona.name,tone=tone.Text,
   value=(float)initiative.Value/100,flag=state.settings.autonomous,enabled=quiet.Checked,extra=from.Text,expression=to.Text}),true);
  PersonalityPreview(expression,tone);
 }

 void PreferenceEditor(){
  var listed=state.memories.Where(item=>(string.IsNullOrEmpty(item.personaId)||item.personaId==state.persona.id)&&MemoryMatches(item.label+" "+item.content)).ToArray();
  var selected=Array.Find(listed,m=>m.id==memoryId);
  if(state.suggestion!=null&&!string.IsNullOrWhiteSpace(state.suggestion.label)){
   var candidate=Card("待确认的记忆",129,true);
   Description(candidate,state.suggestion.label+" · "+state.suggestion.content,41,34);
   At(candidate,"记住这条",20,81,()=>Send("chat_remember"),true);
   At(candidate,"忽略",144,81,()=>Send("chat_forget_suggestion"));
  }
  var mem=Card("关于你",333);
  var memories=Choice(mem,"记下的偏好",20,46,254,new[]{"添加偏好"}.Concat(listed.Select(m=>m.label)),null);
  memories.SelectedIndex=Array.FindIndex(listed,m=>m.id==memoryId)+1;
  memories.SelectionChangeCommitted+=(s,e)=>{memoryId=memories.SelectedIndex>0?listed[memories.SelectedIndex-1].id:null;Render();};
  var title=Input(mem,"记忆标题",selected==null?null:selected.label,20,110,159);
  var text=Input(mem,"记忆内容",selected==null?null:selected.content,191,110,335);
  var source=Description(mem,selected==null?"新偏好会随桌宠档案保存。":"来源："+selected.source+"    更新："+selected.updated,172,22);
  var scoped=Toggle(mem,"仅当前角色使用",selected!=null&&!string.IsNullOrEmpty(selected.personaId),20,241,180);
  var local=Toggle(mem,"仅在本机使用",selected==null||selected.localOnly,218,241,190);
  Button save=null;
  save=At(mem,"保存偏好",20,201,async ()=>{
   if(await SaveFrom(save,source,new ControlRequest{action="memory_save",id=memoryId,text=title.Text,extra=text.Text,flag=scoped.Checked,enabled=local.Checked})&&!save.IsDisposed){
    var saved=state.memories.FirstOrDefault(item=>item.label==title.Text.Trim());
    memoryId=saved==null?memoryId:saved.id;Render();
   }
  },true);
  var delete=At(mem,"忘掉这条",142,201,()=>{if(MessageBox.Show(this,"忘掉这条偏好？",Text,MessageBoxButtons.OKCancel)==DialogResult.OK){Send("memory_delete",id:memoryId);memoryId=null;}});delete.Enabled=selected!=null;
  bool silent=state.memories.Exists(m=>m.label=="自主行为只做表情"&&m.content=="启用");
  var quietReply=Toggle(mem,"自主行为只做表情",silent,20,284,230);
  quietReply.CheckedChanged+=(s,e)=>Send("speech_preference",flag:quietReply.Checked);
 }

 void HistoryEditor(){
  var settings=state.settings;
  var listed=state.history.Where(item=>string.IsNullOrEmpty(item.personaId)||item.personaId==state.persona.id).ToArray();
  var history=Card("共同经历",222);
  var remember=Toggle(history,"保存任务经历",settings.rememberHistory,20,43);
  remember.CheckedChanged+=(s,e)=>Send("history_setting",flag:remember.Checked);
  var items=Choice(history,"最近的任务",20,74,374,new[]{"选择一条经历"}.Concat(listed.Select(m=>m.updated+"  "+m.content)),null);
  items.SelectedIndex=Array.FindIndex(listed,m=>m.id==historyId)+1;
  var content=Description(history,"",136,54);
  var delete=At(history,"删除经历",405,96,()=>{if(historyId!=null&&MessageBox.Show(this,"删除这段经历？",Text,MessageBoxButtons.OKCancel)==DialogResult.OK){Send("history_delete",id:historyId);historyId=null;}});
  EventHandler show=(s,e)=>{
   var item=items.SelectedIndex>0?listed[items.SelectedIndex-1]:null;
   historyId=item==null?null:item.id;
   content.Text=item==null?(state.history.Count==0?"完成一次目录检查后，这里可以查看任务回执。":"选择一段经历查看完整内容。"):item.label+"  ·  "+item.updated+Environment.NewLine+item.content;
   delete.Enabled=item!=null;
  };
  items.SelectedIndexChanged+=show;show(null,EventArgs.Empty);
 }

 int capabilityTab;
 void PerceptionCard(){
   var perception=Card("桌面感知状态",204);
   perceptionDisplay=Description(perception,"等待桌宠采集",45);
   perceptionWindow=Description(perception,"",74);
   perceptionPerson=Description(perception,"",103);
   perceptionEnvironment=Description(perception,"",132);
   perceptionUpdated=Description(perception,"",161);
  }
 void WindowCards(){
  var desktop=Card("Windows 桌面",250);
  var windows=Toggle(desktop,"窗口感知与停靠",state.settings.windows,20,48,245);
  var icons=Toggle(desktop,"桌面图标感知",state.settings.icons,20,116,230);
  windows.CheckedChanged+=(s,e)=>Send("capability",id:"windows",flag:windows.Checked);
  icons.CheckedChanged+=(s,e)=>Send("capability",id:"icons",flag:icons.Checked);
  Description(desktop,"访问范围 · 前台窗口的位置和边界",84,23);
  iconScanLive=Description(desktop,"",152,23);
  var perch=At(desktop,"窗边停靠",279,46,()=>Send("perch"));perch.Enabled=windows.Checked;
  At(desktop,"刷新图标列表",279,114,()=>Send("desktop_icons_list")).Enabled=icons.Checked;
  iconChoice=Choice(desktop,"让肥鱼看向",20,184,246,new[]{"离肥鱼最近的图标"},null);
  iconChoice.Enabled=icons.Checked;
  At(desktop,"看向选中图标",279,202,()=>Send("desktop_icon",text:iconChoice.SelectedIndex>0?iconChoice.Text:null)).Enabled=icons.Checked;

  var pointing=Card("鼠标指向与带路",171);
  var external=Toggle(pointing,"Windows 指认",state.settings.guideExternal,20,44,225);
  external.CheckedChanged+=(_,__)=>Send("capability",id:"guide_external",flag:external.Checked);
  Description(pointing,"把鼠标放在按钮上问「这个做什么？」。需开启上方对应的窗口或图标感知。",79,22);
  Description(pointing,"提问时会把控件短名称和类型发给对话模型。普通桌面文件名仅在本机识别。",107,22);
  Description(pointing,"鼠标停在选文上说「解释选区」，确认后仅发送选文。跳过输入框。",135,22);
  MarkGuide(external,"external");
 }
 void VisionCard(){
  var vision=Card("视觉指认与全屏看图",235);
  var askScreen=Toggle(vision,"允许请求看屏",!state.settings.disableScreenVision,20,45,225);
  askScreen.CheckedChanged+=(_,__)=>Send("capability",id:"screen_vision",flag:askScreen.Checked);
  Description(vision,"指着图片说「看这里，这是什么？」或「在图里找一下红色背包」。",79);
  Description(vision,"局部只发蓝框内一帧。说「看全屏」会发送所有显示器画面，包括通知和任务栏。",107);
  Description(vision,"说「跟踪我指的这个」仅本机追踪，或「跟踪视频里的红球」发送首帧定位。",135);
  Description(vision,"追踪只读蓝框范围，最长 20 秒，按 Esc 提前停止。每次都要单独确认。",162);
  Description(vision,"请先隐藏隐私。遮挡、切镜或目标变化过大时可能跟丢。",189);
 }
 void FocusCard(){
  var attention=Card("专注与陪伴",110);
  var quiet=Toggle(attention,"全屏时保持安静",!state.settings.allowFullscreenActivity,20,42,230);
  quiet.CheckedChanged+=(_,__)=>Send("desktop_fullscreen_quiet",flag:quiet.Checked);
  Description(attention,"全屏时减少主动动作和提醒，手动交互仍可继续。",73);
 }
 void FolderCards(){
  var watch=Card("监听文件夹",212);
  var folder=state.capabilityFolder??new CapabilityFolder();
  Description(watch,"只检查所选目录的顶层，不移动文件。整理文件需在下方另行授权。",43);
  var auto=Toggle(watch,"结束专注后自动检查",folder.afterFocus,20,113,225);
  auto.Enabled=!string.IsNullOrEmpty(folder.path);
  auto.CheckedChanged+=(_,__)=>Send("capability_folder",text:folder.path,flag:auto.Checked);
  folderWatchLive=Description(watch,"",72,40);
  At(watch,"授权目录",20,157,()=>ChooseCapabilityFolder(state.capabilityFolder!=null&&state.capabilityFolder.afterFocus),false,108);
  folderWatchButton=At(watch,"开始监听",137,157,()=>Send("desktop_folder_watch",flag:state.folderWatchStatus!="watching"),true,108);
  At(watch,"撤回授权",371,157,()=>Send("capability_folder"),false,108).Enabled=state.capabilityFolder!=null&&!string.IsNullOrEmpty(state.capabilityFolder.path);
  At(watch,"立即检查",254,157,()=>InvokeCapability("mori.folder.inspect"),false,108).Enabled=auto.Enabled;
  At(watch,"执行记录",488,157,()=>{ShowHub(3,-1);if(capabilityHistory!=null)stack.ScrollControlIntoView(capabilityHistory.Parent); },false,105);
  OrganizationCard();
  var demo=Card("示例练习",91);
  Description(demo,"用示例便签练习整理与撤销。",47).Width=360;
  AtRight(demo,"打开演示",142,29,()=>ShowHub(0,8),false,118);
 }
 void DemoCard(){
  var file=Card("文件操作演示",236);
  var files=Toggle(file,"允许检查和演示整理",state.settings.demoFiles,20,47,262);
  files.CheckedChanged+=(s,e)=>Send("capability",id:"files",flag:files.Checked);
  Description(file,"演示整理仅操作示例便签，执行前在桌面显示移动计划。",79);
  var later=Toggle(file,"结束专注后再汇报",deferFolderReport,20,111,247);
  later.CheckedChanged+=(s,e)=>deferFolderReport=later.Checked;
  At(file,"检查演示目录",20,151,()=>Send("watch",flag:later.Checked),true,116).Enabled=files.Checked;
  At(file,"选目录并检查",146,151,()=>PickFolder(later.Checked),false,116).Enabled=files.Checked;
  At(file,"演示整理",272,151,()=>{WindowState=FormWindowState.Minimized;Send("plan");}).Enabled=files.Checked;
  At(file,"撤销整理",394,151,()=>Send("undo")).Enabled=files.Checked;
  filesLive=Description(file,"",195,32);
 }
 void DesktopSourcesPage(){
  var media=Card("音乐与声音",205);
  var music=Toggle(media,"音乐播放感知",state.settings.senseMusic,20,46,210);
  music.CheckedChanged+=(_,__)=>Send("desktop_media",id:"music",flag:music.Checked);
  mediaLive=Description(media,"",79,31);
  var audio=Toggle(media,"音频设备感知",state.settings.senseAudio,20,120,210);
  audio.CheckedChanged+=(_,__)=>Send("desktop_media",id:"audio",flag:audio.Checked);
  audioLive=Description(media,"",153,32);
  MediaControlCard();
 }
 void UpdateDesktopSourcesUI(){
  UpdateHandsUI();
  var observed=state.desktopObservation;
  if(iconScanLive!=null)iconScanLive.Text=state.settings.icons?
   (state.desktopIcons==null||state.desktopIcons.Count==0?"列表为空，点「刷新图标列表」读取主屏图标。":"主屏图标 · 已读取 "+state.desktopIcons.Count+" 项"): "启用后可读取主屏图标名称与位置";
  if(folderWatchLive!=null){
   var path=state.capabilityFolder==null?null:state.capabilityFolder.path;
   string status=state.folderWatchStatus=="watching"?"正在监听顶层 · "+state.folderWatchChanges+" 条变化":
    state.folderWatchStatus=="interrupted"?"监听已中断，可重新开始":"尚未开始监听";
   if(feedbackTip.GetToolTip(folderWatchLive)!=(path??""))feedbackTip.SetToolTip(folderWatchLive,path??"");
   folderWatchLive.Text=string.IsNullOrEmpty(path)?"先选择要监听的本地文件夹。":status+"\r\n"+path;
   folderWatchButton.Enabled=!string.IsNullOrEmpty(path);
   folderWatchButton.Text=state.folderWatchStatus=="watching"?"停止监听":"开始监听";
  }
  if(mediaLive!=null){
   string play=observed==null?null:observed.playback;
   mediaLive.Text=!state.settings.senseMusic?"音乐感知已关闭":play=="none"?"Windows 当前没有媒体会话":
    play=="playing"||play=="paused"||play=="stopped"?(play=="playing"?"正在播放":play=="paused"?"已暂停":"已停止")+" · "+
    (string.IsNullOrWhiteSpace(observed.track)?"曲名未提供":observed.track):play=="unavailable"?"媒体会话暂不可用":"正在读取播放状态";
  }
  if(audioLive!=null)audioLive.Text=!state.settings.senseAudio?"音频设备感知已关闭":observed==null||observed.audio=="starting"?"正在读取默认输出":
   observed.audio=="available"?"默认输出 · "+observed.audioOutput:observed.audio=="none"?"没有默认输出设备":"音频设备暂不可用";
 }
 void UpdatePerceptionUI(){
  if(perceptionDisplay==null||state.desktopObservation==null)return;
  var observed=state.desktopObservation;
  var primary=(state.desktopMonitors??new DesktopMonitor[0]).FirstOrDefault(screen=>screen.primary);
  perceptionDisplay.Text="屏幕 · "+observed.monitorCount+" 块"+
   (primary==null?"":"　主屏工作区 "+(primary.workRight-primary.workLeft)+" × "+(primary.workBottom-primary.workTop));
  string pointer=observed.pointer=="held"?"被提起":observed.pointer=="near"?"光标在角色附近":"光标远离角色";
  perceptionWindow.Text="窗口 · "+(observed.fullscreen?"覆盖全屏":observed.windowAvailable?"检测到前台窗口":"当前无可识别窗口")+
   "　角色 · "+(observed.seated?"坐在窗沿":pointer);
  string session=observed.session=="locked"?"已锁屏":observed.session=="suspended"?"已休眠":
   observed.session=="unlocked"?"已解锁":observed.session=="resumed"?"已唤醒":"等待系统会话事件";
  perceptionPerson.Text="用户 · "+(observed.idleSeconds<0?"输入状态未知":"距上次输入 "+observed.idleSeconds+" 秒")+
   "　会话 · "+session;
  string power=observed.power=="ac"?"接通电源":observed.power=="battery"?"电池供电":"供电未知";
  string network=observed.network=="available"?"网卡可用":observed.network=="unavailable"?"网络不可用":"网络未知";
  perceptionEnvironment.Text="桌宠专注 · "+(observed.petFocus?"开启":"关闭")+"　"+power+"　"+network;
  DateTimeOffset seen;
  perceptionUpdated.Text=DateTimeOffset.TryParse(observed.observedUtc,out seen)
   ?"最近感知 · "+seen.ToLocalTime().ToString("HH:mm:ss"):"等待时间戳";
 }
 void PickFile(string filter,string command) {
  using(var pick=new OpenFileDialog{Filter=filter,CheckFileExists=true,RestoreDirectory=true})
   if(pick.ShowDialog(this)==DialogResult.OK)Send(command,text:pick.FileName);
 }
 void PickFolder(bool later) {
  using(var pick=new FolderBrowserDialog{Description="选择一个只读检查的文件夹",ShowNewFolderButton=false})
   if(pick.ShowDialog(this)==DialogResult.OK)Send("watch",text:pick.SelectedPath,flag:later);
 }

 void UpdateLive() {
  if(state==null)return;
  UpdateSpeechStatus();MeetLive();
  var profile=state.avatars.Find(a=>a.id==state.settings.avatarId);
  profileName.Text=profile==null?"桌面在线":profile.name;
  if(activity!=null){activity.Text=state.status;reason.Text=state.reason;overviewSkills.Text=state.actions.Count+" 个动作  ·  "+CurrentExpressions.Count()+" 个表情";}
  if(modelState!=null)modelState.Text="桌面 · "+state.modelStatus;
  UpdateChatUI();
  UpdatePersonaTrial();RefreshNeeds();
  UpdateExpressionUI();
  UpdateMotionUI();
  UpdateExtensionUI();
  UpdateDisplayUI();
  if(overviewModel!=null){
   var config=state.settings.connection;
   var status=state.connectionStatus;
   overviewModel.Text=config==null||!config.enabled?"本地对话可用 · 大模型对话已关闭":ModelEndpoint.RequiresKey(config.provider)&&!state.hasKey?
    "等待配置模型密钥":config.model+"  ·  "+MeetingConnection();
   overviewModel.ForeColor=status!=null&&status.phase=="连接失败"?Alert:Muted;
  }
  if(overviewGrants!=null)overviewGrants.Text="已启用 "+InstalledExtensions.Count(item=>item.enabled)+" 个扩展  ·  "+
   (string.IsNullOrEmpty(state.capabilityFolder==null?null:state.capabilityFolder.path)?"尚未授权文件夹":"已授权一个文件夹");
  if(mailTaskButton!=null)mailTaskButton.Visible=state.desktopTask!=null&&!string.IsNullOrEmpty(state.desktopTask.id);
  if(focusButton!=null)focusButton.Text=state.settings.focus?"结束专注":"进入专注";
  if(taskState!=null) {
   var task=state.task;
   string phase=task==null?null:task.phase;
   taskState.Text=string.IsNullOrEmpty(phase)?"目前没有待办。":phase=="checking"?"正在检查文件夹。":phase=="waiting"?"结果已记下，等待汇报。":phase=="expired"?"这次检查已经过期。":task.result;
   reportButton.Enabled=phase=="waiting";
   cancelTaskButton.Enabled=phase=="waiting"||phase=="checking";
   reportButton.Visible=reportButton.Enabled;cancelTaskButton.Visible=cancelTaskButton.Enabled;
   cancelTaskButton.Left=reportButton.Visible?reportButton.Right+10:reportButton.Left;
   var primary=(PaperButton)reportButton;
   primary.Primary=reportButton.Enabled;primary.Invalidate();
  }
  UpdatePerceptionUI();
  UpdateDesktopSourcesUI();UpdateHub();
  if(filesLive!=null){
   var task=state.task;
   filesLive.Text=string.IsNullOrEmpty(task==null?null:task.phase)?"最近检查 · 暂无回执":task.phase=="checking"?"最近检查 · 正在查看目录":
    task.phase=="waiting"?"最近检查 · 结果已就绪，待汇报":"最近检查 · "+(task.result??"检查已结束");
  }
  if(recentAction!=null)recentAction.Text=state.lastResult;
  if(iconChoice!=null) {
   var names=(state.desktopIcons??new List<DesktopIcon>()).Select(i=>i.name).Distinct().OrderBy(x=>x).ToArray();
   string stamp=string.Join("\n",names);
   if(stamp!=iconListStamp) {
    string selected=iconChoice.Text;iconChoice.Items.Clear();iconChoice.Items.Add("离肥鱼最近的图标");iconChoice.Items.AddRange(names);
    iconChoice.SelectedIndex=Math.Max(0,iconChoice.Items.IndexOf(selected));iconListStamp=stamp;
   }
  }
  if(eventList!=null) {
   string next=string.Join("\n",state.events.Take(6));
   if(next!=fingerprint||eventList.Items.Count==0){eventList.Items.Clear();eventList.Items.AddRange(state.events.Take(6).Cast<object>().ToArray());fingerprint=next;}
  }
 }

 async void Send(string action,string id=null,string text=null,string extra=null,bool flag=false) {
  await Perform(new ControlRequest{action=action,id=id,text=text,extra=extra,flag=flag});
 }
 async void Send(ControlRequest request){await Perform(request);}

 async Task Perform(ControlRequest request) {
  bool redraw= !new[]{"hand_imitate","hand_calibrate","hand_preview","speech_preview","speech_stop","speech_reload","chat","chat_cancel","chat_retry","chat_new","chat_remember","chat_forget_suggestion","chat_take_operation","chat_decline_operation","focus","report","watch","expression","expression_reset","motion_play","stop_motion","desktop_icons_list","desktop_icon","perch","bottom","model_test","reaction_preview"}.Contains(request.action);
  await Exchange(request,redraw);
 }

 async Task<ControlSnapshot> Exchange(ControlRequest request,bool redraw) {
  if(request==null){if(!transport.Wait(0))return null;}
  else await transport.WaitAsync();
  try {
   if(IsDisposed)return null;
   var before=state;
   var query=request??new ControlRequest{action="snapshot",flag=before!=null,sinceChatRevision=before==null?0:before.chatRevision};
   query.guideWindow=GuideLayout();
   var next=await Task.Run(()=>Request(query));
   if(IsDisposed||next==null||next.settings==null)return null;
   if(next.conversationUnchanged&&before!=null)next.conversation=before.conversation;
   state=next;
   if(before!=null&&before.settings.avatarId!=next.settings.avatarId&&
     (selectedAvatarId==null||selectedAvatarId==before.settings.avatarId||!before.avatars.Exists(a=>a.id==next.settings.avatarId)))
    selectedAvatarId=next.settings.avatarId;
   if(next.audioPageRequest!=0&&(before==null||before.audioPageRequest!=next.audioPageRequest)){
    page=AbilitiesPage;ShowHub(2,-1);
   }
   else if(next.handPageRequest!=0&&(before==null||before.handPageRequest!=next.handPageRequest)){
    page=AbilitiesPage;hubOrigin=hubOffset=0;hubDetail=0;ShowHub(0,0);
    var proof=Environment.GetEnvironmentVariable("MORI_TEST_PROFILE");
    if(Environment.GetEnvironmentVariable("MORI_HAND_ROUTE_QA")=="1"&&Directory.Exists(proof))
     BeginInvoke(new Action(()=>CaptureManagerClient(proof,"hand-route.png")));
   }
   else if(next.actionLibraryRequest!=0&&(before==null||before.actionLibraryRequest!=next.actionLibraryRequest)){
    actionTab=0;
    if(page=="动作与行为"){stack.AutoScrollPosition=Point.Empty;Render();}
    else OpenPage("动作与行为");
   }
   if(next.organizeReviewRequest!=0&&(before==null||before.organizeReviewRequest!=next.organizeReviewRequest)&&next.operation!=null&&next.operation.plan!=null)
    BeginInvoke(new Action(ReviewOrRunOperation));
   var newlyStaged=before==null?null:next.avatars.Find(item=>item.staged&&!before.avatars.Any(old=>old.id==item.id));
   if(newlyStaged!=null&&page==RolePage){selectedAvatarId=newlyStaged.id;roleTab=4;}
   bool expressionsChanged=before!=null&&(page==RolePage||page=="动作与行为")&&
    !(before.expressions??new List<ExpressionProfile>()).Select(e=>e.id).SequenceEqual(CurrentExpressions.Select(e=>e.id));
   if(redraw&&(state.ok||page==AbilitiesPage)||before==null||page==MemoryPage&&memoryTab==3&&(before.diary==null?null:before.diary.stamp)!=(next.diary==null?null:next.diary.stamp)||page==MemoryPage&&memoryTab==2&&LifeChanged(before.lifeView,next.lifeView)||before.avatars.Count!=next.avatars.Count||before.actions.Count!=next.actions.Count||
      before.settings.avatarId!=next.settings.avatarId||expressionsChanged||(page==MemoryPage&&memoryTab==1&&knowledgeFilter==1&&before!=null&&RelationStamp(before)!=RelationStamp(next))||(page==MemoryPage&&memoryTab==1&&knowledgeFilter==0&&before!=null&&(before.suggestion==null)!=(next.suggestion==null)))Render();
   else UpdateLive();
   if(request!=null||before==null||before.notice!=next.notice)SetFeedback(state.notice,!state.ok);
   return next;
  } catch(IOException) {if(!IsDisposed)SetFeedback("连接暂时中断，正在重试。",true);}
    catch(TimeoutException) {if(!IsDisposed)SetFeedback("桌宠正在初始化，正在重试。");}
    catch(InvalidOperationException) {if(!IsDisposed)SetFeedback("暂时无法读取桌宠状态。",true);}
  finally { transport.Release(); }
  return null;
 }

 async Task<bool> SaveFrom(Button button,Label message,ControlRequest request){
  if(!button.Enabled)return false;
  button.Enabled=false;message.Text="正在保存…";message.ForeColor=Muted;
  var answer=await Exchange(request,false);
  if(!button.IsDisposed){
   button.Enabled=true;
   message.Text=answer==null?"暂时无法保存，输入已保留。":answer.notice;
   message.ForeColor=answer!=null&&answer.ok?Ink:Alert;
  }
  return answer!=null&&answer.ok;
 }

 static bool ClearSubmittedDraft<T>(Dictionary<string,T> drafts,string id,T submitted) where T:class {
  T latest;
  drafts.TryGetValue(id,out latest);
  if(!ReferenceEquals(latest,submitted))return false;
  drafts.Remove(id);
  return true;
 }

 void SetFeedback(string message,bool isError=false) {
  message=message??"";
  if(feedback.Text!=message){feedback.Text=message;feedbackTip.SetToolTip(feedback,message);}
  feedback.ForeColor=isError?Alert:LinkInk;
 }

 ControlSnapshot Request(ControlRequest request) {return NativePipe.Request<ControlSnapshot>(pipe,request);}
}
