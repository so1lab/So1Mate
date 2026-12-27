using System;
using System.Drawing;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

internal sealed partial class ManagerForm {
 CancellationTokenSource voiceTransfer;
 Process meter;
 Label voiceProgress;
 SpeechStrip speechStrip;
 Button previewSpeech,stopSpeech;
 bool speechSaveError;
 // Only repaint the status line, never rebuild the form on each elapsed second.
 sealed class SpeechStrip : Control {
  static readonly Font TitleFont=Face(9,true),BodyFont=Face(9);
  string title,detail,elapsed;
  Color fill,accent;
  internal SpeechStrip(){
   SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer,true);
   BackColor=Paper;TabStop=false;AccessibleRole=AccessibleRole.StatusBar;
  }
  internal void Display(string name,string note,string clock,int mode){
   if(title==name&&detail==note&&elapsed==clock)return;
   title=name;detail=note;elapsed=clock;
   fill=mode==1?MintPaper:mode==2?Tint:mode==3?Color.FromArgb(255,230,221):RailPaper;
   accent=mode==1?Color.FromArgb(38,111,84):mode==2?Color.FromArgb(150,78,24):mode==3?Alert:Muted;
   AccessibleName=title+" "+detail+" "+elapsed;Invalidate();
  }
  protected override void OnPaint(PaintEventArgs e){
   if(Width<60||title==null)return;
   var g=e.Graphics;g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
   using(var path=Rounded(new RectangleF(0,0,Width-1,Height-1),9))
   using(var brush=new SolidBrush(fill))g.FillPath(brush,path);
   using(var dot=new SolidBrush(accent))g.FillEllipse(dot,14,(Height-8)/2,8,8);
   int divider=34+TextRenderer.MeasureText(title,TitleFont).Width;
   int reserve=string.IsNullOrEmpty(elapsed)?12:TextRenderer.MeasureText(elapsed,BodyFont).Width+18;
   TextRenderer.DrawText(g,title,TitleFont,new Rectangle(28,0,divider-28,Height),accent,PaintedText);
   TextRenderer.DrawText(g,detail,BodyFont,new Rectangle(divider+6,0,Math.Max(0,Width-reserve-divider-6),Height),Muted,PaintedText);
   if(elapsed!="")TextRenderer.DrawText(g,elapsed,BodyFont,new Rectangle(Width-reserve,0,reserve-12,Height),accent,PaintedText|TextFormatFlags.Right);
  }
 }
 void UpdateSpeechStatus(){
  if(!InVoice||speechStrip==null||speechStrip.IsDisposed)return;
  string phase=speechSaveError?"error":state.speechPhase;
  string title,detail,clock="";int mode=0;
  bool loading=phase=="starting"||phase=="model"||phase=="alignment"||phase=="priming";
  bool busy=phase=="warmup"||phase=="synthesis"||phase=="buffering"||phase=="preview"||phase=="playing";
  switch(phase){
   case "starting":title="启动中";detail="正在准备本地语音引擎";mode=2;break;
   case "model":title="加载中";detail=state.speechSeconds>=25?"正在加载模型，首次读取较慢，请稍候":"正在加载 Qwen3-TTS 模型";mode=2;break;
   case "alignment":title="定位中";detail="正在准备语音和动作同步";mode=2;break;
   case "priming":title="后台预热";detail="正在准备声线，预热不会播放声音";mode=2;break;
   case "warmup":title="预热中";detail="正在准备首次发声";mode=2;break;
   case "synthesis":title="合成中";detail="正在生成声音";mode=2;break;
   case "buffering":title="缓冲中";detail="正在准备下一段声音";mode=2;break;
   case "preview":title="试听中";detail="正在播放所选声线";mode=1;break;
   case "playing":title="说话中";detail=(string.IsNullOrEmpty(state.speechDetail)?"正在播放回复":state.speechDetail)+" · 按听写键可打断";mode=1;break;
   case "finished":title="试听结束";detail="可以切换声线再听一次";mode=1;break;
   case "stopped":title="已停止";detail="可以重新试听";break;
   case "listening":title="听写中";detail="请先结束听写，再试听";mode=2;break;
   case "ready":title="已就绪";detail="语音模型已就绪，可以试听";mode=1;break;
   case "standby":title="待机中";detail="下次说话时自动加载模型";break;
   case "off":title="已关闭";detail="仍可单独试听声音";break;
   case "error":title="语音不可用";detail=speechSaveError?"设置保存失败，请检查本机目录。":state.speechDetail;mode=3;break;
   default:title="等待连接";detail="正在获取语音状态";break;
  }
  if(loading||phase=="warmup"||phase=="synthesis"||phase=="buffering")clock="已等待 "+state.speechSeconds+" 秒";
  speechStrip.Display(title,detail??"",clock,mode);
  previewSpeech.Enabled=!busy&&phase!="listening";
  stopSpeech.Enabled=busy||loading;
 }
 void SaveSpeech(Action<VoiceOptions> change){
  try{
   var o=VoiceOptions.Load();change(o);o.Save();voiceStamp=VoiceStamp();
   speechSaveError=false;Send("speech_reload");
  }catch(Exception){speechSaveError=true;UpdateSpeechStatus();}
 }
 string voiceMessage="";
 long voiceStamp;
 static long VoiceStamp(){
  try{return File.GetLastWriteTimeUtc(VoiceOptions.SettingsFile).Ticks;}catch(Exception){return 0;}
 }
 void CheckVoiceChanges(){
  if(InVoice&&voiceProgress!=null&&meter==null&&voiceTransfer==null&&VoiceStamp()!=voiceStamp)Render();
 }
 bool InVoice {get{return !IsDisposed&&page==AbilitiesPage&&capabilityTab==2;}}
 void CloseVoiceView(){
  voiceProgress=null;speechStrip=null;previewSpeech=stopSpeech=null;speechSaveError=false;
  var running=meter;meter=null;
  if(running!=null)try{running.StandardInput.Close();}catch(Exception){}
 }
 void VoiceReport(string message){
  voiceMessage=message;
  if(voiceProgress!=null&&!voiceProgress.IsDisposed)voiceProgress.Text=message;
 }
 void SaveVoice(Action<VoiceOptions> change,bool refresh=false){
  try{
   var o=VoiceOptions.Load();change(o);o.Save();voiceStamp=VoiceStamp();
   VoiceReport("");
  }catch(Exception){VoiceReport("设置保存失败，请检查本机目录。");refresh=true;}
  if(refresh&&InVoice)Render();
 }
 void VoicePage(){
  voiceStamp=VoiceStamp();
  var o=VoiceOptions.Load();
  var engines=VoiceEngine.List();
  var current=VoiceEngine.Resolve(o.engine);
  var top=Card("语音输入",246,true);
  var enable=Toggle(top,"启用听写",o.enabled,top.Width-140,12,118);
  enable.Anchor=AnchorStyles.Top|AnchorStyles.Right;
  enable.CheckedChanged+=(s,e)=>SaveVoice(x=>x.enabled=enable.Checked,true);
  string summary=!o.enabled?"已关闭麦克风输入，键盘聊天仍可用。":current==null?"上次选择的模块不可用，请重新选择。":
   current.Id.StartsWith("external.")?"外部模块运行时拥有本机程序权限，请仅使用可信来源。":
   "正在使用 "+current.Title+"   ·   按键开始听写，文字显示在角色旁。";
  Description(top,summary,45,23);
  var names=new[]{"自动选择（优先 X-ASR）"}.Concat(engines.Select(x=>x.Title)).ToArray();
  var engine=Choice(top,"识别引擎",20,78,197,names,o.engine=="auto"||current==null?names[0]:current.Title);
  if(current==null)engine.SelectedIndex=-1;
  engine.SelectedIndexChanged+=(s,e)=>{
   if(engine.SelectedIndex<0)return;
   var id=engine.SelectedIndex==0?"auto":engines[engine.SelectedIndex-1].Id;
   if(id.StartsWith("external.")&&MessageBox.Show(this,"此模块可以读取麦克风并以本机用户权限运行。仅在你信任其来源时启用。","启用外部语音模块",MessageBoxButtons.YesNo,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)!=DialogResult.Yes){Render();return;}
   SaveVoice(x=>x.engine=id,true);
  };
  var devices=new[]{"系统默认麦克风"}.Concat(VoiceDevices.Names()).ToArray();
  bool windows=current==null||current.Id=="windows";
  var mic=Choice(top,windows?"麦克风 · Windows 跟随系统":"麦克风",232,78,top.Width-369,devices,windows?devices[0]:o.mic);
  mic.Anchor=AnchorStyles.Left|AnchorStyles.Right|AnchorStyles.Top;mic.Enabled=!windows&&o.enabled;
  if(!windows&&!string.IsNullOrEmpty(o.mic)&&Array.IndexOf(devices,o.mic)<0)mic.SelectedIndex=-1;
  mic.SelectedIndexChanged+=(s,e)=>SaveVoice(x=>x.mic=mic.SelectedIndex<=0?"":mic.Text);
  Button test=null;
  test=At(top,"测试音量",top.Width-122,99,()=>TestVoiceMic(test,windows?"":VoiceOptions.Load().mic),false,98);
  test.Anchor=AnchorStyles.Top|AnchorStyles.Right;
  test.Enabled=o.enabled&&File.Exists(VoiceEngine.Worker);
  bool builtin=current!=null&&current.Model!=null;
  var backend=Choice(top,"本地识别后端",20,155,197,new[]{"CPU（推荐）","GPU 优先 · CUDA"},o.recognitionGpu?"GPU 优先 · CUDA":"CPU（推荐）");
  backend.Enabled=builtin&&o.enabled;
  backend.SelectedIndexChanged+=(s,e)=>SaveVoice(x=>x.recognitionGpu=backend.SelectedIndex==1,true);
  var backendNote=Description(top,!builtin?"当前引擎自行管理识别后端。":
   !o.recognitionGpu?"短句听写推荐 CPU，语音输出独立运行。":
   !File.Exists(Path.Combine(Path.GetDirectoryName(VoiceEngine.Worker),"Cuda","So1MateVoice.exe"))?"未安装 CUDA 组件，将使用 CPU。":
   "需要 NVIDIA 显卡，启动较慢，失败自动回退。",157,25);
  backendNote.Width-=212;backendNote.Left+=212;
  var recent=Description(top,builtin?VoiceOptions.LastBackend():"切换到本地模型后可选。",187,26);
  recent.Width-=212;recent.Left+=212;
  var output=Card("语音输出",266);
  var speak=Toggle(output,"回复时开口",o.speechEnabled,output.Width-140,12,118);
  speak.Anchor=AnchorStyles.Top|AnchorStyles.Right;
  speak.CheckedChanged+=(s,e)=>{SaveSpeech(x=>x.speechEnabled=speak.Checked);};
  Description(output,"Qwen3-TTS 1.7B  ·  本地合成，口型跟随声音。首次加载需等待，按听写键可打断。",45,28);
  var ids=new[]{"Spark","Mochi","Soda","Vivian","Serena"};
  var tones=new[]{"小星 · 元气少女","糯米 · 软甜少女","汽水 · 俏皮少女","Vivian · 明快","Serena · 柔和"};
  int index=Array.IndexOf(ids,o.speechSpeaker);
  var voice=Choice(output,"角色声音",20,80,190,tones,tones[index<0?0:index]);
  voice.SelectedIndexChanged+=(s,e)=>{
   if(voice.SelectedIndex<0)return;
   SaveSpeech(x=>x.speechSpeaker=ids[voice.SelectedIndex]);
  };
  var levels=new[]{"25%","45%","65%","85%","100%"};
  var volume=Choice(output,"音量",225,80,110,levels,o.speechVolume+"%");
  volume.SelectedIndexChanged+=(s,e)=>{if(volume.SelectedIndex>=0){SaveSpeech(x=>x.speechVolume=int.Parse(volume.Text.TrimEnd('%')));}};
  var modes=new[]{"smart","resident","eco"};
  var labels=new[]{"智能释放","始终常驻","节省显存"};
  var notes=new[]{"启动时预热。空闲 15 分钟或显存紧张时释放。","启动时预热。开启语音期间持续占用显存，关闭语音即可释放。","需要说话时才加载。空闲 30 秒后释放，再次开口需要等待。"};
  int selected=Math.Max(0,Array.IndexOf(modes,o.speechResidency));
  var mode=Choice(output,"模型驻留",351,80,160,labels,labels[selected]);
  var note=Description(output,notes[selected],143,24);
  mode.SelectedIndexChanged+=(s,e)=>{
   if(mode.SelectedIndex<0)return;
   note.Text=notes[mode.SelectedIndex];
   SaveSpeech(x=>x.speechResidency=modes[mode.SelectedIndex]);
  };
  var auditions=new[]{"neutral","happy","mischievous","shy","gentle"};
  var audition=new PaperChoice{AccessibleName="试听语气",DropDownStyle=ComboBoxStyle.DropDownList,Font=Face(9),IntegralHeight=false,DropDownHeight=190};
  AddThemeChoices(audition);
  Place(output,audition,20,170,151,32);
  audition.Items.AddRange(new object[]{"日常问候","得意 · 扫雷","吐槽 · 最终版","心虚 · 偷吃","关心 · 休息"});
  audition.SelectedIndex=0;
  previewSpeech=At(output,"试听声音",187,171,()=>Send("speech_preview",auditions[Math.Max(0,audition.SelectedIndex)]),true,109);
  stopSpeech=At(output,"停止",309,171,()=>Send("speech_stop"),false,82);
  speechStrip=Place(output,new SpeechStrip(),20,213,output.Width-40,37);
  speechStrip.Anchor=AnchorStyles.Top|AnchorStyles.Left|AnchorStyles.Right;
  var usage=Card("说话与发送",146);
  var hotkeys=new[]{"Ctrl + Alt + Space","F8","F9","F10","Ctrl + Shift + V","关闭全局快捷键"}.ToList();
  string active=o.shortcut=="off"?hotkeys.Last():o.shortcut;
  if(!hotkeys.Contains(active))hotkeys.Insert(0,active);
  var key=Choice(usage,"全局快捷键",20,49,177,hotkeys,active);
  key.SelectedIndexChanged+=(s,e)=>SaveVoice(x=>x.shortcut=key.Text==hotkeys.Last()?"off":key.Text);
  key.KeyDown+=(s,e)=>{
   if(e.KeyCode==Keys.Escape||e.KeyCode==Keys.Tab)return;
   string value=new KeysConverter().ConvertToInvariantString(e.KeyData);
   if(VoiceOptions.ParseKey(value)==Keys.None)return;
   e.SuppressKeyPress=true;
   if(!key.Items.Contains(value))key.Items.Add(value);
   key.SelectedItem=value;
  };
  var trigger=Choice(usage,"按键方式",212,49,120,new[]{"按一次切换","按住说话"},o.hold?"按住说话":"按一次切换");
  trigger.SelectedIndexChanged+=(s,e)=>SaveVoice(x=>x.hold=trigger.SelectedIndex==1);
  bool external=current!=null&&current.Id.StartsWith("external.");
  var send=Toggle(usage,"自动发送",o.auto&&!external,354,72,111);
  send.Enabled=!external;
  var seconds=Number(usage,"预览秒数",o.delay,1,10,480,49,93);
  seconds.Enabled=o.auto&&!external;
  send.CheckedChanged+=(s,e)=>{seconds.Enabled=send.Checked;SaveVoice(x=>x.auto=send.Checked);};
  seconds.ValueChanged+=(s,e)=>SaveVoice(x=>x.delay=(int)seconds.Value);
  Description(usage,external?"外部引擎必须手动确认文字后发送。":"在快捷键框里直接按组合键可自定义。Esc 取消听写或倒计时，有草稿时需手动发送。",111,21);
  var library=Card("离线语音模型",218);
  var folder=At(library,"打开目录",library.Width-122,10,()=>{
   try{Directory.CreateDirectory(VoiceOptions.Models);Process.Start(new ProcessStartInfo(VoiceOptions.Models){UseShellExecute=true});}
   catch(Exception){VoiceReport("无法打开模型目录。");}
  },false,98);
  folder.Anchor=AnchorStyles.Top|AnchorStyles.Right;
  bool busy=voiceTransfer!=null;
  int y=52;
  foreach(var model in VoiceModel.All){
   bool installed=model.Installed;
   string line=model.Id=="xasr"?"中英混说 · 自动标点":"普通话 · 低占用";
   Place(library,TextLabel(model.Name,11,true),20,y,175,25);
   Place(library,TextLabel(line+"   /   "+model.Size,9,false,Muted),20,y+25,226,22);
   string status=current!=null&&current.Id==model.Id?"使用中":installed?"已安装":Directory.Exists(model.Folder)?"需修复":"未安装";
   Place(library,TextLabel(status,9,true,installed?Color.FromArgb(33,112,84):Muted),library.Width-366,y+12,70,24).Anchor=AnchorStyles.Top|AnchorStyles.Right;
   int left=library.Width-296;
   var run=At(library,installed?"使用":"下载安装",left,y+7,()=>{
    if(installed)SaveVoice(x=>x.engine=model.Id,true);else VoiceAction(model,"download");
   },!installed&&model.Id=="xasr",94);
   run.Enabled=!busy&&status!="使用中"&&File.Exists(VoiceEngine.Worker);
   var local=At(library,installed?"校验":"导入",left+101,y+7,()=>VoiceAction(model,installed?"verify":"import"),false,76);
   var remove=At(library,"卸载",left+184,y+7,()=>VoiceAction(model,"remove"),false,87);
   foreach(var b in new[]{run,local,remove})b.Anchor=AnchorStyles.Top|AnchorStyles.Right;
   local.Enabled=!busy&&File.Exists(VoiceEngine.Worker);remove.Enabled=!busy&&Directory.Exists(model.Folder);
   y+=57;
  }
  if(!File.Exists(VoiceEngine.Worker))voiceMessage="本构建仅含 Windows 听写，请安装带语音模块的桌伴。";
  voiceProgress=Description(library,string.IsNullOrEmpty(voiceMessage)?"模型来自 GitHub，安装后可离线使用。仅发送确认后的文字，不保存录音。":voiceMessage,172,30);
  if(busy){
   voiceProgress.Width-=110;
   At(library,"取消",library.Width-122,170,()=>{if(voiceTransfer!=null)voiceTransfer.Cancel();},false,98).Anchor=AnchorStyles.Top|AnchorStyles.Right;
  }
 }
 async void VoiceAction(VoiceModel model,string action){
  if(voiceTransfer!=null)return;
  string source=null;
  if(action=="import"){
   using(var dialog=new OpenFileDialog{Title="选择 "+model.Archive+".tar.bz2",Filter="原始语音包 (*.tar.bz2)|*.tar.bz2"}){
    if(dialog.ShowDialog(this)!=DialogResult.OK)return;
    source=dialog.FileName;
   }
  }
  if(action=="remove"&&MessageBox.Show(this,"仅移除 "+model.Name+" 的模型文件。当前引擎如受影响将切回自动选择。","卸载离线模型",MessageBoxButtons.OKCancel,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.OK)return;
  var transfer=voiceTransfer=new CancellationTokenSource();
  voiceMessage="正在处理 "+model.Name+"…";Render();
  IProgress<string> progress=new Progress<string>(msg=>{if(voiceTransfer==transfer)VoiceReport(model.Name+" · "+msg);});
  try{
   await Task.Run(()=>{
    if(action=="remove")model.Remove();
    else if(action=="verify"){
     if(!model.Verify())throw new InvalidDataException("校验失败，请卸载后重新安装。");
    }else model.Install(source,progress.Report,transfer.Token);
   });
   if(action=="remove"&&VoiceOptions.Load().engine==model.Id)SaveVoice(x=>x.engine="auto");
   voiceMessage=model.Name+(action=="remove"?" 已卸载":action=="verify"?" 校验通过":" 已安装，自动选择会优先使用 X-ASR。");
  }catch(OperationCanceledException){voiceMessage="已取消安装。";}
   catch(Exception ex){voiceMessage=ex.Message;}
  finally{transfer.Dispose();voiceTransfer=null;if(InVoice)Render();}
 }
 async void TestVoiceMic(Button button,string mic){
  if(meter!=null)return;
  int id=VoiceDevices.Resolve(mic);
  if(!string.IsNullOrEmpty(mic)&&id<0){VoiceReport("所选麦克风已断开。");return;}
  var start=new ProcessStartInfo(VoiceEngine.Worker){UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,RedirectStandardOutput=true};
  start.EnvironmentVariables["SO1MATE_VOICE_METER"]="1";
  start.EnvironmentVariables["SO1MATE_VOICE_DEVICE"]=id.ToString();
  button.Enabled=false;
  try{
   using(var p=Process.Start(start)){
    meter=p;p.StandardInput.WriteLine("START");p.StandardInput.Flush();
    int peak=0;
    for(;;){
     var line=await p.StandardOutput.ReadLineAsync();
     if(meter!=p)return;
     if(line==null)break;
     if(line.StartsWith("LEVEL ")){
      int level=int.Parse(line.Substring(6));peak=Math.Max(peak,level);
      button.Text="音量 "+level+"%";
     }
    }
    VoiceReport(peak>0?"测试完成 · 峰值 "+peak+"%   未保存录音":"未检测到声音，请检查麦克风及系统权限。");
   }
  }catch(Exception){if(!button.IsDisposed)VoiceReport("麦克风测试失败。");}
  finally{if(!button.IsDisposed){button.Text="测试音量";button.Enabled=true;meter=null;}}
 }
}
