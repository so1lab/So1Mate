using System;
using System.Collections;
using System.IO;
using System.Linq;
using UnityEngine;

namespace Mori {
 public sealed partial class So1MateApp {
  // CheckStage runs only with an isolated profile. Use a real directory worker
  // there and a synthetic leased mail job, never an account or connector.
  IEnumerator CheckCoordination(string path,Action<bool,string> check){
   if(string.IsNullOrEmpty(path)||path!=Environment.GetEnvironmentVariable("MORI_TEST_PROFILE"))yield break;
   ClearQuestion();CancelModelRequest(false);holdDialoguePose=false;
   var sandbox=Directory.CreateDirectory(Path.Combine(path,"coordination-"+Guid.NewGuid().ToString("N"))).FullName;
   var target=Directory.CreateDirectory(Path.Combine(sandbox,"inputs")).FullName;
   File.WriteAllText(Path.Combine(target,"sample.txt"),"test");
   capabilityJournal=new CapabilityJournal(sandbox);
   capabilityJournal.ConfigureFolder(new CapabilityFolder{path=target,grantId=Guid.NewGuid().ToString("N")});
   AddChat("user","检查指定文件夹","QA");
   var folder=StartCapability(FolderCapability.Id,"chat",false,"one-scan");
   var root=folder.id;
   AddChat("user","面包店","QA");
   var pending=session.Begin("","面包店",false);
   pending.traceId=currentResponse.id;
   float until=Time.realtimeSinceStartup+5;
   while(Time.realtimeSinceStartup<until)yield return null;
   var receipt=capabilityJournal.Find(root);
   check(receipt.status=="succeeded"&&deferredReports.Count==1&&!conversation.Any(l=>l.role=="assistant"&&l.response==receipt.response),
    "D2 real folder receipt waits behind generation: "+receipt.status);
   BeginChat("改为书店");BeginChat("只用文字");
   check(pending.Cancellation.IsCancellationRequested&&pendingInput?.count==3&&pendingInput.text=="面包店\n改为书店\n只用文字"&&
    pendingInput.root==pending.traceId&&currentResponse.parentId!=null,"D1 three inputs in order with lineage");
   check(!session.Finish(pending,new ConversationResult{Reply=new ConversationReply{text="旧答复"}})&&modelStatusLive.pending,
    "D1 obsolete result cannot commit");
   check(TextConstraint(pendingInput?.text)&&!holdDialoguePose,"D2 text only is scoped to one turn");
   CancelModelRequest(false);desktopReplyUntil=0;
   FlushReports();FlushReports();
   check(deferredReports.Count==0&&conversation.Count(l=>l.role=="assistant"&&l.response==receipt.response)==1,
    "D2 deferred result reported once");
   check(TryRecallQuery("刚才文件夹检查结果呢",out var detail,out var stored)&&stored.id==root&&detail.Contains(receipt.detail)&&
    capabilityJournal.Runs.Count==1&&capabilityJobs.Count==0,"D2 folder lookup without another scan");
   var test=session.Begin("","",true);
   BeginChat("下一句");BeginChat("再下一句");
   check(waitingInputs.Select(i=>i.text).SequenceEqual(new[]{"下一句","再下一句"})&&!test.Cancellation.IsCancellationRequested,
    "D1 connection test isolated from plain inputs");
   BeginChat("先别动");
   check(holdDialoguePose&&waitingInputs.Count==0&&!modelStatusLive.pending&&test.Cancellation.IsCancellationRequested,
    "D1 local stop preempts queue");
   holdDialoguePose=false;
   CapabilityJob MockMail(string status){
    AddChat("user","查询未读邮件","QA");
    var run=new CapabilityRun{id=Guid.NewGuid().ToString("N"),toolId=MailUnreadTool,name="模拟邮箱",source="chat",provider="qa",
     status=status,grantId="qa",createdAt=CapabilityJournal.Now(),updatedAt=CapabilityJournal.Now(),response=currentResponse};
    currentResponse.operationId=run.id;currentResponse.goal=run.toolId;
    var job=new CapabilityJob{run=run,lease="one",deadline=DateTime.UtcNow.AddSeconds(30)};
    capabilityJournal.Record(run);capabilityJobs.Add(job);ShowMailTask(run);
    return job;
   }
   var mail=MockMail("running");
   liftCheckRunning=true;var grab=feet+new Vector2(0,-90);
   BeginDrag(grab);UpdateDrag(grab+new Vector2(20,-60));
   BeginChat("先别动");
   check(holdDialoguePose&&dragging&&moved&&mail.run.response.delivery=="quiet"&&mail.lease=="one"&&capabilityJobs.Contains(mail),
    "D2 stop while held preserves mail lease");
   FinishCapability(mail,"succeeded","模拟未读 3 封");ReportCapability(mail.run,mail.run.detail,false);
   check(mail.run.response.completionPosture=="held"&&GetChatHud().mailId==null&&deferredReports.Count==0&&
    !conversation.Any(l=>l.role=="assistant"&&l.response==mail.run.response),"D2 quiet completion while held");
   EndDrag();liftCheckRunning=false;
   yield return new WaitForSecondsRealtime(2);
   BeginChat("刚才查到了吗");
   check(currentResponse.relatedOperationId==mail.run.id&&capabilityJobs.Count==0&&capabilityJournal.Runs.Count==2&&
    conversation.Last().text.Contains("3 封")&&holdDialoguePose,"D2 explicit recall without resubmission");
   holdDialoguePose=false;
   var quiet=MockMail("running");
   BeginChat("继续查，先别告诉我");
   check(!holdDialoguePose&&quiet.run.response.delivery=="quiet"&&capabilityJobs.Contains(quiet),"D2 only silence this job");
   BeginChat("别查了");
   check(!capabilityJobs.Contains(quiet)&&quiet.run.status=="interrupted","D2 dispatched query cancellation unconfirmed");
   var queued=MockMail("queued");BeginChat("别查了");
   check(queued.run.status=="cancelled"&&capabilityJobs.Count==0,"D2 cancellation before dispatch");
   var waiting=MockMail("running");
   session.Begin("","generation",false);
   FinishCapability(waiting,"succeeded","模拟未读 5 封");ReportCapability(waiting.run,waiting.run.detail,false);
   check(deferredReports.Any(x=>x.id==waiting.run.id),"D2 result queued when channel busy");
   session.Cancel();BeginChat("上次有几封未读邮件");
   check(currentResponse.relatedOperationId==waiting.run.id&&desktopMailTaskId==null&&deferredReports.Count==0&&
    conversation.Last().text.Contains("5 封"),"D2 recall consumes queued notification");
   var disk=new CapabilityJournal(sandbox);
   check(disk.Available&&disk.Find(root)?.status=="succeeded"&&disk.Find(mail.run.id)?.response.delivery=="quiet"&&
    disk.Find(quiet.run.id)?.status=="interrupted","D2 persisted terminal receipts");
  }

  IEnumerator CheckVisits(Action<bool,string> check){
   if(string.IsNullOrEmpty(Environment.GetEnvironmentVariable("MORI_TEST_PROFILE")))yield break;
   Settings.windows=true;holdDialoguePose=false;Settings.allowFullscreenActivity=true;
   ClearQuestion();CloseVisits();
   void CloseVisits(){peerFixture=null;FinishDialogueWalk(false,"test_end");}
   check(AdaptiveSteps,"D3 negotiated 3 steps and 1 read retry");
   var legacy=new Delegation("legacy","visit_peer",false);
   check(!legacy.RetryRead()&&legacy.Advance("approach")&&legacy.Advance("verify")&&!legacy.Advance("extra"),"D3 finite steps and no retry for old core");
   var same=new ActorDescription{id="qa-peer",name="测试同桌"};
   PeerWindow At(float x,long hwnd=1)=>new PeerWindow{handle=hwnd,center=new Vector2(x,Ground()),actor=same,testDestination=new Vector2(x,Ground())};
   PeerWindow target=null;
   float Offset(float delta)=>feet.x<W/2?feet.x+delta:feet.x-delta;
   ResponseRecord StartVisit(){
    AddChat("user","去同桌身边","QA");
    var owner=currentResponse;
    BindPeer(owner,same,"同桌");
    RouteActorMove(new ConversationReply{moveId=PeerMove},PlanGestures("去同桌身边"),"去同桌身边");
    return owner;
   }
   IEnumerator WaitForVisit(ResponseRecord owner){
    float until=Time.unscaledTime+5;
    while(owner.movementResult is ("started" or "locating")&&Time.unscaledTime<until)yield return null;
    Debug.Log("Visit "+owner.movementResult+" "+owner.movementReason+" "+JsonUtility.ToJson(owner.delegation));
   }
   try{
    peerFixture=()=>target;
    float x=Offset(170);target=At(x);
    var movedPeer=StartVisit();
    yield return new WaitForSecondsRealtime(.38f);
    target=At(Offset(68),2);
    yield return WaitForVisit(movedPeer);
    check(movedPeer.movementResult=="arrived"&&movedPeer.delegation?.verified==true&&movedPeer.delegation.readRetries==1&&
     movedPeer.delegation.step==3&&Mathf.Abs(feet.x-target.center.x)<=6&&Mathf.Abs(feet.x-x)>8,"D3 same actor new window, verify fresh destination");
    target=At(Offset(220));
    var gone=StartVisit();yield return new WaitForSecondsRealtime(.38f);
    target=null;yield return WaitForVisit(gone);
    check(gone.movementResult=="interrupted"&&gone.movementReason=="target_unavailable"&&gone.delegation?.verified==false&&
     !conversation.Any(l=>l.response==gone&&l.source=="本机 · 到达回执"),"D3 lost target gives no arrival");
    target=At(feet.x);
    var changed=StartVisit();yield return new WaitForSecondsRealtime(.07f);
    target.actor=new ActorDescription{id="other",name="另一个角色"};
    yield return WaitForVisit(changed);
    check(changed.movementResult=="skipped"&&changed.delegation?.verified==false,"D3 actor replaced at final check");
    target=At(Offset(180));var held=StartVisit();
    yield return new WaitForSecondsRealtime(.32f);
    liftCheckRunning=true;var hand=feet+new Vector2(0,-90);
    BeginDrag(hand);UpdateDrag(hand+new Vector2(20,-60));
    yield return new WaitForSecondsRealtime(.45f);
    check(held.movementResult=="interrupted"&&held.movementReason=="lifted"&&held.delegation?.verified==false&&dialogueWalk==null,
     "D3 lift stops visit, late sample cannot claim arrival");
    EndDrag();liftCheckRunning=false;
   }finally{CloseVisits();}
  }

  IEnumerator CheckInvitationWindow(){
   if(!desktop.HasStartupVirtualDesktop)yield break;
   testingShare=true;Settings.windows=false;
   qaAttentionOffset=new Vector2(600,-180);
   Settings.autonomous=mind.Autonomous=true;
   nextDesktopObservation=Time.unscaledTime+515;
   desktopObservation=new DesktopObservation{windowAvailable=true,idleSeconds=23,playback="paused"};
   bool observed=false;
   for(int i=0;i<244;i++){
    yield return new WaitForSecondsRealtime(2);
    if(!observed&&invitation!=null&&!string.IsNullOrEmpty(invitation.turn.firstPaintUtc)){
     observed=true;
     Debug.Log("WINDOW C candidate registered, relation="+invitation.thread.relation);
    }
    if(i%5==0)Debug.Log("WINDOW C elapsed="+(i*2)+" allowed="+AllowTalkTopics+" shown="+sharePainted+" topic="+
     (threads.Count>0&&threads[0].subject!=null)+" candidate="+(invitation!=null)+" ready="+ShareEligible+" outcome="+shareOutcome);
   }
  }
  static void CheckSpeechGlances(Action<bool,string> check){
   const string line="想起来了，原来是它。";
   var beat=new SpeechBeat{text=line,style="thinking",pace="steady",cue="idea",focus="原来",gaze="aside",gesture="tilt"};
   var speech=new SpeechDirective{mode="allow",beats=new[]{beat}};
   check(!DirectedFace(beat)&&!DirectedEyes(beat),"legacy voice beats still use the original envelope");
   var next=new PerformanceBeat{segment="b",when="on_show",gaze="aside"};
   var segue=new BeatClock(new PerformanceDraft{segments=new[]{new TurnSegment{id="a"},new TurnSegment{id="b"}},
    beats=new[]{next}},new[]{beat,new SpeechBeat{text="第二句话。"}});
   check(segue.CanOverlapClip,"voice and eyes can continue during an authored gesture");
   next.gesture="nod";
   check(!segue.CanOverlapClip,"no competing body track during an authored gesture");
   next.gesture=null;segue.NextSpeech.pinned=true;
   check(!segue.CanOverlapClip,"explicit marks keep their own gesture slot");
   var shaped=new SpeechBeat{facePeak=68,faceRest=29,faceAttackMs=160,gaze="up",gazeMode="ponder",eyePower=80};
   check(DirectedFace(shaped)&&DirectedEyes(shaped)&&
    DirectedWeight(shaped,true,true,.15f,2)==0&&DirectedWeight(shaped,true,true,.28f,2)==1&&
    DirectedWeight(shaped,true,true,1.9f,2)==0,"binary face gives pupils a lead and releases without blending");
   check(Mathf.Abs(DirectedWeight(shaped,false,true,.19f,2)-.68f)<.01f&&
    Mathf.Abs(DirectedWeight(shaped,false,true,1.1f,2)-.29f)<.01f&&
    DirectedWeight(shaped,false,true,1.1f,.04f)<.05f,"continuous face attacks, settles, releases on voice time");
   check(EyeShape("ponder",.51f)>.90f&&EyeShape("glance",.51f)==0&&
    EyeShape("check",.51f)<.25f&&EyeShape("soft",.06f)<.3f,"separate short, checking, pondering and soft eye curves");
   shaped.eyePower=400;shaped.faceRest=88;
   check(!DirectedEyes(shaped)&&!DirectedFace(shaped),"untrusted envelopes cannot override legacy limits");
   var draft=SpeechScore(speech,line);
   check(BeatClock.Valid(draft,line,speech.beats)&&draft.beats.Single().gaze=="aside"&&
    draft.beats.Single().gesture=="tilt","unprompted glance coexists with a spoken gesture");
   if(draft==null)return;
   var owner=new ResponseRecord{id="qa-glance"};
   var run=new Stage{owner=owner,clock=new BeatClock(draft,speech.beats),playing=draft.beats[0],duration=1};
   PrepareStageEffects(run,draft,speech.beats);
   var eye=owner.effects.Single(e=>e.channel=="gaze");
   check(PlayedChannels(owner).Length==0,"a suggested glance does not count as experience");
   eye.state="started";eye.startedUtc=DateTime.UtcNow.ToString("o");
   run.channels.Add(eye);run.age=1;
   check(CloseStageChannels(run)&&PlayedChannels(owner).SequenceEqual(new[]{"gaze=aside"}),
    "completed glance reaches the next conversation independently of its body channel");
   beat.gaze="unknown";
   check(SpeechScore(speech,line)==null,"no uncalibrated glance reaches the head");
   var look=StageAim("aside",true,0,false);
   var head=Vector2.zero;float nod=0;
   ContactPose contact=default;PetBody.ScreenPose screen=default;
   ProjectGlance(look,"tilt","aside",.04f,.4f,1,ref head,ref nod,ref contact,ref screen);
   check(screen.eyes.x<-.3f&&head==Vector2.zero&&screen.turn==0&&
    CompanionExpressions.SpokenEyeWeight(screen.eyes)>.99f,"lateral glance clears the eyelids before the head turns");
   ProjectGlance(look,"shake","aside",.43f,1,1,ref head,ref nod,ref contact,ref screen);
   check(Mathf.Abs(head.x)<.15f&&screen.eyes.x<-.7f&&Mathf.Abs(screen.turn)<1,
    "shake owns head yaw without losing the eye target");
   // ProjectGlance adds to this frame's pose. Start the next scenario
   // with a new frame, not the downward offset of the previous side glance.
   head=Vector2.zero;nod=0;contact=default;screen=default;
   ProjectGlance(StageAim("down",false,0,false),"nod","down",.43f,1,1,ref head,ref nod,ref contact,ref screen);
   check(screen.eyes.y<-.8f&&head.y>-.4f&&nod>0&&nod<2,"downward glance does not double a nod");
   ProjectGlance(look,"tilt","aside",1,0,1,ref head,ref nod,ref contact,ref screen);
   check(screen.eyes==Vector2.zero&&CompanionExpressions.SpokenEyeWeight(screen.eyes)==0,
    "released gaze restores the expression and idle blink");
   check(StageAim("user",true,353,false).x<-.2f&&Mathf.Abs(StageAim("user",true,353,true).x)<.01f,
    "camera contact accounts for seated and standing rest yaw");
  }
  static void CheckSpeechSequence(Action<bool,string> check){
   CheckSpeechGlances(check);
   check(ReportedPointer("路上有人指着前面说快看。")&&ReportedPointer("她指着一幅画问我多少钱。")&&
     ReportedPointer("他说“我指的这个好看”")&&!ReportedPointer("我指着的这个按钮怎么用？")&&
     !ReportedPointer("刚才同学指了指我。现在帮我看看鼠标下面是什么？"),"reported speech cannot request a desktop probe");
   var padding=new float[SpeechMouth.Rate/5];padding[padding.Length/2-1]=.05f;
   check(Mathf.Abs(LocalSpeech.PlayedQuiet(padding,padding.Length,padding.Length)-.1f)<.001f&&
    LocalSpeech.PlayedQuiet(padding,padding.Length,padding.Length-1)==0,"credit only the played quiet tail");
   var join=new SpeechDirective{mode="allow",beats=new[]{
    new SpeechBeat{text="等等。",style="neutral",pace="steady",pauseMs=90,joinSpeech=true},
    new SpeechBeat{text="想到了。",style="happy",pace="steady"}}};
   var credit=new BeatClock(SpeechScore(join,"等等。想到了。"),join.beats);
   check(credit.MayLendLead&&!credit.JoinedPrevious,"a sealed unmarked lead can prefetch without exposing the next clause");
   join.beats[0].focus="等等";
   check(!credit.MayLendLead,"an unresolved focus retains its worker until audible");
   join.beats[0].focus=null;
   join.beats[1].pinned=true;
   check(!credit.MayLendLead&&!credit.CanJoin,"a pinned second cue keeps its explicit pause");
   join.beats[1].pinned=false;
   check(Mathf.Abs(LocalSpeech.SafeLead(padding)-.08f)<.001f,"only preserved leading quiet is credited");
   padding[0]=.001f;
   check(LocalSpeech.SafeLead(padding)==0&&LocalSpeech.SafeLead(null)==0,"no quiet credit across an audible onset");
   credit.Advance(.01f,true,true,_=>{},()=>{},true);
   credit.AccountQuiet(.13f);
   credit.Advance(.01f,true,true,_=>{},()=>{},false,true);
   check(credit.Next()&&credit.index==1&&credit.JoinedPrevious&&!credit.CanJoin,
    "a delayed tick cannot append a second pause to a completed clause");
   const string line="看那颗星星。  星星在眨眼。我们回家吧。";
   var d=new SpeechDirective{mode="allow",beats=new[]{
    new SpeechBeat{text="看那颗星星。",focus="星星",gaze="up",gesture="tilt",cue="idea",style="happy",pace="quick",pauseMs=220,pinned=true},
    new SpeechBeat{text="星星在眨眼。",focus="眨眼",gesture="blink",cue="listen",style="thinking",pace="gentle",pinned=true},
    new SpeechBeat{text="我们回家吧。",focus="回家",gesture="tilt",gaze="user",style="gentle",pace="steady",pinned=true}
   }};
   var draft=SpeechScore(d,line);
   check(BeatClock.Valid(draft,line,d.beats)&&string.Concat(draft.segments.Select(s=>s.text))==line&&
    draft.beats.Select(b=>b.focusQuote).SequenceEqual(new[]{"星星","眨眼","回家"}),"speech segments preserve exact text and local anchors");
   if(draft==null)return;
   var clock=new BeatClock(draft,d.beats);int starts=0;
   void Advance(float dt,bool audible=false,bool played=false)=>clock.Advance(dt,true,true,_=>starts++,()=>{},audible,played);
   Advance(.02f,true);Advance(2,true);
   check(!clock.Next()&&clock.phase==BeatClock.Phase.Reading&&starts==1&&clock.Speech.style=="happy"&&clock.Pace=="quick",
    "current segment owns the audio clock");
   Advance(.01f,played:true);Advance(.20f);
   check(!clock.Next(),"short pause cannot reveal the next segment early");
   Advance(.03f);
   check(clock.Next()&&clock.Speech.style=="thinking"&&clock.Pace=="gentle"&&clock.At("on_show")?.gesture=="blink",
    "next segment receives its own style, pace and gesture");
   Advance(.01f,true);Advance(.01f,played:true);Advance(.01f);
   check(clock.Next()&&clock.Speech==d.beats[2]&&starts==2,"no extra reading delay after short audio");

   var owner=new ResponseRecord{id="qa-voice",plan=new TurnPlan{segments=Array.Empty<TurnSegment>(),beats=Array.Empty<PerformanceBeat>()}};
   var run=new Stage{owner=owner,clock=new BeatClock(draft,d.beats),playing=draft.beats[0]};
   PrepareStageEffects(run,draft,d.beats);
   AppendStagePart(run);
   check(run.clock.NextSpeech==d.beats[1]&&owner.plan.segments.Length==1&&owner.plan.beats.Length==1,
    "preparing the next segment does not publish its text or focus");
   var first=run.CurrentSpeech;
   FinishStageSpeech(first,"completed",12000,12000,null);
   var tilt=owner.effects.First(e=>e.channel=="action");
   tilt.state="started";tilt.startedUtc=first.startedUtc;run.channels.Add(tilt);
   var gaze=owner.effects.First(e=>e.channel=="gaze");run.channels.Add(gaze);
   check(CloseSpeechTail(run)&&gaze.state=="skipped"&&tilt.state=="started","no late gaze after last audio sample");
   CloseStageChannels(run,true);
   run.clock.index=1;
   AppendStagePart(run);
   var second=run.CurrentSpeech;
   FinishStageSpeech(second,"interrupted",6400,12000,"voice_start");
   FinishStageSpeech(second,"completed",12000,12000,null);
   SkipStageRemainder(run,"voice_start");
   check(first.state=="completed"&&second.state=="interrupted"&&run.speechEffects[2].state=="skipped"&&
    owner.effects.Where(e=>e.target=="tilt").Select(e=>e.state).SequenceEqual(new[]{"completed","skipped"})&&
    owner.plan.beats.Length==2&&owner.effects.All(e=>e.state!="scheduled"),"barge-in preserves completed segment and drops unseen tail");

   var plain=new SpeechDirective{mode="allow",beats=new[]{new SpeechBeat{text="晚安。",style="gentle"}}};
   var words=SpeechScore(plain,"晚安。");
   check(BeatClock.Valid(words,"晚安。",plain.beats)&&words.beats.Length==0&&!BeatClock.Valid(words,"晚安。"),
    "speech-only segment cannot invent a body beat");
   check(SpeechScore(d,line.Replace("回家","出门"))==null&&SpeechScore(d,line+"再见。")==null,"rewritten line or missing tail rejects the whole sequence");
   d.beats[0].focus=null;check(SpeechScore(d,line)==null,"pinned gesture requires an exact mark");d.beats[0].focus="星星";
   d.beats[1].focus="回家";check(SpeechScore(d,line)==null,"anchor cannot cross segments");
   d.beats[1].focus="眨眼";d.beats[2].gesture="clip";check(SpeechScore(d,line)==null,"speech never authorizes a clip");
   foreach(var gesture in SpokenMovements){
    d.beats[2].gesture=gesture;
    var bounded=SpeechScore(d,line);
    check(bounded!=null&&bounded.beats[2].gesture==gesture&&BeatClock.Valid(bounded,line,d.beats),"spoken body channel "+gesture);
   }
   d.beats[2].gesture="walk";check(SpeechScore(d,line)==null,"spoken body cannot navigate");
   d.beats[2].gesture="nod";d.beats[0].pauseMs=1001;check(SpeechScore(d,line)==null,"bounded pauses");
   d.beats[0].pauseMs=0;d.beats[2]=null;check(SpeechScore(d,line)==null,"missing speech segment");
  }
  IEnumerator CheckStage(string path){
   bool ok=true;
   void Check(bool value,string what){Debug.Log((value?"PASS: ":"FAIL: ")+what);ok&=value;}
   yield return new WaitForSecondsRealtime(2.2f);
   for(int i=0;i<150&&avatarLoading;i++)yield return new WaitForSecondsRealtime(.1f);
   Settings.quietHours=false;Settings.focus=false;mind.Autonomous=false;mind.Quiet=false;Settings.windows=true;
   Settings.allowFullscreenActivity=true;
   Settings.connection.desktopBubble=true;
   nextDesktopObservation=float.PositiveInfinity;
   qaPeerTargets=Array.Empty<Vector2>();peerLookUntil=0;
   // Measure the actual handshake instead of sampling it once during cold launch.
   var handshakeDeadline=Time.realtimeSinceStartup+5f;
   while(!emotionCore.Ready&&Time.realtimeSinceStartup<handshakeDeadline)yield return null;
   Check(emotionCore.Ready&&emotionCore.PerformanceV2,"v2 negotiated");
   var leadSamples=new float[SpeechMouth.Rate];
   Check(LocalSpeech.LeadPadding(leadSamples,24000,-1,true)==0,"never skip an unknown attack");
   Check(LocalSpeech.LeadPadding(leadSamples,24000,12000,true)==6720,"bounded digital padding");
   Check(LocalSpeech.LeadPadding(leadSamples,15360,12000,false)==0,"never shorten first stream buffer");
   Check(LocalSpeech.LeadPadding(leadSamples,17760,12000,false)==2400,"streaming reserve after seek");
   leadSamples[2640]=.0008f;
   Check(LocalSpeech.LeadPadding(leadSamples,24000,12000,true)==720,"keep soft onset and attack margin");
   leadSamples[1200]=.001f;
   Check(LocalSpeech.LeadPadding(leadSamples,24000,12000,true)==0,"do not trim soft attack");
   Check(LocalSpeech.FastTier(.29f,6,0)==6&&LocalSpeech.FastTier(.248f,5,2)==5&&
    LocalSpeech.FastTier(.4f,6,2)==0&&LocalSpeech.FastTier(.01f,6,2)==0,"tier uses real complete packets");
   Check(LocalSpeech.StreamSize(5,2,0,1)==5&&LocalSpeech.StreamSize(6,2,1,0)==8&&
    LocalSpeech.StreamSize(5,2,0,16)==8,"underrun and idle reset fast tier");
   Check(LocalSpeech.StartSamples(5,false,true)==9600&&LocalSpeech.StartSamples(6,false,true)==11520&&
    LocalSpeech.StartSamples(6,true,true)==12000&&LocalSpeech.StartSamples(5,false,false)==12000,"short lead without changing resume reserve");
   Check(LocalSpeech.PacketGuard(5,.35f,0,.24f)==0&&LocalSpeech.PacketGuard(6,.55f,0,.49f)>.15f,"short packet reserve");
   Check(LocalSpeech.PacketSize(1,0)==8&&LocalSpeech.PacketSize(2,0)==7&&LocalSpeech.PacketSize(2,1)==8,"only stable streams earn lower startup latency");
   Check(LocalSpeech.PairQuality(1,.37f)==2&&LocalSpeech.PairQuality(2,.4f)==0&&LocalSpeech.PairQuality(1,0)==0,"late or batched packets lose qualification");
   Check(LocalSpeech.PairQuality(1,.383f,8)==2&&LocalSpeech.PairQuality(2,.43f,8)==0&&LocalSpeech.PairQuality(2,.383f,7)==0,"qualify against projected cadence, measure actual short packets");
   Check(LocalSpeech.PacketGuard(8,.63f,.43f)==0&&LocalSpeech.PacketGuard(7,.585f,.38f)==0&&
    LocalSpeech.PacketGuard(8,.70f,.61f)==0,"normal and recovered cadence do not hold the first sound");
   float shortGuard=LocalSpeech.PacketGuard(6,.533f,.353f,.323f);
   Check(.48f+shortGuard-.512f>.10f&&shortGuard<=.16f,"short packet reserve covers second-packet jitter");
   Check(LocalSpeech.BufferWait(shortGuard,.18f,false,11520,false)==0&&
    LocalSpeech.BufferWait(shortGuard,0,false,11520,true)==0,"primed or sealed short speech has no extra hold");
   float slowGuard=LocalSpeech.PacketGuard(8,.838f,0);
   Check(LocalSpeech.PacketGuard(8,1.039f,.45f,.45f)==0&&LocalSpeech.PacketGuard(8,.82f,.63f,.667f)>.20f,
    "discarded draft time is not slow decoding, sustained slow supply still holds");
   Check(LocalSpeech.PairQuality(1,.45f,8,.44f)==2&&LocalSpeech.PairQuality(1,.45f,8,.53f)==0,
    "synthesis and packet arrival must both support a shorter lead");
   Check(LocalSpeech.FullPacket(8,new string('a',40960))&&!LocalSpeech.FullPacket(8,new string('a',20480))&&
    LocalSpeech.FullPacket(7,new string('a',35840))&&!LocalSpeech.FullPacket(7,null),
    "short tail cannot qualify a stream for faster playback");
   Check(slowGuard<=.26f&&Enumerable.Range(1,4).All(i=>slowGuard+i*.64f-i*.667f>.10f),
    "slow delivery keeps four consecutive packets above low water");
   Check(LocalSpeech.PacketGuard(8,.757f,.667f)>.12f&&LocalSpeech.PacketGuard(8,.757f,.44f)==0&&
    LocalSpeech.PacketGuard(8,7,2)<=.26f,"recent supply informs the guard within a fixed ceiling");
   Check(LocalSpeech.BufferWait(slowGuard,.3f,false,15360,false)==0&&
    LocalSpeech.BufferWait(slowGuard,0,false,15360,true)==0&&LocalSpeech.BufferWait(slowGuard,0,false,30720,false)==0,
    "preparation age, sealed clips and queued packets avoid a redundant delay");
   Check(LocalSpeech.BufferWait(0,.07f,true,17300,false)>.08f&&LocalSpeech.BufferWait(0,.17f,true,17300,false)==0,
    "resume restores headroom after starvation");
   var reply=new ConversationReply{participation="act",text="嗯，我想好了。先把周一藏起来。",performance=new PerformanceDraft{
    version=2,intent="tease",segments=new[]{new TurnSegment{id="a",text="嗯，我想好了。"},new TurnSegment{id="b",text="先把周一藏起来。"}},
    beats=new[]{
     new PerformanceBeat{id="ready",segment="a",when="before_show",gaze="up"},
     new PerformanceBeat{id="one",segment="a",when="on_show",gesture="nod",tone="neutral"},
     new PerformanceBeat{id="two",segment="b",when="on_show",gesture="shrug",tone="thinking",gaze="aside"},
     new PerformanceBeat{id="last",segment="b",when="after_read",pause="half",gesture="small_laugh",tone="mischievous"}
    }}};
   Check(RequestedActionSentence("第一句说早安，第二句挥挥手")==2&&
    RequestedActionSentence("第一句摇头，第二句说早安")==1&&RequestedActionSentence("第一句报时，最后一句点头")==-1,"C ordinal belongs to gesture");
   Check(SentenceActionStart("第一。第二？第三。",3)==6&&SentenceActionStart("没有下一句。",2)<0,"C no fabricated sentence");
   Check(AlignDialogueClauses("早上好，出门带伞。",2)=="早上好。出门带伞。"&&
    AlignDialogueClauses("收到1,200元。",2)=="收到1,200元。"&&AlignDialogueClauses("晚安。",2)=="晚安。"&&
    AlignDialogueClauses("他说“明早，再见”。",2)=="他说“明早，再见”。","C preserve words and quoted boundaries");
   Check(!CandidateAge(89)&&CandidateAge(95)&&!CandidateAge(600),"C invitation expires rather than catching up");
   var d=reply.performance;
   Check(!BeatClock.Valid(d,"different"),"text drift rejected");
   var aligned=JsonUtility.FromJson<PerformanceDraft>(JsonUtility.ToJson(d));
   var noComma=reply.text.Replace("，","");
   Check(BeatClock.Valid(aligned,noComma)&&string.Concat(aligned.segments.Select(p=>p.text))==noComma,"separator alignment preserves displayed text");
   var pause=JsonUtility.FromJson<PerformanceDraft>(JsonUtility.ToJson(d));
   pause.segments[0].text="等一下——";pause.segments[1].text="想到啦。";
   Check(BeatClock.Valid(pause,"等一下，想到啦。")&&pause.segments[0].text=="等一下，","pause punctuation keeps boundary");
   Check(!BeatClock.Valid(d,reply.text.Replace("好","不好")),"negation cannot be aligned");
   var amount=JsonUtility.FromJson<PerformanceDraft>(JsonUtility.ToJson(d));
   amount.segments[0].text="1,234";
   Check(!BeatClock.Valid(amount,"1234"+amount.segments[1].text),"numeric boundary protected");
   Check(!BeatClock.Valid(d,reply.text.Replace("。","？")),"question polarity protected");
   Check(GestureLine("我挥手。明天见。")=="明天见。","safe spoken clause survives");
   Check(TextConstraint("只输出结果")&&!TextConstraint("讲个笑话"),"explicit text constraint");
   d.beats[1].id="ready";Check(!BeatClock.Valid(d,reply.text),"duplicate rejected");d.beats[1].id="one";
   d.beats[2].gesture="run";Check(!BeatClock.Valid(d,reply.text),"unknown gesture rejected");d.beats[2].gesture="shrug";
   var legacy=BuildTurnPlan(reply.text,new PerformanceDraft{version=1,segments=d.segments,actionSegmentId="b"},action:DialogueNod);
   Check(legacy.version==1&&legacy.actionSegmentId=="b","legacy second clause");
   AddChat("user","先别动","QA");
   Check(!TryStage(reply,PlanGestures("先别动"),reply.text,"QA"),"stillness blocks stage");
   Settings.connection.desktopBubble=false;
   Check(!TryStage(reply,PlanGestures("你好"),reply.text,"QA"),"disabled bubble blocks stage");
   Settings.connection.desktopBubble=true;
   var silent=new ConversationReply{participation="words",expressionTone="shared_joke",expression="preset:happy"};
   ResolveDelivery(silent,PlanGestures("只用文字"),"只用文字","可以",true,true);
   Check(silent.textOnly&&silent.participation=="words","explicit words beat face");
   var happy=new ConversationReply{participation="words",expressionTone="shared_joke",expression="preset:happy"};
   ResolveDelivery(happy,PlanGestures("聊聊"),"聊聊","好呀",true,true);
   Check(happy.participation=="face"&&happy.expression=="preset:happy","eligible face without body action");
   var unanchored=new ConversationReply{participation="act",text="原文里没有那个停顿。",arc=new DialogueArc{intent="share",pivot="不存在",accent="celebrate",gesture="clip"}};
   ResolveDelivery(unanchored,PlanGestures("聊聊"),"聊聊",unanchored.text,true,true);
   Check(unanchored.participation=="face"&&unanchored.expression!=null&&unanchored.performance==null&&unanchored.actionId==null,"missing anchor retains a face without a clip");
   var samples=new LocalFaces();
   var profiles=new System.Collections.Generic.List<ExpressionProfile>{
    new ExpressionProfile{id="preset:happy",label="开心"},
    new ExpressionProfile{id="custom:07",label="07",chatMode="auto"},
    new ExpressionProfile{id="custom:08",label="08",chatMode="off",faceEdited=true,description="manual"},
    new ExpressionProfile{id="custom:09",label="09",chatMode="auto"}
   };
   samples.Add(profiles[0],new float[]{24,10,0},new float[3]);
   samples.Add(profiles[1],new float[]{18,8,0},new float[3]);
   samples.Add(profiles[2],new float[]{23,9,0},new float[3]);
   samples.Add(profiles[3],new float[]{0,0,24},new float[3]);
   samples.Classify();samples.Apply(profiles);
   Check(RoleVocabulary.Face(profiles[1]).Contains("celebrate")&&profiles[1].visualFamily==profiles[0].visualFamily,"scaled visual alias finds local cue and family");
   Check(profiles[2].description=="manual"&&ChatExpressionState(profiles[2],true,default)=="manual_only","manual expression override survives classification");
   Check(RoleVocabulary.Face(profiles[3]).Length==0&&ChatExpressionState(profiles[3],false,default)=="by_request","unrelated expression stays out of chat");
   var jokePlan=PlanGestures("聊聊");
   var joke=new ConversationReply{participation="words",expressionTone="playful_decline",expression="custom:dislike"};
   Check(RequestedMotionFace(jokePlan,joke,"nod")==null,"cooperative gesture excludes accidental refusal");
   recentDialogueFaces["custom:dislike"]=Time.time;
   ResolveDelivery(joke,jokePlan,"聊聊","有点意思",true,true);
   Check(joke.participation=="face"&&joke.expression!=null&&joke.expression!="custom:dislike","direct expressive face rotates");
   recentDialogueFaces.Remove("custom:dislike");
   ShowChatLine("好。","QA");
   var arc=new DialogueArc{intent="tease",pace="quick",setup="blank",pivot="才怪",accent="laugh",gesture="clip",gaze="aside",when="after_read"};
   var glance=new DialogueArc{intent="share",accent="listen",gaze="down",focusQuote="一片叶子",gesture="nod"};
   const string example="推开窗子，一片叶子落了下来。";
   var focused=ComposeArc(glance,example,false,false,false);
   Check(BeatClock.Valid(focused,example)&&focused.segments.Length==2&&focused.beats.Single().segment=="main"&&
    focused.beats.Single().gaze=="down","look follows the referenced clause");
   Check(ComposeArc(glance,"推开窗子，一片白云。",false,false,false).beats.All(b=>b.gaze==null)&&
    ComposeArc(glance,"一片叶子，一片叶子。",false,false,false).beats.All(b=>b.gaze==null)&&
    ComposeArc(glance,example,false,false,true).beats.All(b=>b.gaze==null&&b.gesture==null),"no stale, ambiguous or face-only gaze");
   var softLean=ComposeArc(new DialogueArc{intent="comfort",accent="comfort",gesture="lean_forward"},example,true,true,false);
   Check(softLean?.beats.Single().gesture=="lean_forward"&&softLean.pace=="gentle","listening can lean gently without a clip");
   var splitArc=ComposeArc(arc,"我信了。才怪！",false,false,false);
   Check(splitArc!=null&&BeatClock.Valid(splitArc,"我信了。才怪！")&&splitArc.segments.Length==2&&
    splitArc.beats[1].gesture=="clip"&&splitArc.beats[1].pause=="half","arc preserves clause and delayed accent");
   Check(ComposeArc(arc,"我信了。真的！",false,false,false)==null&&ComposeArc(arc,"我信了才怪！",false,false,false)==null&&
    ComposeArc(arc,"才怪。才怪！",false,false,false)==null,"reject changed, mid-word or ambiguous pivot");
   Check(ComposeArc(arc,"我信了。才怪！",false,true,false).beats[1].gesture=="small_laugh","sitting translates intent");
   Check(ComposeArc(arc,"我信了。才怪！",false,false,true).beats.All(b=>b.gesture==null&&b.gaze==null),"face only remains face only");
   Check(ComposeArc(arc,"我信了。才怪！",true,false,false)==null,"subdued blocks joking arc");
   var slowArc=ComposeArc(new DialogueArc{accent="comfort",intent="comfort",gesture="clip",pace="quick"},"我信了。",true,false,false);
   Check(slowArc.beats[0].gesture==null&&new BeatClock(slowArc).Hold>new BeatClock(splitArc).Hold,"gentle tempo and no large clip");
   string longLine=new string('甲',26)+"。"+new string('乙',30)+"。";
   var longScore=ComposeArc(new DialogueArc{intent="tease",accent="sour",gesture="clip"},longLine,false,false,false);
   Check(longScore!=null&&BeatClock.Valid(longScore,longLine)&&longScore.segments[0].text.Length==27&&
    longScore.beats.Last().gesture=="clip","long unanchored line keeps its accent");
   Check(ComposeArc(new DialogueArc{accent="tease"},new string('甲',48),false,false,false)==null,"no invented midword boundary");
   Check(!WantsScreen("昨天我换了屏幕壁纸。")&&!WantsScreen("这张图是副屏上的截图。")&&
    WantsScreen("我屏幕上有什么？")&&WantsScreen("看看副屏上的报错")&&WantsScreen("你看看桌面上的两条鱼 都是什么穿搭呀")&&
    WantsScreen("看屏，请分别读出两台显示器的标题")&&!WantsScreen("别读屏幕上的字")&&!WantsScreen("先别看我的屏幕")&&!WantsScreen("看一下桌面有几个图标"),"screen consent only for visual requests");
   var extended="开头。转折在此，"+new string('甲',19)+"。"+new string('乙',24)+"。";
   var anchored=ComposeArc(new DialogueArc{pivot="转折",setup="blank",accent="proud",gesture="tilt"},extended,false,false,false);
   Check(anchored!=null&&BeatClock.Valid(anchored,extended)&&anchored.segments.Length==3&&
    anchored.segments[1].id==anchored.beats[1].segment&&anchored.segments[1].text.StartsWith("转折"),"long accent keeps exact pivot");
   var simulated=new BeatClock(d);int events=0;
   void Step(bool visible)=>simulated.Advance(.1f,visible,true,_=>events++,()=>{});
   for(int i=0;i<50;i++)Step(false);
   Check(events==0,"no invisible beat");
   for(int i=0;i<55;i++)Step(true);
   Check(events==1&&simulated.Next(),"one exposure despite redraws");
   for(int i=0;i<17;i++)Step(true);
   Check(events==2,"delayed reveal");
   for(int i=0;i<35;i++)Step(true);
   Check(events==3&&simulated.Done,"single after-read");
   ResponseRecord Play(){
    AddChat("user","周末过得太快了。","QA");
    bool accepted=TryStage(reply,PlanGestures("周末过得太快了。"),reply.text,"QA");
    Check(accepted,"accepted "+DialoguePosture+" state="+mind.State+" stageFree="+StageFree+" CanNod="+CanNod+
     " chat="+DesktopChatVisible+" expanded="+desktopExpanded+" bubble="+Settings.connection.desktopBubble+" busy="+motions.Busy+
     " carrying="+carrying+" quiet="+QuietCompany+" held="+holdDialoguePose+" seat="+(seatedGestureOwner!=null)+" peer="+SocialGaze);
    return currentResponse;
   }
   IEnumerator Complete(string label){
    int count=conversation.Count;var owner=Play();bool second=false,finish=false;
    if(stage==null||owner?.plan?.segments==null){Check(false,"missing stage / "+label);yield break;}
    float limit=Time.unscaledTime+10;
    while(stage!=null&&Time.unscaledTime<limit){
     if(stage.age>.37f&&stage.playing?.id=="two"&&!second){
      second=true;yield return new WaitForEndOfFrame();SaveOverlayPreview(Path.Combine(path,label+"-second.png"),feet.x-225,feet.y-185,feet.x+175,feet.y+80);
     }
     if(stage.age>.42f&&stage.playing?.id=="last"&&!finish){
      finish=true;yield return new WaitForEndOfFrame();SaveOverlayPreview(Path.Combine(path,label+"-finish.png"),feet.x-225,feet.y-185,feet.x+175,feet.y+80);
     }
     yield return null;
    }
    Check(owner.plan.segments.All(x=>x.firstPage>=1&&!string.IsNullOrEmpty(x.paintedUtc))&&
     owner.effects.Any(e=>e.channel=="action"&&e.accentUtc!=null&&e.releasedUtc!=null),"C actual exposure and beat phases / "+label);
    Debug.Log("PERF "+label+" "+JsonUtility.ToJson(owner));
    Check(second&&finish&&stage==null&&conversation.Count==count+2&&conversation.Last().text==reply.text,"one message / "+label);
    Check(owner.effects?.Count(e=>e.channel=="action"&&e.state=="completed")==3&&owner.expressionResult=="shown"&&owner.expression!="neutral","applied / "+label);
   }
   Check(IntactAccent("而且等雨停了，我们就去散步。","而且我们就去散步")=="我们就去散步"&&
     IntactAccent("而且别误会，我们就去散步。","而且我们就去散步")=="而且我们就去散步"&&
     IntactAccent("而且等雨停了，我们就去散步。我们就去散步。","而且我们就去散步")=="而且我们就去散步","unique accent recovery excludes reversals and duplicates");
   var longerLine=new string('甲',25)+"，"+new string('乙',34)+"。"+new string('丙',32)+"。";
   var longer=ComposeArc(new DialogueArc{gesture="clip",accent="idea",focusQuote="甲甲甲甲，"},longerLine,false,false,false);
   Check(BeatClock.Valid(longer,longerLine)&&longer.segments.Length==3,"three breath groups preserve a long reply");
   var glanceOnly=new DialogueArc{intent="share",pace="quick",accent="idea",gaze="up",focusQuote="风铃",when="on_show"};
   const string focusLine="我想把风铃挂在那儿。";
   var glanceReply=new ConversationReply{participation="face",arc=glanceOnly,text=focusLine};
   Check(glanceOnly.SpokenLookOnly(focusLine)&&!glanceOnly.SpokenLookOnly("风铃和风铃")&&!glanceOnly.SpokenLookOnly("挂好了。"),"quoted gaze must be unique and current");
   var early=ComposeArc(new DialogueArc{accent="idea",gaze="up",gesture="tilt",focusQuote="风铃"},
    focusLine+new string('甲',15)+"，"+new string('乙',22)+"。",false,false,false);
   Check(early?.segments.Length==2&&early.beats.Single().segment==early.segments[0].id&&early.beats.Single().gesture=="tilt"&&early.beats.Single().gaze=="up","pagination cannot separate a gesture from its quote");
   CheckStageChannelReceipts(Check);
   CheckSpeechSequence(Check);
   var warmFace=new GestureHint{cues=new[]{"relief","grateful"}};
   Check(NeighborFace(warmFace,"promise")&&!NeighborFace(warmFace,"sour"),"agree can use a warm face without borrowing a pout");
   Check(AllowedFace(PlanGestures(""),PickFace(PlanGestures(""),"promise",RoleVocabulary.Tone("promise")))!=null,
    "workwear agreement face resolves in the live catalog");
   var marked=new SpeechDirective{version=1,turn="b",revision=2,mode="allow",focus="风铃",gesture="blink"};
   Check(ValidDirective(marked,"b",2)&&!ValidDirective(marked,"b",1)&&!ValidDirective(marked,"a",2)&&
    !ValidDirective(null,"b",2),"speech directives belong to one revision only");
   Check(MarkFits(marked,focusLine)&&!MarkFits(marked,"风铃和风铃")&&!MarkFits(marked,"风筝"),"exact span or no cue");
   marked.lead=5;
   Check(MarkFits(marked,"窗边风铃。又是风铃。")&&!MarkFits(marked,"窗边风铃呀。又是风铃。"),"quoted sentence boundary");
   marked.gesture="clip";
   Check(!MarkFits(marked,"窗边风铃。又是风铃。"),"speech mark cannot start a clip");
   var playback=new SpeechReceipt{expected=2,state="pending"};
   SettleSpeech(playback,"completed",24000,24000,null);
   Check(playback.state=="partial"&&playback.completed==1&&playback.playedMs==1000,"first clause is not full playback");
   playback.state="pending";SettleSpeech(playback,"interrupted",12000,0,"voice_start");
   SettleSpeech(playback,"completed",24000,24000,null);
   Check(playback.state=="interrupted"&&playback.reason=="voice_start"&&playback.playedMs==1500&&playback.completed==1,"late completion cannot overwrite interruption");
   playback=new SpeechReceipt{expected=1,state="pending"};
   SettleSpeech(playback,"completed",0,0,null);
   Check(playback.state=="failed","empty output never succeeds");
   Check(!AllowedVoiceStyle("run")&&AllowedVoiceStyle("gentle"),"closed voice style set");
   var beatTest=new Stage{playing=new PerformanceBeat{gesture="nod"}};
   SetSpokenFocus(beatTest,2.65f);
   Check(beatTest.lookDelay>2.4f&&beatTest.lookDelay<beatTest.gestureDelay&&beatTest.gestureDelay<2.65f,"late spoken focus schedules eyes before gesture");
   var nodDelay=beatTest.gestureDelay;
   beatTest.playing.gesture="blink";SetSpokenFocus(beatTest,2.65f);
   Check(beatTest.gestureDelay<nodDelay&&beatTest.gestureDelay>beatTest.lookDelay,"blink has a separate attack");
   beatTest.playing.gesture="lean_forward";SetSpokenFocus(beatTest,2.65f);
   Check(beatTest.gestureDelay>nodDelay,"short lean does not lead like a nod");
   beatTest.seekFocus=true;beatTest.interveningUnits=1;
   UpdateSpokenFocus(beatTest,.3f,.5f,.78f);
   Check(beatTest.aligned&&!beatTest.seekFocus&&beatTest.lookDelay>=.85f&&beatTest.gestureDelay>=.88f,"word cannot cross pause and intervening syllable");
   float settledEyes=beatTest.lookDelay;
   beatTest.age=.87f;
   UpdateSpokenFocus(beatTest,.89f,-1,1f);
   Check(beatTest.lookDelay==settledEyes&&beatTest.gestureDelay>1f,"late floor affects only unplayed motion");
   beatTest.age=1.5f;float applied=beatTest.gestureDelay;
   UpdateSpokenFocus(beatTest,1.55f,2f,2f);
   Check(beatTest.gestureDelay==applied&&beatTest.lookDelay==settledEyes,"late correction never replays gaze or action");
   var pendingWord=new Stage{playing=new PerformanceBeat{gesture="small_laugh"},seekFocus=true,
    gestureDelay=.66f,lookDelay=.61f,age=.64f,focusDeadline=.98f};
   HoldPendingFocus(pendingWord,.67f,.91f,false);
   Check(pendingWord.gestureDelay>.67f&&pendingWord.lookDelay==.61f,"wait past a false breath without replaying eyes");
   HoldPendingFocus(pendingWord,1.3f,.72f,false);
   Check(pendingWord.gestureDelay==.98f,"pending word wait is bounded");
   pendingWord.gestureDelay=.72f;
   HoldPendingFocus(pendingWord,.7f,.17f,false);
   Check(pendingWord.gestureDelay==.72f,"unresolved word cannot delay short audio tail");
   UpdateSpokenFocus(pendingWord,.68f,1.32f,.70f);
   Check(pendingWord.gestureDelay>1.25f&&pendingWord.aligned&&!pendingWord.seekFocus,"real timestamp replaces estimate");
   AddChat("user","放在哪里呢？","QA");
   var eyesPlan=PlanGestures("放在哪里呢？");
   ResolveDelivery(glanceReply,eyesPlan,"放在哪里呢？",focusLine,true,true);
   bool eyeStage=TryStage(glanceReply,eyesPlan,focusLine,"QA");
   float eyeUntil=Time.unscaledTime+5;
   while(stage!=null&&Time.unscaledTime<eyeUntil)yield return null;
   Check(eyeStage&&currentResponse.effects.Any(e=>e.channel=="gaze"&&e.target=="up"&&e.state=="completed"&&e.accentUtc!=null)&&
    !currentResponse.effects.Any(e=>e.channel=="action"),"face hint with standalone up gaze reaches renderer, no forced gesture");
   var silentReply=new ConversationReply{participation="face",arc=glanceOnly,text=focusLine};
   ResolveDelivery(silentReply,eyesPlan,"只用文字",focusLine,true,true);
   Check(silentReply.performance==null&&silentReply.textOnly,"explicit text-only defeats gaze");
   desktopInventoryGaze=true;
   try{yield return Complete("standing");}
   finally{desktopInventoryGaze=false;}
   Check(currentResponse.effects.Any(e=>e.channel=="gaze"&&e.state=="skipped"&&e.detail=="desktop_scan")&&
    conversation.Last().text==reply.text,"D2 scan yields only gaze, keeps line and gesture");
   yield return CheckCatalogBeats(path,Check);
   Check(!ValidVoiceTime(0,DateTime.UtcNow.Ticks)&&!ValidVoiceTime(DateTime.UtcNow.AddMinutes(-2).Ticks,DateTime.UtcNow.Ticks),"C stale voice rejected");
   var voiceRun=Play();
   yield return new WaitForSecondsRealtime(.51f);
   var voiceSignal=new ControlRequest{action="desktop_editor_draft",id="qa-voice",voiceStartedTicks=DateTime.UtcNow.AddMilliseconds(-50).Ticks,voiceCapturing=true,text="检查指定文件夹"};
   int countBeforeVoice=conversation.Count;
   desktopEditing=true;desktopEditorSession=voiceSignal.id;
   ObserveVoice(voiceSignal);int epochAfterVoice=bodyEpoch;ObserveVoice(voiceSignal);
   Check(ListeningNow&&stage==null&&epochAfterVoice==bodyEpoch&&voiceRun.interruptSource=="voice_start"&&
    voiceRun.interruptUtc!=voiceRun.interruptReceivedUtc&&conversation.Count==countBeforeVoice,"C voice edge stops body once without submitting draft");
   voiceSignal.voiceCapturing=false;ObserveVoice(voiceSignal);
   desktopEditing=false;desktopEditorSession=null;
   Check(!ListeningNow,"C voice released");
   AddChat("user","第一句说早安，第二句再点头。","QA");
   var waiting=currentResponse;
   DeliverModelLine("早安。今天天气不错。","QA",DialogueNod,null,PlanGestures("第二句点头"),null,false,requestedSentence:2);
   yield return new WaitForSecondsRealtime(.25f);
   Check(waiting.actionResult=="queued"&&waiting.plan.segments[0].firstPage==1&&waiting.plan.segments[1].firstPage==0,"C first segment painted no gesture");
   HandleControl(new ControlRequest{action="chat",text="先别动"});
   Check(waiting.actionResult=="skipped"&&pendingTurnCue==null&&waiting.interruptSource=="user_stop"&&
    !waiting.effects.Any(item=>!string.IsNullOrEmpty(item.startedUtc)),"C stop before second sentence skips without start");
   holdDialoguePose=false;
   var frozen=Play();
   yield return new WaitForSecondsRealtime(.78f);
   HandleControl(new ControlRequest{action="chat",text="先别动"});
   Check(stage==null&&frozen.effects?.Any(e=>e.state=="interrupted")==true,"spoken stop cancels pending beats");
   holdDialoguePose=false;quietCompanyUntil.Remove(memory.CurrentPersonaId);yield return new WaitForSecondsRealtime(.6f);
   d.beats[2].gesture="nod";var interrupted=Play();
   yield return new WaitForSecondsRealtime(.74f);
   var grab=feet+new Vector2(0,-110);liftCheckRunning=true;
   BeginDrag(grab);UpdateDrag(grab+new Vector2(12,-32));
   Check(stage==null&&interrupted.effects?.Any(e=>e.target=="nod"&&e.state=="interrupted")==true&&
    interrupted.effects.Any(e=>e.target=="nod"&&e.state=="skipped")&&conversation.Last().text==d.segments[0].text,"lift stops and drops unrevealed tail");
   Check(interrupted.interruptedLine,"D4 interrupted line marked incomplete");
   Check(TurnReceipts()?.LastOrDefault(t=>t.channel=="gesture")?.status=="interrupted","recall ignores discarded cues");
   EndDrag();liftCheckRunning=false;
   yield return new WaitForSecondsRealtime(2);
   d.beats[2].gesture="shrug";
   if(Environment.GetEnvironmentVariable("SO1MATE_PERF_LIVE")=="1"){
    var config=ModelEndpoint.Normalize(new ModelProfile{enabled=true,includeMemory=true,desktopBubble=true});
    SaveModelProfile(config,null);
    Check(hasApiKey,"DeepSeek credential available");
    if(hasApiKey){
     liveDialogueCheck=true;int played=0,round=0;
     var prompts=Environment.GetEnvironmentVariable("SO1MATE_PERF_VARIANT")=="1"?
      new[]{"我今天的理财方式是路过奶茶店，假装自己已经喝了。","我省了三十块。","其实我在担心这个月交完房租就没多少钱了。","我省了三十块。"}:
      new[]{"我刚发现了一个发财秘诀，每天少买一栋别墅。你觉得呢？","快，咱俩现在就是首富了，第一笔钱你打算怎么花？","我宣布，今天的家务由扫地机器人全权负责。你这个大总管准备干嘛？","其实我今天有点失落，先别逗我了。"};
     foreach(var prompt in prompts){
      liveModelReply=null;
      HandleControl(new ControlRequest{action="chat",text=prompt});
      float until=Time.unscaledTime+65;
      round++;string captured=null;
      do {
       yield return new WaitForEndOfFrame();
       if(stage?.playing!=null&&stage.age>.35f&&stage.playing.id!=captured){
        captured=stage.playing.id;
        SaveOverlayPreview(Path.Combine(path,"live-"+round+"-"+captured+".png"),feet.x-245,feet.y-192,feet.x+190,feet.y+40);
       }
      }while((modelStatusLive.pending||stage!=null||conversation.Last().role=="user")&&Time.unscaledTime<until);
      Debug.Log("PERF live "+prompt+" => "+conversation.Last().text+" proposal="+JsonUtility.ToJson(liveModelReply)+" receipt="+JsonUtility.ToJson(currentResponse));
      Check(liveModelReply!=null&&!modelStatusLive.pending&&conversation.Last().role=="assistant","live reply");
      if(round==4)Check(liveModelReply?.expressionStyle!="playful"&&
       (currentResponse?.plan?.version!=2||currentResponse.effects.All(e=>e.target!="mischievous"&&e.target!="small_laugh")),"no teasing while subdued");
      if(currentResponse?.plan?.version==2&&currentResponse.effects.Any(e=>e.state=="completed"))played++;
      yield return new WaitForSecondsRealtime(1.5f);
     }
     Check(played>0,"live performed "+played);
     liveDialogueCheck=false;
     if(QuietCompany)Check(stage==null,"quiet suppresses stages");
     quietCompanyUntil.Remove(memory.CurrentPersonaId);holdDialoguePose=false;ClearQuestion();
    }
   }
   var window=desktop.OpenIsolatedLedge();yield return new WaitForSecondsRealtime(.35f);
   try{
    if(desktop.QueryWindow(window,out var bounds)&&TrySeatEdge(bounds,out var edge)){
     StartWindowSeat(window,"test",edge,W*.66f);
     yield return new WaitForSecondsRealtime(2);
     yield return Complete("window");Check(perched,"remains seated");
    }else Check(false,"missing ledge");
   }finally{desktop.CloseIsolatedLedge();}
   yield return new WaitForSecondsRealtime(2);
   var fixture=Environment.GetEnvironmentVariable("MORI_EXPRESSION_AVATAR");
   if(File.Exists(fixture)){
    var old=Play();yield return new WaitForSecondsRealtime(.75f);
    ImportAvatar(fixture);
    float until=Time.unscaledTime+20;
    while(avatarLoading&&Time.unscaledTime<until)yield return null;
    yield return new WaitForSecondsRealtime(1);
    Check(Settings.avatarId!="builtin"&&stage==null&&old.effects?.Any(e=>e.state=="interrupted")==true,"avatar invalidation");
    yield return Complete("vivi");
   }
   Check(UncommittedLine(new ConversationReply{text="First. Next.",claimQuote="First."})=="Next.","unique gesture claim");
   Check(UncommittedLine(new ConversationReply{text="Hello.",claimQuote="Other."})=="Hello.","bad claim ignored");
   testingShare=true;sharePainted=false;pendingShareText="这段话来自分享回执检查。";
   SetDesktopReply("这条消息已换过。",memory.CurrentPersona.name,8,true);
   yield return new WaitForSecondsRealtime(.35f);
   Check(!sharePainted,"unrelated repaint not counted");
   SetDesktopReply(pendingShareText,memory.CurrentPersona.name,8,true);
   yield return new WaitForSecondsRealtime(.8f);
   Check(sharePainted,"rendered share acknowledged");
   testingShare=false;pendingShareText=null;desktopReply=null;desktopReplyUntil=0;
   Settings.connection.enabled=true;Settings.connection.includeMemory=true;
   Settings.disableDiary=Settings.disableDiaryAI=false;
   threads.Clear();
   ResponseRecord Topic(string op,string message,string parent=null,string evidence=null){
    var row=currentResponse=new ResponseRecord{id=Guid.NewGuid().ToString("N"),personaId=memory.CurrentPersonaId};
    var turn=new ConversationTurn("",message,false,Array.Empty<ConversationMessage>(),System.Threading.CancellationToken.None,false){traceId=row.id};
    row.turnId=row.id;row.batchId=row.id;
    AcceptThread(turn,new ConversationReply{threadOp=op,threadQuote=evidence??message,threadId=parent});
    return row;
   }
   var first=Topic("open","one");
   Topic("open","two");
   Topic("open","three",null,"fabricated");
   var newer=Topic("correct","one revised",first.threadId);
   Check(threads.Count==2&&newer.traceId==first.id&&newer.parentId==first.id&&threads[0].origin=="one"&&
    threads[0].corrections.SequenceEqual(new[]{"one revised"}),"correction lineage and verified quote");
   Check(newer.turnId==newer.id&&newer.id!=first.id&&newer.batchId==newer.id&&newer.threadId==first.threadId,
    "P3 distinct turn and batch on shared topic");
   var received=new DesktopPresence{state="visible",peerId="qa1",peerWindowRegion="left",visibleWindows=1};
   var observed=new DesktopPresence{state="visible",peerId="qa1",peerWindowRegion="left",visibleWindows=1};
   Check(SameDesktopPeer(received,observed),"P3 stable observation accepts reply");
   observed.peerWindowRegion="right";
   Check(!SameDesktopPeer(received,observed),"P3 peer moved while awaiting model");
   observed.peerWindowRegion="left";observed.peerId="qa2";
   Check(!SameDesktopPeer(received,observed),"P3 identity changes with same position");
   observed.state="unknown";observed.peerId=null;
   Check(!SameDesktopPeer(received,observed),"P3 revoked or lost observation");
   foreach(string state in new[]{"unknown","not_visible","unidentified","visible"}){
    var sample=new DesktopPresence{state=state,peerId=state=="visible"?"dsh:1":null,visibleWindows=state=="visible"?1:0};
    var restored=JsonUtility.FromJson<PresenceOnly>(JsonUtility.ToJson(new PresenceOnly{desktopNow=sample}));
    Check(SameDesktopPeer(restored.desktopNow,sample),"P3 serialized observation remains stable "+state);
   }
   Topic("close","finished",first.threadId);
   Check(threads.Count==1&&threads[0].origin=="two","close only matching thread");
   for(int i=0;i<6;i++)Topic("open","sample "+i);
   Check(threads.Count==4,"bounded threads");
   foreach(var x in threads)x.at-=1810;
   Check(ThreadContext()?.Length==0,"thread expiry");
   var original=Topic("open","meeting place");
   AddChat("assistant","first reply","QA",original,true);
   var next=Topic("correct","change the hour",original.threadId);
   next.interruptedLine=true;
   AddChat("assistant","spoken prefix","QA",next,true);
   var other=Topic("open","other subject");
   threads[0].attitude="sparring";
   var saved=ThreadContext()?.Single(x=>x.id==original.threadId);
   Check(saved?.phase=="paused"&&saved.firstReply=="first reply"&&saved.interrupted&&saved.assistant=="spoken prefix",
    "D4 paused topic keeps corrections and visible prefix");
   var calm=currentResponse=new ResponseRecord{id=Guid.NewGuid().ToString("N"),personaId=memory.CurrentPersonaId};
   var kindness=new ConversationTurn("","new kindness",false,Array.Empty<ConversationMessage>(),System.Threading.CancellationToken.None,false){traceId=calm.id};
   AcceptThread(kindness,new ConversationReply{feelingEvent="repair",threadOp="correct",threadQuote="new kindness",threadId=original.threadId});
   Check(threads[0].attitude=="settled"&&threads[1].tail==next,"D4 repair cannot overwrite a different plan");
   var back=Topic("resume","meeting again",original.threadId);
   Check(back.traceId==original.id&&ThreadContext()[0].previousReply=="spoken prefix"&&threads[0].corrections.Count==1,
    "D4 resume after interruption restores only delivered words");
   threads.Clear();
   yield return CheckCoordination(path,Check);
   yield return CheckVisits(Check);
   Debug.Log("PERF finished "+ok);Application.Quit(ok?0:1);
  }
 }
}
