using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using UnityEngine;
using Process=System.Diagnostics.Process;
using ProcessStartInfo=System.Diagnostics.ProcessStartInfo;

namespace Mori {
 public sealed partial class So1MateApp {
  enum DesktopChatButton { None,Input,History,Stop,Retry,Expand,Remember,Ignore,TakeOperation,Decline,ReportWatch,HideReport,MailConfirm,MailCancel,FirstChoice,SecondChoice,OwnChoice,PreviousPage,NextPage }
  struct ChatHud {
   public AgentNoticeJob agent;
   public bool plainSpeech,replyPage;
   public PetQuestion question;
   public Rect firstChoice,secondChoice,ownChoice;
   public Rect input,history,panel,more,stop,retry,remember,ignore,run,decline,scroll,memoryText,report,hideReport,mailConfirm,mailCancel;
   public Rect replyText,pageNumber,previousPage,nextPage;
   public string title,body,memoryLabel,operationLabel,reportId,mailId;
  }

  static readonly Color ChatSurface=new Color(1,.98f,.93f,.99f),ChatBorder=new Color(.43f,.36f,.29f);
  static readonly Color ChatText=new Color(.19f,.15f,.12f),ChatMuted=new Color(.40f,.34f,.28f),ChatAccent=new Color(.19f,.42f,.33f);
  Process desktopInputProcess;
  string desktopEditorSession,desktopDraft="",desktopReply,desktopReplyTitle;
  string desktopTranscript;
  string pagedReply;
  readonly List<string> replyPages=new();
  int replyPageIndex,replyFontSize,replyPageRevision,pressedPageRevision;
  float replyWidth,replyTextHeight,replyPageRemaining;
  bool pagedDesktopReply;
  bool desktopEditing,desktopExpanded;
  float desktopReplyUntil,desktopEngagedUntil,desktopEditorDeadline,desktopWorkAreaAt,desktopLastGround;
  int desktopEditorHeight=88;
  int desktopDpi=96,desktopDownRevision,desktopTranscriptRevision=-1;
  DesktopChatButton desktopDown;
  string desktopDownTaskId;
  Vector2 desktopChatScroll;
  IntPtr desktopReturnWindow;
  bool DesktopChatAvailable=>overlay&&desktop!=null&&desktop.Available;
  bool DesktopChatVisible=>DesktopChatAvailable&&desktopSession is not ("locked" or "suspended")&&!FocusEdgeHidesChat&&(!perched||Time.time>=seatStarted+seatDuration)&&!dragging&&!controlsVisible&&!planOpen&&mind.State!="Fall";
  bool DesktopEngaged=>desktopEditing||desktopExpanded||Time.unscaledTime<desktopEngagedUntil;
  bool DesktopWaiting=>session.WaitingForReply||pendingInput!=null||desktopLayoutOwner!=null;
  float ChatUnit=>desktopDpi/96f/Mathf.Max(.1f,Scale);
  float DesktopSoleLift=>pet.SoleLift*pet.Root.localScale.y*95f;
  float DesktopGround {
   get {
    var area=desktop.WorkArea;
    var bottom=desktop.ToOverlay((int)area.center.x,(int)area.yMax);
    return Mathf.Clamp((bottom.y-1)/Scale-DesktopSoleLift,165,800-1/Scale);
   }
  }

  float entryUntil,entryOpacity;
  bool EntryVisible=>Time.unscaledTime<entryUntil||desktopExpanded||!string.IsNullOrEmpty(desktopDraft);
  Rect DesktopInputRect(bool editing){
   if(editing&&encore!=null&&nearScene!=null){
    float w=Mathf.Min(W-20,330*ChatUnit),h=Mathf.Min(390,desktopEditorHeight*ChatUnit);
    return new Rect((W-w)/2,792-h,w,h);
   }
   var anchor=feet;
   if(editing&&dialogueWalk!=null)anchor.x=dialogueWalk.from;
   if(perched)anchor.y+=pet.SeatedFootOffset*pet.Root.localScale.y*95f;
   float bodyHeight=pet.Root.localScale.y*271;
   return DesktopChatLayout.Input(anchor,W,800,ChatUnit,editing,desktopEditorHeight,bodyHeight*.44f,bodyHeight);
  }

  bool editorDictationRequested;
  void OpenDesktopEditor(bool startDictation=false) {
   if(encore?.monday==true&&!MondayInputOpen)return;
   if(!DesktopChatAvailable||FocusEdgeHidesChat||dragging||planOpen||mind.State=="Fall")return;
   if(desktopEditing)return;
   if(!File.Exists(ManagerPath)){Say("找不到桌面输入组件。请保留新版目录里的 So1MateManager.exe。",6);return;}
   controlsVisible=false;ringPage=RingPage.Main;desktopDown=DesktopChatButton.None;
   desktopEngagedUntil=Time.unscaledTime+32;
   if(!desktopReplyAutoDismiss&&!string.IsNullOrEmpty(desktopReply))desktopReplyUntil=Time.unscaledTime+7;
   desktopReturnWindow=desktop.LastExternal.Handle;
   LockEditorGuide();
   editorDictationRequested=startDictation&&MondayInputOpen;
   editorQuestionId=MondayInputOpen?null:pendingQuestion?.id;desktopEditorSession=Guid.NewGuid().ToString("N");desktopEditing=true;
   desktopEditorDeadline=Time.unscaledTime+4;
   try {
    management??=new ManagementPipe();
    desktopInputProcess?.Dispose();
    var args="--desktop-input "+management.Name+" "+desktopEditorSession;
    var proof=Environment.GetEnvironmentVariable("MORI_DESKTOP_CHAT_PROOF");
    if(!string.IsNullOrEmpty(proof)&&Array.IndexOf(Environment.GetCommandLineArgs(),"--qa-desktop-chat")>=0)
     args+=" \""+Path.GetFullPath(proof)+"\"";
    if(desktop.IsolatedContact&&editorDictationRequested){
     if(!string.IsNullOrEmpty(proof))proof=Path.Combine(proof,encore.part==EncorePart.Work?"opening":"followup");
     // Isolated verification can only process a supplied wave. Never start a live capture.
     if(!desktop.VisibleOnUserDesktop()||Array.IndexOf(Environment.GetCommandLineArgs(),"--qa-monday")<0||
        string.IsNullOrEmpty(proof)||!File.Exists(Path.Combine(proof,"voice.wav")))throw new InvalidOperationException();
     args+=" \""+Path.GetFullPath(proof)+"\"";
    }
    desktopInputProcess=Process.Start(new ProcessStartInfo(ManagerPath,args){UseShellExecute=false});
    if(desktopInputProcess==null)throw new InvalidOperationException("Input process did not start");
    desktop.InputProcess=desktopInputProcess.Id;
    desktop.AllowInputFocus(desktopInputProcess.Id);
   } catch(Exception error) {
    desktopEditing=false;desktopEditorSession=null;
    Debug.LogWarning("Desktop editor: "+error.GetType().Name);
    Say("刚才没能打开输入框，再点一次试试。",5);
   }
  }

  void SuspendDesktopEditor() {
   desktopEditing=false;
   desktopExpanded=false;
   desktopDown=DesktopChatButton.None;
  }

  DesktopInputState DesktopEditorRequest(ControlRequest request) {
   if(desktopEditorSession==null||request.id!=desktopEditorSession)return new DesktopInputState();
   string action=request.action;
   if(audienceEditor!=null&&request.id==audienceEditor){
    if(action=="desktop_editor_close"||!desktopEditing||arcade==null){
     EndCommentEditor();return new DesktopInputState();
    }
    if(action=="desktop_editor_send"){
     bool ok=PostComment(arcade,request.text);
     if(ok){EndCommentEditor();return new DesktopInputState{submitted=true};}
     arcade.caption="请输入一条不重复的短弹幕，最多32字";arcade.captionUntil=Time.unscaledTime+3;
    }
    desktopEditorDeadline=Time.unscaledTime+4;
    var box=DesktopInputRect(true);var pt=desktop.ToScreen(Mathf.RoundToInt(box.x*Scale),Mathf.RoundToInt(box.y*Scale));
    return new DesktopInputState{open=true,personaName="模拟弹幕",draft=request.text??"",x=(int)pt.x,y=(int)pt.y,
      width=Mathf.RoundToInt(box.width*Scale),height=Mathf.RoundToInt(box.height*Scale),dpi=desktopDpi,returnWindow=desktopReturnWindow.ToInt64()};
   }
   bool wasDictating=ListeningNow;
   ObserveVoice(request);
   if(PresenceEnabled&&!wasDictating&&desktopEditing&&action=="desktop_editor_draft"&&!request.voiceCapturing&&
      !string.IsNullOrEmpty(request.text)&&request.text!=desktopDraft)presence.Type(Time.unscaledTime);
   bool dictate=editorDictationRequested&&action=="desktop_editor_open"&&MondayInputOpen;
   editorDictationRequested=false;
   if(request.editorHeightDip>0)desktopEditorHeight=Mathf.Clamp(request.editorHeightDip,88,420);
   if(action=="desktop_editor_draft"&&!request.voiceCapturing&&string.IsNullOrEmpty(desktopDraft)&&!string.IsNullOrEmpty(request.text)){
    if(hoveredGuide!=null)editorGuide=hoveredGuide;
    if(cursorTrail.Count>0)draftMark=System.Linq.Enumerable.Last(cursorTrail);
    else if(!Settings.disableScreenVision&&desktop.Available)draftMark=CurrentVisualPoint();
   }
   if(action!="desktop_editor_open")desktopDraft=request.text??"";
   if(action=="desktop_editor_close") {
    ClearGuideInput();
    var restoreWindow=request.flag&&desktopEditing;
    desktopEditing=false;desktopEditorSession=null;
    if(restoreWindow)desktopExpanded=false;
    return new DesktopInputState();
   }
   bool submitted=false;
   if(action=="desktop_editor_send"&&desktopEditing&&DesktopChatVisible&&!string.IsNullOrWhiteSpace(desktopDraft)) {
    var submittedDraft=desktopDraft;
    desktopDraft="";
    try {
     desktopEngagedUntil=Time.unscaledTime+45;
     desktopExpanded=false;
     if(editorQuestionId!=null&&!DialogueInterruption.IsStop(submittedDraft)){var id=editorQuestionId;editorQuestionId=null;AnswerQuestion(id,"write",submittedDraft);}
     else BeginChat(submittedDraft,sceneLine:encore?.monday==true,hearing:TakeHearing(request));
     editorQuestionId=pendingQuestion?.id;submitted=true;
    } catch(InvalidOperationException error) {desktopDraft=submittedDraft;SetDesktopReply(error.Message,"本机",6);}
   }
   if(!desktopEditing||!DesktopChatVisible)return new DesktopInputState{submitted=submitted};
   desktopEditorDeadline=Time.unscaledTime+4;
   var rect=DesktopInputRect(true);
   var point=desktop.ToScreen(Mathf.RoundToInt(rect.x*Scale),Mathf.RoundToInt(rect.y*Scale));
   return new DesktopInputState {open=true,startDictation=dictate,personaName=memory.CurrentPersona.name,waiting=modelStatusLive.pending,draft=desktopDraft,submitted=submitted,
    x=(int)point.x,y=(int)point.y,width=Mathf.RoundToInt(rect.width*Scale),height=Mathf.RoundToInt(rect.height*Scale),dpi=desktopDpi,
    returnWindow=desktopReturnWindow.ToInt64()};
  }

  void TickDesktopChat(Vector2 mouse) {
   if(Time.unscaledTime>desktopWorkAreaAt) {
    desktopWorkAreaAt=Time.unscaledTime+.55f;
    desktop.RefreshWorkArea();
    desktopDpi=desktop.WindowDpi();
   }
   if(overlay) {
    float ground=DesktopGround;
    if(desktopLastGround>0&&!Mathf.Approximately(ground,desktopLastGround)&&!dragging&&!perched&&!placedHigh&&mind.State!="Fall") {
     if(Mathf.Abs(feet.y-desktopLastGround)<6)feet.y=ground;
     if(Mathf.Abs(goal.y-desktopLastGround)<6)goal.y=ground;
    }
    desktopLastGround=ground;
   }
   if(desktopEditing&&(Time.unscaledTime>desktopEditorDeadline||desktopInputProcess?.HasExited==true))desktopEditing=false;
   if(!DesktopChatVisible)return;
   var entry=DesktopInputRect(false);var head=DesktopHead();
   float reach=Mathf.Max(55*ChatUnit,Mathf.Abs(feet.y-head.y)*.47f);
   if(entry.Contains(mouse)||mouse.x>=feet.x-reach&&mouse.x<=feet.x+reach&&mouse.y>=head.y-reach&&mouse.y<=feet.y+8*ChatUnit)
    entryUntil=Time.unscaledTime+.85f;
   entryOpacity=Mathf.MoveTowards(entryOpacity,EntryVisible?1:0,Time.unscaledDeltaTime*9);
   var hud=GetChatHud();
   if(hud.replyPage&&replyPages.Count>1) {
    if((desktopReplyAutoDismiss||!hud.panel.Contains(mouse))&&desktopDown!=DesktopChatButton.PreviousPage&&desktopDown!=DesktopChatButton.NextPage)
     AdvanceReplyPage(Time.unscaledDeltaTime);
    if(replyPageRemaining>0&&hud.question==null) {
     if(hud.mailId!=null)desktopMailUntil=Mathf.Max(desktopMailUntil,Time.unscaledTime+.4f);
     else if(pagedDesktopReply)desktopReplyUntil=Mathf.Max(desktopReplyUntil,Time.unscaledTime+.4f);
     else speechUntil=Mathf.Max(speechUntil,Time.time+.4f);
    }
   }
   PlayTurnCue(hud);
   if(!desktopReplyAutoDismiss&&!string.IsNullOrEmpty(desktopReply)&&hud.panel.Contains(mouse))desktopReplyUntil=Mathf.Max(desktopReplyUntil,Time.unscaledTime+1);
  }

  void OnDesktopConversationLine(ChatLine line) {
   if(line.role=="user"){
    // The manager can submit a turn with DesktopEngaged false. Retire only
    // the previous dialogue bubble; choices and tool notices own their UI.
    if(extensionBubbleOwner==null&&desktopReplyTitle==memory.CurrentPersona.name&&
       pendingQuestion==null&&!WatchReportOffered&&memorySuggestion==null&&operationSuggestion==null){
     desktopReplyUntil=0;desktopReply=null;pagedReply=null;
    }
    return;
   }
   if(!DesktopEngaged&&!Settings.connection.desktopBubble)return;
   bool capabilityResult=line.source?.StartsWith("能力结果 · ",StringComparison.Ordinal)==true;
   SetDesktopReply(line.text,capabilityResult?line.source:line.role=="notice"?"对话状态":memory.CurrentPersona.name,8,line.source==MaidReactionSource);
  }

  bool desktopReplyAutoDismiss;
  void SetDesktopReply(string text,string label,float seconds,bool autoDismiss=false) {
   extensionBubbleOwner=null;
   desktopReplyAutoDismiss=autoDismiss;
   if(pagedDesktopReply)pagedReply=null;
   desktopReply=text;desktopReplyTitle=label;desktopReplyUntil=Time.unscaledTime+seconds;
  }

  Vector2 DesktopHead() {
   var p=camera3d.WorldToScreenPoint(pet.HeadWorld);
   return new Vector2(p.x/Scale,(Screen.height-p.y)/Scale);
  }

  ChatHud GetChatHud() {
   var hud=new ChatHud();
   if(!DesktopChatVisible)return hud;
   float u=ChatUnit;
   hud.input=DesktopInputRect(desktopEditing);
   if(!desktopEditing)hud.history=new Rect(hud.input.xMax-31*u,hud.input.y+2*u,27*u,hud.input.height-4*u);
   if(FillMailHud(ref hud))return hud;
   if(pendingQuestion!=null&&!desktopExpanded&&!WatchReportOffered){FillQuestion(ref hud);return hud;}
   if(agentQuestion!=null&&AgentWindow){FillAgentPanel(ref hud);return hud;}
   bool waiting=DesktopEngaged&&DesktopWaiting;
   bool suggestions=(desktopEditing||desktopExpanded||Time.unscaledTime<desktopReplyUntil)&&(DesktopEngaged||Settings.connection.desktopBubble);
   bool suggestMemory=suggestions&&memorySuggestion!=null;
   bool suggestOperation=suggestions&&operationSuggestion!=null;
   bool latest=Time.unscaledTime<desktopReplyUntil&&!string.IsNullOrEmpty(desktopReply);
   bool general=Time.time<speechUntil&&!string.IsNullOrWhiteSpace(speech);
   bool report=WatchReportOffered;
   // Keep the input hit area. While dictating, hide the previous ordinary
   // reply without deleting history, choices, reports or extension notices.
   if(ListeningNow&&!desktopExpanded&&!waiting&&!report&&!suggestMemory&&!suggestOperation&&
      extensionBubbleOwner==null&&desktopReplyTitle==memory.CurrentPersona.name)return hud;
   if(!desktopExpanded&&!waiting&&!latest&&!general&&!suggestMemory&&!suggestOperation&&!report)return hud;
   hud.title=desktopExpanded?"本次对话":waiting?"在想…":report?"目录检查完成":latest?desktopReplyTitle:memory.CurrentPersona.name;
   bool reportError=report&&latest&&desktopReplyTitle=="汇报状态";
   hud.body=!desktopExpanded&&report?(reportError?desktopReply:"现在要听结果吗？"):waiting?"":latest?desktopReply:general?speech:"";
   if(suggestMemory)hud.memoryLabel="记下「"+memorySuggestion.label+"："+memorySuggestion.content+"」？";
   if(suggestOperation)hud.operationLabel=operationSuggestion.label;
   hud.plainSpeech=!desktopExpanded&&!waiting&&!report&&!suggestOperation&&!suggestMemory&&!(latest&&desktopReplyTitle=="对话状态"&&CanRetryChat);
   if(hud.title==memory.CurrentPersona.name)hud.title="";
   float panelWidth=desktopExpanded?330:300;
   float textTop=hud.plainSpeech?8:32;
   float bodyHeight=desktopExpanded?0:MeasureReplyBody(ref hud,panelWidth,latest,hud.plainSpeech?15:13);
   if(hud.replyPage&&hud.plainSpeech&&replyPages.Count==1) {
     var style=ReplyStyle(15);
     panelWidth=Mathf.Clamp(Mathf.Ceil(style.CalcSize(new GUIContent(replyPages[0])).x/u)+30,64,panelWidth);
   }
   float replyHeight=desktopExpanded?226:!hud.replyPage?42:textTop+bodyHeight+8;
   float memoryHeight=suggestMemory?37+14*EstimateLines(hud.memoryLabel,panelWidth-24,11):0;
   float operationHeight=suggestOperation?41:0;
   float reportHeight=report?(desktopExpanded?59:37):0;
   hud.panel=BesideHead(hud.input,panelWidth,replyHeight+memoryHeight+operationHeight+reportHeight);
   float left=hud.panel.x+12*u,right=hud.panel.xMax-12*u;
   PlaceReplyBody(ref hud,textTop,hud.plainSpeech&&latest&&conversation.Count>0);
   if(hud.plainSpeech)return hud;
   if(desktopExpanded||conversation.Count>0)hud.more=new Rect(right-40*u,hud.panel.y+7*u,40*u,22*u);
   if(waiting)hud.stop=new Rect(right-(hud.more.width>0?106:64)*u,hud.panel.y+7*u,62*u,22*u);
   else if(CanRetryChat&&(desktopExpanded||latest&&desktopReplyTitle=="对话状态"))
    hud.retry=new Rect(right-(hud.more.width>0?106:64)*u,hud.panel.y+7*u,62*u,22*u);
   if(desktopExpanded)hud.scroll=new Rect(left,hud.panel.y+35*u,hud.panel.width-24*u,179*u);
   float actionsAt=hud.panel.yMax-(memoryHeight+operationHeight+reportHeight)*u;
   if(suggestMemory) {
    hud.memoryText=new Rect(left,actionsAt+4*u,right-left,(memoryHeight-36)*u);
    hud.remember=new Rect(right-85*u,actionsAt+(memoryHeight-28)*u,41*u,23*u);
    hud.ignore=new Rect(right-40*u,actionsAt+(memoryHeight-28)*u,40*u,23*u);
    actionsAt+=memoryHeight*u;
   }
   if(suggestOperation) {
    hud.run=new Rect(right-108*u,actionsAt+6*u,64*u,23*u);
    hud.decline=new Rect(right-40*u,actionsAt+6*u,40*u,23*u);
    actionsAt+=operationHeight*u;
   }
   if(report) {
    hud.reportId=memory.Value.task.id;
    float y=hud.panel.yMax-32*u;
    hud.report=new Rect(right-133*u,y,75*u,23*u);
    hud.hideReport=new Rect(right-53*u,y,53*u,23*u);
   }
   return hud;
  }

  static int EstimateLines(string value,float available,int textSize) {
   float width=0;int lines=1;
   foreach(char character in value??"") {
    if(character=='\n'){lines++;width=0;continue;}
    width+=character>127?textSize:textSize*.62f;
    if(width>available){width=textSize;lines++;}
   }
   return lines;
  }

  DesktopChatButton ChatButtonAt(ChatHud hud,Vector2 point) {
   if(hud.firstChoice.Contains(point))return DesktopChatButton.FirstChoice;
   if(hud.secondChoice.Contains(point))return DesktopChatButton.SecondChoice;
   if(hud.ownChoice.Contains(point))return DesktopChatButton.OwnChoice;
   if(hud.previousPage.Contains(point))return DesktopChatButton.PreviousPage;
   if(hud.nextPage.Contains(point))return DesktopChatButton.NextPage;
   if(hud.mailConfirm.Contains(point))return DesktopChatButton.MailConfirm;
   if(hud.mailCancel.Contains(point))return DesktopChatButton.MailCancel;
   if(hud.more.Contains(point))return DesktopChatButton.Expand;
   if(hud.stop.Contains(point))return DesktopChatButton.Stop;
   if(hud.retry.Contains(point))return DesktopChatButton.Retry;
   if(hud.remember.Contains(point))return DesktopChatButton.Remember;
   if(hud.ignore.Contains(point))return DesktopChatButton.Ignore;
   if(hud.run.Contains(point))return DesktopChatButton.TakeOperation;
   if(hud.decline.Contains(point))return DesktopChatButton.Decline;
   if(hud.report.Contains(point))return DesktopChatButton.ReportWatch;
   if(hud.hideReport.Contains(point))return DesktopChatButton.HideReport;
   if(EntryVisible&&hud.history.Contains(point))return DesktopChatButton.History;
   if(!desktopEditing&&EntryVisible&&hud.input.Contains(point))return DesktopChatButton.Input;
   return DesktopChatButton.None;
  }

  bool DesktopChatHit(Vector2 point) {
   if(!DesktopChatVisible)return false;
   var hud=GetChatHud();
   var input=hud.input;input.xMin-=2*ChatUnit;input.xMax+=2*ChatUnit;
   return !desktopEditing&&EntryVisible&&input.Contains(point)||hud.panel.Contains(point);
  }

  bool HandleDesktopChatEvent(ChatHud hud,Event evt) {
   if(evt.button!=0)return false;
   if(HandleAgentPanel(hud,evt))return true;
   if(evt.type==EventType.MouseDown) {
    pressedQuestionId=hud.question?.id;desktopDown=ChatButtonAt(hud,evt.mousePosition);desktopDownRevision=chatRevision;desktopDownTaskId=hud.mailId??hud.reportId;
    pressedPageRevision=replyPageRevision;
    if(desktopDown==DesktopChatButton.None)return false;
    evt.Use();return true;
   }
   if(evt.type!=EventType.MouseUp||desktopDown==DesktopChatButton.None)return false;
   var button=desktopDown;desktopDown=DesktopChatButton.None;
   if(button==ChatButtonAt(hud,evt.mousePosition)) {
    switch(button) {
     case DesktopChatButton.FirstChoice:
     case DesktopChatButton.SecondChoice:
      if(hud.question!=null&&pressedQuestionId==hud.question.id)AnswerQuestion(pressedQuestionId,button==DesktopChatButton.FirstChoice?"first":"second");break;
     case DesktopChatButton.OwnChoice:if(hud.question!=null&&pressedQuestionId==hud.question.id)OpenDesktopEditor();break;
     case DesktopChatButton.Input:OpenDesktopEditor();break;
     case DesktopChatButton.History:ToggleDesktopHistory();break;
     case DesktopChatButton.Stop:CancelModelRequest();break;
     case DesktopChatButton.Retry:desktopEngagedUntil=Time.unscaledTime+50;UseDesktopSuggestion("chat_retry");break;
     case DesktopChatButton.Expand:ToggleDesktopHistory();break;
     case DesktopChatButton.PreviousPage:
     case DesktopChatButton.NextPage:
      if(pressedPageRevision==replyPageRevision)ShowReplyPage(replyPageIndex+(button==DesktopChatButton.NextPage?1:-1));break;
     case DesktopChatButton.Remember:if(desktopDownRevision==chatRevision)UseDesktopSuggestion("chat_remember");break;
     case DesktopChatButton.Ignore:if(desktopDownRevision==chatRevision)UseDesktopSuggestion("chat_forget_suggestion");break;
     case DesktopChatButton.TakeOperation:
      if(desktopDownRevision==chatRevision){
       if(operationSuggestion?.id==OrganizeTool){organizeReviewRequest++;OpenManagement();}
       else UseDesktopSuggestion("chat_take_operation");
      }
      break;
     case DesktopChatButton.Decline:if(desktopDownRevision==chatRevision)UseDesktopSuggestion("chat_decline_operation");break;
     case DesktopChatButton.MailConfirm:AnswerMailTask(hud.mailId,true);break;
     case DesktopChatButton.MailCancel:AnswerMailTask(hud.mailId,false);break;
     case DesktopChatButton.ReportWatch:
      AnswerWatchOffer(hud.reportId,true);
      break;
     case DesktopChatButton.HideReport:
      AnswerWatchOffer(hud.reportId,false);
      break;
    }
   }
   evt.Use();return true;
  }

  void AnswerWatchOffer(string id,bool show){
   if(id==null||desktopDownTaskId!=id)return;
   try {
    if(show){
     if(ReportWatch(force:true))SetDesktopReply(lastAction,"目录检查结果",10);
    } else if(memory.DismissCheckOffer(id)) {
     SetDesktopReply("我把结果留着。想看时说「现在汇报」。","目录检查",6);
    }
   } catch(Exception error)when(error is IOException or UnauthorizedAccessException){
    Debug.LogWarning("Watch response: "+error.GetType().Name);
    SetDesktopReply("暂时没能保存这次选择，可以再试一次。","汇报状态",6);
   }
  }

  void ToggleDesktopHistory() {
   desktopExpanded=!desktopExpanded;
   desktopEngagedUntil=Time.unscaledTime+32;
   if(desktopExpanded)desktopChatScroll=new Vector2(0,float.MaxValue);
  }

  void UseDesktopSuggestion(string action) {
   try {HandleControl(new ControlRequest{action=action,id=operationSuggestion?.receiptId});}
   catch(Exception error)when(error is ArgumentException or InvalidOperationException){SetDesktopReply(error.Message,"对话状态",6);}
  }

  void DrawDesktopChat() {
   if(!DesktopChatVisible)return;
   var hud=GetChatHud();
   if(HandleDesktopChatEvent(hud,Event.current))return;
   float u=ChatUnit;
   DrawDesktopActivity();
   if(!desktopEditing&&entryOpacity>.01f){
    var saved=GUI.color;GUI.color=new Color(saved.r,saved.g,saved.b,saved.a*entryOpacity);
    DrawChatEntry(hud,u);GUI.color=saved;
   }
   if(hud.panel.width<=0)return;
   if(hud.agent!=null){DrawAgentPanel(hud);return;}
   if(hud.question!=null){DrawQuestion(hud);return;}
   if(hud.plainSpeech){
    DrawSpeechShell(hud.panel);
    DrawReplyPage(hud);
    if(hud.more.width>0)DrawChatButton(hud.more,"看全文");
    return;
   }
   DrawChatSurface(hud.panel,ChatSurface,13*u);
   var caption=new Rect(hud.panel.x+12*u,hud.panel.y+7*u,hud.panel.width-104*u,22*u);
   DrawChatText(caption,hud.title,12,ChatAccent,true,TextAnchor.MiddleLeft);
   if(hud.more.width>0)DrawChatButton(hud.more,desktopExpanded?"收起":"展开");
   if(hud.stop.width>0)DrawChatButton(hud.stop,"停止等待");
   if(hud.retry.width>0)DrawChatButton(hud.retry,"重试",true);
   if(desktopExpanded)DrawDesktopHistory(hud.scroll);
   else DrawReplyPage(hud);
   if(hud.remember.width>0) {
    DrawChatText(hud.memoryText,hud.memoryLabel,11,ChatMuted,false,TextAnchor.UpperLeft,true);
    DrawChatButton(hud.remember,"记住",true);DrawChatButton(hud.ignore,"忽略");
   }
   if(hud.run.width>0) {
    DrawChatText(new Rect(hud.panel.x+12*u,hud.run.y,hud.run.x-hud.panel.x-18*u,31*u),hud.operationLabel,11,ChatMuted,false,TextAnchor.UpperLeft,true);
    DrawChatButton(hud.run,operationSuggestion?.id==OrganizeTool?"查看计划":"执行一次",true);DrawChatButton(hud.decline,"收起");
   }
   if(hud.mailConfirm.width>0)DrawChatButton(hud.mailConfirm,"确认查询",true);
   if(hud.mailCancel.width>0)DrawChatButton(hud.mailCancel,hud.mailConfirm.width>0?"拒绝":"取消");
   if(hud.reportId!=null) {
    if(desktopExpanded)DrawChatText(new Rect(hud.panel.x+12*u,hud.report.y-21*u,hud.panel.width-24*u,20*u),
     "目录检查完成，要现在汇报吗？",12,ChatText,false,TextAnchor.MiddleLeft);
    DrawChatButton(hud.report,"现在汇报",true);DrawChatButton(hud.hideReport,"先收起");
   }
  }

  void DrawChatEntry(ChatHud hud,float u){
   var box=hud.input;bool over=box.Contains(Mouse);
   GUI.DrawTexture(box,white,ScaleMode.StretchToFill,true,0,RingPaper,0,14*u);
   GUI.DrawTexture(box,white,ScaleMode.StretchToFill,true,0,over?RingInk:new Color(.48f,.40f,.31f),u,14*u);
   var icon=new Rect(box.x+9*u,box.center.y-7*u,18*u,13*u);
   GUI.DrawTexture(icon,white,ScaleMode.StretchToFill,true,0,RingMint,0,4*u);
   GUI.DrawTexture(icon,white,ScaleMode.StretchToFill,true,0,RingInk,u,4*u);
   GUI.DrawTexture(new Rect(icon.x+4*u,icon.center.y,9*u,u),white,ScaleMode.StretchToFill,true,0,RingInk,0,0);
   DrawChatText(new Rect(icon.xMax+4*u,box.y,36*u,box.height),string.IsNullOrEmpty(desktopDraft)?"聊天":"草稿",12,RingInk,true,TextAnchor.MiddleCenter);
   GUI.DrawTexture(new Rect(hud.history.x-3*u,box.y+9*u,u,box.height-18*u),white,ScaleMode.StretchToFill,true,0,new Color(.83f,.78f,.69f),0,0);
   DrawChatText(hud.history,"···",15,RingInk,true,TextAnchor.MiddleCenter);
  }
  string DesktopActivityLabel(){
   if(iconScanning)return "正在看桌面";
   if(taskRunning)return "正在整理文件";
   if(memory.Value.task?.phase=="checking")return "正在查看目录";
   if(memory.Value.task?.phase=="waiting"&&!WatchReportOffered)return "结果已备好";
   return null;
  }

  void DrawDesktopActivity(){
   string message=DesktopActivityLabel();
   if(message==null)return;
   float u=ChatUnit;
   var head=DesktopHead();
   float width=(message.Length*12+32)*u,height=23*u;
   var badge=new Rect(Mathf.Clamp(head.x-width/2,8*u,W-width-8*u),
    Mathf.Clamp(head.y-36*pet.Root.localScale.x-height-11*u,8*u,800-height-8*u),width,height);
   GUI.DrawTexture(badge,white,ScaleMode.StretchToFill,true,0,RingPaper,0,height/2);
   GUI.DrawTexture(badge,white,ScaleMode.StretchToFill,true,0,RingInk,.8f,height/2);
   var dot=new Rect(badge.x+9*u,badge.center.y-3*u,6*u,6*u);
   GUI.DrawTexture(dot,white,ScaleMode.StretchToFill,true,0,RingMint,0,3*u);
   DrawChatText(new Rect(badge.x+20*u,badge.y,width-24*u,height),message,11,RingInk,true,TextAnchor.MiddleLeft);
  }

  GUIStyle ReplyStyle(int size) {
   var style=ChatStyle(size,ChatText,false,TextAnchor.UpperLeft,false);
   style.richText=false;
   return style;
  }

  float MeasureReplyBody(ref ChatHud hud,float panelWidth,bool latest,int fontSize) {
   if(!stylesReady||string.IsNullOrWhiteSpace(hud.body))return 0;
   float u=ChatUnit;
   PrepareReplyPages(hud.body,latest,fontSize,Mathf.Min(panelWidth*u,W-16*u)-26*u);
   hud.replyPage=true;
   return replyTextHeight/u+(replyPages.Count>1?29:0);
  }

  void PlaceReplyBody(ref ChatHud hud,float top,bool fullText=false) {
   if(!hud.replyPage)return;
   float u=ChatUnit,right=hud.panel.xMax-12*u;
   hud.replyText=new Rect(hud.panel.x+13*u,hud.panel.y+top*u,hud.panel.width-26*u,replyTextHeight);
   if(replyPages.Count<=1)return;
   float y=hud.replyText.yMax+4*u;
   hud.pageNumber=new Rect(right-111*u,y,41*u,21*u);
   if(replyPageIndex>0)hud.previousPage=new Rect(right-156*u,y,41*u,21*u);
   if(replyPageIndex+1<replyPages.Count)hud.nextPage=new Rect(right-66*u,y,66*u,21*u);
   if(fullText)hud.more=new Rect(hud.panel.x+12*u,y,53*u,21*u);
  }

  void PrepareReplyPages(string message,bool latest,int fontSize,float width) {
   if(pagedReply==message&&pagedDesktopReply==latest&&replyFontSize==fontSize&&Mathf.Approximately(replyWidth,width))return;
   int page=pagedReply==message&&pagedDesktopReply==latest?replyPageIndex:0;
   pagedReply=message;pagedDesktopReply=latest;replyFontSize=fontSize;replyWidth=width;
   var style=ReplyStyle(fontSize);
   replyPages.Clear();
   var pageLines=new List<string>(4);
   gesturePageIndex=-1;
   if(latest&&pendingTurnCue?.Text==message) {
    if(pendingTurnCue.Split>0){
     AddParagraphs(message[..pendingTurnCue.Split]);FlushPage();
    }
    gesturePageIndex=replyPages.Count;
    AddParagraphs(message[pendingTurnCue.Split..]);
   }else AddParagraphs(message);
   FlushPage();
   replyTextHeight=0;
   foreach(string pageText in replyPages)
    replyTextHeight=Mathf.Max(replyTextHeight,Mathf.Ceil(style.CalcSize(new GUIContent(pageText)).y)+3*ChatUnit);
   ShowReplyPage(Mathf.Min(page,replyPages.Count-1));

   void AddParagraphs(string portion) {
    foreach(string paragraph in portion.Trim().Replace("\r\n","\n").Replace('\r','\n').Split('\n')) {
     var starts=StringInfo.ParseCombiningCharacters(paragraph);
     if(starts.Length==0)AddLine("");
     for(int start=0;start<starts.Length;) {
      int end=start+1,lastSpace=-1;
      for(;end<starts.Length;end++) {
       if(char.IsWhiteSpace(paragraph[starts[end]]))lastSpace=end;
       if(style.CalcSize(new GUIContent(paragraph.Substring(starts[start],Offset(end+1)-starts[start]))).x>width-2)break;
      }
      if(end<starts.Length) {
       const string closing="，。！？；：、）】》〉」』’”％…,.!?;:)]}";
       const string opening="（【《〈「『‘“([{";
       if(lastSpace>start+(end-start)/2)end=lastSpace;
       else if(end>start+1&&(closing.IndexOf(paragraph[starts[end]])>=0||opening.IndexOf(paragraph[starts[end-1]])>=0))end--;
      }
      AddLine(paragraph.Substring(starts[start],Offset(end)-starts[start]).TrimEnd());
      start=end;
      while(start<starts.Length&&char.IsWhiteSpace(paragraph[starts[start]]))start++;
     }
     int Offset(int index)=>index<starts.Length?starts[index]:paragraph.Length;
    }
   }
   void FlushPage(){
    if(pageLines.Count==0)return;
    replyPages.Add(string.Join("\n",pageLines));pageLines.Clear();
   }

   void AddLine(string line) {
    pageLines.Add(line);
    if(pageLines.Count<4)return;
    const string sentenceEnd="。！？!?";
    for(int i=3;i>=2;i--) {
     string candidate=pageLines[i];
     int stop=candidate.Length-1;
     while(stop>=0&&sentenceEnd.IndexOf(candidate[stop])<0)stop--;
     if(stop<0)continue;
     while(stop+1<candidate.Length&&"”’」』）》".IndexOf(candidate[stop+1])>=0)stop++;
     string remainder=candidate.Substring(stop+1).TrimStart();
     pageLines[i]=candidate.Substring(0,stop+1);
     replyPages.Add(string.Join("\n",pageLines.GetRange(0,i+1)));
     pageLines.RemoveRange(0,i+1);
     if(remainder.Length>0)pageLines.Insert(0,remainder);
     return;
    }
    replyPages.Add(string.Join("\n",pageLines));
    pageLines.Clear();
   }
  }

  void ShowReplyPage(int page) {
   replyPageIndex=page;replyPageRevision++;
   replyPageRemaining=pendingTurnCue!=null&&page<gesturePageIndex?
    Mathf.Clamp(.55f+replyPages[page].Length/9f,1.12f,12f):Mathf.Clamp(3+replyPages[page].Length/7f,5,20);
  }

  void AdvanceReplyPage(float elapsed) {
   if(pendingTurnCue!=null&&Voicing(pendingTurnCue.Owner)&&pagedReply==pendingTurnCue.Text){
    if(replyPageIndex==gesturePageIndex&&!speechPlayer.CueReady)return;
    if(replyPageIndex<gesturePageIndex){
     if(speechPlayer.CueReady){ShowReplyPage(gesturePageIndex);return;}
     if(!speechPlayer.Audible||replyPageIndex+1==gesturePageIndex)return;
    }
   }
   replyPageRemaining-=elapsed;
   if(replyPageRemaining<=0&&replyPageIndex+1<replyPages.Count)ShowReplyPage(replyPageIndex+1);
  }

  void DrawReplyPage(ChatHud hud) {
   if(!hud.replyPage)return;
   GUI.Label(hud.replyText,replyPages[replyPageIndex],ReplyStyle(replyFontSize));
   if(Event.current.type==EventType.Repaint&&pendingShareText!=null&&pagedDesktopReply&&
      pagedReply==pendingShareText&&desktopReply==pendingShareText&&ShareDesktop())sharePainted=true;
   if(Event.current.type==EventType.Repaint&&pagedDesktopReply&&pagedReply==desktopReply&&replyPageIndex==0){
    var last=conversation.Count>0?conversation[conversation.Count-1]:null;
    if(last?.role=="assistant"&&last.response!=null&&string.IsNullOrEmpty(last.response.firstPaintUtc)&&
       (last.text==pagedReply||stage?.line==last&&stage.clock.Part.text==pagedReply)){
     last.response.firstPaintUtc=System.DateTime.UtcNow.ToString("o");chatHistoryDirty=Settings.saveLocalConversation;
    }
   }
   if(Event.current.type==EventType.Repaint&&pagedDesktopReply&&pagedReply==desktopReply&&hud.question==null){
    ObservePaintedSegment();
    if(currentResponse?.commitLesson!=null&&replyPageIndex+1==replyPages.Count){
     var delivered=conversation.LastOrDefault(x=>x.response==currentResponse&&x.role=="assistant");
     if(delivered?.text==pagedReply)ConfirmStudyDelivery(delivered);
    }
   }
   StagePainted();
   if(hud.pageNumber.width<=0)return;
   DrawChatText(hud.pageNumber,$"{replyPageIndex+1}/{replyPages.Count}",11,ChatMuted,false,TextAnchor.MiddleCenter);
   if(hud.previousPage.width>0)DrawChatButton(hud.previousPage,"上一段");
   if(hud.nextPage.width>0)DrawChatButton(hud.nextPage,"下一段");
  }

  void DrawChatSurface(Rect rect,Color color,float radius) {
   GUI.DrawTexture(rect,white,ScaleMode.StretchToFill,true,0,color,0,radius);
   GUI.DrawTexture(rect,white,ScaleMode.StretchToFill,true,0,ChatBorder,Mathf.Max(.5f,.75f*ChatUnit),radius);
  }

  GUIStyle ChatStyle(int pixels,Color color,bool bold,TextAnchor alignment,bool wrap) {
   var style=new GUIStyle(text){fontSize=Mathf.Max(7,Mathf.RoundToInt(pixels*ChatUnit)),fontStyle=bold?FontStyle.Bold:FontStyle.Normal,
    alignment=alignment,wordWrap=wrap,clipping=TextClipping.Clip};
   style.normal.textColor=color;return style;
  }

  void DrawChatText(Rect rect,string value,int pixels,Color color,bool bold,TextAnchor alignment,bool wrap=false) {
   GUI.Label(rect,value??"",ChatStyle(pixels,color,bold,alignment,wrap));
  }

  void DrawChatButton(Rect rect,string label,bool primary=false) {
   bool hover=rect.Contains(Mouse);
   var background=primary?RingMint:hover?new Color(.92f,.90f,.79f):new Color(.96f,.93f,.85f);
   GUI.DrawTexture(rect,white,ScaleMode.StretchToFill,true,0,background,0,7*ChatUnit);
   DrawChatText(rect,label,11,primary?new Color(.16f,.19f,.27f):ChatText,primary,TextAnchor.MiddleCenter);
  }

  void DrawDesktopHistory(Rect area) {
   if(desktopTranscriptRevision!=chatRevision) {
    var transcript=new StringBuilder();
    foreach(var message in conversation) {
     string name=message.role=="user"?"你":message.role=="notice"?"状态":memory.CurrentPersona.name;
     transcript.Append(name).Append("  ").Append(message.time).Append('\n').Append(message.text).Append("\n\n");
    }
    desktopTranscript=transcript.ToString();
    desktopTranscriptRevision=chatRevision;
   }
   var style=ChatStyle(13,ChatText,false,TextAnchor.UpperLeft,true);
   var content=new GUIContent(desktopTranscript.Length>0?desktopTranscript:string.IsNullOrWhiteSpace(desktopReply)?"还没有对话。":desktopReply);
   float contentWidth=Mathf.Max(20,area.width-18*ChatUnit);
   float contentHeight=Mathf.Max(area.height,style.CalcHeight(content,contentWidth));
   desktopChatScroll=GUI.BeginScrollView(area,desktopChatScroll,new Rect(0,0,contentWidth,contentHeight));
   GUI.Label(new Rect(0,0,contentWidth,contentHeight),content,style);
   GUI.EndScrollView();
  }
 }
}
