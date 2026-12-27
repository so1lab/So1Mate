using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace Mori {
 public sealed partial class So1MateApp {
  int gestureAvatarRevision;
  readonly GestureClipProbe gestureClipProbe=new();
  float nextChatMotion,lastChatMotionUntil;
  string lastChatMotion;
  readonly Dictionary<string,float> recentRoleMotions=new();
  readonly Dictionary<string,float> recentDialogueFaces=new();

  [Serializable] sealed class GestureHint {
   public string id,label,name,description,mode,state,role;
   public string[] tones,cues;
   public string visualFamily;
   public bool explicitFace,flatFace,binaryFace;
   public PetMemory.ActingCard acting;
   public bool requested,named;
   internal bool keepPosition;
   public MotionCapabilityView variant;
  }

  [Serializable] sealed class GestureDirectoryGroup {
   public string state;
   public string[] names;
  }

  static GestureDirectoryGroup[] GestureDirectory(List<GestureHint> items)=>items
   .GroupBy(item=>item.state)
   .Select(group=>new GestureDirectoryGroup{state=group.Key,names=group.Select(item=>item.label).ToArray()}).ToArray();

  int bodyEpoch;
  string ReadyCoreFace(GesturePlan plan){
   if(plan==null||string.IsNullOrEmpty(plan.coreFace)||plan.still||QuietCompany||Settings.focus||
      !CanStyleFace||ListeningNow||plan.epoch!=bodyEpoch||plan.avatarRevision!=gestureAvatarRevision||
      memory.CurrentPersona.expressionStrength<=0||pet.Expressions.Find(plan.coreFace)==null)return null;
   var h=plan.expressions.Find(f=>f.id==plan.coreFace&&f.state=="ready");
   if(h==null||!plan.coreNamed&&(h.explicitFace||plan.faceRanks?.Any(x=>x!=null&&x.id==h.id&&x.bias<=-40)==true))return null;
   return h.id;
  }
  sealed class GesturePlan {
   public string coreFace; public bool coreNamed,faceInhibited,corePlayed;
   public GrowthRank[] faceRanks;
   // Only the validated beat in this turn can carry a separate facial cue.
   public readonly Dictionary<PerformanceBeat,string> faceCues=new();
   public int epoch;
   public int avatarRevision;
   public bool still;
   public string style;
   public GestureMemory.DialogueCue cue;
   public List<GestureHint> actions=new(),expressions=new(),unavailableActions=new(),unavailableExpressions=new();
   public List<DialogueWalkOption> moves;
   public MotionOffer[] menu;
   public ToolHint[] visualEffects;
  }


  string DialoguePosture {
   get {
    if(dragging)return "held";
    if(mind.State=="Fall"||Time.time<landingUntil)return "landing";
    if(perched)return "seated";
    if(!string.IsNullOrEmpty(activeDesktopRest))return memory.Action(activeDesktopRest)?.desktopRestRole=="lie"?"lying":"seated";
    return "standing";
   }
  }
  const string DialogueNod="gesture.nod";
  float dialogueNodUntil;
  ResponseRecord dialogueNodOwner;
  ResponseRecord explicitGestureOwner;
  bool CanNod=>!holdDialoguePose&&CanStyleFace&&(!QuietCompany||explicitGestureOwner!=null&&explicitGestureOwner==currentResponse)&&!dragging&&!avatarLoading&&!TaskBusy&&!placedHigh&&!motions.ManualBusy&&!motions.Walking&&
   (perched||CanStyleBody)&&string.IsNullOrEmpty(activeDesktopRest)&&mind.State!="Fall"&&Time.time>=landingUntil;
  bool dialogueBow;
  bool StartDialogueNod(ResponseRecord owner=null,bool bow=false){
   if(!CanNod)return false;
   EndSeatedGesture("interrupted");
   if(dialogueNodOwner!=null)SetGestureReceipt(dialogueNodOwner,"interrupted");
   dialogueNodOwner=owner;
   dialogueBow=bow;dialogueNodUntil=Time.time+(bow?1.54f:.62f);
   SetGestureReceipt(owner,"loading");
   return true;
  }
  bool CanStyleFace=>!avatarLoading&&!expressionPlayback.Manual&&!mind.Quiet&&!controlsVisible&&!FocusEdgeHidesChat;
  bool CanStyleBody=>!holdDialoguePose&&DialoguePosture=="standing"&&PresentationNow.DialogueGesture&&!motions.ManualBusy;

  string ChatMotionState(ActionProfile action,bool requested,AvatarProfile avatar) {
   if(action==null)return "missing";
   bool automatic=action.chatMode==GestureChatMode.Auto&&!requested;
   string intent=MotionIntent(action);
   if(!automatic&&!GestureMemory.Permitted(action.chatMode,requested))return action.chatMode==GestureChatMode.Off?"manual_only":"by_request";
   int builtIn=DesktopMotions.BuiltInIndex(action.id);
   if(builtIn<0&&(!Guid.TryParseExact(action.id,"N",out _)||!File.Exists(memory.AssetPath(action.id,".vrma"))))return "missing";
   if(!CanStyleBody||placedHigh)return "posture_or_busy";
   if(action.restSequence&&!RestFitsDesktop(action.desktopRestRole??PetMemory.DesktopRestRole(action.label)))return "needs_space";
   if(!requested&&QuietCompany)return "quiet_company";
   if(automatic&&builtIn<0&&intent!=null&&!gestureClipProbe.SupportsConversation(memory.AssetPath(action.id,".vrma"),action.speed))return "by_request";
   if(!requested&&intent==null)return "by_request";
   if(!requested&&(Time.time<nextChatMotion||lastChatMotion==action.id&&Time.time<lastChatMotionUntil||
      recentRoleMotions.TryGetValue(action.id,out float repeatAfter)&&Time.time<repeatAfter))return "cooldown";
   return "ready";
  }

  string ChatExpressionState(ExpressionProfile face,bool requested,GestureMemory.DialogueCue cue) {
   if(!GestureMemory.Permitted(face.chatMode,requested)&&!(face.chatMode==GestureChatMode.Auto&&GestureMemory.AutomaticFace(face,cue)))return face.chatMode==GestureChatMode.Off?"manual_only":"by_request";
   return CanStyleFace?"ready":"face_busy";
  }

  GesturePlan PlanGestures(string prompt) {
   var cue=new GestureMemory.DialogueCue(prompt);
   var plan=new GesturePlan{epoch=bodyEpoch,avatarRevision=gestureAvatarRevision,still=cue.Still||holdDialoguePose,cue=cue,moves=PlanDialogueWalks(prompt,cue.Still||cue.KeepPosition||holdDialoguePose)};
   plan.visualEffects=OfferConversationVisuals(prompt,plan.still);
   var avatar=memory.Avatar(Settings.avatarId);
   string explicitIntent=RequestedSpokenAction(prompt);
   var entries=CatalogEntries(CatalogPosture);
   if(CatalogPosture!="standing")entries=entries.Concat(CatalogEntries("standing").Where(entry=>entry.adapter=="vrma"));
   foreach(var candidate in entries.Select(entry=>(entry,score:entry.adapter=="daily"&&prompt.Contains(entry.label)?20:memory.Action(entry.id)==null?0:GestureMemory.Match(memory.Action(entry.id),cue)))
     .OrderByDescending(x=>CatalogPreferred(avatar,x.entry)).ThenByDescending(x=>x.score)){
    var entry=candidate.entry;
    bool requested=cue.RequestsSkill(candidate.score)||explicitIntent!=null&&entry.intent==explicitIntent;
    string state=plan.still?"asked_to_keep_still":cue.Blocks(entry.id,entry.intent,entry.label)?"excluded_by_user":CatalogState(entry,requested,avatar);
    var hint=new GestureHint{keepPosition=cue.KeepPosition||cue.Still||StayPut.IsMatch(prompt),id=entry.id,label=entry.label,description=state=="ready"?entry.description:null,mode=memory.Action(entry.id)?.chatMode??GestureChatMode.Context,
     state=state,requested=requested,role=entry.role,variant=entry,cues=RoleVocabulary.Move(entry)};
    if(state=="ready"){
     entry.preferred=CatalogPreferred(avatar,entry);
     hint.acting=memory.ActingFor(entry.id);
     if(hint.acting?.cues is {Length:>0}&&entry.description?.Contains("[cue:")!=true)
      hint.cues=hint.acting.cues.Where(RoleVocabulary.Known).Distinct().Take(4).ToArray();
    }
    (state=="ready"?plan.actions:plan.unavailableActions).Add(hint);
   }
   foreach(var candidate in pet.Expressions.Profiles.Select(skill=>(skill,score:GestureMemory.Match(skill,cue))).OrderByDescending(x=>x.score).ThenByDescending(x=>x.skill.category=="组合")){
    var skill=candidate.skill;
    bool requested=cue.RequestsSkill(candidate.score);
    string state=ChatExpressionState(skill,requested,cue);
    var hint=new GestureHint{id=skill.id,label=skill.label,name=skill.name,description=state=="ready"?skill.description:null,mode=skill.chatMode,state=state,requested=requested,tones=GestureMemory.CatalogTones(skill),cues=RoleVocabulary.Face(skill),
     visualFamily=skill.visualFamily??(Settings.avatarId=="builtin"?BuiltinFaceFamily(skill.id):null),
     explicitFace=NeedsFaceChoice(skill.id),flatFace=skill.faceFlat,binaryFace=skill.binary};
    (state=="ready"?plan.expressions:plan.unavailableExpressions).Add(hint);
   }
   return plan;
  }

  bool TryNamedChatGesture(string prompt) {
   string concise=prompt.TrimEnd('。','！','？','!');
   // Procedural entries live in the role catalog, not the user's imported-file list.
   if(TryNamedDaily(concise))return true;
   if(concise is "挥手" or "挥挥手" or "窗沿挥手" or "窗沿轻挥手"){
    var planForWave=PlanGestures(prompt);
    var wave=concise.StartsWith("窗沿",StringComparison.Ordinal)?
     planForWave.actions.Find(h=>h.variant?.label==concise):ResolveCatalogMotion(planForWave,"wave");
    currentResponse.pendingBody=concise.StartsWith("窗沿",StringComparison.Ordinal)?BodyGoal("play_asset",wave?.id,"none","named_asset"):BodyGoal("perform_intent","wave","same_intent","user_request");
    if(wave!=null&&ApplyChatGesture(planForWave,null,wave.id)){
     ShowChatLine("嗨。","本机 · 动作与表情");return true;
    }
   }
   if(!GestureMemory.TryName(prompt,out var name,out var kind))return false;
   var actions=kind=="expression"?Array.Empty<ActionProfile>():memory.Value.actions.Where(item=>GestureMemory.MatchName(item,name)).ToArray();
   var faces=kind=="action"?Array.Empty<ExpressionProfile>():pet.Expressions.Profiles.Where(item=>GestureMemory.MatchName(item,name)).ToArray();
   if(actions.Length+faces.Length==0){
    if(kind==null)return false;
    PresentChat("我没在"+(kind=="action"?"动作库":"当前模型的表情里")+"找到「"+name+"」。可以核对一下名称。","本机 · 动作与表情");
    return true;
   }
   if(actions.Length+faces.Length>1){
    PresentChat("「"+name+"」对应了好几项："+string.Join("、",actions.Select(a=>"动作 "+a.label+"（"+a.id+"）").Concat(faces.Select(f=>"表情 "+f.label+"（"+f.id+"）")))+"。可以用完整名称或 ID 点名。","本机 · 动作与表情");
    return true;
   }
   var action=actions.FirstOrDefault();
   var face=faces.FirstOrDefault();
   var plan=new GesturePlan{avatarRevision=gestureAvatarRevision};
   string state=action!=null?ChatMotionState(action,true,memory.Avatar(Settings.avatarId)):ChatExpressionState(face,true,default);
   var hint=new GestureHint{id=action?.id??face.id,label=action?.label??face.label,requested=true,named=true};
   if(action!=null)hint.variant=ReadMotionEntry(action.id,"standing");
   if(state=="ready")(action!=null?plan.actions:plan.expressions).Add(hint);
   currentResponse.goal="named_gesture";
   currentResponse.pendingBody=BodyGoal(action!=null?"play_asset":"show_expression",hint.id,"none","named_asset");
   bool accepted=ApplyChatGesture(plan,face?.id,action?.id);
   if(state=="ready"&&!accepted)state="posture_or_busy";
   if(accepted&&state=="ready"&&action!=null){
    StartCoroutine(PublishAfterGesture(currentResponse,hint,label=>PresentChat(label==null?"这个动作没能播出来。":"（"+label+"）","本机 · 动作与表情")));
    return true;
   }
   string text=state switch {
    "manual_only"=>"「"+hint.label+"」设成了仅手动，去管理页可以试播。",
    "missing"=>"「"+hint.label+"」的动作文件找不到了。",
    "needs_space"=>"「"+hint.label+"」需要多一点空间，先让我回到桌面底部吧。",
    "face_busy"=>"我现在没法切换「"+hint.label+"」，等我空下来再试一下。",
    "posture_or_busy"=>"我现在腾不出身子做「"+hint.label+"」，等我站稳再试一下。",
    _=>action!=null?"好，来一遍「"+hint.label+"」。":"好，给你看看「"+hint.label+"」。"
   };
   PresentChat(text,"本机 · 动作与表情");
   return true;
  }

  // A semantic beat is optional. It cannot override a concrete choice, user limit, task or cooldown.
  float nextDialogueBeat;
  void ConsiderDialogueBeat(GesturePlan plan,ConversationReply reply){
   if(plan==null||plan.still||QuietCompany||holdDialoguePose||TaskBusy||Time.unscaledTime<nextDialogueBeat||
      reply.company=="quiet"||reply.delivery=="quiet"||reply.participation=="words"||
      !string.IsNullOrEmpty(reply.intent)&&reply.intent!="none"||!string.IsNullOrEmpty(reply.bodyRequest)||
      !string.IsNullOrEmpty(reply.actionId)&&reply.actionId!="none"||
      !string.IsNullOrEmpty(reply.actionIntent)&&reply.actionIntent!="none")return;
   string[] pool=reply.gestureBeat switch {
    "tease"=>new[]{"KayKit_Interact","Idle_Talking_Loop",DialogueNod},
    "emphasis"=>new[]{"KayKit_Interact",DialogueNod},
    "explain"=>new[]{"Idle_Talking_Loop","KayKit_Interact"},
    "celebrate"=>new[]{"KayKit_Jump_Full_Short",DialogueNod},
    "ponder"=>new[]{"KayKit_Idle_B",DialogueNod},
    "welcome"=>new[]{"KayKit_Waving",DialogueNod},
    "acknowledge"=>new[]{DialogueNod},
    _=>Array.Empty<string>()
   };
   foreach(var id in pool){
    if(!plan.actions.Any(h=>h.id==id&&!h.requested&&h.state=="ready"))continue;
    reply.actionId=id;reply.actionIntent=null;reply.participation="act";nextDialogueBeat=Time.unscaledTime+9;return;
   }
  }

  string SelectDialogueAction(GesturePlan plan,ConversationReply reply) {
   if(reply==null||plan==null||plan.avatarRevision!=gestureAvatarRevision||plan.still||reply.company=="quiet"||reply.delivery=="quiet")return null;
   if(reply.actionIntent=="none")return null;
   var preferred=Lookup(plan.actions,reply.actionId);
   string intent=reply.actionIntent;
   if(string.IsNullOrEmpty(intent))intent=preferred?.variant?.intent;
   if(reply.participation is "face" or "words"&&preferred?.requested!=true&&EmptyCue(reply.bodyRequest)&&EmptyCue(reply.bodyScope))return null;
   if(preferred?.state=="ready"&&reply.visualEffect==ExcitedEffect&&preferred.variant?.intent==intent)return preferred.id;
   if((intent=="decline"||intent=="shrug")&&reply.expressionTone is ("firm_decline" or "gentle_decline"))intent="shake";
   if(intent=="decline"&&preferred==null&&reply.expressionTone=="playful_decline")intent="shrug";
   string cue=RoleVocabulary.Known(reply.performanceCue)?reply.performanceCue:CueOf(Lookup(plan.expressions,reply.expression));
   if(preferred?.requested!=true&&reply.participation=="act"&&EmptyCue(reply.bodyRequest)&&EmptyCue(reply.bodyScope)){
    cue??=IntentCue(intent);
    var selected=PickMove(plan,cue,preferred?.id,reply.expression,intent);
    if(selected!=null)return selected.id;
   }
   if(intent==null)return preferred?.id;
   return ResolveCatalogMotion(plan,intent,preferred?.id,broad:true)?.id;
  }

  static bool RotateDialogueFace(string tone)=>tone is "shared_joke" or "playful_decline" or "contained_laughter" or "embarrassment";

  string RequestedMotionFace(GesturePlan plan,ConversationReply reply,string intent){
   if(reply.textOnly)return null;
   // Acknowledging a cooperative request must not inherit a refusal from an unrelated tone.
   if(intent is "nod" or "bow" or "wave" && reply.expressionTone is "playful_decline" or "firm_decline" or "gentle_decline")
    return plan.expressions.Find(h=>h.requested&&h.id==reply.expression)?.id;
   return SelectDialogueExpression(plan,reply);
  }

  string SelectDialogueExpression(GesturePlan plan,ConversationReply reply) {
   if(reply==null||plan==null||plan.avatarRevision!=gestureAvatarRevision)return null;
   if(plan.faceInhibited)return null;
   if(plan.coreFace!=null)return ReadyCoreFace(plan);
   var preferred=Lookup(plan.expressions,reply.expression);
   if(currentResponse?.presentationReason=="catalog_pair"&&preferred!=null)return preferred.id;
   if(reply.expressionTone=="none")return preferred!=null&&(preferred.requested||reply.participation=="face")?preferred.id:null;

   string tone=reply.expressionTone;
   if(GestureMemory.ExpressionsForTone(tone)==null&&reply.actionIntent=="decline")
    tone=reply.expressionStyle=="playful"?"playful_decline":"firm_decline";
   if(preferred?.requested==true)return preferred.id;
   if(!plan.still&&!Calm(plan)&&tone is not ("firm_decline" or "gentle_decline" or "comfort")){
    string cue=ValidVoiceFace(plan,reply.expression,reply.faceCue)?reply.faceCue:
     RoleVocabulary.Known(reply.performanceCue)?reply.performanceCue:
     CueOf(Lookup(plan.actions,reply.actionId))??ToneCue(tone)??CueOf(preferred);
    if(cue!=null){
     var choice=PickFace(plan,cue,tone,preferred?.id);
     if(choice!=null)return choice;
    }
   }
   var palette=GestureMemory.ExpressionsForTone(tone);
   if(palette==null)return pet.Expressions.ReviewedFish?preferred?.id:reply.expression;
   if(preferred?.requested==true)return preferred.id;

   bool rotate=RotateDialogueFace(tone);
   float LastUsed(string id)=>LastExpression(id);
   var candidates=palette.Concat(plan.expressions.Where(item=>item.tones?.Contains(tone)==true).Select(item=>item.id)).Distinct()
    .Where(id=>{
     var face=pet.Expressions.Find(id);
     return (!NeedsFaceChoice(id)||id==preferred?.id)&&plan.expressions.Any(item=>item.id==id)&&face!=null&&ChatExpressionState(face,false,plan.cue)=="ready";
    }).ToArray();

   if(preferred!=null&&candidates.Contains(preferred.id)&&(!rotate||Time.time-LastUsed(preferred.id)>24))return preferred.id;
   if(rotate&&candidates.Length>1)return candidates.OrderBy(LastUsed).First();
   return candidates.FirstOrDefault()??(reply.participation=="face"?preferred?.id:null);
  }

  bool ApplyChatGesture(GesturePlan plan,string expression,string actionId,ResponseRecord owner=null) {
   if(plan==null||plan.avatarRevision!=gestureAvatarRevision)return false;
   bool result=false;
   var response=owner??currentResponse;
   if(response!=null){
    if(actionId!=null||response.plan?.actionId==null)response.action=actionId;
    response.expression=expression;
    if(actionId!=null||response.plan?.actionId==null)response.actionResult=string.IsNullOrEmpty(actionId)?"none":"skipped";
    response.expressionResult=string.IsNullOrEmpty(expression)?"none":"skipped";
   }
   var choice=plan.actions.Find(item=>item.id==actionId);
   bool blocked=AcceptedSchedule?.allowGesture==false&&(choice?.requested!=true||AcceptedSchedule.focus is "listen" or "contact" or "manual");
   if(blocked&&actionId!=null&&response!=null)response.bodyReason=AcceptedSchedule?.reason;
   if(!blocked&&choice?.variant!=null&&CatalogState(choice.variant,choice.requested,memory.Avatar(Settings.avatarId),choice.named)=="ready")
    result=StartCatalogMotion(choice,response);
   if(actionId!=null&&response?.actionResult=="skipped")SetGestureReceipt(response,"skipped");
   var facialChoice=plan.expressions.Find(item=>item.id==expression);
   var face=pet.Expressions.Find(facialChoice?.id);
   if(face!=null&&ChatExpressionState(face,facialChoice.requested,plan.cue)=="ready"){
    float strength=facialChoice.requested?1:Mathf.Min(QuietCompany||plan.style=="subdued"?.3f:plan.style=="playful"?1f:.8f,memory.CurrentPersona.expressionStrength);
    if(!facialChoice.requested)strength=Mathf.Min(memory.CurrentPersona.expressionStrength,FitExpression(face,strength));
    if(owner?.goal=="主动分享")
     expressionPlayback.Show(face.id,face.binary?1:strength,face.binary?1.65f:2.8f,false,.18f,.45f);
    else expressionPlayback.Show(face.id,face.binary?1:strength,GestureMemory.ExpressionDuration(face.id,facialChoice.requested),false);
    if(!facialChoice.requested)NoteExpression(face.id);
    if(response!=null)response.expressionResult="shown";
    result=true;
   }
   if(response!=null)RecordTurnEffect(response,"expression",expression,response.expressionResult,segmentId:response.plan?.actionSegmentId);
   return result;
  }

  void SetGestureReceipt(ResponseRecord response,string status,string reason=null) {
   if(response==null)return;
   if(response.actionResult is "interrupted" or "completed" or "failed")return;
   var contract=response.pendingBody??response.plan?.body;
   if(contract!=null&&contract.successCondition is ("perform_intent" or "play_asset" or "respond_freely")){
    response.commitment=contract.requestedTarget??response.action;
    response.commitmentState=status;
   }
   else if(response.action!=null){
    response.commitment=response.plan?.actionIntent??response.action;
    response.commitmentState=status;
   }
   if(reason!=null)response.bodyReason=reason;
   response.actionResult=status;
   RecordTurnEffect(response,"action",response.plan?.actionIntent??response.action,status,response.bodyReason,
    segmentId:response.plan?.actionSegmentId,variant:response.action);
   chatHistoryDirty=Settings.saveLocalConversation;
   chatRevision++;
  }

  void PresentOfflineChat(string prompt) {
   var plan=PlanGestures(prompt);
   if(prompt.Contains("你好")||prompt.Contains("在吗")||prompt.TrimEnd('。','！','!')=="再见") {
    PresentChat(prompt.Contains("再见")?"回头见，我在这儿。":OfflineChat(prompt),"本机",plan:plan,scene:"greeting");
   } else if(prompt.Contains("难过")||prompt.Contains("伤心")||prompt.Contains("累了")||prompt.Contains("压力好大")) {
    PresentChat("我在这儿陪你。我们可以慢一点。","本机",plan:plan,scene:"comfort");
   } else if(prompt.Contains("成功了")||prompt.Contains("太好了")||prompt.Contains("搞定了")||prompt.Contains("我做完了")) {
    PresentChat("太好了，给你庆祝一下！","本机",plan:plan,scene:"celebrate");
   } else {
    var action=plan.actions.Find(x=>x.requested);
    var face=plan.expressions.Find(x=>x.requested);
    bool acted=ApplyChatGesture(plan,face?.id,action?.id);
    string reply=acted?"好呀。":OfflineChat(prompt);
    PresentChat(reply,"本机");
   }
  }
 }
}
