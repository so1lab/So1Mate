using System;
using System.Collections;
using System.IO;
using System.Linq;
using UnityEngine;

namespace Mori {
 public sealed partial class So1MateApp {
  IEnumerator CheckChoice(){
   string dir=Environment.GetEnvironmentVariable("MORI_TEST_PROFILE");
   if(string.IsNullOrEmpty(dir)){Application.Quit(1);yield break;}
   yield return new WaitForSeconds(1.5f);
   mind.Autonomous=false;
   int previousAnswers=conversation.Count(l=>l.role=="user"&&l.text=="轻松聊聊");
   BeginChat("陪我聊聊");
   for(float end=Time.realtimeSinceStartup+5;pendingQuestion==null&&Time.realtimeSinceStartup<end;)yield return null;
   if(!coreQuestion){Debug.LogError("FAIL: core question unavailable");Application.Quit(1);yield break;}
   foreach(float edge in new[]{44f,W-44f})foreach(float unit in new[]{.8f,1f,1.5f}){
    var head=new Vector2(edge,620);
    var panel=DesktopChatLayout.Reply(head,default,W,800,unit,267,117,80);
    if(panel.xMin<0||panel.xMax>W||panel.Contains(head)){Debug.LogError("FAIL: edge placement");Application.Quit(1);yield break;}
   }
   var hud=GetChatHud();var id=pendingQuestion.id;
   if(hud.question==null||hud.panel.Contains(DesktopHead())||Snapshot(true,"").question.id!=id){Debug.LogError("FAIL: choice bounds or snapshot");Application.Quit(1);yield break;}
   ScreenCapture.CaptureScreenshot(Path.Combine(dir,"choices.png"));yield return new WaitForSeconds(.3f);
   hud=GetChatHud();
   if(hud.firstChoice.width<=0){Debug.LogError("FAIL: choice hidden before press: "+mind.State+" perched="+perched+" visible="+DesktopChatVisible);Application.Quit(1);yield break;}
   HandleDesktopChatEvent(hud,new Event{type=EventType.MouseDown,button=0,mousePosition=hud.firstChoice.center});
   feet.x-=14*ChatUnit;
   var held=GetChatHud();
   if(held.firstChoice!=hud.firstChoice){Debug.LogError("FAIL: choice moved under press");Application.Quit(1);yield break;}
   HandleDesktopChatEvent(held,new Event{type=EventType.MouseUp,button=0,mousePosition=hud.firstChoice.center});
   bool duplicate=false;
   try{HandleControl(new ControlRequest{action="question_answer",id=id,extra="second"});}catch(InvalidOperationException){duplicate=true;}
   if(!duplicate||pendingQuestion!=null||conversation.Count(l=>l.role=="user"&&l.text=="轻松聊聊")!=previousAnswers+1){Debug.LogError("FAIL: first choice commit or stale-answer rejection: rejected="+duplicate+" down="+desktopDown+" first answers="+conversation.Count(l=>l.role=="user"&&l.text=="轻松聊聊"));Application.Quit(1);yield break;}
   for(float end=Time.realtimeSinceStartup+5;!conversation.Any(l=>l.source=="情绪核心")&&Time.realtimeSinceStartup<end;)yield return null;
   if(!conversation.Any(l=>l.source=="情绪核心")){Debug.LogError("FAIL: missing core answer");Application.Quit(1);yield break;}
   BeginChat("陪我聊聊");
   for(float end=Time.realtimeSinceStartup+5;pendingQuestion==null&&Time.realtimeSinceStartup<end;)yield return null;
   HandleControl(new ControlRequest{action="question_answer",id=pendingQuestion.id,extra="write",text="聊动画"});
   if(GetChatHud().question!=null||!conversation.Any(l=>l.text=="聊动画")){Debug.LogError("FAIL: manager answer not synced");Application.Quit(1);yield break;}
   Debug.Log("PASS: choice snapshot, face clearance, stable press, desktop answer, stale rejection and manager answer.");Application.Quit();
  }
  IEnumerator CheckDesktopChat() {
   string proof=Environment.GetEnvironmentVariable("MORI_DESKTOP_CHAT_PROOF");
   if(string.IsNullOrEmpty(Environment.GetEnvironmentVariable("MORI_TEST_PROFILE"))||string.IsNullOrEmpty(proof)) {
    Debug.LogError("Desktop chat verification requires its own profile and capture directory.");Application.Quit(1);yield break;
   }
   Directory.CreateDirectory(proof);
   yield return new WaitForSeconds(1.1f);
   bool Check(bool pass,string title) {
    if(pass){Debug.Log("PASS: "+title);return true;}
    Debug.LogError("FAIL: "+title);Application.Quit(1);return false;
   }
   mind.Autonomous=false;
   if(!Check(DesktopChatVisible&&Mathf.Abs(feet.y-Ground())<4,"desktop chat is available at normal ground"))yield break;
   var floor=desktop.ToScreen(Mathf.RoundToInt(feet.x*Scale),Mathf.RoundToInt((Ground()+DesktopSoleLift)*Scale));
   if(!Check(Mathf.Abs(floor.y-desktop.WorkArea.yMax)<=2,"the pet is anchored to the Windows work-area bottom"))yield break;
   float contactLine=Ground()+DesktopSoleLift;
   var taskbarEntry=DesktopInputRect(false);
   var taskbarEditor=DesktopInputRect(true);
   if(!Check(taskbarEntry.yMax<contactLine&&taskbarEditor.yMax<contactLine&&
      !taskbarEntry.Contains(new Vector2(feet.x,taskbarEntry.center.y))&&
      !taskbarEditor.Contains(new Vector2(feet.x,taskbarEditor.center.y)),
      "compact chat and editor fit beside the pet above the taskbar"))yield break;
   entryUntil=Time.unscaledTime+8;var hud=GetChatHud();
   yield return new WaitForSeconds(.2f);
   yield return new WaitForEndOfFrame();
   SaveOverlayPreview(Path.Combine(proof,"chat-entry.png"),Mathf.Min(feet.x-120*ChatUnit,hud.input.xMin-8*ChatUnit),DesktopHead().y-100*ChatUnit,Mathf.Max(feet.x+120*ChatUnit,hud.input.xMax+8*ChatUnit),Ground()+8*ChatUnit);
   if(!Check(hud.input.yMax<contactLine&&DesktopChatHit(hud.input.center)&&!DesktopChatHit(new Vector2(20,70)),"input beside the feet is clickable and blank surface stays click-through"))yield break;
   foreach(float scale in new[]{.7f,1,1.3f,1.6f}) {
    foreach(float left in new[]{60f,625f}) {
     var bar=DesktopChatLayout.Input(new Vector2(left,799),680,800,scale,true,208);
     var reply=DesktopChatLayout.Reply(new Vector2(left,640),bar,680,800,scale,250,125);
     if(!Check(bar.xMin>=0&&bar.xMax<=680&&bar.yMax<=800&&!reply.Overlaps(bar),"scaled input and reply stay in bounds"))yield break;
    }
   }
   var openAt=new Vector2(hud.input.xMin+23*ChatUnit,hud.input.center.y);
   HandleDesktopChatEvent(hud,new Event{type=EventType.MouseDown,button=0,mousePosition=openAt});
   if(!Check(!desktopEditing,"press alone does not open the editor"))yield break;
   HandleDesktopChatEvent(hud,new Event{type=EventType.MouseUp,button=0,mousePosition=openAt});
   float limit=Time.realtimeSinceStartup+12;
   while((desktopEditing||!File.Exists(Path.Combine(proof,"native-draft.txt")))&&Time.realtimeSinceStartup<limit)yield return null;
   if(!Check(desktopDraft=="桌边还有一条中文草稿"&&!desktopEditing,"loss of focus keeps the unsent draft"))yield break;
   if(!Check(managementProcess==null,"foot input does not start the manager window"))yield break;
   controlsVisible=true;ActivateRingButton(1);
   limit=Time.realtimeSinceStartup+26;
   string nativeProof=Path.Combine(proof,"native-submit.txt");
   while((desktopEditing||!File.Exists(nativeProof))&&Time.realtimeSinceStartup<limit)yield return null;
   if(!Check(File.Exists(nativeProof)&&File.ReadAllText(nativeProof).StartsWith("PASS:",StringComparison.Ordinal),"native editor completed keyboard and composition checks"))yield break;
   bool voiceCheck=File.Exists(Path.Combine(proof,"voice.wav"));
   if(!Check(conversation.Count(c=>c.role=="user")== (voiceCheck?3:2)&&memory.Value.memories.Exists(m=>m.content=="桌面验收"),"Chinese turns share the existing conversation and local memory"))yield break;
   if(voiceCheck){
    string spoken=File.ReadAllText(Path.Combine(proof,"voice-preview.txt"))+(File.Exists(Path.Combine(proof,"voice-auto.txt"))?"":"？");
    if(!Check(conversation.Last(c=>c.role=="user").text==spoken,"only confirmed voice draft sent"))yield break;
    for(float end=Time.realtimeSinceStartup+5;conversation.Last().role=="user"&&Time.realtimeSinceStartup<end;)yield return null;
    if(!Check(conversation.Last().role!="user"&&!string.IsNullOrWhiteSpace(conversation.Last().text),"voice received text reply"))yield break;
    File.WriteAllText(Path.Combine(proof,"voice-reply.txt"),conversation.Last().text);
   }
   if(!Check(conversation[0].text=="桌面长消息"+new string('鱼',6500)+"桌面消息结尾","native chat preserves the full message beyond the old input and pipe limits"))yield break;
   var replyHud=GetChatHud();
   if(!Check(replyHud.panel.width>0&&!replyHud.panel.Overlaps(replyHud.input),"reply sits beside the pet without covering input"))yield break;
   ScreenCapture.CaptureScreenshot(Path.Combine(proof,"desktop-reply.png"));yield return new WaitForSeconds(.25f);
   ToggleDesktopHistory();
   if(!Check(desktopExpanded&&GetChatHud().scroll.width>20,"history expands beside the pet"))yield break;
   ScreenCapture.CaptureScreenshot(Path.Combine(proof,"desktop-history.png"));yield return new WaitForSeconds(.25f);
   if(Environment.GetEnvironmentVariable("SO1PET_BUBBLE_QA")=="1") {
    ToggleDesktopHistory();
    string shortReply="站稳啦。刚才是在给我换位置吗？";
    SetDesktopReply(shortReply,"",5);
    var shortHud=GetChatHud();
    if(!Check(shortHud.replyPage&&replyPages.Count==1&&replyPages[0]==shortReply&&shortHud.replyText.height>0,
     "short Chinese sentence fits with its closing punctuation"))yield break;
    string longReply="我先说第一件事。你把我放在任务栏边上以后，我就可以把窗外的事情慢慢讲给你听。"
     +"第一眼看上去，这里跟刚才没有什么不同，仔细一看，每个窗口都在做自己的事。\n\n"
     +"第二件事是今天的安排。我们可以先休息一会儿，等桌面安静下来，再挑一件你想聊的事。"
     +"我会把剩下的话讲完。就说到这里，晚点再聊。";
    SetDesktopReply(longReply,"",8);
    var first=GetChatHud();
    if(!Check(replyPages.Count>1&&string.Concat(replyPages).Replace("\n","")==longReply.Replace("\n","")&&
      replyPages[0].EndsWith("。",StringComparison.Ordinal)&&first.nextPage.width>0&&!first.panel.Contains(DesktopHead()),
      "long response retains all text and prefers a sentence break"))yield break;
    yield return new WaitForEndOfFrame();
    SaveOverlayPreview(Path.Combine(proof,"bubble-page-1.png"),Mathf.Min(first.panel.xMin,feet.x-85*ChatUnit)-12*ChatUnit,
     Mathf.Min(first.panel.yMin,DesktopHead().y-36*ChatUnit)-12*ChatUnit,Mathf.Max(first.panel.xMax,feet.x+85*ChatUnit)+12*ChatUnit,
     Mathf.Max(first.panel.yMax,feet.y)+5*ChatUnit);
    float remaining=replyPageRemaining;
    TickDesktopChat(first.panel.center);
    if(!Check(replyPageIndex==0&&Mathf.Approximately(remaining,replyPageRemaining),"hover pauses the reading timer"))yield break;
    HandleDesktopChatEvent(first,new Event{type=EventType.MouseDown,button=0,mousePosition=first.nextPage.center});
    HandleDesktopChatEvent(first,new Event{type=EventType.MouseUp,button=0,mousePosition=first.nextPage.center});
    var second=GetChatHud();
    if(!Check(replyPageIndex==1&&second.replyText==first.replyText&&second.previousPage.width>0,
      "next page click keeps the panel in place"))yield break;
    HandleDesktopChatEvent(second,new Event{type=EventType.MouseDown,button=0,mousePosition=second.previousPage.center});
    HandleDesktopChatEvent(second,new Event{type=EventType.MouseUp,button=0,mousePosition=second.previousPage.center});
    AdvanceReplyPage(replyPageRemaining+1);
    if(!Check(replyPageIndex==1&&replyPageRemaining>=5,"auto advance gives the next page its own reading time"))yield break;
    yield return new WaitForEndOfFrame();
    SaveOverlayPreview(Path.Combine(proof,"bubble-page-2.png"),Mathf.Min(first.panel.xMin,feet.x-85*ChatUnit)-12*ChatUnit,
     Mathf.Min(first.panel.yMin,DesktopHead().y-36*ChatUnit)-12*ChatUnit,Mathf.Max(first.panel.xMax,feet.x+85*ChatUnit)+12*ChatUnit,
     Mathf.Max(first.panel.yMax,feet.y)+5*ChatUnit);
    AskQuestion("想接着聊哪件事？",new[]{"桌面","今天的安排"},fullReply:longReply);
    var withChoices=GetChatHud();
    if(!Check(withChoices.question!=null&&withChoices.nextPage.width>0&&withChoices.firstChoice.yMin>=withChoices.nextPage.yMax&&
      string.Concat(replyPages).EndsWith("想接着聊哪件事？",StringComparison.Ordinal),"long reply and question fit above actionable choices"))yield break;
    Debug.Log("PASS: desktop bubble pagination and native chat complete.");Application.Quit();yield break;
   }
   desktopDraft="要存的草稿";
   BeginDrag(feet+new Vector2(0,-104));
   if(!Check(!DesktopChatVisible&&!desktopExpanded&&desktopDraft=="要存的草稿","drag hides the HUD and preserves draft"))yield break;
   EndDrag();
   if(!Check(DesktopChatVisible,"chat returns after interaction ends"))yield break;
   if(Environment.GetEnvironmentVariable("SO1PET_TASKBAR_QA")=="1"){
    Debug.Log("PASS: taskbar contact and desktop chat checks complete.");
    Application.Quit();yield break;
   }
   BeginChat("帮我看一下演示目录，等我忙完再说");
   if(!Check(DesktopActivityLabel()=="正在查看目录"&&!WatchReportOffered,"folder activity follows the real inspection"))yield break;
   limit=Time.realtimeSinceStartup+6;
   while(memory.Value.task?.phase=="checking"&&Time.realtimeSinceStartup<limit)yield return null;
   if(!Check(DesktopActivityLabel()=="结果已备好"&&Settings.focus&&GetChatHud().reportId==null,"finished result waits quietly during focus"))yield break;
   BeginChat("结束专注");
   // Chat is intentionally hidden until the returning avatar clears the edge.
   // Exercise a real, hittable confirmation and still fail on a missing report.
   if(FocusEdgeHidesChat)Debug.Log("Desktop check awaiting focus return: "+focusEdgePhase);
   limit=Time.realtimeSinceStartup+4;
   while(FocusEdgeHidesChat&&Time.realtimeSinceStartup<limit)yield return null;
   if(!Check(DesktopChatVisible&&GetChatHud().reportId==memory.Value.task.id&&GetChatHud().report.width>0,
    "focus exit exposes the matching report button"))yield break;
   var offer=GetChatHud();
   if(!Check(offer.reportId==memory.Value.task.id&&DesktopChatHit(offer.report.center)&&!offer.panel.Overlaps(offer.input),
    "leaving focus opens the desktop confirmation above the chat input"))yield break;
   desktopDraft="";
   ScreenCapture.CaptureScreenshot(Path.Combine(proof,"desktop-watch-confirm.png"));yield return new WaitForSeconds(.25f);
   yield return new WaitForEndOfFrame();
   SaveOverlayPreview(Path.Combine(proof,"watch-preview.png"),Mathf.Min(offer.panel.xMin,offer.input.xMin),
    Mathf.Min(offer.panel.yMin,DesktopHead().y-58*pet.Root.localScale.x),Mathf.Max(offer.panel.xMax,offer.input.xMax),offer.input.yMax);
   HandleDesktopChatEvent(offer,new Event{type=EventType.MouseDown,button=0,mousePosition=offer.report.center});
   HandleDesktopChatEvent(offer,new Event{type=EventType.MouseUp,button=0,mousePosition=Vector2.zero});
   if(!Check(memory.Value.task.phase=="waiting","releasing outside the confirmation does not report"))yield break;
   HandleDesktopChatEvent(offer,new Event{type=EventType.MouseDown,button=0,mousePosition=offer.hideReport.center});
   HandleDesktopChatEvent(offer,new Event{type=EventType.MouseUp,button=0,mousePosition=offer.hideReport.center});
   if(!Check(!WatchReportOffered&&new PetMemory(profileDirectory).Value.task.reportOfferDismissed&&memory.Value.task.phase=="waiting",
    "hiding the question leaves the result available across restart"))yield break;
   BeginChat("现在汇报");
   if(!Check(memory.Value.task.phase=="reported","a hidden result can still be requested manually"))yield break;
   TryPlay(DesktopMotions.BuiltInId(1),"循环试播验证。",ActionPlayback.Loop);
   limit=Time.realtimeSinceStartup+9;
   while(motions.Playback==null&&Time.realtimeSinceStartup<limit)yield return null;
   var playback=motions.Playback;
   if(!Check(motions.LoopingPreview&&playback!=null,"manual loop started before the next folder check"))yield break;
   BeginChat("检查演示目录，等我忙完再说");
   if(!Check(!motions.LoopingPreview&&motions.Playback!=playback,"sending a folder request interrupts the test animation"))yield break;
   limit=Time.realtimeSinceStartup+6;
   while(memory.Value.task?.phase=="checking"&&Time.realtimeSinceStartup<limit)yield return null;
   BeginChat("结束专注");
   // Chat is intentionally hidden until the returning avatar clears the edge.
   // Exercise a real, hittable confirmation and still fail on a missing report.
   if(FocusEdgeHidesChat)Debug.Log("Desktop check awaiting focus return: "+focusEdgePhase);
   limit=Time.realtimeSinceStartup+4;
   while(FocusEdgeHidesChat&&Time.realtimeSinceStartup<limit)yield return null;
   if(!Check(DesktopChatVisible&&GetChatHud().reportId==memory.Value.task.id&&GetChatHud().report.width>0,
    "focus exit exposes the matching report button"))yield break;
   offer=GetChatHud();
   HandleDesktopChatEvent(offer,new Event{type=EventType.MouseDown,button=0,mousePosition=offer.report.center});
   HandleDesktopChatEvent(offer,new Event{type=EventType.MouseUp,button=0,mousePosition=offer.report.center});
   if(!Check(memory.Value.task.phase=="reported"&&desktopReplyTitle=="目录检查结果"&&memory.Value.history.Count(h=>h.label=="检查文件夹")==2&&
    !ReportWatch(true),"confirming shows the actual result and writes one receipt per task"))yield break;
   ScreenCapture.CaptureScreenshot(Path.Combine(proof,"desktop-watch-result.png"));yield return new WaitForSeconds(.25f);
   Debug.Log("Desktop chat end-to-end checks passed.");Application.Quit();
  }
 }
}
