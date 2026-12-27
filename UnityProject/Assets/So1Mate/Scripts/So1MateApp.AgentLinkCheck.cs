using System;
using System.Collections;
using System.IO;
using System.Linq;
using UnityEngine;

namespace Mori {
 public sealed partial class So1MateApp {
  bool agentCheck;
  // QA only. Never creates the normal user pairing or handles permission requests.
  IEnumerator CheckAgentBridge(string dir){
   agentCheck=true;
   // Keep the profile path fixed while recording a separate run for each restart.
   // Only the isolated QA launcher supplies a precreated sibling of _profiles.
   string run=Environment.GetEnvironmentVariable("SO1MATE_QA_RUN_DIRECTORY");
   if(!string.IsNullOrWhiteSpace(run)){
    var profile=new DirectoryInfo(dir);
    var runDir=new DirectoryInfo(run);
    if(!runDir.Exists||profile.Parent?.Name!="_profiles"||runDir.Name=="_profiles"||
       !string.Equals(runDir.Parent?.FullName,profile.Parent.Parent?.FullName,StringComparison.OrdinalIgnoreCase)||
       (runDir.Attributes&FileAttributes.ReparsePoint)!=0||File.Exists(Path.Combine(runDir.FullName,"pair.json"))){
     Debug.LogError("DSH QA invalid output directory");Application.Quit(7);yield break;
    }
    dir=runDir.FullName;
   }
   float start=Time.realtimeSinceStartup;
   while((emotionCore?.Ready!=true||!DesktopChatVisible||extensionPipe==null)&&Time.realtimeSinceStartup-start<18)yield return null;
   if(!DesktopChatVisible||emotionCore?.AgentNotices!=true||!emotionCore.Ready){
    Debug.LogError("DSH QA bridge not ready");Application.Quit(4);yield break;
   }
   if(Environment.GetEnvironmentVariable("SO1MATE_QA_WEB")=="1"&&!string.IsNullOrEmpty(run)){
    Settings.quietHours=false;Settings.focus=false;mind.Quiet=false;mind.Autonomous=false;Settings.allowFullscreenActivity=true;
    SaveModelProfile(new ModelProfile{enabled=true,includeMemory=true,desktopBubble=true},null);
    yield return new WaitForSecondsRealtime(2);
    Debug.Log("P16 start avatar="+Settings.avatarId+" name="+memory.Avatar(Settings.avatarId)?.name+" persona="+memory.CurrentPersonaId+" model="+Settings.connection.model+" chat="+ChatBackendAvailable);
    int index=0;
    foreach(var input in File.ReadAllLines(Path.Combine(dir,"inputs.txt"))){
     if(string.IsNullOrWhiteSpace(input))continue;
     index++;
     desktopEngagedUntil=Time.unscaledTime+50;
     if(input=="@lesson-permissions"){
      var item=CurrentKnowledge().FirstOrDefault(d=>d.research?.routine?.stage=="ready");
      if(item==null){Debug.LogError("P16D missing ready lesson");continue;}
      var lessonId=item.id;
      bool off=LiveLessons().Length==0;
      if(!string.IsNullOrEmpty(item.research.routine.pattern)){
       SetLessonAccess(lessonId,"live",true);
       var active=LiveLessons();
       SetLessonAccess(lessonId,"use",false);
       bool removed=LiveLessons().Length==0;
       SetLessonAccess(lessonId,"use",true);
       Debug.Log("P16D access initialOff="+off+" on="+string.Join(",",active)+" removed="+removed+" grantReset="+(LiveLessons().Length==0));
      }
      continue;
     }
     if(input.StartsWith("@cancel ")){
      int before=CurrentKnowledge().Sum(d=>d.research?.routine?.trials??0);
      BeginChat(input.Substring(8));
      yield return new WaitForSecondsRealtime(.3f);
      bool pending=modelStatusLive.pending;
      CancelModelRequest();
      yield return new WaitForSecondsRealtime(1.5f);
      Debug.Log("P16D interrupt pending="+pending+" settled="+!modelStatusLive.pending+" unchanged="+(before==CurrentKnowledge().Sum(d=>d.research?.routine?.trials??0)));
      continue;
     }
     BeginChat(input);
     yield return new WaitForSecondsRealtime(.25f);
     float end=Time.realtimeSinceStartup+56;
     while(modelStatusLive.pending&&Time.realtimeSinceStartup<end)yield return null;
     yield return new WaitForSecondsRealtime(1.2f);
     var last=conversation.LastOrDefault(x=>x.role=="assistant");
     Debug.Log("P16 done "+index+" "+last?.text+" "+modelStatusLive.detail);
     File.WriteAllText(Path.Combine(dir,"turn-"+index+".json"),JsonUtility.ToJson(last,true));
     ScreenCapture.CaptureScreenshot(Path.Combine(dir,"turn-"+index+".png"));
     yield return new WaitForSecondsRealtime(2.2f);
    }
    Application.Quit();yield break;
   }
   const string id="so1lab.dsh";
   if(extensions.Find(id)==null){
    var preview=InspectExtension(new ControlRequest{action="extension_inspect",id="dsh"});
    if(preview.manifest?.id!=id){Debug.LogError("DSH QA sample: "+preview.error);Application.Quit(5);yield break;}
    extensions.Install(preview.ticket,true);
   }
   var auth=PairExtension(id);
   if(string.IsNullOrEmpty(auth.token)){Debug.LogError("DSH QA pair error");Application.Quit(6);yield break;}
   mind.Autonomous=false;
   string pair=Path.Combine(dir,"pair.json");
   File.WriteAllText(pair,JsonUtility.ToJson(auth));
   Debug.Log("DSH QA ready model="+Settings.avatarId+" "+memory.Avatar(Settings.avatarId)?.name+" core="+emotionCore.AgentNotices);
   string script=Environment.GetEnvironmentVariable("SO1MATE_QA_DELEGATE");
   if(!string.IsNullOrEmpty(script)){
    yield return CheckDelegation(dir,script);
    if(Environment.GetEnvironmentVariable("SO1MATE_QA_WIDGET")=="1"){
     File.WriteAllText(Path.Combine(dir,"widgets.qa"),"ready");
     while(Time.realtimeSinceStartup-start<550&&!File.Exists(Path.Combine(dir,"stop.qa")))yield return new WaitForSecondsRealtime(.2f);
    }
    start=-1000;
   }
   int count=0;
   string seen=null;
   while(Time.realtimeSinceStartup-start<720&&!File.Exists(Path.Combine(dir,"stop.qa"))){
    yield return new WaitForSecondsRealtime(.22f);
    if(File.Exists(Path.Combine(dir,"quiet.qa"))!=Settings.focus)SetFocus(!Settings.focus);
    if(File.Exists(Path.Combine(dir,"revoke.qa"))){
     File.Delete(Path.Combine(dir,"revoke.qa"));
     ExtensionControl(new ControlRequest{action="extension_revoke",id=id});
    }
    var job=agentQuestion??agentJobs.LastOrDefault(j=>j.state=="shown");
    if(job==null||job.receipt.id==seen)continue;
    yield return new WaitForSecondsRealtime(.48f);
    var hud=GetChatHud();
    if(job.state=="asking"&&hud.agent!=job||job.state=="shown"&&(extensionBubbleOwner!=id||hud.panel.width==0))continue;
    seen=job.receipt.id;count++;
    if(job.state=="asking"||job.state=="shown"){
     Debug.Log("DSH QA frame "+count+" status="+job.kind+" panel="+hud.panel+" headClear="+!hud.panel.Contains(DesktopHead()));
     ScreenCapture.CaptureScreenshot(Path.Combine(dir,"frame-"+count.ToString("D2")+"-"+job.kind+".png"));
    }
    if(job==agentQuestion){
     yield return new WaitForSecondsRealtime(1.15f);
     if(job!=agentQuestion)continue;
     string choice=Environment.GetEnvironmentVariable("SO1MATE_QA_AGENT_PREFERENCE");
     int index=Array.IndexOf(job.options,choice);
     if(index<0&&choice!="@skip")continue;
     hud=GetChatHud();if(hud.agent!=job)continue;
     var at=AgentButton(hud,index).center;
     HandleDesktopChatEvent(hud,new Event{type=EventType.MouseDown,button=0,mousePosition=at});
     yield return new WaitForSecondsRealtime(.15f);
     HandleDesktopChatEvent(GetChatHud(),new Event{type=EventType.MouseUp,button=0,mousePosition=at});
     Debug.Log("DSH QA clicked index="+index+" label="+choice+" result="+job.state);
    }
   }
   ExtensionControl(new ControlRequest{action="extension_revoke",id=id});
   if(File.Exists(pair))File.Delete(pair);
   Debug.Log("DSH QA closed frames="+count);
   Application.Quit();
  }
  // Freeze a synthetic board for this single QA input. No broadcast process,
  // room adapter, socket, fan database write or platform connection is needed.
  sealed class AirCheck {
   public readonly System.Threading.CancellationTokenSource stop=new();
   public ArcadeSession session;
   public object fan;
   public AudienceCue result;
   public string error;
  }
  AirCheck airCheck;
  bool IsolatedAirCheck(string dir){
   if(!agentCheck||!desktop.IsolatedContact||!Environment.GetCommandLineArgs().Contains("--qa-profile-root")||
      liveSession!=null||roomPort!=null||arcade!=null||airCheck!=null||speechPlayer?.options.speechEnabled==true||
      !string.Equals(dir,Environment.GetEnvironmentVariable("SO1MATE_QA_RUN_DIRECTORY"),StringComparison.OrdinalIgnoreCase))return false;
   var scope=new DirectoryInfo(startupScope);
   return scope.Parent?.Name=="_profiles"&&(scope.Attributes&FileAttributes.ReparsePoint)==0&&
    string.Equals(scope.FullName,Path.GetFullPath(Environment.GetEnvironmentVariable("MORI_TEST_PROFILE")),StringComparison.OrdinalIgnoreCase);
  }
  object[] CheckStudies()=>CurrentKnowledge().Where(d=>d.research!=null).Select(d=>(object)new{
   d.research.id,d.research.taskId,d.research.executor,d.research.topic,d.research.state,d.research.saved,d.research.routine}).ToArray();
  IEnumerator CheckAirInput(string dir,string mode,string prompt,int index){
   if(!IsolatedAirCheck(dir)){Debug.LogError("DSH TASK not ready for isolated room QA");yield break;}
   string file=Path.Combine(dir,mode+"-"+index.ToString("D2"));
   string error=null;
   var before=LiveLessons();
   var test=new AirCheck();
   bool delivered=false,credited=false;
   if(mode=="grant"){
    var notes=CurrentKnowledge().Where(d=>d.research?.routine!=null);
    if(prompt=="off"){
     foreach(var item in notes.Where(d=>d.research.routine.liveAllowed).ToArray())SetLessonAccess(item.id,"live",false);
    }else{
     var ready=notes.Where(d=>GrantedLesson(d.research.routine)&&(prompt=="on"||d.research.routine.pattern==prompt)).ToArray();
     if(ready.Length!=1)error="Expected a single eligible lesson";
     else SetLessonAccess(ready[0].id,"live",true);
    }
   }else{
    bool entry=prompt=="@enter";
    var a=test.session=new ArcadeSession{x=feet.x,start=Time.unscaledTime,owner=memory.CurrentPersonaId};
    a.rect=new Rect(Mathf.Clamp(feet.x>W/2?feet.x-358:feet.x+135,8,W-338*BoardScale-8),
     Mathf.Clamp(feet.y-444*BoardScale-8,10,800-444*BoardScale-12),338*BoardScale,444*BoardScale);
    a.stage.cursor=a.rect.center;
    a.board=new ArcadeBoard{version=1,round=a.round,game="mines",state="playing",revision=3,size=5,mines=5,cells="11???1???????????????????"};
    a.choice=new ArcadeChoice{version=1,round=a.round,revision=3,index=2,risk=0,compare=-1};
    test.fan=new{session=Guid.NewGuid().ToString("N"),room=Guid.NewGuid().ToString("N"),host=a.owner,
     keys=new{u1=Guid.NewGuid().ToString("N")},gap=60,greeted=0};
    var x=a.audience;
    float until=Time.realtimeSinceStartup+24;
    airCheck=test;arcade=a;gameReceipts.Clear();audienceLast=-1000;
    try{
     if(!entry&&string.IsNullOrWhiteSpace(prompt)||!EnqueueChat(a,entry?"":prompt,"u1",entry))error="Invalid input";
     while(error==null){
      if(arcade!=a||a.owner!=memory.CurrentPersonaId||liveSession!=null||roomPort!=null||
         File.Exists(Path.Combine(dir,"stop.qa"))){error="Interrupted";break;}
      if(Time.realtimeSinceStartup>=until){error="Timed out";break;}
      if(!TickAudience(a,Time.unscaledTime)&&x.queue.Count==0){
       error=test.error??(test.result==null?"No worker response":null);
       break;
      }
      if(x.delivered){
       delivered=true;credited=x.credited;
       ScreenCapture.CaptureScreenshot(file+"-result.png");
       yield return new WaitForSecondsRealtime(.35f);
       break;
      }
      yield return null;
     }
    }finally{
     test.stop.Cancel();
     if(arcade==a)arcade=null;
     airCheck=null;gameReceipts.Clear();audienceLast=-1000;
    }
   }
   test.stop.Dispose();
   var cue=test.result;
   var receipt=new{simulation=true,before,grants=LiveLessons(),workerReplied=cue!=null,
    planned=cue?.lessonReview is "verified" or "unverified",lessonReview=cue?.lessonReview,mode=cue?.mode??mode,source=cue?.source,
    lessonPattern=cue?.lessonPattern,lessonScene=cue?.lessonScene,lessonStamp=cue?.lessonStamp,
    displayed=delivered,committed=credited,error};
   var lines=delivered?new[]{new{role="assistant",text=cue.text,source="模拟弹幕"}}:null;
   File.WriteAllText(file+"-receipt.json",Newtonsoft.Json.JsonConvert.SerializeObject(receipt,Newtonsoft.Json.Formatting.Indented));
   File.WriteAllText(file+"-lines.json",Newtonsoft.Json.JsonConvert.SerializeObject(new{
    lines=(object[])lines??Array.Empty<object>(),studies=CheckStudies()},Newtonsoft.Json.Formatting.Indented));
   if(error!=null)Debug.LogError("DSH TASK not ready "+mode+" "+error);
   Debug.Log($"DSH TASK end {index} mode={mode} response={cue?.mode} displayed={delivered} committed={credited}");
  }
  IEnumerator CheckDelegation(string dir,string script){
   bool replay=Environment.GetEnvironmentVariable("SO1MATE_QA_SUBJECT")=="1";
   bool taskCheck=Environment.GetEnvironmentVariable("SO1MATE_QA_TASKS")=="1";
   if(taskCheck){Settings.quietHours=false;Settings.focus=false;mind.Quiet=false;Settings.allowFullscreenActivity=true;mind.Autonomous=false;}
   var config=new ModelProfile{enabled=true,includeMemory=replay||taskCheck,desktopBubble=true};
   if(script.Contains("扩展")||script.Contains("插件")){
    Settings.quietHours=false;Settings.focus=false;mind.Quiet=false;Settings.allowFullscreenActivity=true;
    Debug.Log("DSH DRAFT loaded="+extensions.Entries.Count(e=>e.enabled&&e.Id.StartsWith("local.d")));
   }
   if(replay){
    Settings.quietHours=false;Settings.focus=false;mind.Quiet=false;Settings.allowFullscreenActivity=true;
    float limit=Time.realtimeSinceStartup+LocalSpeech.StartupLimit+6;
    while((speechPlayer?.Ready!=true||avatarLoading)&&Time.realtimeSinceStartup<limit)yield return null;
    if(speechPlayer?.Ready!=true||speechPlayer.options.speechSpeaker!="Spark"){Debug.LogError("P15 voice not ready "+speechPlayer?.Error);yield break;}
    string replayFile=Path.Combine(dir,"rounds.tsv");
    if(File.Exists(replayFile)&&!extensionLog.Any(x=>x.subjectRound?.session=="qa-replay"))foreach(var row in File.ReadAllLines(replayFile)){
     var r=row.Split('\t');
     var receipt=Activity(MineId,"扫雷","QA","回放本机已结算局");
     receipt.subjectRound=new SubjectRound{owner=memory.CurrentPersonaId,session="qa-replay",utc=r[0],activity="扫雷",outcome=r[1],
       steps=int.Parse(r[2]),opened=int.Parse(r[3]),total=int.Parse(r[4]),studio=true};
    }
    Debug.Log("P15 replay rounds="+extensionLog.Count(x=>x.subjectRound!=null)+" voice="+speechPlayer.options.speechSpeaker);
   }
   SaveModelProfile(config,null);
   Debug.Log("DSH TASK setup core="+emotionCore.AgentDelegation+" followup="+emotionCore.AgentFollowup+" chat="+ChatBackendAvailable+" model="+config.model);
   if(!ChatBackendAvailable||!emotionCore.AgentDelegation)yield break;
   float readyDeadline=Time.realtimeSinceStartup+32;
   while((!DelegationAvailable||!delegateReady||!LedgerReady)&&Time.realtimeSinceStartup<readyDeadline)
    yield return new WaitForSecondsRealtime(.15f);
   if(!LedgerReady)Debug.LogWarning("DSH QA ledger restore timed out");
   yield return new WaitForSecondsRealtime(1);
   Debug.Log("DSH QA ledger ready="+LedgerReady+" saved="+receiptVersions.Count+
     " local="+Settings.saveLocalConversation+" auto="+AutomaticDelegation+
     " research="+researchLink+" lessons="+LessonsOn+" studies="+CurrentKnowledge().Count(d=>d.research!=null));
   int i=0;
   bool exportUsed=false;
   foreach(string row in script.Split('|')){
    if(File.Exists(Path.Combine(dir,"stop.qa")))yield break;
    int split=row.IndexOf(':');if(split<1)continue;
    string mode=row.Substring(0,split),prompt=row.Substring(split+1);
    bool flow=mode=="flow";
    if(flow&&(!taskCheck||!IsolatedAirCheck(dir))){
     Debug.LogError("DSH TASK requires isolated flow QA");yield break;
    }
    if(mode is "grant" or "air"){
     if(!taskCheck){Debug.LogError("DSH TASK not ready for room QA");yield break;}
     yield return CheckAirInput(dir,mode,prompt,++i);
     continue;
    }
    if(mode=="reset")ResetChat();
    float deadline=Time.realtimeSinceStartup+32;
    while((!DelegationAvailable||!delegateReady||DelegateOccupied)&&Time.realtimeSinceStartup<deadline)
     yield return new WaitForSecondsRealtime(.2f);
    if(!DelegationAvailable||!delegateReady||DelegateOccupied){Debug.LogError("DSH TASK not ready");yield break;}
    if(mode=="auto"&&!AutomaticDelegation||(mode=="manual"||mode=="research"||mode=="read"||mode=="decline"||flow)&&AutomaticDelegation)
     Debug.Log("DSH TASK "+ConfigureDelegation(new ControlRequest{flag=mode=="auto",extra=delegateLease,id=Harness}));
    int n=conversation.Count;
    string file=Path.Combine(dir,"chat-"+(++i).ToString("D2"));
    float began=Time.realtimeSinceStartup;
    Debug.Log("DSH TASK begin "+i+" mode="+mode+" text="+prompt+" t="+began.ToString("F3"));
    desktopEngagedUntil=Time.unscaledTime+32;
    if(taskCheck&&mode=="selection"){
     var coord=File.ReadAllText(Path.Combine(dir,"point.qa")).Split(',');
     var point=new GuidePoint{x=int.Parse(coord[0]),y=int.Parse(coord[1])};
     Settings.windows=Settings.guideExternal=true;
     cursorTrail.Enqueue(new CursorMark{x=point.x,y=point.y,root=GuideRoot(GuideAt(point),2).ToInt64(),ticks=DateTime.UtcNow.Ticks});
    }
    BeginChat(prompt);
    var originating=currentResponse;
    if(flow){
     var frame=session.Active?.subject;
     Debug.Log($"P24 QA input v={frame?.coachingVersion} delivered={frame?.coaching?.Length} learn={frame?.learn} store={frame?.store} link={frame?.researchDelegateVersion}");
    }
    if(taskCheck&&mode=="selection"){
     float limit=Time.realtimeSinceStartup+4;
     while(excerptConsent==null&&Time.realtimeSinceStartup<limit)yield return null;
     bool match=excerptConsent!=null&&excerptConsent==File.ReadAllText(Path.Combine(dir,"selection.qa"));
     Debug.Log("P19 QA selected exact="+match);
     if(excerptConsent!=null)AnswerQuestion(pendingQuestion.id,match?"first":"second");
    }
    TraceDelegate("routed="+(session.Active?.delegateSession!=null)+" ready="+delegateReady);
    deadline=Time.realtimeSinceStartup+(flow?100:53);
    while(modelStatusLive.pending&&Time.realtimeSinceStartup<deadline)yield return null;
    yield return new WaitForSecondsRealtime(.65f);
    if(flow&&(modelStatusLive.pending||currentResponse!=originating||File.Exists(Path.Combine(dir,"stop.qa")))){
     Debug.LogError("DSH TASK flow interrupted");yield break;
    }
    bool researchOffered=delegateOffer?.research!=null;
    if(mode=="research"&&!researchOffered)Debug.LogError("DSH QA missing research confirmation");
    if(delegateOffer!=null){
     var expected=delegateOffer;
     var panel=GetChatHud();
     if(panel.question==null){Debug.LogError("DSH TASK missing question");yield break;}
     ScreenCapture.CaptureScreenshot(file+"-preview.png");
     yield return new WaitForSecondsRealtime(.65f);
     if(delegateOffer!=expected||panel.question!=pendingQuestion){Debug.LogError("DSH TASK offer changed");yield break;}
     if(mode=="read"||mode=="reset")Debug.LogError("DSH TASK unexpected offer on read-only turn");
     // Networked QA requires its own explicit per-turn mode. Other test
     // scripts cannot silently accept a newly offered research operation.
     bool decline=flow?!(researchOffered&&expected.category=="research"&&expected.skill==null&&expected.behavior==null&&
       expected.basis==null&&expected.owner==originating&&expected.owner==currentResponse&&expected.prompt==prompt&&
       !AutomaticDelegation&&IsolatedAirCheck(dir)&&!File.Exists(Path.Combine(dir,"stop.qa"))):
       mode=="decline"||mode=="read"||mode=="reset"||researchOffered!=(mode=="research");
     if(flow)Debug.Log("DSH QA flow task="+expected.category+" confirmed="+!decline);
     var at=(decline?panel.secondChoice:panel.firstChoice).center;
     HandleDesktopChatEvent(GetChatHud(),new Event{type=EventType.MouseDown,button=0,mousePosition=at});
     yield return new WaitForSecondsRealtime(.12f);
     HandleDesktopChatEvent(GetChatHud(),new Event{type=EventType.MouseUp,button=0,mousePosition=at});
    }
    if(mode=="focus"&&delegateTask!=null){
     SetFocus(true);
     deadline=Time.realtimeSinceStartup+36;
     while(delegateTask!=null&&Time.realtimeSinceStartup<deadline)yield return new WaitForSecondsRealtime(.15f);
     yield return new WaitForSecondsRealtime(2);
     Debug.Log("DSH TASK focus held="+DelegateOccupied);SetFocus(false);
    }
    deadline=Time.realtimeSinceStartup+(mode=="research"||flow?210:mode=="dev"?180:60);
    while(DelegateOccupied&&Time.realtimeSinceStartup<deadline&&!File.Exists(Path.Combine(dir,"stop.qa")))yield return new WaitForSecondsRealtime(.16f);
    if((mode=="research"||flow)&&DelegateOccupied){Debug.LogError("DSH QA research timeout");yield break;}
    if(flow&&pendingQuestion!=null){
     var expected=studyFileConsent;
     var panel=GetChatHud();
     if(expected!=null&&panel.question==pendingQuestion&&panel.question.options[0]=="保存到桌面"){
      ScreenCapture.CaptureScreenshot(file+"-export.png");
      yield return new WaitForSecondsRealtime(.45f);
      if(expected!=studyFileConsent||panel.question!=pendingQuestion||originating!=currentResponse||
         originating!=expected.owner||!IsolatedAirCheck(dir)||File.Exists(Path.Combine(dir,"stop.qa")))yield break;
      var at=(exportUsed?panel.secondChoice:panel.firstChoice).center;
      exportUsed=true;
      HandleDesktopChatEvent(GetChatHud(),new Event{type=EventType.MouseDown,button=0,mousePosition=at});
      yield return new WaitForSecondsRealtime(.12f);
      if(expected==studyFileConsent&&panel.question==pendingQuestion)
       HandleDesktopChatEvent(GetChatHud(),new Event{type=EventType.MouseUp,button=0,mousePosition=at});
      Debug.Log("DSH QA flow export="+originating.studyFileState+" verified="+(originating.studyFile!=null));
     }else if(visionConsent!=null){
      Debug.LogWarning("DSH QA flow unexpected screen request, not approved");
      AnswerQuestion(pendingQuestion.id,"second");
     }
    }
    if(skillPreview!=null){
     var v=skillPreview;var view=GetChatHud();
     if(view.question==null){Debug.LogError("P17 missing review");yield break;}
     Debug.Log("P17 verified "+v.result.id+" attempt="+v.ticket.attempt+" cases="+v.result.count+" source="+v.ticket.skill.source);
     ScreenCapture.CaptureScreenshot(file+"-verified.png");
     yield return new WaitForSecondsRealtime(.7f);
     var at=(mode=="dev"?view.firstChoice:view.secondChoice).center;
     HandleDesktopChatEvent(GetChatHud(),new Event{type=EventType.MouseDown,button=0,mousePosition=at});
     yield return new WaitForSecondsRealtime(.12f);
     HandleDesktopChatEvent(GetChatHud(),new Event{type=EventType.MouseUp,button=0,mousePosition=at});
     deadline=Time.realtimeSinceStartup+22;
     while(devBusy&&Time.realtimeSinceStartup<deadline)yield return null;
     Debug.Log("P17 final "+v.ticket.owner.status);
     if(mode=="dev"&&v.ticket.owner.status=="completed"){
      if(v.ticket.skill.source=="mines"){
       string key=Guid.NewGuid().ToString("N");
       SkillEvent("mines",1,key,memory.CurrentPersonaId);
       SkillEvent("mines",1,key,memory.CurrentPersonaId);
       SkillEvent("mines",0,Guid.NewGuid().ToString("N"),memory.CurrentPersonaId);
       SkillEvent("mines",1,Guid.NewGuid().ToString("N"),memory.CurrentPersonaId);
      }else if(v.ticket.skill.source=="focus"){
       foreach(int min in new[]{25,10,30}){SkillFocus(true);skillFocusStart=DateTime.UtcNow.AddMinutes(-min);SkillFocus(false);}
      }
      while((skillEvents.Count>0||skillDelivery!=null)&&Time.realtimeSinceStartup<deadline)yield return null;
     }
    }
    if(draftPreview!=null){
     var w=draftPreview;string plugin=w.id;
     var panel=GetChatHud();
     if(panel.question==null||extensions.Find(plugin)!=null){Debug.LogError("DSH DRAFT invalid preview");yield break;}
     ScreenCapture.CaptureScreenshot(file+"-review.png");
     yield return new WaitForSecondsRealtime(.55f);
     bool install=mode=="install"||mode=="auto";
     var at=(install?panel.firstChoice:panel.secondChoice).center;
     HandleDesktopChatEvent(GetChatHud(),new Event{type=EventType.MouseDown,button=0,mousePosition=at});
     yield return new WaitForSecondsRealtime(.12f);
     HandleDesktopChatEvent(GetChatHud(),new Event{type=EventType.MouseUp,button=0,mousePosition=at});
     var entry=extensions.Find(plugin);
     Debug.Log("DSH DRAFT before=False installed="+(entry!=null)+" enabled="+entry?.enabled+" mode="+mode+" confirmed="+(draftPreview==null));
     if(entry!=null&&install){
      File.WriteAllBytes(file+"-extension.zip",w.zip);
      string topic=entry.manifest.rules[0].on;
      if(topic=="command.invoked")ExtensionControl(new ControlRequest{action="extension_test",id=plugin});
      else{EmitExtensionEvent(topic);EmitExtensionEvent(topic);}
      var stored=new ExtensionCatalog(profileDirectory).Find(plugin);
      Debug.Log("DSH DRAFT reload="+(stored?.enabled==true&&stored.automatic)+" queued="+extensionQueue.Count(x=>x.receipt.pluginId==plugin));
      deadline=Time.realtimeSinceStartup+26;
      while(extensionQueue.Any(x=>x.receipt.pluginId==plugin)&&Time.realtimeSinceStartup<deadline)yield return new WaitForSecondsRealtime(.1f);
      Debug.Log("DSH DRAFT screen="+DesktopChatVisible+" bubble="+PresentationNow.ExtensionBubble+" available="+PresentationNow.AutomaticExtensionWindow+" quiet="+mind.Quiet+" response="+(desktopReply==entry.manifest.rules[0].bubble)+" pose="+mind.State);
      Debug.Log("DSH DRAFT "+topic+" records="+string.Join(",",extensionLog.Where(x=>x.pluginId==plugin).Select(x=>x.status+"/"+x.detail)));
      yield return new WaitForSecondsRealtime(.45f);
      ScreenCapture.CaptureScreenshot(file+"-event.png");
     }
    }
    if(taskCheck){
     ScreenCapture.CaptureScreenshot(file+"-stage.png");
     yield return new WaitForSecondsRealtime(.32f);
     float until=Time.realtimeSinceStartup+14;
     while(Time.realtimeSinceStartup<until&&(stage!=null||currentResponse?.commitLesson!=null||
        currentResponse?.actionResult is "queued" or "loading" or "started")){
      if(stage==null&&currentResponse?.commitLesson!=null&&pagedDesktopReply&&pagedReply==desktopReply&&
         replyPageIndex+1<replyPages.Count&&GetChatHud().replyPage)ShowReplyPage(replyPageIndex+1);
      yield return null;
     }
     Debug.Log($"P19 turn={i} label={memory.Action(currentResponse?.action??"")?.label} action={currentResponse?.action} result={currentResponse?.actionResult} face={currentResponse?.expression} goal={currentResponse?.goal}");
     File.WriteAllText(file+"-receipt.json",JsonUtility.ToJson(currentResponse,true));
     File.WriteAllText(file+"-lines.json",Newtonsoft.Json.JsonConvert.SerializeObject(new{
      lines=conversation.Skip(n).Select(l=>new{l.role,l.text,l.source}),
      studies=CheckStudies(),
      coaching=flow&&LessonsOn?DeliveredCoaching():null
     },Newtonsoft.Json.Formatting.Indented));
    }
    if(replay){
     float until=Time.realtimeSinceStartup+23;
     bool heard=false;
     while(Time.realtimeSinceStartup<until&&(speechPlayer.Busy||stage!=null||currentResponse?.actionResult is "loading" or "started")){
      heard|=speechPlayer.Playing;yield return null;
     }
     Debug.Log($"P15 turn={i} heard={heard} speech={currentResponse?.speech?.completed} action={currentResponse?.action} result={currentResponse?.actionResult} face={currentResponse?.expression} goal={currentResponse?.goal}");
    }
    yield return new WaitForSecondsRealtime(.27f);
    var hud=GetChatHud();
    Debug.Log("DSH TASK end "+i+" pending="+DelegateOccupied+" headClear="+!hud.panel.Contains(DesktopHead())+
      " after="+(Time.realtimeSinceStartup-began).ToString("F3")+
      " saved="+receiptVersions.Count+" pages="+replyPages.Count+" elapsed="+modelStatusLive.milliseconds+" tokens="+modelStatusLive.inputTokens+
      " lines="+string.Join(" / ",conversation.Skip(n).Select(l=>l.source+" · "+l.text.Replace("\n"," "))));
    ScreenCapture.CaptureScreenshot(file+"-result.png");
    yield return new WaitForSecondsRealtime(1.55f);
   }
  }
 }
}
