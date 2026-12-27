using System;
using System.IO;
using System.Drawing;
using System.Text;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;

// Trusted view only. No script, markup, path, process name or remote image is
// accepted from an extension. All durable state and transitions belong to Core.
internal sealed class SkillWindow:Form {
 sealed class View {
  public string status,detail,kind,title,note,layout,receipt;
  public int revision;
  public int[] values,options;
  public long deadline;
  public bool notify;
 }
 readonly Process owner;
 readonly Timer pulse=new Timer{Interval=120};
 readonly JavaScriptSerializer json=new JavaScriptSerializer();
 readonly StreamReader incoming=new StreamReader(Console.OpenStandardInput(),Encoding.UTF8);
 readonly StreamWriter outgoing=new StreamWriter(Console.OpenStandardOutput(),new UTF8Encoding(false)){AutoFlush=true};
 readonly Color ink=Color.FromArgb(35,38,46),muted=Color.FromArgb(96,92,88);
 Color accent,tint;
 Label title,status,info,digits,phase;
 Button primary,secondary,prev,next;
 Panel strip;
 TextBox memo;
 View view;
 bool busy,dirty,writing,exitAfter,abandon;
 int action,follow;
 DateTime edited,retry;
 string sent,pendingRequest;
 bool Clock{get{return view.kind=="timer";}}
 [DllImport("user32.dll")] static extern bool FlashWindow(IntPtr hwnd,bool invert);
 public static void Run(string pid){
  int id;if(!int.TryParse(pid,out id))return;
  try{using(var p=Process.GetProcessById(id))using(var f=new SkillWindow(p))Application.Run(f);}catch(ArgumentException){}
 }
 [ComImport,Guid("A5CD92FF-29BE-454C-8D04-D82879FB3F1B"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
 interface IVirtualDesktopManager{
  [PreserveSig]int Current(IntPtr window,out bool current);
  [PreserveSig]int Desktop(IntPtr window,out Guid desktop);
  [PreserveSig]int Move(IntPtr window,ref Guid desktop);
 }
 protected override bool ShowWithoutActivation{get{return true;}}
 protected override void OnHandleCreated(EventArgs e){
  base.OnHandleCreated(e);
  try{
   var service=(IVirtualDesktopManager)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("AA509086-5CA9-4C25-8F95-589D3C07B48A")));
   Guid target;
   try{
    if(Guid.TryParse(Environment.GetEnvironmentVariable("SO1PET_TEST_DESKTOP"),out target)||
       (owner.MainWindowHandle!=IntPtr.Zero&&service.Desktop(owner.MainWindowHandle,out target)==0))service.Move(Handle,ref target);
   }finally{Marshal.ReleaseComObject(service);}
  }catch(COMException){}
 }
 SkillWindow(Process parent){
  owner=parent;Text="守一桌伴 · 小组件";FormBorderStyle=FormBorderStyle.FixedSingle;
  MaximizeBox=false;DoubleBuffered=true;AutoScaleMode=AutoScaleMode.None;
  Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);
  StartPosition=FormStartPosition.Manual;
  BackColor=Color.FromArgb(255,250,241);ForeColor=ink;
  ClientSize=new Size(356,290);
  var area=Screen.PrimaryScreen.WorkingArea;
  Location=new Point(area.Right-ClientSize.Width-47,area.Top+68);
  title=Caption("正在打开…",20,15,316,32,14,true);
  status=Caption("",20,248,318,28,9,false);status.ForeColor=muted;
  Shown+=delegate{Listen();Ask(0);pulse.Tick+=Tick;pulse.Start();};
 }
 protected override void Dispose(bool disposing){
  if(disposing)pulse.Dispose();base.Dispose(disposing);
 }
 Label Caption(string text,int x,int y,int w,int h,float size,bool bold){
  var label=new Label{Text=text,UseMnemonic=false,AutoEllipsis=true,TextAlign=ContentAlignment.MiddleLeft,
   BackColor=Color.Transparent,Font=new Font("Microsoft YaHei UI",size,bold?FontStyle.Bold:FontStyle.Regular)};
  label.SetBounds(x,y,w,h);Controls.Add(label);return label;
 }
 Button Key(string text,int x,int y,int w,int n){
  var b=new Button{Text=text,FlatStyle=FlatStyle.Flat,BackColor=n==1?accent:Color.FromArgb(255,253,248),
   Cursor=Cursors.Hand,Font=new Font("Microsoft YaHei UI",10,n==1?FontStyle.Bold:FontStyle.Regular)};
  b.FlatAppearance.BorderColor=n==1?ink:Color.FromArgb(200,183,165);
  b.SetBounds(x,y,w,36);b.Click+=delegate{Ask(n);};Controls.Add(b);return b;
 }
 void Build(){
  SuspendLayout();
  int i=view.options[2];
  accent=new[]{Color.Salmon,Color.FromArgb(121,217,182),Color.FromArgb(255,209,103),Color.FromArgb(134,201,252)}[i];
  tint=Color.FromArgb(200+accent.R/5,200+accent.G/5,200+accent.B/5);
  Text="守一桌伴 · "+view.title;title.Text=view.title;
  info=Caption("",213,16,123,31,9,true);info.TextAlign=ContentAlignment.MiddleRight;info.ForeColor=muted;info.BringToFront();
  if(Clock){
   phase=Caption("",20,57,316,37,11,true);
   phase.TextAlign=ContentAlignment.MiddleCenter;phase.BackColor=tint;
   digits=Caption("",20,94,316,76,34,true);
   digits.Font=new Font("Consolas",40,FontStyle.Bold);digits.TextAlign=ContentAlignment.MiddleCenter;digits.BackColor=tint;
   strip=new Panel{BackColor=accent};strip.SetBounds(20,170,316,6);Controls.Add(strip);
   primary=Key("开始",20,199,190,1);secondary=Key("重置本段",220,199,116,2);
  }else{
   var area=Screen.PrimaryScreen.WorkingArea;
   ClientSize=new Size(356,345);
   Location=new Point(Math.Max(area.Left,area.Right-782),area.Top+68);
   var paper=new Panel{BackColor=tint};paper.SetBounds(20,58,316,190);Controls.Add(paper);
   memo=new TextBox{Multiline=true,AcceptsReturn=true,WordWrap=true,ScrollBars=ScrollBars.Vertical,MaxLength=view.options[1],
    BorderStyle=BorderStyle.None,BackColor=tint,ForeColor=ink,Font=new Font("Microsoft YaHei UI",11)};
   memo.SetBounds(12,12,296,167);paper.Controls.Add(memo);
   memo.TextChanged+=delegate{if(!writing){dirty=true;edited=DateTime.UtcNow;status.Text="编辑中   ·   "+memo.TextLength+" / "+memo.MaxLength;}};
   memo.KeyDown+=(s,e)=>{if(e.Control&&e.KeyCode==Keys.S){e.SuppressKeyPress=true;Ask(1);}};
   primary=Key("保存",20,261,78,1);secondary=Key("置顶",106,261,84,4);
   prev=Key("上页",198,261,65,3);next=Key("下页",271,261,65,2);
   status.Top=304;
  }
  if(view.layout!=null){
   var rows=view.layout.Split('|');
   int top=57,left=20;
   if(Clock)foreach(string cell in rows[0].Split(',')){
    Control c=cell=="clock"?digits:cell=="phase"?phase:(Control)strip;
    c.Top=top;top+=c.Height;
   }
   foreach(string key in rows[1].Split(',')){
    Button b=key=="toggle"||key=="save"?primary:key=="pin"||key=="reset"?secondary:key=="next"?next:prev;
    b.Left=left;left+=b.Width+(Clock?10:8);
   }
  }
  ResumeLayout();
 }
 void EnableKeys(bool on){
  if(primary==null)return;
  primary.Enabled=secondary.Enabled=on;
  if(!Clock)prev.Enabled=next.Enabled=on&&view.options[0]>1;
 }
 void Ask(int n){
  if(busy||abandon)return;
  if(memo!=null&&dirty&&n!=1){follow=n;n=1;}
  sent=memo!=null&&n==1?memo.Text:null;
  action=n;busy=true;EnableKeys(false);
  if(memo!=null)memo.ReadOnly=n!=1||exitAfter||follow!=0;
  var data=new{value=n,revision=view==null?0:view.revision,note=sent,request=n==0?pendingRequest:null};
  if(n==0)pendingRequest=null;
  try{outgoing.WriteLine(Convert.ToBase64String(Encoding.UTF8.GetBytes(json.Serialize(data))));}
  catch(IOException){Quit();}
 }
 void RaisePanel(){
  if(WindowState==FormWindowState.Minimized)WindowState=FormWindowState.Normal;
  BringToFront();Activate();
 }
 void Quit(){abandon=true;Close();}
 async void Listen(){
  try{
   while(!IsDisposed){
    var line=await incoming.ReadLineAsync();
    if(IsDisposed)return;
    if(line==null)break;
    if(line=="raise"){RaisePanel();continue;}
    if(line.StartsWith("request ",StringComparison.Ordinal)){
     var parts=line.Split(' ');
     Guid token;
     if(parts.Length==3&&Guid.TryParseExact(parts[1],"N",out token)){
      pendingRequest=parts[1];
      if(parts[2]=="open")RaisePanel();
      if(!busy&&view!=null&&!exitAfter)Ask(0);
     }
     continue;
    }
    var res=json.Deserialize<View>(Encoding.UTF8.GetString(Convert.FromBase64String(line)));
    busy=false;EnableKeys(true);if(memo!=null)memo.ReadOnly=false;
    if(res.status=="gone")break;
    if(res.status!="widget"){
     pendingRequest=null;status.Text=res.detail;follow=0;exitAfter=false;retry=DateTime.UtcNow.AddSeconds(8);
     if(view==null||res.status=="conflict"){EnableKeys(false);abandon=true;}
     continue;
    }
    bool first=view==null;view=res;if(first)Build();
    if(Clock){
     if(res.notify){
      if(WindowState==FormWindowState.Minimized)WindowState=FormWindowState.Normal;
      FlashWindow(Handle,true);
     }
     RefreshClock();
    }else{
     bool more=action==1&&sent!=memo.Text;
     if(!more){
      dirty=false;
      if(memo.Text!=res.note){writing=true;memo.Text=res.note;writing=false;}
      status.Text=(action==1?"已保存":"本机自动保存")+"   ·   "+memo.TextLength+" / "+memo.MaxLength;
     }
     info.Text="第 "+(res.values[0]+1)+" 页   /   "+res.options[0];
     TopMost=res.values[1]==1;secondary.Text=TopMost?"取消置顶":"置顶";
     if(exitAfter){if(dirty){Ask(1);continue;}Quit();return;}
     if(follow!=0){int f=follow;follow=0;Ask(f);}
    }
    if(!String.IsNullOrEmpty(res.receipt)){
     Update();
     var visible=(int[])res.values.Clone();
     if(!Clock){
      visible[1]=TopMost?1:0;
      if(memo.Text!=res.note)visible[0]=-1;
     }
     var ack=new{ack=res.receipt,revision=res.revision,visible=visible,options=res.options};
     outgoing.WriteLine(Convert.ToBase64String(Encoding.UTF8.GetBytes(json.Serialize(ack))));
    }
    if(!busy&&!exitAfter&&pendingRequest!=null)Ask(0);
   }
  }catch(Exception){if(IsDisposed)return;}
  Quit();
 }
 static string Format(int seconds){return (seconds/60).ToString("00")+":"+(seconds%60).ToString("00");}
 void RefreshClock(){
  int mode=view.values[0],count=view.values[2];
  bool rest=count%2==1;
  int total=view.options[count%2],left=mode==0||mode==3?total:mode==1?(int)Math.Min((double)total,Math.Ceiling(Math.Max(0L,view.deadline-DateTime.UtcNow.Ticks)/(double)TimeSpan.TicksPerSecond)):view.values[1];
  string clock=Format(left);
  if(digits.Text!=clock)digits.Text=clock;
  info.Text="已完成 "+((count+1)/2)+" 轮";
  phase.Text=(rest?"休息":"专注")+(mode==1?"  ·  计时中":mode==2?"  ·  已暂停":mode==3?"  ·  等你开始":"  ·  准备好了吗");
  primary.Text=mode==1?"暂停":mode==2?"继续":rest?"开始休息":"开始专注";
  strip.Width=Math.Max(1,316*left/total);
  status.Text=mode==3?(rest?"专注时间到，休息一下吧。":"休息结束，可以开始下一轮了。"):
   "专注 "+Format(view.options[0])+"    /    休息 "+Format(view.options[1]);
  if(mode==1&&left==0&&!busy)Ask(0);
 }
 void Tick(object sender,EventArgs e){
  if(owner.HasExited){Quit();return;}
  if(view==null||busy||abandon||DateTime.UtcNow<retry)return;
  if(Clock)RefreshClock();
  else if(dirty&&(DateTime.UtcNow-edited).TotalMilliseconds>800)Ask(1);
 }
 protected override void OnFormClosing(FormClosingEventArgs e){
  if(!abandon&&e.CloseReason==CloseReason.UserClosing&&view!=null){
   if(Clock&&(busy||view.values[0]==1)){e.Cancel=true;WindowState=FormWindowState.Minimized;return;}
   if(!Clock&&(dirty||busy)){e.Cancel=true;exitAfter=true;follow=0;if(!busy)Ask(1);return;}
  }
  base.OnFormClosing(e);
 }
}