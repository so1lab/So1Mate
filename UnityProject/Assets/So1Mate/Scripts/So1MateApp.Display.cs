using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace Mori {
 public sealed partial class So1MateApp {
  double displaySampleAt,displayIdleAfter;
  int displayFrames;
  float measuredDisplayFps,displayRefreshRate;

  float DisplayLight(float avatarLight)=>Bound(avatarLight,.30f,.92f)*Settings.display.lightPercent/100f;

  void SaveDisplaySettings(DisplayProfile requested) {
   if(requested==null)throw new ArgumentException("请选择显示设置。");
   var normalized=DisplayProfile.Normalize(requested);
   if(normalized.targetFps!=requested.targetFps||normalized.idleFps!=requested.idleFps||
      normalized.shadowMode!=requested.shadowMode||normalized.msaa!=requested.msaa||normalized.lightPercent!=requested.lightPercent)
    throw new ArgumentException("有一项显示参数超出可用范围。");
   var previous=Settings.display;
   Settings.display=normalized;
   try {memory.Save();}
   catch {Settings.display=previous;throw;}
   ApplyDisplaySettings();
  }

  void ApplyDisplaySettings() {
   var settings=Settings.display;
   QualitySettings.vSyncCount=settings.sync?1:0;
   Application.targetFrameRate=settings.targetFps;
   QualitySettings.antiAliasing=settings.msaa;
   camera3d.allowMSAA=settings.msaa>0;
   motions?.SetFinish(settings);
   portraitMotions?.SetFinish(settings);
   portraitLight.intensity=DisplayLight(memory.Avatar(Settings.avatarId).light);
   displayRefreshRate=(float)Screen.currentResolution.refreshRateRatio.value;
   OnDemandRendering.renderFrameInterval=1;
   double now=Time.realtimeSinceStartupAsDouble;
   displayIdleAfter=now+2;
   ResetDisplaySample(now);
  }

  void TickDisplay(Vector2 mouse,bool overInteractiveSurface) {
   double now=Time.realtimeSinceStartupAsDouble;
   var settings=Settings.display;
   if(settings.idleFps>0){
    bool interactive=overInteractiveSurface||(mouse-new Vector2(feet.x,feet.y-120)).sqrMagnitude<150*150;
    bool active=liveSession!=null||!overlay||interactive||hintVisible||imitating||Flicking||controlsVisible||dragging||TaskBusy||avatarLoading||
       DesktopEngaged||DesktopWaiting||Time.unscaledTime<desktopReplyUntil||Time.time<speechUntil||
       motions.Busy||motions.Blending||expressionPlayback.Manual||mind.State is not ("Idle" or "Sleep");
    if(active)displayIdleAfter=now+2;
    int interval=now>=displayIdleAfter
     ?Mathf.Max(1,Mathf.CeilToInt(DisplayBaseRate()/settings.idleFps)):1;
    if(interval!=OnDemandRendering.renderFrameInterval){
     OnDemandRendering.renderFrameInterval=interval;
     ResetDisplaySample(now);
     return;
    }
   }
   if(OnDemandRendering.willCurrentFrameRender)displayFrames++;
   double elapsed=now-displaySampleAt;
   if(elapsed<.85)return;
   measuredDisplayFps=(float)(displayFrames/elapsed);
   displayFrames=0;
   displaySampleAt=now;
   displayRefreshRate=(float)Screen.currentResolution.refreshRateRatio.value;
  }

  void ResetDisplaySample(double now) {
   displayFrames=0;
   displaySampleAt=now;
   measuredDisplayFps=0;
  }

  float DisplayBaseRate()=>Settings.display.sync&&displayRefreshRate>0?displayRefreshRate:Settings.display.targetFps;

  DisplayRuntime CurrentDisplay()=>new DisplayRuntime{
   voiceReady=speechPlayer?.Ready==true,voiceFirstMs=speechPlayer?.LastWorkerMs??0,
   voiceFrames=speechPlayer?.LastPacketFrames??0,voiceUnderruns=speechPlayer?.Underruns??0,
   fps=measuredDisplayFps,refreshRate=displayRefreshRate,width=Screen.width,height=Screen.height,
   targetFps=Mathf.RoundToInt(DisplayBaseRate()/OnDemandRendering.renderFrameInterval),
   renderInterval=OnDemandRendering.renderFrameInterval,msaa=QualitySettings.antiAliasing,synced=QualitySettings.vSyncCount>0
  };
 }
}
