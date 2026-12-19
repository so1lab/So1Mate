using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;
using Mori;

internal sealed partial class ResidentTray {
 // Only claim the selected combination, never install a keyboard hook.
 sealed class VoiceShortcut : NativeWindow,IDisposable {
  [DllImport("user32.dll",SetLastError=true)] static extern bool RegisterHotKey(IntPtr window,int id,uint modifiers,uint key);
  [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr window,int id);
  readonly Action pressed;
  bool registered;
  public VoiceShortcut(Action action){
   pressed=action;
   CreateHandle(new CreateParams{Parent=new IntPtr(-3)});
  }
  public bool Bind(string mode){
   if(registered){UnregisterHotKey(Handle,7);registered=false;}
   if(mode=="off")return true;
   Keys key=VoiceOptions.ParseKey(mode);
   uint mods=(uint)(((key&Keys.Alt)!=0?1:0)|((key&Keys.Control)!=0?2:0)|((key&Keys.Shift)!=0?4:0));
   registered=key!=Keys.None&&RegisterHotKey(Handle,7,0x4000u|mods,(uint)(key&Keys.KeyCode));
   return registered;
  }
  protected override void WndProc(ref Message message){
   if(message.Msg==0x0312&&message.WParam.ToInt32()==7&&registered){pressed();return;}
   base.WndProc(ref message);
  }
  public void Dispose(){Bind("off");DestroyHandle();}
 }
 VoiceShortcut voiceShortcut;
 bool requestingVoice,voiceClosed;
 static readonly string[] VoiceModes={"Ctrl + Alt + Space","F8","off"};
 readonly ToolStripMenuItem[] voiceChoices=new ToolStripMenuItem[3];
 ToolStripMenuItem voiceRoot,voiceAutoMenu;
 string boundMode;
 internal static bool AutoVoiceSend(){var o=VoiceOptions.Load();return o.enabled&&o.auto;}
 internal static string VoiceSignalName(string name){return @"Local\So1Mate.Voice."+name;}
 void SetupVoiceMenu(){
  var root=voiceRoot=new ToolStripMenuItem("语音输入");
  root.DropDownItems.Add("开始 / 停止听写",null,(s,e)=>RequestVoice());
  root.DropDownItems.Add(new ToolStripSeparator());
  string[] labels={"Ctrl + Alt + 空格","F8","关闭全局快捷键"};
  for(int i=0;i<labels.Length;i++){
   int index=i;
   voiceChoices[i]=new ToolStripMenuItem(labels[i],null,(s,e)=>BindVoice(index));
   root.DropDownItems.Add(voiceChoices[i]);
  }
  root.DropDownItems.Add(new ToolStripSeparator());
  var auto=voiceAutoMenu=new ToolStripMenuItem("听写后自动发送（预览 3 秒）"){Checked=AutoVoiceSend()};
  auto.Click+=(s,e)=>{
   try{
    var o=VoiceOptions.Load();o.auto=!auto.Checked;o.Save();auto.Checked=o.auto;
   }catch(Exception){icon.ShowBalloonTip(3000,"语音输入","无法保存发送设置，已保留原来的选择。",ToolTipIcon.Info);}
  };
  root.DropDownItems.Add(auto);
  menu.Items.Add(root);
  voiceShortcut=new VoiceShortcut(()=>RequestVoice(true));
  checkOwner.Tick+=(s,e)=>RefreshVoiceBinding();
  RefreshVoiceBinding();
 }
 void BindVoice(int index){
  var o=VoiceOptions.Load();o.shortcut=VoiceModes[index];
  try{o.Save();RefreshVoiceBinding();}catch(Exception){icon.ShowBalloonTip(3000,"语音输入","无法保存快捷键。",ToolTipIcon.Info);}
 }
 void RefreshVoiceBinding(){
  if(voiceClosed)return;
  var o=VoiceOptions.Load();
  voiceRoot.Enabled=o.enabled;
  voiceAutoMenu.Checked=o.auto;
  voiceAutoMenu.Text="听写后自动发送（预览 "+o.delay+" 秒）";
  string mode=o.enabled?o.shortcut:"off";
  if(mode==boundMode)return;
  boundMode=mode;
  bool registered=voiceShortcut.Bind(mode);
  for(int i=0;i<voiceChoices.Length;i++)voiceChoices[i].Checked=registered&&VoiceModes[i]==mode;
  voiceRoot.Text=!registered?"语音输入 · 快捷键被占用":mode=="off"?"语音输入":"语音输入 · "+mode;
  if(!registered){
   Action warn=()=>icon.ShowBalloonTip(3500,"语音快捷键被占用","可在「能力与扩展 → 语音交互」重新设置。",ToolTipIcon.Info);
   if(icon!=null)warn();
   else {EventHandler handler=null;handler=(s,e)=>{Application.Idle-=handler;if(!voiceClosed)warn();};Application.Idle+=handler;}
  }
 }
 static bool SignalEditor(string name){
  System.Threading.EventWaitHandle signal;
  if(!System.Threading.EventWaitHandle.TryOpenExisting(name,out signal))return false;
  using(signal)return signal.Set();
 }
 async void RequestVoice(bool fromKey=false){
  var options=VoiceOptions.Load();
  if(!options.enabled||requestingVoice||voiceClosed)return;
  requestingVoice=true;
  try{
   string name=VoiceSignalName(pipe)+(fromKey&&options.hold?".hold":"");
   // The open editor checks focus and the held key itself. No second round trip through the host.
   if(fromKey&&SignalEditor(name))return;
   AllowSetForegroundWindow(owner);
   var result=await Task.Run(()=>NativePipe.Request<ControlSnapshot>(pipe,new ControlRequest{action="desktop_open_chat"}));
   if(voiceClosed)return;
   if(result==null||!result.ok)throw new InvalidOperationException();
   // The editor process can still be starting. Never queue a request for a later window.
   for(int i=0;i<35&&!voiceClosed;i++){
    if(SignalEditor(name))return;
    await Task.Delay(55);
   }
   if(!voiceClosed)throw new TimeoutException();
  }catch(Exception){
   if(!voiceClosed)icon.ShowBalloonTip(3000,"语音输入","暂时无法打开输入框。请退出专注，等角色站稳后再试。",ToolTipIcon.Info);
  }finally{requestingVoice=false;}
 }
 void DisposeVoiceMenu(){
  voiceClosed=true;
  if(voiceShortcut!=null)voiceShortcut.Dispose();
 }
}
