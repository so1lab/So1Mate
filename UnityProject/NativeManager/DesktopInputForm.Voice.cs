using System;
using System.Drawing;
using System.IO;
using System.Speech.Recognition;
using System.Threading.Tasks;
using System.Windows.Forms;

internal sealed partial class DesktopInputForm {
 long voiceStartedTicks,pendingVoiceStart,acceptedRecording;
 bool pendingVoiceSync,pendingUnclear;
 async void SyncVoiceCapture(){
  if(closing||IsDisposed)return;
  if(voiceActive)pendingVoiceStart=voiceStartedTicks;
  pendingVoiceSync=true;
  await Pulse();
 }
 readonly Button voiceButton=new Button();
 readonly Timer voiceTick=new Timer{Interval=40};
 System.Threading.EventWaitHandle voiceSignal,holdSignal;
 VoiceOptions voiceSettings=VoiceOptions.Load();
 int voiceHoldKey,voiceRefresh;
 [System.Runtime.InteropServices.DllImport("user32.dll")]static extern short GetAsyncKeyState(int key);
 SpeechRecognitionEngine recognizer;
 string recognitionDevice="";
 bool voiceActive,voiceStopping,voiceReady,voiceF8;
 int voiceEpoch,voiceStart,voiceLast,voiceStop,voiceCaret,voiceLevel;
 string voiceOriginal,voiceAccepted,voicePartial,voiceNotice;
 int voiceNoticeAt,countdownAt;
 bool voiceCountdown,voiceAuto,voiceRejected;
 void CancelCountdown(){
  voiceCountdown=false;ShowVoiceNotice("可修改 · Enter 发送");
 }
 bool CanAutoSend(){
  return ContainsFocus&&failedPolls==0&&!state.waiting&&!editor.Composing&&editor.Text==voiceAccepted;
 }
 void TickCountdown(int now){
  int elapsed=unchecked(now-countdownAt);
  if(!CanAutoSend()){
   CancelCountdown();return;
  }
  int timeout=voiceSettings.delay*1000;
  if(elapsed>=timeout){
   if(elapsed>=timeout+1200)CancelCountdown();
   else if(!submitting)Submit(true);
   return;
  }
  string label=(voiceSettings.delay-elapsed/1000)+" 秒后发送 · Esc 取消";
  if(voiceNotice!=label)ShowVoiceNotice(label);
 }

 void SetupVoice(){
  voiceButton.FlatStyle=FlatStyle.Flat;voiceButton.FlatAppearance.BorderSize=0;
  voiceButton.Cursor=Cursors.Hand;voiceButton.AccessibleName="开始或结束语音输入，快捷键 F8";
  voiceButton.Click+=(s,e)=>ToggleVoice();
  voiceButton.SizeChanged+=(s,e)=>{
   if(voiceButton.Width<2||voiceButton.Height<2)return;
   var old=voiceButton.Region;
   using(var path=RoundedPath(voiceButton.ClientRectangle,D(10)))voiceButton.Region=new Region(path);
   if(old!=null)old.Dispose();
  };
  voiceButton.Paint+=(s,e)=>{
   if(!voiceReady||!voiceActive)return;
   int width=(int)(voiceButton.Width*Math.Min(1,voiceLevel/55.0));
   using(var b=new SolidBrush(Color.FromArgb(154,56,36)))e.Graphics.FillRectangle(b,0,voiceButton.Height-D(3),width,D(3));
  };
  Controls.Add(voiceButton);
  KeyPreview=true;
  KeyDown+=(s,e)=>{
   if(!voiceSettings.enabled||e.KeyData!=Keys.F8)return;
   e.Handled=e.SuppressKeyPress=true;
   if(!voiceF8){voiceF8=true;ToggleVoice(voiceSettings.hold?(int)Keys.F8:0);}
  };
  KeyUp+=(s,e)=>{
   if(e.KeyCode!=Keys.F8)return;
   voiceF8=false;
   if(voiceHoldKey==(int)Keys.F8)StopVoice();
  };
  voiceTick.Tick+=(s,e)=>VoiceTick();
 }
 void StartVoiceSignals(){
  // Only an open editor accepts a one-shot tray signal. There is no model or extension microphone command.
  try{voiceSignal=new System.Threading.EventWaitHandle(false,System.Threading.EventResetMode.AutoReset,ResidentTray.VoiceSignalName(pipe));
   holdSignal=new System.Threading.EventWaitHandle(false,System.Threading.EventResetMode.AutoReset,ResidentTray.VoiceSignalName(pipe)+".hold");}
  catch(UnauthorizedAccessException){}catch(System.Threading.WaitHandleCannotBeOpenedException){}
  voiceTick.Start();
 }
 void DisposeVoice(){
  voiceTick.Dispose();
  if(voiceSignal!=null)voiceSignal.Dispose();
  if(holdSignal!=null)holdSignal.Dispose();
  voiceActive=false;voiceEpoch++;ReleaseRecognizer();
 }
 void ShowVoiceNotice(string text){
  voiceNotice=text;voiceNoticeAt=Environment.TickCount;UpdateControls();
 }
 void UpdateVoiceControls(){
  voiceButton.Visible=voiceSettings.enabled;
  voiceButton.Enabled=voiceSettings.enabled&&!closing&&!submitting&&!voiceStopping;
  voiceButton.BackColor=voiceActive?Color.FromArgb(255,176,148):Color.FromArgb(224,240,229);
  voiceButton.ForeColor=Ink;
  voiceButton.Text=voiceActive?"■  停止":"语音 F8";
  keys.ForeColor=voiceActive?Color.FromArgb(156,56,34):Muted;
  keys.Text=voiceActive?(voiceStopping?"正在整理文字…":voiceReady?"正在听"+recognitionDevice+"  ·  Esc 取消":"正在打开麦克风…"):
    voiceNotice??"Enter 发送 · Shift+Enter 换行";
  hint.Text=!voiceActive?"想说点什么？":voiceStopping?"正在整理文字…":!voiceReady?"正在准备语音输入…":
    voiceHoldKey!=0?"请说话，松键结束":"请说话，停顿后自动结束";
 }
 void VoiceTick(){
  if(closing||IsDisposed)return;
  int now=Environment.TickCount;
  if(unchecked(now-voiceRefresh)>500||voiceRefresh==0){
   voiceRefresh=now;
   var fresh=VoiceOptions.Load();
   if(!fresh.enabled){
    if(voiceActive)CancelVoice();
    if(voiceCountdown)CancelCountdown();
   }
   if(!voiceActive&&!voiceCountdown){voiceSettings=fresh;UpdateVoiceControls();}
  }
  if(voiceSignal!=null&&voiceSignal.WaitOne(0)&&ContainsFocus)ToggleVoice();
  if(holdSignal!=null&&holdSignal.WaitOne(0)&&ContainsFocus){
   int key=(int)(VoiceOptions.ParseKey(VoiceOptions.Load().shortcut)&Keys.KeyCode);
   if(key!=0&&(GetAsyncKeyState(key)&0x8000)!=0)ToggleVoice(key);
  }
  if(voiceActive&&!voiceStopping&&voiceHoldKey!=0&&(GetAsyncKeyState(voiceHoldKey)&0x8000)==0){StopVoice();return;}
  if(!voiceActive){
   if(voiceCountdown){TickCountdown(now);return;}
   if(voiceNotice!=null&&unchecked(now-voiceNoticeAt)>6000)ShowVoiceNotice(null);
   return;
  }
  int elapsed=unchecked(now-voiceStart);
  if(voiceStopping){
   if(unchecked(now-voiceStop)>(voiceWorker==null?3000:voiceSettings.recognitionGpu?22000:9000))FinishVoice("识别超时，请重试");
  }else if(!voiceReady){
   if(elapsed>8000)FinishVoice("麦克风启动超时");
  }else if(elapsed>45000){voiceAuto=false;StopVoice();
  }else if(voiceHoldKey==0&&voiceWorker==null&&unchecked(now-voiceLast)>(voiceAccepted.Length==0?9000:2600)){
   StopVoice();
  }
 }
 void ToggleVoice(int holdKey=0){
  // A held shortcut only starts capture. Its release owns the stop transition.
  if(holdKey!=0&&voiceActive&&voiceHoldKey!=0){if(voiceStopping)voiceAuto=false;return;}
  if(voiceActive){StopVoice();return;}
  if(voiceCountdown){CancelCountdown();return;}
  if(closing||submitting||editor.Composing)return;
  voiceHoldKey=holdKey;editor.Focus();BeginVoice(null);
 }
 static SpeechRecognitionEngine CreateRecognizer(){
  foreach(var info in SpeechRecognitionEngine.InstalledRecognizers())
   if(info.Culture.Name=="zh-CN")return new SpeechRecognitionEngine(info);
  return null;
 }
 void PostVoice(int epoch,Action update){
  try{BeginInvoke((Action)(()=>{if(!IsDisposed&&voiceActive&&epoch==voiceEpoch)update();}));}
  catch(InvalidOperationException){}
 }
 // Recognition runs outside the editor. A failed or canceled session never starts a second capture.
 System.Diagnostics.Process voiceWorker;
 async Task StreamVoice(VoiceEngine engine,string wave,int epoch){
  string program=engine.Program;
  var info=new System.Diagnostics.ProcessStartInfo(program,wave==null?"":"\""+Path.GetFullPath(wave)+"\""){
   UseShellExecute=false,CreateNoWindow=true,WorkingDirectory=Path.GetDirectoryName(program),
   RedirectStandardInput=true,RedirectStandardOutput=true
  };
  int device=VoiceDevices.Resolve(voiceSettings.mic);
  if(wave==null&&!string.IsNullOrEmpty(voiceSettings.mic)&&device<0){FinishVoice("所选麦克风已断开");return;}
  if(engine.Model!=null)info.EnvironmentVariables["SO1MATE_VOICE_BACKEND"]=voiceSettings.recognitionGpu?"gpu":"cpu";
  info.EnvironmentVariables["SO1MATE_VOICE_ENGINE"]=engine.Id;
  info.EnvironmentVariables["SO1MATE_VOICE_DEVICE"]=device.ToString();
  info.EnvironmentVariables["SO1MATE_VOICE_MODEL"]=engine.Model==null?"":engine.Model.Folder;
  info.EnvironmentVariables["SO1MATE_VOICE_HOLD"]=voiceHoldKey==0?"0":"1";
  info.EnvironmentVariables["SO1MATE_VOICE_METER"]="0";
  using(var child=System.Diagnostics.Process.Start(info)){
   if(child==null)throw new InvalidOperationException();
   voiceWorker=child;
   try{
    if(wave==null&&!ContainsFocus){CancelVoice();return;}
    child.StandardInput.WriteLine("START");
    child.StandardInput.Flush();
    while(epoch==voiceEpoch&&voiceActive){
     string line=await child.StandardOutput.ReadLineAsync();
     if(epoch!=voiceEpoch||!voiceActive||IsDisposed)return;
     if(line==null||line.Length>65536)break;
     if(line=="READY"){
      if(voiceReady)continue;
      voiceReady=true;voiceStart=Environment.TickCount;UpdateControls();continue;
     }
     if(engine.Model!=null&&(line=="BACKEND CPU"||line=="BACKEND CUDA"||line=="BACKEND FALLBACK")){
      string result=line.Substring(8);
      recognitionDevice=result=="CUDA"?" · GPU":result=="CPU"?" · CPU":" · 已回退 CPU";
      try{Directory.CreateDirectory(VoiceOptions.Home);File.WriteAllText(VoiceOptions.BackendFile,result);}catch(Exception){}
      UpdateControls();continue;
     }
     if(line.StartsWith("LEVEL ")){
      int.TryParse(line.Substring(6),out voiceLevel);voiceButton.Invalidate();continue;
     }
     if(line=="SILENT"){FinishVoice(null);return;}
     if(line=="MIC"){FinishVoice("请检查麦克风和权限");return;}
     if(line.StartsWith("ERROR"))break;
     int split=line.IndexOf(' ');
     if(split<0)continue;
     string text=System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(line.Substring(split+1)));
     if(line.StartsWith("DRAFT ")){voicePartial=text;ShowTranscript();}
     if(line.StartsWith("FINAL ")||line.StartsWith("LIMIT ")){
      voiceAccepted=text;
      FinishVoice(line.StartsWith("LIMIT ")?"已到时，请核对后发送":null);return;
     }
    }
    if(epoch==voiceEpoch&&voiceActive)FinishVoice("本地语音组件异常");
   }finally{
    if(voiceWorker==child)voiceWorker=null;
    try{child.StandardInput.Close();}catch(IOException){}catch(ObjectDisposedException){}
   }
  }
 }
 void EndVoiceWorker(){
  var worker=voiceWorker;voiceWorker=null;
  if(worker==null)return;
  try{worker.StandardInput.Close();}catch(IOException){}catch(InvalidOperationException){}
 }
 // Wave input is used only by the isolated desktop chat verification.
 async void BeginVoice(string wave){
  if(voiceActive||closing||IsDisposed)return;
  voiceSettings=VoiceOptions.Load();
  if(!voiceSettings.enabled)return;
  int epoch=++voiceEpoch;
  voiceOriginal=editor.Text;voiceCaret=editor.SelectionStart+editor.SelectionLength;
  voiceAuto=voiceOriginal.Length==0&&!state.waiting&&ResidentTray.AutoVoiceSend();
  pendingUnclear=false;voiceRejected=false;voiceCountdown=false;
  acceptedRecording=0;voiceStartedTicks=DateTime.UtcNow.Ticks;
  recognitionDevice="";
  voiceActive=true;voiceReady=voiceStopping=false;
  voiceStart=voiceLast=Environment.TickCount;
  voicePartial=voiceAccepted="";voiceNotice=null;voiceLevel=0;
  SyncVoiceCapture();
  editor.ReadOnly=true;editor.BackColor=Paper;UpdateControls();
  SpeechRecognitionEngine engine=null;
  try{
   var selected=VoiceEngine.Resolve(voiceSettings.engine);
   if(selected==null){FinishVoice("请检查语音模块");return;}
   if(selected.Id.StartsWith("external."))voiceAuto=false;
   if(selected.Program!=null){await StreamVoice(selected,wave,epoch);return;}
   engine=await Task.Run(()=>{
    var r=CreateRecognizer();
    if(r==null)return null;
    try{
     r.LoadGrammar(new DictationGrammar());
     r.EndSilenceTimeout=TimeSpan.FromMilliseconds(550);
     r.EndSilenceTimeoutAmbiguous=TimeSpan.FromMilliseconds(950);
     return r;
    }catch{r.Dispose();throw;}
   });
   if(epoch!=voiceEpoch||!voiceActive||IsDisposed){if(engine!=null)engine.Dispose();return;}
   if(engine==null){FinishVoice("请安装中文语音识别包");return;}
   recognizer=engine;
   engine.AudioStateChanged+=(s,e)=>PostVoice(epoch,()=>voiceLast=Environment.TickCount);
   engine.AudioLevelUpdated+=(s,e)=>PostVoice(epoch,()=>{voiceLevel=e.AudioLevel;if(engine.AudioState==AudioState.Speech)voiceLast=Environment.TickCount;voiceButton.Invalidate();});
   engine.SpeechDetected+=(s,e)=>PostVoice(epoch,()=>voiceLast=Environment.TickCount);
   engine.SpeechHypothesized+=(s,e)=>PostVoice(epoch,()=>{
    voiceLast=Environment.TickCount;voicePartial=e.Result.Text;ShowTranscript();
   });
   engine.SpeechRecognized+=(s,e)=>PostVoice(epoch,()=>{
    voiceLast=Environment.TickCount;voiceAccepted+=e.Result.Text;voicePartial="";ShowTranscript();
   });
   engine.SpeechRecognitionRejected+=(s,e)=>PostVoice(epoch,()=>{voiceRejected=true;voicePartial="";ShowTranscript();});
   engine.RecognizeCompleted+=(s,e)=>PostVoice(epoch,()=>FinishVoice(e.Error==null?null:"识别中断，请重试"));
   if(wave==null){
    if(!ContainsFocus){CancelVoice();return;}
    engine.SetInputToDefaultAudioDevice();
   }else engine.SetInputToWaveFile(wave);
   engine.RecognizeAsync(RecognizeMode.Multiple);
   voiceReady=true;voiceStart=voiceLast=Environment.TickCount;UpdateControls();
  }catch(Exception){
   if(epoch==voiceEpoch&&voiceActive)FinishVoice("请检查语音组件或麦克风");
  }
 }
 void ShowTranscript(){
  string heard=voiceAccepted+voicePartial;
  editor.Text=voiceOriginal.Insert(voiceCaret,heard);
  editor.Select(voiceCaret+heard.Length,0);
  editor.ScrollToCaret();
 }
 void StopVoice(){
  if(!voiceActive||voiceStopping)return;
  if(!voiceReady){CancelVoice();return;}
  voiceStopping=true;voiceStop=Environment.TickCount;UpdateControls();
  if(voiceWorker!=null){
   try{voiceWorker.StandardInput.WriteLine("STOP");voiceWorker.StandardInput.Flush();}
   catch(IOException){FinishVoice("语音组件已断开");}catch(InvalidOperationException){FinishVoice("语音组件已退出");}
   return;
  }
  try{recognizer.RecognizeAsyncStop();}
  catch(InvalidOperationException){FinishVoice("请核对文字后发送");}
 }
 void CancelVoice(){
  voiceAccepted="";FinishVoice("已取消语音输入");
 }
 void ReleaseRecognizer(){
  EndVoiceWorker();
  var r=recognizer;recognizer=null;
  if(r==null)return;
  try{r.RecognizeAsyncCancel();}catch(InvalidOperationException){}
  r.Dispose();
 }
 void FinishVoice(string notice){
  if(!voiceActive)return;
  pendingUnclear=notice==null&&(voiceRejected||string.IsNullOrWhiteSpace(voiceAccepted));
  acceptedRecording=notice==null&&!pendingUnclear&&voiceOriginal.Length==0?voiceStartedTicks:0;
  voiceHoldKey=0;voiceActive=voiceStopping=voiceReady=false;voiceEpoch++;
  ReleaseRecognizer();
  editor.ReadOnly=false;voicePartial="";ShowTranscript();
  SyncVoiceCapture();
  if(ContainsFocus)editor.Focus();
  if(notice==null&&voiceAuto&&!voiceRejected&&!string.IsNullOrWhiteSpace(voiceAccepted)&&ContainsFocus){
   voiceCountdown=true;countdownAt=Environment.TickCount;TickCountdown(countdownAt);return;
  }
  ShowVoiceNotice(notice??(voiceAccepted.Length==0?"没听清，再试一次":"可修改 · Enter 发送"));
 }
}
