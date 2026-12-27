using System;
using System.Linq;
using System.IO;
using System.Drawing;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;
using Mori;

internal sealed partial class ManagerForm {
 [ComImport,Guid("A5CD92FF-29BE-454C-8D04-D82879FB3F1B"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
 interface IMeetDesktop {
  [PreserveSig]int Current(IntPtr window,out bool current);
  [PreserveSig]int Desktop(IntPtr window,out Guid desktop);
  [PreserveSig]int Move(IntPtr window,ref Guid desktop);
 }
 void PlaceMeeting(Form f) {
  try{
   var service=(IMeetDesktop)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("AA509086-5CA9-4C25-8F95-589D3C07B48A")));
   try{Guid target;using(var app=Process.GetProcessById(owner)){
    if(Guid.TryParse(Environment.GetEnvironmentVariable("SO1PET_TEST_DESKTOP"),out target)||
     (app.MainWindowHandle!=IntPtr.Zero&&service.Desktop(app.MainWindowHandle,out target)==0))service.Move(f.Handle,ref target);
   }}finally{Marshal.ReleaseComObject(service);}
  }catch(Exception){}
 }
 Form meet;
 Panel meetPanel;
 Label meetNote,meetStatus;
 bool meetBusy,meetClose,meetStandalone;
 string meetRoute;
 void MeetOverview(){
  var m=state.settings.firstMeet;
  var box=Card("我的能力",159);
  meetStatus=Description(box,"",44,53);
  At(box,m!=null&&m.version==1&&!m.complete?"继续初次引导":"重新进行引导",20,106,()=>OpenMeeting(false),true,129);
  At(box,"连接与工具",159,106,()=>OpenPage("AI 与连接"),false,116);
  At(box,"管理权限",285,106,OpenComputerAbilities,false,106);
  At(box,"语音设置",401,106,()=>{OpenComputerAbilities();ShowHub(2,-1);},false,106);
 }
 string MeetingConnection(){
  var p=state.settings.connection;
  var m=state.settings.firstMeet;
  var phase=state.connectionStatus==null?"尚未测试":state.connectionStatus.phase;
  return phase=="尚未测试"&&m!=null&&m.verifiedProvider==p.provider&&m.verifiedModel==p.model?"上次已连通":phase;
 }
 void MeetLive(){
  if(meetStatus==null||meetStatus.IsDisposed||state==null)return;
  var p=state.settings.connection;
  string chat=!p.enabled?"未连接":ModelEndpoint.RequiresKey(p.provider)&&!state.hasKey?"缺密钥":MeetingConnection();
  string tools=p.agentRuntime!="dsh"?"内置对话":!state.standaloneReady?"组件不完整":!p.enabled?"等待连接":"已启用 "+new[]{1,2,4}.Count(k=>(p.agentMcpEnabled&p.agentMcpInstalled&k)!=0)+"/3";
  string text="聊天  "+chat+"     ·     相关记忆  "+(p.includeMemory?"允许":"关闭")+"     ·     联网  "+(p.disableWeb?"关闭":"允许")+"     ·     工具  "+tools+
   "\r\n语音  "+(!state.voiceReady?"缺少语音包":state.speechPhase=="error"?"加载失败":VoiceOptions.Load().speechEnabled?"开启":"关闭")+"     ·     看屏  "+(state.settings.disableScreenVision?"关闭":"逐次询问")+"     ·     摄像头  "+(state.settings.handEnabled?"开启":"关闭");
  if(meetStatus.Text!=text)meetStatus.Text=text;
 }
 async void OpenMeeting(bool standalone){
  if(meet!=null||meetBusy||state==null)return;
  meetBusy=true;meetStandalone=standalone;meetRoute=null;meetClose=false;
  var m=state.settings.firstMeet;
  if(!standalone){
   var r=await Exchange(new ControlRequest{action="first_meet",meeting=new MeetingInput{op=m==null||m.version!=1||m.complete?"restart":"resume",step=m==null?0:m.step}},false);
   if(r==null||!r.ok){meetBusy=false;return;}
  }
  meetBusy=false;
  using(var dialog=new Form{Text="守一桌伴 · 初次见面",Icon=AppArtwork.Window,Font=Face(10),BackColor=Paper,ForeColor=Ink,AutoScaleMode=AutoScaleMode.None,
   FormBorderStyle=FormBorderStyle.FixedDialog,MinimizeBox=false,MaximizeBox=false,StartPosition=FormStartPosition.CenterScreen,AutoScroll=true,KeyPreview=true}){
   meet=dialog;
   dialog.HandleCreated+=(a,b)=>PlaceMeeting(dialog);
   dialog.FormClosing+=(a,b)=>{if(!meetClose&&b.CloseReason==CloseReason.UserClosing){b.Cancel=true;if(!meetBusy)dialog.BeginInvoke(new Action(()=>MeetingStep("later")));}};
   dialog.KeyDown+=(a,b)=>{if(b.KeyCode==Keys.Escape){b.SuppressKeyPress=true;MeetingStep("later");}};
   DrawMeeting();
   if(standalone)dialog.ShowDialog();else dialog.ShowDialog(this);
   meet=null;meetPanel=null;
  }
  if(IsDisposed)return;
  if(standalone&&meetRoute==null){Close();return;}
  Opacity=1;ShowInTaskbar=true;Activate();
  if(meetRoute=="vault")OpenPage("档案与数据");
  else if(meetRoute=="ai")OpenPage("AI 与连接");
  else if(meetRoute=="voice"){OpenComputerAbilities();ShowHub(2,-1);}
  else Render();
 }
 void DrawMeeting(){
  var f=meet;var m=state.settings.firstMeet;
  if(m==null||m.version!=1||m.complete){meetClose=true;f.Close();return;}
  int i=m.step;
  f.SuspendLayout();f.AcceptButton=null;
  if(meetPanel!=null)meetPanel.Dispose();
  var card=meetPanel=new Panel{Size=new Size(494,450),BackColor=Paper};
  f.Controls.Add(card);
  var labels=new[]{"认识一下","连接对话","允许的能力","相处方式","一起试试"};
  Place(card,TextLabel("初次见面    /    0"+i+"    "+labels[i-1],9,true,FieldFocus),26,21,283,22);
  for(int k=0;k<5;k++)Place(card,new Panel{BackColor=k<i?FieldFocus:Line},330+28*k,28,22,5);
  string[] titles={"我以后怎么叫你呀？","想和我聊点什么？","你想让我帮哪些忙？","平时我能来找你玩吗？","要不要试试我的本事？"};
  Place(card,TextLabel(titles[i-1],17,true),24,53,448,43);
  var p=state.settings.connection;
  Action<string,int,int> hint=(text,y,h)=>Place(card,TextLabel(text,9,false,Muted),26,y,442,h);
  Button next=null;
  meetNote=Place(card,TextLabel("",9,false,FieldFocus),26,342,440,44);
  At(card,"稍后继续",24,393,()=>MeetingStep("later"),false,94);
  if(i>1)At(card,"上一步",126,393,()=>MeetingStep("back"),false,82);
  if(i>1&&i<5)At(card,i==2?(p.enabled?"保留连接":"暂不连接"):"跳过",216,393,()=>MeetingStep("skip"),false,93);
  if(i==1){
   hint("我会把你选的称呼记在这个角色的档案里。换个叫法时再告诉我就好。",108,54);
   var name=Input(card,"你的昵称",state.userNickname,26,178,440);
   name.MaxLength=20;
   At(card,"叫我主人",26,250,()=>name.Text="主人",false,106);
   At(card,"先不告诉你",145,250,()=>MeetingStep("skip"),false,125);
   hint("称呼会保存在本机。是否为 AI 对话提供相关记忆，由你在第三步决定。",302,49);
   next=At(card,"认识一下",318,393,()=>MeetingStep("name",name.Text),true,150);
   if(!String.IsNullOrEmpty(Environment.GetEnvironmentVariable("SO1MATE_VAULT_HOME")))
    At(card,"找回旧档案",281,250,()=>{meetRoute="vault";MeetingStep("later");},false,118);
   f.ActiveControl=name;
  } else if(i==2){
   hint("只需一把 API 密钥。对话会发给你选择的服务，测试和聊天可能产生费用。也可以先离线玩。",102,48);
   var provider=Choice(card,"服务",26,156,218,new[]{"DeepSeek 官方","智算方舟"},p.provider=="fangzhou"?"智算方舟":"DeepSeek 官方");
   bool ds=provider.SelectedIndex==0;
   var key=Input(card,"API 密钥",null,26,224,440,true);
   var guide=Link(card,"获取密钥",265,180,ModelEndpoint.KeyPage,91);
   var alt=Link(card,"获取密钥",265,180,ModelEndpoint.FangzhouConsole,91);
   At(card,"更多服务",365,174,()=>{meetRoute="ai";MeetingStep("later");},false,101);
   var saved=Place(card,TextLabel("",9,false,Muted),26,289,442,47);
   Action update=()=>{
    ds=provider.SelectedIndex==0;guide.Visible=ds;alt.Visible=!ds;
    saved.Text=(state.hasKey&&p.provider==(ds?"deepseek":"fangzhou")?"已有密钥，留空可沿用。":"密钥保存在 Windows 凭据管理器。")+
      (ds&&state.standaloneReady?"使用独立 DSH 会话。":"使用内置对话。");
   };
   provider.SelectedIndexChanged+=(a,b)=>{key.Clear();update();};update();
   next=At(card,"连接并测试",318,393,()=>MeetingStep("connect",null,ds?"deepseek":"fangzhou",key.Text),true,150);
  } else if(i==3){
   bool tools=state.standaloneReady&&p.provider=="deepseek"&&p.agentRuntime=="dsh";
   var plan=Choice(card,"能力组合",26,101,440,new[]{"陪你聊天","聪明的小伙伴（推荐）","自己选择"},"聪明的小伙伴（推荐）");
   var mem=Toggle(card,"使用相关记忆",true,26,166,187);
   var web=Toggle(card,"联网查公开资料",true,238,166,224);
   var files=Toggle(card,"工作区读写和制文档",tools,26,202,206);
   var compute=Toggle(card,"受限计算",tools,238,202,210);
   Action choose=()=>{
    bool smart=plan.SelectedIndex==1,custom=plan.SelectedIndex==2;
    mem.Enabled=!smart;web.Enabled=custom;files.Enabled=compute.Enabled=tools&&custom;
    mem.Checked=smart||custom&&p.includeMemory;web.Checked=smart||custom&&!p.disableWeb;
    files.Checked=tools&&(smart||custom&&p.agentWorkspace);compute.Checked=tools&&(smart||custom&&p.agentCompute);
   };
   plan.SelectedIndexChanged+=(a,b)=>choose();choose();
   hint("相关记忆会随对话提供给所选模型。联网会发送检索词。"+(tools?"文件只在我的工作区处理，计算不能运行系统命令。":"工作区和计算需独立版及 DeepSeek 官方。")+"\r\n导出到桌面、看屏会另行询问。摄像头和个人文件不在本次授权内。",246,92);
   meetNote.Text=p.enabled?"选「自己选择」可单独调整。确认后按需加载工具。":"可以先保存选择，连接 AI 后生效。";
   next=At(card,"确认选择",318,393,()=>MeetingStep(new[]{"chat","smart","custom"}[plan.SelectedIndex],null,null,null,
    new MeetingInput{recall=mem.Checked,web=web.Checked,files=files.Checked,compute=compute.Checked}),true,150);
  } else if(i==4){
   var rhythms=new[]{"我比较忙","看你心情吧","多来烦烦我"};
   var rhythm=Choice(card,"主动找我聊天的频率",26,111,440,rhythms,rhythms[state.persona.initiative<.3?0:state.persona.initiative>.75?2:1]);
   hint("忙的时候少来打扰。选「看你心情吧」，我会结合最近的经历和自己的兴趣找你。",183,52);
   var voice=Toggle(card,"回复时开口  ·  守一大肥鱼",state.voiceReady&&VoiceOptions.Load().speechEnabled,26,248,276);
   voice.Enabled=state.voiceReady;
   At(card,state.voiceReady?"试听声音":"语音设置",345,245,async ()=>{
    if(!state.voiceReady){meetRoute="voice";MeetingStep("later");return;}
    var result=await Exchange(new ControlRequest{action="speech_preview",id="happy"},false);
    if(!meetNote.IsDisposed)meetNote.Text=result==null?"暂时无法试听":result.speechDetail;
   },false,120);
   hint(state.voiceReady?"语音在本机合成，首次加载需要等一会儿。":"暂未找到语音包，可以先使用文字。",291,44);
   next=At(card,"就这样吧",318,393,()=>MeetingStep("style",new[]{"low","normal","high"}[rhythm.SelectedIndex],null,null,null,voice.Checked),true,150);
  } else {
   hint((string.IsNullOrEmpty(state.userNickname)?"":state.userNickname+"，")+"选一件事，我这就试试。",111,52);
   At(card,"朝我挥挥手",26,172,()=>MeetingStep("finish","wave"),false,211);
   At(card,"凑近一点",250,172,()=>MeetingStep("finish","near"),true,215);
   At(card,"告诉你我的喜好",26,226,()=>MeetingStep("finish","remember"),false,211);
   At(card,"联网查点东西",250,226,()=>MeetingStep("finish","search"),false,215).Enabled=p.enabled&&!p.disableWeb;
   hint("今后右键打开「管理」，可以在概览查看能力和调整权限。",289,48);
   next=At(card,"你自己玩吧",318,393,()=>MeetingStep("finish","idle"),true,150);
  }
  f.AcceptButton=next;
  var area=Screen.PrimaryScreen.WorkingArea;
  float scale;using(var gfx=f.CreateGraphics())scale=Math.Max(1,gfx.DpiX/96f);
  if(scale>1)card.Scale(new SizeF(scale,scale));
  f.ClientSize=new Size(Math.Min(card.Width,area.Width-32),Math.Min(card.Height,area.Height-64));
  f.AutoScrollMinSize=card.Size;
  f.ResumeLayout(true);
 }
 async void MeetingStep(string op,string value=null,string provider=null,string secret=null,MeetingInput input=null,bool voice=false){
  if(meetBusy||meet==null||meetClose)return;
  meetBusy=true;meetPanel.Enabled=false;
  try{
   var x=input??new MeetingInput();x.step=state.settings.firstMeet.step;x.op=op;x.value=value;x.provider=provider;
   if(op=="connect")meetNote.Text="正在连接，密钥不会写入聊天记录…";
   var r=await Exchange(new ControlRequest{action="first_meet",meeting=x,extra=secret},false);
   if(r==null||!r.ok){if(op=="later"){meetClose=true;meet.Close();return;}meetNote.Text=r==null?"暂时连接不上桌伴，请重试。":r.notice;return;}
   if(op=="connect"){
    for(int k=0;k<110&&r!=null&&r.connectionStatus.pending;k++){
     await Task.Delay(420);r=await Exchange(new ControlRequest{action="snapshot"},false);
    }
    if(r==null||r.connectionStatus.phase!="连接正常"){
     meetNote.Text=r==null?"桌伴暂时离线。":"未连通。"+r.connectionStatus.detail;return;
    }
    r=await Exchange(new ControlRequest{action="first_meet",meeting=new MeetingInput{op="verified",step=2}},false);
    if(r==null||!r.ok){meetNote.Text="未能确认连接，请重试。";return;}
   }
   if(op=="style"){
    var options=VoiceOptions.Load();options.speechEnabled=voice;
    if(voice)options.speechSpeaker="So1Fish";
    try{options.Save();await Exchange(new ControlRequest{action="speech_reload"},false);}
    catch(Exception){DrawMeeting();meetNote.Text="语音偏好未能保存，稍后可到语音设置重试。";return;}
   }
   if(op=="later"||op=="finish"){meetClose=true;meet.Close();return;}
   DrawMeeting();
  }catch(Exception){if(meetNote!=null&&!meetNote.IsDisposed)meetNote.Text="未能保存，请重试或稍后设置。";}
  finally{meetBusy=false;if(meetPanel!=null&&!meetPanel.IsDisposed)meetPanel.Enabled=true;}
 }
}