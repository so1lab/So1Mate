using System;
namespace Mori {
 public sealed partial class So1MateApp {
  bool InquiriesEnabled=>DiaryOn&&!Settings.disableAttention&&!Settings.disableInquiry&&Diary?.status=="ok";
  InquiryView CurrentInquiry {
   get{
    var v=CurrentLifeView?.inquiry;
    if(!InquiriesEnabled||v==null||v.cue=="music"&&!Settings.senseMusic||v.cue=="ledge"&&!Settings.windows)return null;
    return v;
   }
  }
  InquiryView InquiryForChat()=>DiaryAI?CurrentInquiry:null;
  bool InquiryAllowed(LifeChoice c){
   var v=CurrentInquiry;
   return v!=null&&v.id==c.inquiryId&&v.kind==c.kind&&v.phase is "offered" or "active"&&
    (v.cue!="music"||HeardMusic)&&!WishBusy;
  }
  void StopInquiryBody(){
   var a=living;if(string.IsNullOrEmpty(a?.choice?.inquiryId))return;
   if(a.choice.kind=="window"&&perched&&perchedWindow==a.window&&!dragging)ReturnGround();
   if(a.choice.kind=="sit"&&ambientDesktopRest&&a.body==activity)InterruptDesktopRest("暂时放下这次尝试");
   if(a.body!=null&&a.body==activity)EndActivity("changed");
   FinishLife("finished","这次没试完");
  }
  string ManageInquiry(ControlRequest request){
   var view=CurrentLifeView;
   if(view?.supportsInquiry!=true||view.persona!=request.id)throw new InvalidOperationException("请刷新当前角色。");
   Settings.disableInquiry=!request.flag;memory.Save();InvalidateModelContext();
   if(!request.flag)StopInquiryBody();
   return request.flag?"已允许她根据经历尝试。":"已暂停自主好奇，不影响原有心愿和偏好。";
  }
 }
}
