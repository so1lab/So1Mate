using System;
using System.Collections;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

namespace Mori {
 public sealed partial class So1MateApp {
  [Serializable] sealed class ShareFacts {
   public string kind,personality,action,effect,interest,earlier,laterOutcome;
   public string lens,bridge,mood,theme;
   public string memoryRef;
   [NonSerialized] public string reviewId,topicSource;
   [NonSerialized] public int generation;
   [NonSerialized] public Invitation opportunity;
  }
  CancellationTokenSource shareWorker;
  bool sharingNow=>shareWorker!=null;
  string shareOutcome;
  int shareInput,shareOutput;
  static int ShareDay=>(int)(DateTime.Today.Ticks/TimeSpan.TicksPerDay);
  bool ShareEnabled=>emotionCore?.LifeSharing==true&&Settings.shareLife&&!SelfManagedChat&&
   Settings.connection is {enabled:true,provider:"deepseek",includeMemory:true,desktopBubble:true}&&
   hasApiKey&&!memory.Preference("自主行为只做表情")&&!ShareQuietToday;
  bool ShareQuietToday=>memory.Value.relationships.Exists(r=>r.personaId==memory.CurrentPersonaId&&r.quietDay==Today);
  string pendingShareText;
  bool sharePainted;
  bool ShareBudget=>Settings.shareRetryUtc<=DateTime.UtcNow.Ticks&&
   (Settings.shareAttemptDay!=ShareDay||Settings.shareAttempts<4)&&!Settings.shareAwaiting&&Settings.shareNextUtc<=DateTime.UtcNow.Ticks&&
   (Settings.shareDay!=ShareDay||Settings.shareCount<2);
  bool ShareMoment=>CoordinatorAllowsShare&&AttentionNow?.hush!=true&&!LifeQuiet&&!LifeEngaged&&activity==null&&living==null&&FreeToRoam&&
   PresentationNow.AutomaticReaction&&!SocialGaze&&!dragging&&mind.State=="Idle"&&
   !session.WaitingForReply&&!CanRetryChat&&operationSuggestion==null&&memorySuggestion==null&&
   Time.time>=speechUntil&&desktopObservation is {fullscreen:false,idleSeconds:>=5}&&
   (desktopObservation.idleSeconds<180||testingShare)&&!desktopObservation.reading&&
   (!Settings.windows||!desktop.ForegroundIsMarkedGame(DesktopOperations.apps));
  bool TopicsEnabled=>ShareEnabled&&!Settings.disableTopicQuestions&&InquiriesEnabled&&DiaryAI&&Bond?.paused==false&&
   CurrentLifeView?.supportsTopics==true;
  DiaryTrait TopicEvidence(string kind,string source){
   if(!TopicsEnabled||string.IsNullOrEmpty(source)||kind=="listen"&&!Settings.senseMusic||kind=="window"&&!Settings.windows)return null;
   if(kind.StartsWith("talk.",StringComparison.Ordinal)&&!AllowTalkTopics||kind=="life.peer"&&!Settings.windows)return null;
   var extra=Diary.conversationTopics?.FirstOrDefault(t=>t.topic==kind&&t.days>=2&&t.evidence?.Contains(source)==true);
   if(extra!=null)return Diary.entries?.Any(v=>v.id==source&&!v.retired&&v.utc>=DateTime.UtcNow.AddDays(-14).Ticks&&
    v.utc<=DateTime.UtcNow.AddHours(-6).Ticks&&new DateTime(v.utc,DateTimeKind.Utc).ToLocalTime().Date<DateTime.Today)==true?extra:null;
   var row=Diary.entries?.FirstOrDefault(v=>v.id==source&&v.category=="activity"&&v.measured&&v.benefit>=.12f&&
    v.topic==kind&&!v.retired&&v.emotion=="完成");
   if(row==null||row.utc<=0||row.utc>DateTime.UtcNow.AddHours(-6).Ticks||row.utc<DateTime.UtcNow.AddDays(-14).Ticks||
     new DateTime(row.utc,DateTimeKind.Utc).ToLocalTime().Date>=DateTime.Today)return null;
   return Diary.traits?.FirstOrDefault(t=>t.topic==kind&&t.days>=3&&t.evidence?.Contains(source)==true);
  }
  bool StoryEnabled=>ShareEnabled&&ReflectionEnabled&&DiaryAI;
  const string MemoryShareKind="memory.reflection";
  bool CanReflectMemory=>AllowTalkTopics&&ReflectionEnabled&&Settings.connection?.agentRuntime=="dsh"&&
   Settings.questionNextUtc<=DateTime.UtcNow.Ticks;
  bool ShareEligible=>ShareEnabled&&ShareBudget&&ShareMoment&&!composingReflection;
  bool StoryValid(string id,string kind){
   var v=LiveReflection;
   return StoryEnabled&&v!=null&&v.id==id&&v.kind==kind&&v.reviewed>0&&v.stage is "supported" or "mixed";
  }
  string ShareStatus(){
   if(emotionCore?.LifeSharing!=true)return null;
   if(!Settings.shareLife)return "已关闭。只保留原来的自主活动。";
   if(memory.Preference("自主行为只做表情"))return "已按「自主行为只做表情」暂停分享。";
   if(ShareQuietToday)return "已按今天的安静约定暂停分享。";
   if(!ShareEnabled)return "请连接 DeepSeek，启用模型对话、使用相关记忆和桌面显示回复。";
   if(sharingNow)return "正在斟酌要不要开口…";
   if(Settings.shareAwaiting)return "上回已经分享过了，等你下次主动聊天。";
   if(!ShareBudget)return "这会儿先安静陪着你。";
   if(LifeQuiet)return "目前已暂停自主交流。";
   if(TopicsEnabled&&Diary.conversationTopics?.Length>0)
    return "最近好奇 · "+string.Join("、",Diary.conversationTopics.Take(3).Select(t=>t.title+"（"+t.days+" 天）"));
   if(TopicsEnabled&&Diary.traits?.Length>0)
    return "最近常惦记 · "+string.Join("、",Diary.traits.Take(3).Select(t=>t.title+"（"+t.days+" 天）"));
   return "有新鲜事，碰上合适的时机再说。";
  }
  void CancelShare(){
   if(shareWorker!=null&&!shareWorker.IsCancellationRequested)shareWorker.Cancel();
  }
  bool ShareDesktop()=>testingShare&&desktop.HasStartupVirtualDesktop||desktop.VisibleOnUserDesktop();
  // Preferences are evaluated over the actual avatar's ready catalog. A
  // spontaneous turn never enables a manual/request-only skill or a tool.
  string lastSharedMotion,lastSharedFace,lastShareActor;
  void ChooseShareStyle(GesturePlan plan,ConversationReply reply,ShareFacts facts,out string face,out GestureHint motion){
   string actor=memory.CurrentPersonaId+"/"+Settings.avatarId;
   if(lastShareActor!=actor){lastSharedMotion=lastSharedFace=null;lastShareActor=actor;}
   string tone=facts.laterOutcome=="completed_weak"?"unsure":reply.expressionTone;
   var feeling=Feeling;
   bool quiet=feeling?.mode is "tired" or "settled" or "irritated" or "jealous"||feeling?.fatigue>.68f;
   bool bright=feeling?.mode is "excited" or "pleased";
   bool playful=tone=="playful"||bright&&tone=="delighted";
   bool curious=tone is "curious" or "wonder"||feeling?.mode=="curious";
   string theme=string.IsNullOrEmpty(facts.theme)?facts.kind:facts.theme;
   bool cozy=theme is "nap" or "sit" or "taste" or "nature" or "window";
   bool considering=tone=="unsure"||theme=="observe";
   plan.style=quiet?"subdued":playful?"playful":null;
   string cue=quiet?"relief":considering?"hesitate":tone=="relieved"?"relief":
    theme=="nap"&&!playful?"sleepy":playful?(theme=="jokes"?"laugh":theme=="friends"?"shy":"tease"):
    theme=="making"||theme=="work"&&tone=="wonder"?"idea":
    tone=="wonder"?"expect":curious?"listen":tone=="delighted"||bright?(theme=="friends"?"grateful":"celebrate"):
    cozy?"relief":"explain";
   face=PickFace(plan,cue,RoleVocabulary.Tone(cue),avoid:lastSharedFace);
   motion=quiet||cue is "sleepy" or "relief"?null:PickMove(plan,cue,face:face,avoid:lastSharedMotion);
   if(quiet||face!=null||motion!=null)return;
   string[] moves;
   string[] faces;
   if(quiet){
    moves=new[]{DialogueNod,"hesitate"};
    faces=new[]{"preset:relaxed","blend:shy-smile","blend:ponder-up"};
   }else if(considering){
    moves=new[]{"hesitate","shrug",DialogueNod};
    faces=new[]{"blend:ponder-up","custom:think","blend:hesitant","preset:relaxed"};
   }else if(theme=="making"){
    moves=new[]{"KayKit_Work_B","mime","Idle_Talking_Loop",DialogueNod};
    faces=new[]{bright?"blend:knowing-wink":"blend:lightbulb","blend:ponder-up","blend:squint-smile"};
   }else if(theme is "rhythm" or "listen"){
    moves=new[]{bright?"banter":"KayKit_Interact","KayKit_Interact","Idle_Talking_Loop",DialogueNod};
    faces=new[]{playful?"blend:mischief-wink":curious?"blend:lightbulb":"blend:squint-smile","blend:side-smile","preset:happy"};
   }else if(theme is "fiction" or "pets"){
    moves=new[]{playful?"banter":"social","Idle_Talking_Loop","KayKit_Interact","hesitate",DialogueNod};
    faces=new[]{curious?"blend:lightbulb":playful?"blend:trying-not-to-laugh":"blend:caught-off-guard","blend:knowing-wink","blend:shy-smile"};
   }else if(theme=="friends"){
    moves=new[]{"wave","Idle_Talking_Loop",DialogueNod};
    faces=new[]{bright?"preset:happy":"blend:squint-smile","blend:shy-smile","preset:relaxed"};
   }else if(cozy){
    moves=new[]{bright?"Idle_Talking_Loop":"hesitate",DialogueNod,"Idle_Talking_Loop"};
    faces=new[]{curious?"blend:ponder-up":playful?"blend:shy-smile":"preset:relaxed","blend:shy-smile","blend:squint-smile"};
   }else{
    moves=new[]{curious?"hesitate":"Idle_Talking_Loop","KayKit_Interact",DialogueNod};
    faces=new[]{playful?"blend:side-smile":"preset:happy","blend:lightbulb","preset:relaxed"};
   }
   plan.style=quiet?"subdued":playful?"playful":null;
   var avatar=memory.Avatar(Settings.avatarId);
   int Rank(string[] order,string id,string intent,string previous){
    int rank=Array.IndexOf(order,id);
    if(rank<0&&intent!=null&&id!=DialogueNod)rank=Array.IndexOf(order,intent);
    return rank<0?100:rank*4+(id==previous?15:0);
   }
   motion=plan.actions.Where(h=>!h.requested&&h.variant!=null&&CatalogState(h.variant,false,avatar)=="ready")
    .Select(h=>(hint:h,rank:Rank(moves,h.id,h.variant.intent,lastSharedMotion)))
    .Where(x=>x.rank<100).OrderBy(x=>x.rank).ThenByDescending(x=>x.hint.variant.preferred)
    .Select(x=>x.hint).FirstOrDefault();
   face=null;
   if(memory.CurrentPersona.expressionStrength<=0)return;
   if(pet.Expressions.SimpleFish)faces=faces.Select(pet.Expressions.SceneFace).ToArray();
   face=plan.expressions.Where(f=>!f.requested&&faces.Contains(f.id))
    .OrderBy(f=>Rank(faces,f.id,null,lastSharedFace)).FirstOrDefault()?.id;
   if(face==null)face=SelectDialogueExpression(plan,new ConversationReply{
    expressionTone=considering||curious?"thinking":playful?"contained_laughter":"gratitude"});
  }
  // Share its own response record. Never attach a spontaneous expression to
  // the previous user turn or execute model-supplied action IDs and tools.
  void DeliverShare(ResponseRecord owner,string line,ConversationReply reply,ShareFacts facts){
   var plan=PlanGestures("");
   ChooseShareStyle(plan,reply,facts,out var face,out var motion);
   owner.expression=face;owner.action=motion?.id;
   AttachTurnPlan(owner,BuildTurnPlan(line,action:owner.action,expression:face));
   SkipSpeech(owner,"silent_share");
   AddChat("assistant",line,"主动分享 · DeepSeek",owner,silent:true);
   if(desktopReply==line&&ShareDesktop()&&!holdDialoguePose)
   {
    ApplyChatGesture(plan,face,motion?.id,owner);
    if(owner.actionResult is not ("skipped" or "none"))lastSharedMotion=motion?.id;
    if(owner.expressionResult=="shown")lastSharedFace=face;
   }
  }
  void TryShareLife(CoreEvent e,LifeShare offer,float stamp){
   if(offer==null||!e.life.canShare||!Current(e)||!CanChooseLife||!ShareEligible||stamp!=mind.Until||
      !ShareDesktop()||string.IsNullOrEmpty(offer.ticket)||string.IsNullOrEmpty(offer.kind))return;
   if(!string.IsNullOrEmpty(offer.conversationRef)){
    RespondToConversation(e,offer,stamp);return;
   }
   if(!string.IsNullOrEmpty(offer.topicSource)){
    if(offer.kind==MemoryShareKind){
     if(!CanReflectMemory||!e.life.memoryReflection||!e.life.topicsEnabled||e.id!=offer.ticket||
        offer.topicSource.Length!=32||!offer.topicSource.All(Uri.IsHexDigit))return;
     // Core re-reads the current source before generation and after review.
     // The host only has a version fingerprint and the normal display ticket.
     RequestShare(e,stamp,null,new ShareFacts{kind=MemoryShareKind,theme="friends",memoryRef=offer.topicSource,
      topicSource=offer.topicSource,personality=memory.CurrentPersona.SelfDescription(),generation=diaryGeneration});
     return;
    }
    var t=TopicEvidence(offer.kind,offer.topicSource);
    if(t==null||Settings.questionNextUtc>DateTime.UtcNow.Ticks||!e.life.topicsEnabled||e.id!=offer.ticket||string.IsNullOrEmpty(offer.lens)||
      string.IsNullOrEmpty(t.theme)&&CurrentLifeView?.interests?.Any(i=>i.kind==offer.kind&&i.signal>=0)!=true)return;
    var question=new ShareFacts{kind=t.topic,theme=t.theme,interest=t.description,lens=offer.lens,bridge=offer.bridge,
     personality=memory.CurrentPersona.SelfDescription(),topicSource=offer.topicSource,generation=diaryGeneration};
    RequestShare(e,stamp,null,question);
    return;
   }
   bool story=!string.IsNullOrEmpty(offer.reviewId);
   if(story&&!StoryValid(offer.reviewId,offer.kind))return;
   var item=RecentLife()?.LastOrDefault(x=>!offer.freshExperience||x.ticket==offer.ticket);
   var b=CurrentLifeView?.interests?.FirstOrDefault(x=>x.kind==offer.kind);
   if(offer.personal&&(!DiaryAI||!WishesEnabled||CurrentLifeView?.wish?.phase!="done"||
     CurrentLifeView.wish.kind!=offer.kind||Diary?.traits?.Any(t=>t.topic==offer.kind)!=true))return;
   if(item==null||item.ticket!=offer.ticket||item.kind!=offer.kind||item.result!="已完成"||
      Time.realtimeSinceStartup-item.at>(offer.freshExperience?180:80)||b==null||b.signal<0||b.completed<(offer.personal||story||offer.freshExperience?1:2)||!story&&b.benefit<.045f)return;
   string effect=item.kind switch{
    "observe"=>"好奇心得到一点满足","window"=>"换个地方坐过，感觉轻松了些",
    "nap"=>"打过盹后精神好了一点","sit"=>"坐过一会儿，感觉放松了些",
    "listen"=>"跟着音乐点头后，没那么无聊了",_=>null
   };
   if(effect==null)return;
   var facts=new ShareFacts{kind=item.kind,personality=memory.CurrentPersona.SelfDescription(),action=item.action,
    interest=offer.reason,effect=effect};
   if(story){
    var v=LiveReflection;
    facts.reviewId=v.id;facts.earlier=v.earlier;facts.laterOutcome=v.laterOutcome;
    if(v.laterOutcome=="completed_weak")facts.effect="认真试完了，这回感觉一般，仍然不能下结论";
   }
   if(offer.personal)facts.interest+="。"+CurrentLifeView.wish.why;
   RequestShare(e,stamp,item,facts);
  }
  void RequestShare(CoreEvent e,float stamp,AutonomousExperience item,ShareFacts facts){
   facts.mood=Feeling?.feeling;
   var job=new ModelJob{traceId=item?.ticket??e.id,parentId=e.id,profile=Settings.connection,prompt=facts.kind,context=JsonUtility.ToJson(facts),
    avatarRoleNote=memory.Avatar(Settings.avatarId)?.notes?.role,shareLife=true,askTopic=facts.topicSource!=null,shareReflection=facts.reviewId!=null,persona=e.persona,directory=profileDirectory};
   if(facts.kind==MemoryShareKind){
    if(!CanReflectMemory)return;
    job.runtimeHistory=true;
   }
   // Bound provider work independently of delivered messages.
   if(Settings.shareAttemptDay!=ShareDay){Settings.shareAttemptDay=ShareDay;Settings.shareAttempts=0;}
   Settings.shareAttempts++;Settings.shareRetryUtc=DateTime.UtcNow.AddMinutes(15).Ticks;
   try{memory.Save();}catch(Exception){shareOutcome="save_failed";return;}
   StartCoroutine(GenerateShare(e,stamp,chatRevision,JsonUtility.ToJson(job),item,facts));
  }
  IEnumerator GenerateShare(CoreEvent e,float stamp,int revision,string payload,AutonomousExperience item,ShareFacts facts){
   var kind=facts.kind;
   bool topic=facts.topicSource!=null;
   using var source=new CancellationTokenSource();
   shareWorker=source;
   shareOutcome="pending";
   string core=WorkerCall.CorePath;
   bool StillSafe()=>!source.IsCancellationRequested&&Current(e)&&revision==chatRevision&&stamp==mind.Until&&
    ShareEnabled&&ShareMoment&&(facts.reviewId==null||StoryValid(facts.reviewId,kind))&&
    (topic?facts.generation==diaryGeneration&&(kind==MemoryShareKind?CanReflectMemory:
     facts.opportunity!=null?InvitationCurrent(facts.opportunity):
     TopicEvidence(kind,facts.topicSource)!=null):Time.realtimeSinceStartup-item.at<=80)&&(topic&& !string.IsNullOrEmpty(facts.theme)||CurrentLifeView?.interests?.Any(i=>i.kind==kind&&i.signal>=0)==true);
   try{
    var task=Task.Run(()=>WorkerCall.Run(core,"--model",payload,16000,source.Token));
    float checkAt=0;
    while(!task.IsCompleted){
     if(Time.unscaledTime>=checkAt){
      if(!StillSafe())CancelShare();
      checkAt=Time.unscaledTime+.2f;
     }
     yield return null;
    }
    if(task.IsFaulted)_=task.Exception;
    if(!StillSafe()||!ShareDesktop()){shareOutcome="interrupted";yield break;}
    if(task.IsCanceled||task.IsFaulted){shareOutcome="worker_failed";yield break;}
    ModelWireResult result=null;
    try{result=JsonUtility.FromJson<ModelWireResult>(task.Result);}catch(ArgumentException){}
    if(result==null||result.version!=1||result.status!=200||!string.IsNullOrEmpty(result.error)){
     shareOutcome="connection_failed_"+result?.status;yield break;
    }
    shareInput=result.input;shareOutput=result.output;
    var line=result.reply?.text?.Trim();
    if(result.reply?.shareKind!=kind||string.IsNullOrEmpty(line)||line.Length>60||
      (topic?line.Count(ch=>ch=='？'||ch=='?')!=1||!line.EndsWith("？"):line.IndexOfAny(new[]{'？','?'})>=0)||
      line.IndexOfAny(new[]{'\r','\n','<','>','{','}'})>=0||
      conversation.Any(x=>x.role=="assistant"&&x.text==line)){shareOutcome="silent";yield break;}
    // Tentative surface only. Don't put an invisible question into chat or memory.
    pendingShareText=line;sharePainted=false;
    SetDesktopReply(line,memory.CurrentPersona.name,8,true);
    float paintDeadline=Time.unscaledTime+1.5f;
    while(!sharePainted&&desktopReply==line&&!source.IsCancellationRequested&&Current(e)&&
      revision==chatRevision&&ShareEnabled&&!LifeQuiet&&ShareDesktop()&&Time.unscaledTime<paintDeadline)yield return null;
    if(!sharePainted||!Current(e)||revision!=chatRevision||source.IsCancellationRequested||
       facts.opportunity!=null&&!InvitationCurrent(facts.opportunity)){
     if(desktopReply==line){desktopReply=null;desktopReplyUntil=0;}
     shareOutcome="interrupted";yield break;
    }
    if(Settings.shareDay!=ShareDay){Settings.shareDay=ShareDay;Settings.shareCount=0;}
    if(topic)Settings.questionNextUtc=DateTime.UtcNow.AddDays(1).Ticks;
    Settings.shareCount++;Settings.shareNextUtc=DateTime.UtcNow.AddHours(1).Ticks;
    Settings.shareRetryUtc=0;Settings.shareAwaiting=true;
    try{memory.Save();}catch(Exception){Debug.LogWarning("Share shown, budget save failed");}
    var owner=new ResponseRecord{id=Guid.NewGuid().ToString("N"),traceId=item?.ticket??e.id,parentId=e.id,personaId=e.persona,goal="主动分享",delivery="normal",
     actionResult="none",expressionResult="none"};
    DeliverShare(owner,line,result.reply,facts);
    if(qaDrive)Debug.Log("B7 shown "+line+" face="+owner.expression+" action="+owner.action+" source="+facts.action+" why="+facts.interest);
    desktopReplyAutoDismiss=true;
    if(item!=null)item.sharedFeeling=facts.effect;
    session.AppendShare(line);
    shareOutcome="shown";MarkShownShare(kind,topic?e.id:null);
   }finally{
    pendingShareText=null;
    if(facts.opportunity!=null&&invitation==facts.opportunity)invitation=null;
    if(emotionCore?.DisplayReceipts==true){
     var receipt=Observe("receipt",topic?e.id:item?.ticket);
     receipt.persona=e.persona;receipt.avatar=e.avatar;receipt.selection="life_display";
     receipt.text=kind;receipt.outcome=shareOutcome=="shown"?"shown":"discarded";
     emotionCore.Send(receipt);
    }
    shareWorker=null;
   }
  }
 }
}
