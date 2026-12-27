using System;
using System.IO;
using System.Linq;
using UnityEngine;

namespace Mori {
 public sealed partial class So1MateApp {
  const string MailUnreadTool="plugin.mori.mail.unread-count";
  string desktopMailTaskId;
  bool mailExplicitOpen;
  float desktopMailUntil;

  static bool IsDesktopMail(CapabilityRun run)=>run?.toolId==MailUnreadTool&&run.source is "chat" or "model";
  CapabilityRun LatestMailTask()=>capabilityJournal?.Runs.FirstOrDefault(r=>IsDesktopMail(r)&&
   (r.response==null||r.response.personaId==memory.CurrentPersonaId));

  static bool SilentDelivery(string text)=>System.Text.RegularExpressions.Regex.IsMatch(SpokenScope.ForMuteDetection(text),@"不用(?:念|说|读|播报)|别(?:念|打扰|播报)|不要(?:念|打扰|播报)|静默|安静(?:查|办)|不必(?:念|提醒)|查完.{0,4}不用");
  static bool IsUnreadRequest(string text)=>!System.Text.RegularExpressions.Regex.IsMatch(text,@"(?:别|不要|不用|不必)(?:再|帮我)?(?:查|看)")&&
   System.Text.RegularExpressions.Regex.IsMatch(text,@"(?:邮箱|邮件).{0,16}(?:未读|没读)|(?:未读|没读).{0,12}(?:邮箱|邮件)|几封未读");
  bool TryRecallQuery(string text,out string result,out CapabilityRun run){
   result=null;run=null;
   if(!System.Text.RegularExpressions.Regex.IsMatch(text,@"刚才.{0,10}(?:查|结果)|(?:邮箱|邮件|目录|文件夹).{0,8}(?:结果|查得怎么样|检查得怎么样)|查得怎么样|上次.{0,8}(?:未读|邮件|文件夹|目录).{0,8}(?:结果|怎样|怎么样|未读|多少|几封)|上次.{0,8}(?:未读|邮件)"))return false;
   bool folder=text.Contains("文件夹")||text.Contains("目录"),mail=text.Contains("邮")||text.Contains("未读");
   if(mail&&folder)return false;
   // A remembered organization and a read-only inventory can refer to the
   // same directory. A generic folder match cannot disambiguate the task.
   if(!mail&&ChatBackendAvailable&&AdaptiveSteps&&Settings.connection.includeMemory&&DiaryAI&&
      LookupCandidates().Any(item=>item.toolId==OrganizeTool))return false;
   run=capabilityJournal?.Runs.FirstOrDefault(x=>OwnQuery(x)&&(!folder||x.toolId==FolderCapability.Id)&&(!mail||IsDesktopMail(x)));
   if(run!=null&&run.toolId==FolderCapability.Id){
    result="上次文件夹检查"+(run.status=="succeeded"?"的结果是：":"的状态：")+run.detail;return true;
   }
   var attempt=conversation.LastOrDefault(x=>x.personaId==memory.CurrentPersonaId&&x.response?.goal==MailUnreadTool)?.response;
   if(!folder&&attempt?.status=="not_started"){run=null;result="上次邮箱查询没有启动。"+attempt.detail;return true;}
   if(run==null)return false;
   result=run.status=="succeeded"?"刚才的邮箱查询结果是："+run.detail:"上次邮箱查询的状态："+run.detail;
   return true;
  }

  void ShowMailTask(CapabilityRun run){
   if(!IsDesktopMail(run))return;
   if(desktopMailTaskId!=run.id)mailExplicitOpen=false;
   desktopMailTaskId=run.id;
   desktopMailUntil=Time.unscaledTime+12;
  }

  void OpenDesktopTask(string id){
   var run=capabilityJournal?.Find(id);
   if(!IsDesktopMail(run)||run.response!=null&&run.response.personaId!=memory.CurrentPersonaId)throw new ArgumentException("找不到这次邮箱查询。");
   ConsumeReport(run);
   ShowMailTask(run);mailExplicitOpen=true;
   desktopExpanded=false;
   controlsVisible=false;
  }

  bool FillMailHud(ref ChatHud hud){
   var run=capabilityJournal?.Find(desktopMailTaskId);
   if(run?.response!=null&&run.response.personaId!=memory.CurrentPersonaId)return false;
   if(!mailExplicitOpen&&run!=null&&(ReportSurfaceBusy||deferredReports.Any(x=>x.id==run.id)||
     (run.response!=currentResponse&&Time.unscaledTime<desktopReplyUntil)))return false;
   if(run==null||desktopExpanded||(!CapabilityJournal.Pending(run)&&Time.unscaledTime>=desktopMailUntil))return false;
   if(run.response?.delivery=="quiet"&&run.status!="awaiting_confirmation"&&!mailExplicitOpen)return false;
   hud.mailId=run.id;
   hud.title="邮箱未读查询";
   hud.body=run.status switch {
    "awaiting_confirmation"=>"只读查询已授权收件箱的未读数量。",
    "queued"=>"已确认，正在接通邮箱…",
    "running"=>"正在查询未读数量…",
    "succeeded"=>run.detail,
    "failed"=>"查询失败。"+run.detail,
    "timed_out"=>"查询超时。"+run.detail,
    "cancelled"=>"已取消。"+run.detail,
    "interrupted"=>run.detail,
    _=>run.detail
   };
   float u=ChatUnit;
   bool pending=CapabilityJournal.Pending(run);
   float bodyHeight=MeasureReplyBody(ref hud,250,false,13);
   hud.panel=DesktopChatLayout.Reply(DesktopHead(),hud.input,W,800,u,250,42+bodyHeight+(pending?30:0));
   PlaceReplyBody(ref hud,32);
   if(pending){
    hud.mailCancel=new Rect(hud.panel.xMax-68*u,hud.panel.yMax-28*u,57*u,22*u);
    if(run.status=="awaiting_confirmation")
     hud.mailConfirm=new Rect(hud.mailCancel.xMin-70*u,hud.mailCancel.y,64*u,22*u);
   }
   return true;
  }

  void AnswerMailTask(string id,bool confirm){
   if(id==null||desktopDownTaskId!=id)return;
   var job=capabilityJobs.Find(item=>item.run.id==id);
   if(job==null||!IsDesktopMail(job.run))return;
   try {
    if(confirm){
     ConfirmCapability(id);
     if(operationSuggestion?.receiptId==id)operationSuggestion=null;
    }else StopQuery(job);
   }catch(Exception error)when(error is InvalidOperationException or IOException){
    desktopMailUntil=0;
    if(job.run.status=="awaiting_confirmation"){
     try{FinishCapability(job,"failed",error.Message);}catch(IOException){desktopMailTaskId=null;}
    }
    SetDesktopReply(error.Message,"邮箱查询",8);
   }
  }
 }
}
