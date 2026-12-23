using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;
using Mori;

internal sealed partial class DesktopInputForm : Form {
 static readonly Color Paper=Color.FromArgb(255,250,238), Ink=Color.FromArgb(49,41,35),
  Edge=Color.FromArgb(103,88,72), Muted=Color.FromArgb(111,99,85), Mint=Color.FromArgb(174,226,201);
 readonly Label keys=new Label();
 readonly Button close=new Button();
 readonly string pipe,session;
 readonly ImeEditor editor=new ImeEditor();
 readonly Button send=new Button();
 readonly Label hint=new Label();
 readonly Timer sync=new Timer{Interval=180};
 DesktopInputState state;
 bool exchanging,submitting,closing,hasActivated,restoreOnClose;
 int savedDpi,failedPolls;
 const int Radius=15;
 [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
 [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr window);

 public static void Run(string pipe,string session,string proof) {
  try {
   var state=NativePipe.Request<DesktopInputState>(pipe,new ControlRequest{action="desktop_editor_open",id=session});
   if(state!=null&&state.open)Application.Run(new DesktopInputForm(pipe,session,state,proof));
  } catch(IOException) {} catch(TimeoutException) {} catch(InvalidOperationException) {}
 }

 DesktopInputForm(string pipe,string session,DesktopInputState initial,string proof) {
  this.pipe=pipe;this.session=session;
  Text="大肥鱼 · 桌面输入";AccessibleName="大肥鱼桌面对话";AutoScaleMode=AutoScaleMode.None;
  StartPosition=FormStartPosition.Manual;FormBorderStyle=FormBorderStyle.None;ShowInTaskbar=false;
  TopMost=true;BackColor=Paper;DoubleBuffered=true;
  editor.BorderStyle=BorderStyle.None;editor.BackColor=Paper;editor.ForeColor=Ink;
  editor.Multiline=true;editor.AcceptsReturn=true;editor.WordWrap=true;editor.MaxLength=int.MaxValue;
  editor.ImeMode=ImeMode.NoControl;editor.AccessibleName="跟大肥鱼说话";editor.Text=initial.draft??"";
  editor.Submit=()=>{if(voiceActive)StopVoice();else Submit();};editor.Dismiss=()=>{if(voiceActive)CancelVoice();else if(voiceCountdown)CancelCountdown();else RequestClose(true);};
  editor.TextChanged+=(s,e)=>{if(voiceCountdown)CancelCountdown();UpdateControls();};
  editor.GotFocus+=(s,e)=>UpdateControls();
  send.Text="发送";send.AccessibleName="发送";send.UseVisualStyleBackColor=false;
  send.FlatStyle=FlatStyle.Flat;send.FlatAppearance.BorderSize=0;send.Cursor=Cursors.Hand;send.TabStop=true;
  send.Click+=(s,e)=>{if(!editor.Composing)Submit();};
  keys.Text="Enter 发送   ·   Shift + Enter 换行";keys.ForeColor=Muted;keys.TextAlign=ContentAlignment.MiddleLeft;
  close.Text="×";close.AccessibleName="收起输入框";close.BackColor=Paper;close.ForeColor=Muted;
  close.FlatStyle=FlatStyle.Flat;close.FlatAppearance.BorderSize=0;close.Cursor=Cursors.Hand;
  close.Click+=(s,e)=>RequestClose(true);
  hint.Text="想说点什么？";hint.AutoSize=false;hint.ForeColor=Muted;hint.BackColor=Paper;
  hint.Click+=(s,e)=>editor.Focus();
  Controls.Add(editor);Controls.Add(hint);Controls.Add(keys);Controls.Add(send);Controls.Add(close);
  SetupVoice();
  ApplyState(initial);ActiveControl=editor;editor.Select(editor.TextLength,0);
  Shown+=async (s,e)=>{
   Activate();editor.Focus();sync.Start();StartVoiceSignals();
   if(proof!=null){
    if(initial.startDictation)await VerifySceneVoice(proof);else await VerifyInput(proof);
    return;
   }
   if(!initial.startDictation)return;
   if(!voiceSettings.enabled){ShowVoiceNotice("听写已关闭，可直接打字");return;}
   if(ContainsFocus)ToggleVoice();else ShowVoiceNotice("按 F8 开始听写");
  };
  Activated+=(s,e)=>hasActivated=true;
  Deactivate+=async (s,e)=>{
   voiceF8=false;
   if(voiceCountdown)CancelCountdown();
   if(!hasActivated||closing||proof!=null)return;
   if(voiceActive)CancelVoice();
   await Task.Delay(85);
   if(!IsDisposed&&!ContainsFocus&&!closing)RequestClose(false);
  };
  sync.Tick+=async (s,e)=>await Pulse();
  FormClosed+=(s,e)=>{sync.Dispose();DisposeVoice();};
 }

 protected override CreateParams CreateParams {
  get {var parameters=base.CreateParams;parameters.ExStyle|=0x80;return parameters;}
 }

 void ApplyState(DesktopInputState update) {
  state=update;
  var bounds=new Rectangle(update.x,update.y,Math.Max(40,update.width),Math.Max(22,update.height));
  bool resize=Size!=bounds.Size||savedDpi!=update.dpi;
  if(Bounds!=bounds)Bounds=bounds;
  if(resize) {
   if(savedDpi!=Math.Max(96,update.dpi)) {
   savedDpi=Math.Max(96,update.dpi);
   ReplaceFont(editor,new Font("Microsoft YaHei UI",D(15),FontStyle.Regular,GraphicsUnit.Pixel));
   ReplaceFont(hint,new Font("Microsoft YaHei UI",D(15),FontStyle.Regular,GraphicsUnit.Pixel));
   ReplaceFont(send,new Font("Microsoft YaHei UI",D(12),FontStyle.Bold,GraphicsUnit.Pixel));
   ReplaceFont(voiceButton,new Font("Microsoft YaHei UI",D(12),FontStyle.Bold,GraphicsUnit.Pixel));
   ReplaceFont(keys,new Font("Microsoft YaHei UI",D(11),FontStyle.Regular,GraphicsUnit.Pixel));
   ReplaceFont(close,new Font("Segoe UI",D(15),FontStyle.Regular,GraphicsUnit.Pixel));
   }
   close.SetBounds(Width-D(34),D(4),D(25),D(25));
   editor.SetBounds(D(15),D(12),Width-D(52),Math.Max(D(27),Height-D(58)));
   hint.SetBounds(editor.Left+D(2),editor.Top,editor.Width-D(4),D(23));
   send.SetBounds(Width-D(69),Height-D(37),D(56),D(26));
   voiceButton.SetBounds(D(12),Height-D(37),D(72),D(26));
   keys.SetBounds(D(91),Height-D(38),Math.Max(1,Width-D(164)),D(27));
   var previous=Region;
   using(var path=RoundedPath(new Rectangle(0,0,Width,Height),D(Radius)))Region=new Region(path);
   if(previous!=null)previous.Dispose();
   previous=send.Region;
   using(var shape=RoundedPath(new Rectangle(0,0,send.Width,send.Height),D(10)))send.Region=new Region(shape);
   if(previous!=null)previous.Dispose();
  }
  UpdateControls();
 }

 static void ReplaceFont(Control control,Font font) {
  if(control.Font!=Control.DefaultFont&&control.Font!=null){var previous=control.Font;control.Font=font;previous.Dispose();}
  else control.Font=font;
 }
 int D(int value){return Math.Max(1,(int)Math.Round(value*savedDpi/96f));}

 void UpdateControls() {
  if(state==null)return;
  UpdateVoiceControls();
  hint.Visible=editor.TextLength==0&&!editor.Composing;
  send.Enabled=!voiceActive&&!exchanging&&!submitting&&!closing&&!string.IsNullOrWhiteSpace(editor.Text);
  send.Text=state.waiting&&!DialogueInterruption.IsStop(editor.Text)?"补充":"发送";
  send.BackColor=send.Enabled?Mint:Color.FromArgb(229,226,211);
  send.ForeColor=Ink;
 }

 protected override void OnPaint(PaintEventArgs e) {
  base.OnPaint(e);
  e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;
  using(var path=RoundedPath(new Rectangle(0,0,Width-1,Height-1),D(Radius)))
  using(var pen=new Pen(Edge,1))e.Graphics.DrawPath(pen,path);
  using(var line=new Pen(Color.FromArgb(225,216,198)))e.Graphics.DrawLine(line,D(14),Height-D(42),Width-D(14),Height-D(42));
 }

 static GraphicsPath RoundedPath(Rectangle bounds,int radius) {
  int d=Math.Min(Math.Min(bounds.Width,bounds.Height),radius*2);
  var shape=new GraphicsPath();
  shape.AddArc(bounds.X,bounds.Y,d,d,180,90);
  shape.AddArc(bounds.Right-d,bounds.Y,d,d,270,90);
  shape.AddArc(bounds.Right-d,bounds.Bottom-d,d,d,0,90);
  shape.AddArc(bounds.X,bounds.Bottom-d,d,d,90,90);
  shape.CloseFigure();return shape;
 }

 async Task Pulse() {
  if(closing){await CloseAfterSync();return;}
  if(exchanging||submitting)return;
  do{
   // Keep the original draft through the start edge, even for a short tap during a previous poll.
   long started=pendingVoiceStart!=0?pendingVoiceStart:voiceActive?voiceStartedTicks:0;
   pendingVoiceStart=0;
   pendingVoiceSync=started!=0&&!voiceActive;
   var update=await Exchange("desktop_editor_draft",started!=0?voiceOriginal:editor.Text,false,started);
   if(IsDisposed)return;
   if(update==null){if(++failedPolls>=5){Close();return;}}
   else{
    failedPolls=0;
    if(!update.open){Close();return;}
    ApplyState(update);
   }
  }while(pendingVoiceSync&&!closing);
 }

 async void Submit(bool automatic=false) {
  if(voiceActive||closing||submitting||state==null||string.IsNullOrWhiteSpace(editor.Text))return;
  if(!automatic&&voiceCountdown)CancelCountdown();
  submitting=true;
  try {
   string draft=editor.Text;
   while(exchanging&&!closing)await Task.Delay(20);
   if(closing||IsDisposed)return;
   if(automatic){
    // A poll can change the waiting state. Esc, edits and focus loss still veto a queued send.
    if(!voiceCountdown)return;
    CancelCountdown();
    if(!CanAutoSend()||unchecked(Environment.TickCount-countdownAt)>=voiceSettings.delay*1000+1200||
       !ResidentTray.AutoVoiceSend())return;
   }
   var update=await Exchange("desktop_editor_send",draft,false);
   if(IsDisposed||update==null)return;
   if(update.submitted)acceptedRecording=0;
   if(update.submitted&&string.Equals(editor.Text,draft,StringComparison.Ordinal)){voiceNotice=null;editor.Clear();}
   if(!update.open){Close();return;}
   ApplyState(update);
  } finally {submitting=false;if(!IsDisposed)UpdateControls();}
 }

 async void RequestClose(bool restore) {
  if(closing||IsDisposed)return;
  closing=true;restoreOnClose=restore;
  if(voiceActive)CancelVoice();
  await CloseAfterSync();
 }

 async Task CloseAfterSync() {
  if(exchanging||IsDisposed)return;
  await Exchange("desktop_editor_close",editor.Text,restoreOnClose);
  if(!IsDisposed) {
   if(restoreOnClose&&state.returnWindow!=0&&GetForegroundWindow()==Handle)SetForegroundWindow(new IntPtr(state.returnWindow));
   Close();
  }
 }

 [DllImport("user32.dll",EntryPoint="SendMessageW")] static extern IntPtr EditMessage(IntPtr window,int message,IntPtr wParam,IntPtr lParam);
 async Task<DesktopInputState> Exchange(string action,string draft,bool restore,long started=0) {
  int rows=Math.Max(1,Math.Min(12,EditMessage(editor.Handle,0xBA,IntPtr.Zero,IntPtr.Zero).ToInt32())); // EM_GETLINECOUNT includes soft wraps.
  // No handoff for typed text, mixed drafts, or a changed transcript.
  long commit=action=="desktop_editor_send"&&draft==voiceAccepted?acceptedRecording:0;
  bool capturing=started!=0;
  int energy=capturing&&voiceActive?Math.Min(100,Math.Max(0,voiceLevel)):0;
  bool phrase=capturing&&voiceActive&&(!string.IsNullOrWhiteSpace(voicePartial)||!string.IsNullOrWhiteSpace(voiceAccepted));
  // Only the current recording, never pre-existing typed text or clipboard content.
  string heard=phrase&&!voiceStopping?voiceAccepted+voicePartial:null;
  if(heard!=null&&heard.Length>128){
   int start=heard.Length-128;
   if(char.IsLowSurrogate(heard[start]))start++;
   heard=heard.Substring(start);
  }
  bool unclear=!capturing&&pendingUnclear&&action=="desktop_editor_draft";
  if(unclear)pendingUnclear=false;
  int height=62+(int)Math.Ceiling(rows*editor.Font.Height*96.0/savedDpi);
  exchanging=true;
  try {
   return await Task.Run(()=>NativePipe.Request<DesktopInputState>(pipe,new ControlRequest{action=action,id=session,text=draft,flag=restore,voiceCapturing=capturing,voiceEnergy=energy,voicePhrase=phrase,voicePreview=heard,voiceUnclear=unclear,voiceStartedTicks=started,voiceCommitTicks=commit,editorHeightDip=height},500));
  } catch(IOException) {return null;}
    catch(TimeoutException) {return null;}
    catch(InvalidOperationException) {return null;}
  finally {exchanging=false;}
 }

 internal sealed partial class ImeEditor : TextBox {
  const int ImeStart=0x010D,ImeEnd=0x010E,CompositionString=0x8;
  [DllImport("imm32.dll")] static extern IntPtr ImmGetContext(IntPtr window);
  [DllImport("imm32.dll")] static extern bool ImmReleaseContext(IntPtr window,IntPtr context);
  [DllImport("imm32.dll",EntryPoint="ImmGetCompositionStringW")] static extern int ImmGetCompositionString(IntPtr context,int index,IntPtr output,int length);
  bool composing;
  bool returnStoppedVoice;
  int lastCommit=unchecked(Environment.TickCount-500);
  public Action Submit,Dismiss;
  public bool Composing {
   get {
    if(composing||unchecked(Environment.TickCount-lastCommit)<92)return true;
    if(!IsHandleCreated)return false;
    var context=ImmGetContext(Handle);
    if(context==IntPtr.Zero)return false;
    try{return ImmGetCompositionString(context,CompositionString,IntPtr.Zero,0)>0;}
    finally{ImmReleaseContext(Handle,context);}
   }
  }
  protected override void WndProc(ref Message message) {
   if(message.Msg==ImeStart)composing=true;
   if(message.Msg==ImeEnd){composing=false;lastCommit=Environment.TickCount;}
   base.WndProc(ref message);
  }
  protected override bool ProcessCmdKey(ref Message message,Keys keyData) {
   if(TakeShortcut(keyData))return true;
   return base.ProcessCmdKey(ref message,keyData);
  }
  protected override void OnKeyDown(KeyEventArgs e) {
   if(!e.Handled&&TakeShortcut(e.KeyData)){e.Handled=true;e.SuppressKeyPress=true;return;}
   base.OnKeyDown(e);
  }
  protected override void OnKeyUp(KeyEventArgs e) {
   if(e.KeyCode==Keys.Return)returnStoppedVoice=false;
   base.OnKeyUp(e);
  }
  protected override void OnLostFocus(EventArgs e) {
   returnStoppedVoice=false;
   base.OnLostFocus(e);
  }
  bool TakeShortcut(Keys keyData) {
   // Holding Return to finish dictation must never confirm the resulting text by key repeat.
   if(returnStoppedVoice&&(keyData&Keys.KeyCode)==Keys.Return)return true;
   if((keyData==Keys.Return||keyData==Keys.Escape)&&!Composing) {
    if(keyData==Keys.Return){returnStoppedVoice=ReadOnly;Submit();}else Dismiss();
    return true;
   }
   if(keyData==(Keys.Shift|Keys.Return)&&!Composing){if(!ReadOnly)SelectedText=Environment.NewLine;return true;}
   return false;
  }
 }
}
