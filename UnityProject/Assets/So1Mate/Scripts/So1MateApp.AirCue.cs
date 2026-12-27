using UnityEngine;

namespace Mori {
 public sealed partial class So1MateApp {
  // Playback only. The private core supplies timing and a pair of supported movement keys.
  sealed class AirCue {
   public string segment,first,accent;
   public float zoom,lens,power,accentAt,linger;
  }
  void StartAirCue(ArcadeSession a,AirCue c,ArcadeReceipt record){
   a.air=null;a.airCatch=false;
   if(!LiveActive||c==null||record==null||string.IsNullOrEmpty(c.segment)||c.segment.Length>32||
      string.IsNullOrEmpty(c.first)||string.IsNullOrEmpty(c.accent)||
      !(c.accentAt>=.52f&&c.accentAt<=2&&c.lens>=0&&c.lens<=1&&c.power>=.3f&&c.power<=1.1f&&c.linger>=0&&c.linger<=.85f))return;
   a.air=c;record.segment=c.segment;
   a.airBegin=Time.unscaledTime;a.airVoice=a.ownsVoice?-1:a.airBegin;a.airAccent=false;
   if(desktop.IsolatedContact)Debug.Log($"AIR start game={arcadeNumber} step={a.board.revision} segment={c.segment} {c.first}->{c.accent} at={c.accentAt:F2} hold={c.linger:F2}");
  }
  void TickAirCue(ArcadeSession a,float now){
   a.airCatch=false;
   if(a.air==null)return;
   if(!LiveActive||mind.Quiet||QuietCompany){a.air=null;return;}
   if(a.airVoice<0){
    if(!a.ownsVoice){a.air=null;return;}
    if(speechPlayer?.Playing!=true)return;
    a.airVoice=now;
   }
   float t=now-a.airVoice;
   a.liveBeat=now;
   a.airCatch=t<a.air.accentAt+.55f;
   if(!a.ownsVoice&&t>=a.air.accentAt+1.66f)a.air=null;
  }
 }
}
