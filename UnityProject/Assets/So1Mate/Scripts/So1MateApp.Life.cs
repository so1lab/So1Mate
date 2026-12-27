using System;
using System.Collections.Generic;
using UnityEngine;

namespace Mori {
 public sealed partial class So1MateApp {
  [Serializable] sealed class AutonomousExperience {
   public string actor="桌伴自己",kind,action,motive,result,scope,habitContext,goalId,intention,sharedFeeling;
   public int interruptedBy;
   [NonSerialized] internal string ticket;
   [NonSerialized] internal float at;
  }
  sealed class LifeSession {
   internal CoreEvent source;
   internal LifeChoice choice;
   internal BodyActivity body;
   internal IntPtr window;
   internal float start,until,stamp;
   internal AutonomousExperience entry;
   internal bool rendered,ambientClip;
  }
  LifeSession living;
  LifeView lifeSnapshot;
  LifeView CurrentLifeView=>LifeEnabled&&emotionCore.LifeGrowth&&lifeSnapshot?.persona==memory.CurrentPersonaId?lifeSnapshot:null;
  void AcceptLifeView(CoreEvent e,CoreDecision r){
   if(r?.lifeView?.interests?.Length==6&&r.lifeView.persona==e.persona&&Current(e)){
    // Unity can materialize an absent nested object with empty fields.
    if(!emotionCore.LifeGoals||string.IsNullOrEmpty(r.lifeView.goal?.id))r.lifeView.goal=null;
    if(!emotionCore.LifeIdeas||string.IsNullOrEmpty(r.lifeView.idea?.id))r.lifeView.idea=null;
    if(!r.lifeView.supportsWishes||string.IsNullOrEmpty(r.lifeView.wish?.id))r.lifeView.wish=null;
    AcceptReflection(r.lifeView);
    if(string.IsNullOrEmpty(r.lifeView.inquiry?.id))r.lifeView.inquiry=null;
    if(string.IsNullOrEmpty(r.lifeView.attention?.focus))r.lifeView.attention=null;
    lifeSnapshot=r.lifeView;DiaryIdea(lifeSnapshot.idea);
    if(e.selection=="life_signal"&&DiaryOn){
     if(e.outcome=="clear")DiaryCommand("forget_topic",id:e.text);
     else if(e.context!="chat"||Settings.saveLocalConversation)
      RememberEvent("feedback",e.text,"用户希望我"+(e.outcome=="more"?"多":"少")+LifeAction(e.text)+"。");
    }
   }
  }
  string SendHabitChange(ControlRequest request){
   var v=CurrentLifeView;
   if(v==null||!emotionCore.LifeHabits||v.persona!=request.id)
    throw new InvalidOperationException("请刷新当前角色的生活习惯。");
   if(request.extra is not ("pause_all" or "resume_all")&&
    (request.extra is not ("pause" or "resume" or "forget")||v.habits==null||!Array.Exists(v.habits,h=>h.id==request.text)))
    throw new InvalidOperationException("这条习惯已变化，请刷新。");
   var ev=Observe("receipt","manager");ev.selection="life_habit";ev.text=request.text;ev.outcome=request.extra;
   emotionCore.Send(ev,r=>AcceptLifeView(ev,r));
   return "已提交生活习惯调整。";
  }
  string SendLifeSignal(string persona,string kind,string signal,string source="manager"){
   if(CurrentLifeView==null||persona!=memory.CurrentPersonaId||LifeAction(kind)==null||signal is not ("more" or "less" or "clear"))
    throw new InvalidOperationException("当前角色或活动已变更，请刷新。");
   var e=Observe("receipt",source);e.selection="life_signal";e.text=kind;e.outcome=signal;
   emotionCore.Send(e,r=>AcceptLifeView(e,r));
   return "已提交给当前角色，可在「她的生活」中调整。";
  }
  string LifeSummary(){
   var view=CurrentLifeView;if(view==null)return null;
   var notes=new List<string>();
   foreach(var b in view.interests){
    if(b.completed>0||b.signal!=0)
     notes.Add(b.kind+" "+LifeName(b.kind)+"：实际完成"+b.completed+"次，体验兴趣"+Mathf.RoundToInt(100*b.preference)+"，用户反馈"+(b.signal>0?"欢迎":b.signal<0?"少一点":"未表态"));
   }
   if(emotionCore.LifeHabits&&!view.habitsPaused&&view.habits!=null){
    int count=0;
    foreach(var h in view.habits){
     if(!h.established||h.paused||h.days<3||LifeAction(h.kind)==null)continue;
     notes.Add("我的活动习惯："+h.context+"时，曾在"+h.days+"个不同日期"+LifeName(h.kind)+"。仅代表历史倾向，不代表当前状态或用户习惯。");
     if(++count>=5)break;
    }
   }
   return notes.Count>0?string.Join(" / ",notes):null;
  }
  static string LifeName(string k)=>k=="company"?"安静陪伴":LifeAction(k);
  void ApplyLifeFeedback(ConversationTurn turn,ConversationReply reply){
   if(CurrentLifeView==null||reply.lifeVote is not ("more" or "less")||string.IsNullOrWhiteSpace(reply.lifeQuote)||
     reply.lifeQuote.Length<3||!turn.Prompt.Contains(reply.lifeQuote)||LifeAction(reply.lifeKind)==null)return;
   var context=JsonUtility.FromJson<ChatContext>(turn.Context);
   if(context?.selfPersonaId!=memory.CurrentPersonaId||context.experience?.autonomous==null||
     !Array.Exists(context.experience.autonomous,item=>item.kind==reply.lifeKind))return;
   SendLifeSignal(context.selfPersonaId,reply.lifeKind,reply.lifeVote,"chat");
  }
  float lifeAfter;
  readonly Dictionary<string,List<AutonomousExperience>> lifeRecords=new();
  readonly bool allowLife=Environment.GetEnvironmentVariable("SO1MATE_LIFE_MODE")!="off";
  bool LifeEnabled=>allowLife&&ActivityEnabled&&emotionCore.LifeLoop&&loopMode!="observe";
  bool LifeEngaged=>arcade!=null||DesktopEngaged||DesktopWaiting||TaskBusy||pendingQuestion!=null||controlsVisible||
   modelStatusLive.pending||Time.unscaledTime<desktopReplyUntil||Time.time<watchReportUntil;
  bool LifeQuiet=>imitating||!LifeEnabled||!mind.Autonomous||mind.Quiet||QuietCompany||Settings.focus||DesktopObservationQuiet||
   holdDialoguePose||avatarLoading||FocusEdgeHidesChat;
  bool CanChooseLife=>CoordinatorAllowsLife&&!sharingNow&&!LifeQuiet&&!LifeEngaged&&living==null&&activity==null&&FreeToRoam&&
   !dragging&&Time.time>=landingUntil&&Time.unscaledTime>=lifeAfter&&mind.State is "Idle" or "Look" or "Wave" or "Celebrate";
  bool LifeSeat(out Rect edge){
   edge=default;
   var target=desktop.LastExternal;
   return overlay&&Settings.windows&&target.Handle!=IntPtr.Zero&&desktopObservation?.idleSeconds>=5&&
    desktop.QueryWindow(target.Handle,out var bounds)&&TrySeatEdge(bounds,out edge)&&
    feet.x>=edge.xMin+20&&feet.x<=edge.xMax-20&&Mathf.Abs(edge.y-feet.y)<420;
  }
  bool CanLifeSit(){
   if(!CanOfferAmbientRest||!RestFitsDesktop("sit"))return false;
   var a=GroundRestAction("sit");
   return a!=null&&(Settings.avatarId=="builtin"||MotionApproved(memory.Avatar(Settings.avatarId),a.id));
  }
  bool HeardMusic=>Settings.senseMusic&&desktopObservation?.playback=="playing";
  LifeInput PerceiveLife(bool near,bool allowed){
   bool edge=Settings.windows&&(allowed||emotionCore.LifeHabits)&&LifeSeat(out _);
   var candidate=EligibleConversation();
   return new LifeInput{conversationRef=candidate?.turn.id,conversationTurns=candidate?.thread.discussions??0,
   memoryReflection=CanReflectMemory,
   sharedCreation=candidate?.thread.relation=="create",
   enabled=true,motivationV1=true,displayReceipts=emotionCore.DisplayReceipts,allowTalkTopics=AllowTalkTopics,topicsEnabled=TopicsEnabled&&ShareBudget&&Settings.questionNextUtc<=DateTime.UtcNow.Ticks,storyEnabled=StoryEnabled&&ShareBudget,diaryReady=Diary?.status=="ok",reflectEnabled=ReflectionEnabled,wonderEnabled=InquiriesEnabled,playbackProbe=mediaProbe==null?0:System.Threading.Interlocked.Read(ref mediaProbe.received),allowFullscreen=Settings.allowFullscreenActivity,attend=!Settings.disableAttention,held=dragging&&moved,task=TaskBusy,responding=modelStatusLive.pending,audioPermission=Settings.senseAudio,
   wishes=WishesEnabled,musicPermission=Settings.senseMusic,windowPermission=Settings.windows,ideas=IdeasEnabled,canPlan=allowed&&CanPlanNow,sharing=ShareEnabled,canShare=allowed&&ShareEligible,goals=emotionCore.LifeGoals,suppressed=LifeQuiet,description=emotionCore.LifeGrowth?memory.CurrentPersona.SelfDescription():null,
   avatarRoleNote=emotionCore.LifeGrowth?memory.Avatar(Settings.avatarId)?.notes?.role:null,engaged=LifeEngaged,window=allowed&&edge,sit=allowed&&CanLifeSit(),
   game=emotionCore.LifeHabits&&Settings.windows&&!LifeQuiet&&desktop.ForegroundIsMarkedGame(DesktopOperations.apps),
   ledgeNearby=emotionCore.LifeHabits&&Settings.windows&&(perched||edge),
   music=HeardMusic,running=living?.entry!=null&&!WaitingActivity?living.choice.kind:null,
   attention=LifeEngaged?"user":SocialGaze?"peer":near?"pointer":HeardMusic?"playback":"surroundings"
  };
   }
  static string LifeAction(string id)=>id switch{
   "company"=>"我安静站着陪用户","observe"=>"转头看看周围","listen"=>"跟着音乐轻轻点头",
   "window"=>"坐到窗沿","lie"=>"躺下休息","sit"=>"坐在地上休息","nap"=>"打盹",_=>null
  };
  static string LifeMotive(string code)=>code switch{
   "greet"=>"想和你打个招呼","satisfied"=>"我的好奇心得到了满足，想安静地陪着用户","low_interruption"=>"想少打扰一点","company"=>"我想安静地陪着用户","nearby"=>"好奇靠近的鼠标",
   "curious"=>"有点好奇，想换个方向看看","music"=>"注意到音乐正在播放，想跟着动一动",
   "change_posture"=>"想换个地方坐一会儿","rest"=>"有点累，想坐着歇歇","tired"=>"困了，想打个盹",_=>null
  };
  void SignalGoal(string signal){
   CancelPlanning();
   CancelShare();
   if(signal=="chat"&&Settings.shareAwaiting){
    Settings.shareAwaiting=false;
    try{memory.Save();}catch(Exception){Settings.shareAwaiting=true;}
   }
   if(emotionCore?.LifeGoals!=true||!LifeEnabled)return;
   var e=Observe("receipt");e.selection="life_goal";e.outcome=signal;
   emotionCore.Send(e,r=>AcceptLifeView(e,r));
  }
  void LifeReceipt(CoreEvent source,string kind,string outcome){
   var a=Observe("receipt",source.id);
   a.selection="life";a.text=kind;a.persona=source.persona;a.avatar=source.avatar;a.outcome=outcome=="completed"&&!emotionCore.LifeGrowth?"finished":outcome;
   emotionCore.Send(a,r=>AcceptLifeView(source,r));
  }
  void ChooseLife(CoreEvent e,LifeChoice c,float stamp,IntPtr offered){
   if(c==null)return;
   bool ok=e.available&&Current(e)&&CanChooseLife&&
    (string.IsNullOrEmpty(c.inquiryId)||InquiryAllowed(c))&&
    (string.IsNullOrEmpty(c.wishId)||WishesEnabled&&CurrentLifeView?.wish?.id==c.wishId&&!WishBusy)&&
    (!c.planned||IdeasEnabled&&CurrentLifeView?.idea?.id==c.goalId&&CurrentLifeView.idea.phase=="offered"&&
      !e.life.game&&desktopObservation?.fullscreen!=true&&(!Settings.windows||!desktop.ForegroundIsMarkedGame(DesktopOperations.apps)))&&mind.Until==stamp&&mind.State==e.state&&
    (LifeAction(c.kind)!=null||c.kind=="wave"&&c.motive=="greet")&&LifeMotive(c.motive)!=null&&
    (c.motive!="greet"||emotionCore.LifeGoals&&e.near&&!string.IsNullOrEmpty(c.goalId)&&c.goalId==CurrentLifeView?.goal?.id&&
     c.kind is "wave" or "observe"&&!e.life.game&&PointerClose)&&c.seconds>0&&
    !(c.motive=="nearby"&&!e.near);
   if(ok){
    float duration=Mathf.Clamp(c.seconds,c.motive=="greet"?2:3,200);
    string reason=LifeMotive(c.motive)+"。";
    switch(c.kind){
     case "window":
      ok=e.life.window&&offered==desktop.LastExternal.Handle;
      if(ok&&LifeSeat(out var edge))StartWindowSeat(offered,desktop.LastExternal.Title,edge,feet.x);
      else ok=false;
      break;
     case "sit":ok=e.life.sit&&CanLifeSit()&&StartAmbientRest("sit");break;
     case "wave":mind.Set("Wave",reason,duration);break;
     case "nap":mind.Set("Sleep",reason,duration);break;
     case "listen":ok=e.life.music&&HeardMusic;if(ok)mind.Set("Idle",reason,duration);break;
     case "company":mind.Set("Idle",reason,duration);break;
     case "observe":mind.Set("Look",reason,duration);break;
    }
    if(ok){
     living=new LifeSession{source=e,choice=c,start=Time.time,until=Time.time+duration,stamp=mind.Until,window=offered};
     return;
    }
   }
   LifeReceipt(e,c.kind,"skipped");
  }
  void LifeGaze(ref Vector2 gaze){
   var a=living;
   if(a?.choice.kind!="observe"||mind.State!="Look"||SocialGaze||LifeEngaged||dragging||LifeQuiet)return;
   float t=Time.time-a.start;
   float weight=Mathf.SmoothStep(0,1,Mathf.Min(t,a.until-Time.time)/.85f);
   if(a.choice.attention!="pointer"){
    float x=.68f*Mathf.Sin(1.05f*t);
    gaze=Vector2.Lerp(gaze,new Vector2(x,.14f+.17f*Mathf.Cos(t*1.5f)),weight);
   }
   if(weight>.7f&&(a.choice.attention!="pointer"||PointerClose&&gaze.sqrMagnitude>.01f))a.rendered=true;
  }
  List<AutonomousExperience> RecentLife(){
   if(!lifeRecords.TryGetValue(memory.CurrentPersonaId,out var list))return null;
   list.RemoveAll(x=>Time.realtimeSinceStartup-x.at>1800);
   return list.Count==0?null:list;
  }
  bool PointerClose;
  bool HasExperience=>RecentEpisodes()!=null||RecentLife()!=null||CurrentLifeView?.goal!=null||CurrentLifeView?.idea!=null;
  float nextCompanyGesture;
  static int CompanyFit(string label,string motive){
   // Only self-contained, stationary gestures. No props, greetings, speech or pretend tasks.
   return RoleVocabulary.BaseLabel(label) switch{
    "歪头托腮" or "指尖想一想"=>motive=="satisfied"?5:4,
    "转头环视"=>motive=="satisfied"?5:2,
    "伸展打哈欠"=>DateTime.Now.Hour>=22||DateTime.Now.Hour<6?6:0,
    "换重心" or "轻摆换重心" or "站立稍回神" or "站立待机甲" or "站立待机乙" or "自然站立待机"=>3,
    "侧头倾听" or "指尖碰一碰"=>4,
    _=>0
   };
  }
  void TryCompanyGesture(LifeSession a){
   if(a!=living||a.entry==null||a.choice.kind!="company"||a.choice.motive=="low_interruption"||
      Time.unscaledTime<nextCompanyGesture||a.until-Time.time<5.5f||!PresentationNow.AutomaticReaction||
      LifeEngaged||LifeQuiet||stage!=null||dialogueWalk!=null||sharingNow||SocialGaze||placedHigh||perched||
      !CanPerform||!CanStyleBody||desktopObservation?.fullscreen==true||a.source.life?.game==true)return;
   var avatar=memory.Avatar(Settings.avatarId);
   ActionProfile best=null;int score=int.MinValue;
   foreach(var action in memory.Value.actions){
    if(!action.localMotion||action.danceTail||action.restSequence)continue;
    int fit=CompanyFit(action.label,a.choice.motive);
    if(fit==0||!MotionApproved(avatar,action.id))continue;
    if(DesktopMotions.BuiltInIndex(action.id)<0&&!gestureClipProbe.SupportsConversation(memory.AssetPath(action.id,".vrma"),action.speed))continue;
    int value=fit*5-DailyPenalty(action.id);
    if(value>score){best=action;score=value;}
   }
   if(best==null)return;
   a.ambientClip=true;
   if(!TryPlay(best.id,"安静陪伴",ActionPlayback.Once,
     finished:status=>a.ambientClip=false,
     started:()=>{
      if(a!=living||!a.ambientClip)return;
      nextCompanyGesture=Time.unscaledTime+90;
      NoteDailyClip(best.id);
      a.entry.action="站着陪用户，做了「"+best.label+"」的动作";
     },ambient:true))a.ambientClip=false;
  }
  void ConfirmLife(LifeSession a){
   var id=a.source.persona;
   if(!lifeRecords.TryGetValue(id,out var list))lifeRecords[id]=list=new();
   var c=a.choice;
   var item=new AutonomousExperience{ticket=a.source.id,goalId=c.goalId,intention=c.goalTitle,habitContext=Settings.connection?.includeMemory==true?c.habitContext:null,kind=c.kind,action=LifeAction(c.kind),motive=string.IsNullOrEmpty(c.motivation)?LifeMotive(c.motive):Limit(c.motivation,72),result="进行中",at=Time.realtimeSinceStartup};
   if(!string.IsNullOrEmpty(c.inquiryId)&&CurrentLifeView?.inquiry?.id==c.inquiryId)
    item.motive="想试一试，"+CurrentLifeView.inquiry.question;
   if(!string.IsNullOrEmpty(c.wishId)&&CurrentLifeView?.wish?.id==c.wishId)
    item.motive="这件事我之前就想做，"+item.motive;
   if(c.kind=="wave"){item.action="挥了挥手";item.scope="用户是否看到未知";}
   if(c.kind=="company")item.scope="仅代表我的陪伴意愿，用户是否在场未知";
   if(c.kind=="observe")item.scope="仅改变视线方向，未读取画面，周围有什么、有没有变化都未知";
   if(c.attention=="pointer"&&c.kind=="observe")item.action="朝鼠标那边看了一眼";
   if(c.kind=="listen")item.scope="只根据播放状态点头，未知音乐内容";
   if(c.kind=="company"&&list.Count>0&&list[^1].action==item.action&&list[^1].result=="已完成"&&Time.realtimeSinceStartup-list[^1].at<10){
    if(list[^1].motive==LifeMotive("satisfied")&&c.motive=="company")item.motive=list[^1].motive;
    list.RemoveAt(list.Count-1);
   }
   if(list.Count>=5)list.RemoveAt(0);
   list.Add(item);a.entry=item;
   ConfirmGreeting(c);
   if(c.kind=="company")TryCompanyGesture(a);
   LifeReceipt(a.source,c.kind,"started");
   if(c.kind!="company")AddEvent("自主 · "+item.action+" · "+item.motive);
  }
  void FinishLife(string outcome,string result){
   var a=living;if(a==null)return;
   living=null;
   // Leaving for a scene ends this attempt. It is not feedback on the activity.
   if(outcome=="interrupted")outcome="finished";
   if(a.ambientClip)motions.Stop("陪伴动作结束");
   if(a.entry!=null){
    a.entry.result=result;
    if(qaDrive){
     Debug.Log("B7 life "+outcome+" "+JsonUtility.ToJson(a.entry));
     if(outcome=="completed"&&qaBusyUntil==0)qaBusyUntil=Time.unscaledTime+10;
    }
    if(Current(a.source))LastLife(a.entry);

    a.entry.at=Time.realtimeSinceStartup;
   }
   else if(outcome!="rejected")outcome="skipped";

   LifeReceipt(a.source,a.choice.kind,outcome);
   if(a.entry!=null&&Current(a.source)&&a.entry.kind!="company"&&(outcome=="completed"||a.entry.interruptedBy>0||!string.IsNullOrEmpty(a.choice.inquiryId)&&outcome=="finished"))
    RememberEvent("activity",a.entry.kind,"自己选择了"+a.entry.action+"，"+a.entry.motive+"。"+result+"。"+a.entry.scope,outcome=="completed"?"完成":"中断",ticket:a.source.id);
   float pause=Mathf.Clamp(a.choice.seconds*.085f+(1-mind.Initiative)*2,1.2f,10);
   lifeAfter=Time.unscaledTime+pause;
   if(a.stamp==mind.Until&&(mind.State is "Look" or "Idle" or "Sleep" or "Wave")&&!dragging)
    mind.Set("Idle","活动结束。",pause);
  }
  void AttendLifeChat(){
   SignalGoal("chat");
   if(living?.choice.kind is "company" or "observe" or "listen" or "nap" or "wave")
    FinishLife("finished","开始对话，已结束");
   lifeAfter=Time.unscaledTime+25;
  }
  void TickLife(){
   var a=living;if(a==null)return;
   string k=a.choice.kind;
   if(!string.IsNullOrEmpty(a.choice.inquiryId)&&!InquiryAllowed(a.choice)){StopInquiryBody();return;}
   if(!string.IsNullOrEmpty(a.choice.wishId)&&(!WishesEnabled||CurrentLifeView?.wish?.id!=a.choice.wishId||
     CurrentLifeView.wish.phase=="closed"||WishBusy)){
    StopWishBody();return;
   }
   if(a.choice.planned&&(!IdeasEnabled||CurrentLifeView?.idea?.id!=a.choice.goalId||CurrentLifeView.idea.phase=="closed"||
      desktopObservation?.fullscreen==true)){StopIdeaBody();return;}
   if(!Current(a.source)||LifeQuiet){
    if(Current(a.source)&&a.body!=null&&a.body==activity&&WaitingActivity)EndActivity("changed");
    if(k=="sit"&&ambientDesktopRest&&a.body==activity)InterruptDesktopRest("暂停自主休息");
    FinishLife("finished","自主活动已停止");return;
   }
   if(a.body!=null&&a.body!=activity){
    FinishLife(a.body.phase=="completed"?"completed":"finished",a.body.phase=="completed"?"已完成":a.entry?.interruptedBy>0&&!a.body.resumed?"被打断后未恢复":"已结束");return;
   }
   if(a.body!=null&&WaitingActivity){
    if(a.entry!=null)a.entry.result="被提起打断，等待恢复";
    return;
   }
   if(a.body?.resumed==true&&a.entry!=null)a.entry.result="被打断后已恢复";
   bool body=k is "sit" or "nap" or "window";
   if(body&&activity?.kind==k)a.body=activity;
   bool actual=k switch{
    "window"=>perched&&perchedWindow==a.window&&activity?.kind==k&&pet.LooksSeated(),
    "sit"=>activity?.kind==k&&ambientDesktopRest&&motions.Playback!=null,
    "nap"=>activity?.kind==k&&mind.State=="Sleep",
    "wave"=>mind.State=="Wave"&&!motions.ManualBusy&&(a.entry!=null||pet.WavingHandRaised()),
    "observe"=>mind.State=="Look"&&a.rendered&&!SocialGaze,
    "listen"=>MusicSwayAllowed&&a.rendered,
    "company"=>mind.State=="Idle"&&(!motions.ManualBusy||a.ambientClip),
    _=>false
   };
   if(a.choice.motive=="greet"&&(CurrentLifeView?.goal?.phase=="closed"||!PointerClose&&k=="observe"||SocialGaze||desktopObservation is {windowAvailable:true,idleSeconds:>=0 and <5})){
    FinishLife("finished","时机不合适，先停下");return;
   }
   if(!body&&(dragging&&moved||LifeEngaged||a.stamp!=mind.Until)||!actual&&(a.entry!=null||Time.time>a.start+3)){
    FinishLife("finished",a.entry?.interruptedBy>0?"被提起打断":"已结束");return;
   }
   if(actual&&a.entry==null&&Time.time>=a.start+.75f)ConfirmLife(a);
   if(!a.choice.planned&&k=="company"&&Time.time-a.start>=5&&(HeardMusic&&(!a.source.life.music||LiveReflection is {stage:"recalled",cue:"music"}&&AttentionNow?.focus=="playback")||
    emotionCore.LifeGoals&&!a.source.near&&PointerClose&&desktopObservation?.idleSeconds>=5)){
    FinishLife("finished","已结束");return;
   }
   if(k is "sit" or "nap"||Time.time<a.until)return;
   if(k=="window"){
    if(!actual||dragging||LifeEngaged||motions.ManualBusy||Time.time<seatStarted+seatDuration+2)return;
    if(a.body!=null&&activity==a.body)EndActivity("finished",true);
    ReturnGround();
   }
   FinishLife("completed","已完成");
  }
 }
}
