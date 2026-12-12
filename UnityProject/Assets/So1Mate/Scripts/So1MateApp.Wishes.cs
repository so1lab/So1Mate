using System;
using System.Linq;
using UnityEngine;
namespace Mori {
 public sealed partial class So1MateApp {
  bool WishesEnabled=>DiaryOn&&!Settings.disableWishes;
  float nextWishGameCheck;
  bool wishGame;
  bool WishBusy{
   get{
    if(desktopObservation?.fullscreen==true||desktopObservation?.reading==true)return true;
    if(!Settings.windows)return false;
    if(Time.unscaledTime>=nextWishGameCheck){
     nextWishGameCheck=Time.unscaledTime+.4f;
     wishGame=desktop.ForegroundIsMarkedGame(DesktopOperations.apps);
    }
    return wishGame;
   }
  }
  WishView WishForChat(){
   var w=CurrentLifeView?.wish;
   return WishesEnabled&&DiaryAI&&w!=null&&Diary?.traits?.Any(t=>t.topic==w.kind)==true?w:null;
  }
  void StopWishBody(){
   var a=living;
   if(string.IsNullOrEmpty(a?.choice?.wishId))return;
   if(a.choice.kind=="window"&&perched&&perchedWindow==a.window&&!dragging)ReturnGround();
   if(a.choice.kind=="sit"&&ambientDesktopRest&&a.body==activity)InterruptDesktopRest("已放下这个心愿");
   if(a.body!=null&&a.body==activity)EndActivity("changed");
   FinishLife("finished","心愿暂未完成");
  }
  string ManageWish(ControlRequest request){
   var view=CurrentLifeView;
   if(view?.supportsWishes!=true||view.persona!=request.id)throw new InvalidOperationException("请刷新当前角色。");
   if(request.extra=="enabled"){
    Settings.disableWishes=!request.flag;memory.Save();
    if(request.flag)return "已允许她根据成长经历安排自己的事。";
   }else if(request.extra!="drop"||view.wish==null||request.text!=view.wish.id||view.wish.phase is "done" or "closed")
    throw new InvalidOperationException("这个心愿已经变化。");
   var e=Observe("receipt",view.wish?.id);e.selection="wish_drop";
   emotionCore.Send(e,r=>AcceptLifeView(e,r));CancelShare();StopWishBody();
   return "已放下这件事，不影响她原有的喜好。";
  }
 }
}
