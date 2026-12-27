using System;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;
using Mori;

internal sealed partial class ManagerForm {
 DisplayProfile displayDraft;
 Label displayMeasured,displayMode,displaySurface;

 void ClearDisplayControls(){loadPanel=null;voiceLoad=null;displayMeasured=displayMode=displaySurface=null;}

 int displayTab;
 void DisplayPage(){
  PageTabs(new[]{"显示与性能","直播模式"},displayTab,index=>{displayTab=index;stack.AutoScrollPosition=new System.Drawing.Point(0,0);Render();});
  if(displayTab==1){BroadcastPage();return;}
  var current=displayDraft??DisplayProfile.Normalize(state.settings.display);
  var status=Card("当前桌面渲染",116,true);
  status.Margin=new Padding(0,0,0,10);
  displayMeasured=Place(status,TextLabel("— FPS",20,true),20,44,191,37);
  displayMeasured.AccessibleName="实时帧率";
  displayMode=Place(status,TextLabel("",10,true),222,46,status.Width-244,29);
  displayMode.Anchor=AnchorStyles.Left|AnchorStyles.Right|AnchorStyles.Top;
  displaySurface=Description(status,"",84,22);

  var usage=Card("本机资源",143);
  usage.Margin=new Padding(0,0,0,10);
  loadPanel=Place(usage,new ResourceMeter(),20,44,usage.Width-40,55);
  loadPanel.Anchor=AnchorStyles.Top|AnchorStyles.Left|AnchorStyles.Right;
  hardwareName=Place(usage,TextLabel("正在读取硬件…",9,false,Muted),150,14,usage.Width-173,24);
  hardwareName.TextAlign=System.Drawing.ContentAlignment.MiddleRight;
  hardwareName.Anchor=AnchorStyles.Top|AnchorStyles.Left|AnchorStyles.Right;
  voiceLoad=Description(usage,"",105,24);
  SampleHardware();
  var pace=Card("帧率与同步",141);
  pace.Margin=new Padding(0,0,0,10);
  var sync=Choice(pace,"同步方式",20,46,162,new[]{"自选帧率","垂直同步"},current.sync?"垂直同步":"自选帧率");
  var fps=Choice(pace,"目标帧率",198,46,140,DisplayProfile.FrameRates.Select(value=>value+" FPS"),current.targetFps+" FPS");
  var idle=Choice(pace,"空闲渲染上限",354,46,155,DisplayProfile.IdleLimits.Select(value=>value==0?"关闭":value+" FPS"),current.idleFps==0?"关闭":current.idleFps+" FPS");
  sync.AccessibleName="同步方式";fps.AccessibleName="目标帧率";idle.AccessibleName="空闲渲染上限";
  Description(pace,"垂直同步跟随屏幕刷新率。空闲限帧在拖拽、对话和播放动作时暂停。",109,21);

  var image=Card("画面质量",255);
  image.Margin=new Padding(0,0,0,10);
  var aa=Choice(image,"抗锯齿",20,46,162,DisplayProfile.SampleCounts.Select(value=>value==0?"关闭":value+"× MSAA"),current.msaa==0?"关闭":current.msaa+"× MSAA");
  aa.AccessibleName="抗锯齿";
  var light=Number(image,"全局主光倍率 (%)",current.lightPercent,DisplayProfile.MinLight,DisplayProfile.MaxLight,198,46,140);
  light.AccessibleName="全局主光倍率";
  var modes=new[]{"仅互动时","关闭","始终显示"};
  var shadow=Choice(image,"接触阴影",354,46,155,modes,modes[current.shadowMode]);
  shadow.AccessibleName="接触阴影";
  var renders=new[]{"原版","柔光增强"};
  var render=Choice(image,"角色渲染",20,113,162,renders,renders[current.enhancedAvatar?1:0]);
  var note=Place(image,TextLabel("柔光增强仅用于守一大肥鱼。开启 MSAA 可改善发丝、眉睫等细节。",9,false,Muted),198,124,image.Width-220,48);
  note.Anchor=AnchorStyles.Top|AnchorStyles.Left|AnchorStyles.Right;
  Description(image,"主光倍率会叠加到各模型自己的亮度设置。",176,22);
  var message=Place(image,TextLabel(displayDraft==null?"":"有未应用的更改。",9,false,Muted),289,206,image.Width-309,34);
  message.Anchor=AnchorStyles.Left|AnchorStyles.Right|AnchorStyles.Top;
  Func<DisplayProfile> read=()=>new DisplayProfile{
   targetFps=DisplayProfile.FrameRates[fps.SelectedIndex],idleFps=DisplayProfile.IdleLimits[idle.SelectedIndex],
   enhancedAvatar=render.SelectedIndex==1,shadowMode=shadow.SelectedIndex,msaa=DisplayProfile.SampleCounts[aa.SelectedIndex],lightPercent=(int)light.Value,sync=sync.SelectedIndex==1
  };
  Button apply=null;
  apply=At(image,"应用显示设置",20,206,async ()=>{
   var submitted=displayDraft??read();
   if(await SaveFrom(apply,message,new ControlRequest{action="display",display=submitted})){
    if(ReferenceEquals(displayDraft,submitted))displayDraft=null;
    else if(displayDraft!=null&&!apply.IsDisposed)message.Text="还有未应用的更改。";
   }
  },true,136);
  MarkGuide(sync,"sync");MarkGuide(fps,"fps");MarkGuide(idle,"idle");
  MarkGuide(aa,"aa");MarkGuide(light,"light");MarkGuide(apply,"apply");
  var defaults=At(image,"恢复默认",167,206,()=>{
   var value=new DisplayProfile();
   sync.SelectedIndex=value.sync?1:0;
   fps.SelectedIndex=Array.IndexOf(DisplayProfile.FrameRates,value.targetFps);
   idle.SelectedIndex=Array.IndexOf(DisplayProfile.IdleLimits,value.idleFps);
   aa.SelectedIndex=Array.IndexOf(DisplayProfile.SampleCounts,value.msaa);
   render.SelectedIndex=value.enhancedAvatar?1:0;light.Value=value.lightPercent;shadow.SelectedIndex=value.shadowMode;
   displayDraft=value;
   message.Text="默认值已填入，应用后生效。";message.ForeColor=Muted;
  },false,107);
  MarkGuide(defaults,"reset");
  defaults.AccessibleName="恢复默认显示设置";
  EventHandler changed=(sender,eventArgs)=>{
   fps.Enabled=sync.SelectedIndex==0;
   displayDraft=read();
   message.Text="有未应用的更改。";message.ForeColor=Muted;
  };
  sync.SelectedIndexChanged+=changed;fps.SelectedIndexChanged+=changed;idle.SelectedIndexChanged+=changed;
  render.SelectedIndexChanged+=changed;aa.SelectedIndexChanged+=changed;shadow.SelectedIndexChanged+=changed;light.ValueChanged+=changed;
  fps.Enabled=sync.SelectedIndex==0;
 }

 void UpdateDisplayUI(){
  UpdateBroadcastUI();
  var live=state.displayRuntime;
  if(displayMeasured==null||live==null)return;
  if(voiceLoad!=null)voiceLoad.Text=live.voiceReady?
   (live.voiceFirstMs>0?"本地语音  ·  最近合成首包 "+live.voiceFirstMs+" ms  ·  "+live.voiceFrames+" 帧 / 包  ·  缓冲中断 "+live.voiceUnderruns+" 次":
   "本地语音已就绪  ·  合成后显示首包耗时"):"本地语音未就绪  ·  合成后显示首包耗时";
  displayMeasured.Text=live.fps>0?live.fps.ToString("0.0",CultureInfo.CurrentCulture)+" FPS":"— FPS";
  string mode=live.renderInterval>1?"空闲限帧":live.synced?"垂直同步":"自选帧率";
  displayMode.Text=mode+"  ·  当前目标 "+live.targetFps+" FPS";
  displaySurface.Text=live.width+" × "+live.height+
   (live.refreshRate>0?"  ·  屏幕 "+live.refreshRate.ToString("0.#",CultureInfo.CurrentCulture)+" Hz":"")+
   "  ·  "+(live.msaa==0?"抗锯齿关闭":live.msaa+"× MSAA");
 }
}
