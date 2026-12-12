using System;
using UnityEngine;
namespace Mori {
 public sealed partial class So1MateApp {
  [Serializable] sealed class AttentionEvidence {
   public string focusTitle,why,scene,previousScene,lastNoticed,recentChange,lastRenderedLook,playback;
  }
  Vector2 softLook;
  Vector2? qaAttentionOffset;
  float attentionAt=-10,lookAt=-100;
  string attentionOwner,attentionModel,lastLook,lookTarget;
  AttentionView AttentionNow=>!Settings.disableAttention&&emotionCore?.Ready==true&&
   attentionOwner==memory.CurrentPersonaId&&attentionModel==Settings.avatarId&&
   Time.unscaledTime-attentionAt<2.5f?CurrentLifeView?.attention:null;
  void ClearAttention(){
   attentionOwner=attentionModel=lastLook=lookTarget=null;
   softLook=Vector2.zero;attentionAt=-10;
  }
  void AcceptAttention(CoreEvent e,CoreDecision r){
   if(!Current(e)||r?.lifeView?.persona!=e.persona)return;
   if(Settings.disableAttention||!e.life.attend||r.lifeView.attention==null){ClearAttention();return;}
   if(attentionOwner!=e.persona||attentionModel!=e.avatar||Time.unscaledTime-attentionAt>6)ClearAttention();
   attentionOwner=e.persona;attentionModel=e.avatar;attentionAt=Time.unscaledTime;
   if(!Settings.windows&&lastLook!="鼠标")lastLook=null;
  }
  string ManageAttention(ControlRequest request){
   if(CurrentLifeView?.supportsAttention!=true||request.id!=memory.CurrentPersonaId)
    throw new InvalidOperationException("请刷新当前角色的生活页。");
   Settings.disableAttention=!request.flag;ClearAttention();
   InvalidateModelContext();memory.Save();
   return request.flag?"已开启环境注意力。":"已恢复普通视线跟随。";
  }
  AttentionEvidence AttentionForChat(){
   var a=AttentionNow;
   if(a==null||Settings.connection?.includeMemory!=true)return null;
   bool allowed(string item)=>item switch {
    "窗沿" or "同伴" or "游戏窗口在前台"=>Settings.windows,
    "音乐播放" or "检测到音乐播放" or "播放已暂停"=>Settings.senseMusic,
    "授权文件夹有变化"=>desktopObservation?.folderWatching==true,
    "音频输出发生变化"=>Settings.senseAudio,_=>true
   };
   if(!allowed(a.title)||!allowed(a.scene))return null;
   return new AttentionEvidence{focusTitle=a.title,why=a.reason,scene=a.scene,
    previousScene=allowed(a.previousScene)?a.previousScene:null,lastNoticed=allowed(a.recent)?a.recent:null,
    recentChange=allowed(a.change)?a.change:null,
    lastRenderedLook=Time.unscaledTime-lookAt<90&&allowed(lastLook)?lastLook:null,
    playback=!Settings.senseMusic?null:desktopObservation?.playback switch{"playing" when a.playing=>"播放中","paused"=>"已暂停",_=>null}};
  }
  void AttentionGaze(ref Vector2 gaze){
   lookTarget=null;
   var a=AttentionNow;
   if(a==null||Time.time<pointAtUntil&&CanPerform||expressionPlayback.Manual)return;
   Vector2 target=Vector2.zero;
   if(!dragging&&!LifeQuiet&&!LifeEngaged&&!motions.ManualBusy&&a.focus is not ("quiet" or "settle" or "user" or "held")){
    if(SocialGaze&&Settings.windows){target=gaze;lookTarget="同伴";}
    else if(PointerClose&&(a.focus=="pointer"||living?.choice is {kind:"observe",attention:"pointer"})){
     target=gaze*1.22f;lookTarget="鼠标";
    }else if(a.focus=="ledge"&&LifeSeat(out Rect edge)){
     target=new Vector2(Mathf.Clamp((edge.center.x-feet.x)/330,-.68f,.68f),
      Mathf.Clamp((feet.y-170-edge.y)/280,-.48f,.48f));lookTarget="窗沿";
    }
   }
   softLook=Vector2.Lerp(softLook,target,1-Mathf.Exp(-Time.unscaledDeltaTime*(dragging?25:7)));
   gaze=softLook;
  }
  void StampAttention(Vector2 gaze){
   if(lookTarget==null||gaze.sqrMagnitude<.018f||(gaze-softLook).sqrMagnitude>.005f)return;
   lastLook=lookTarget;lookAt=Time.unscaledTime;
  }
 }
}
