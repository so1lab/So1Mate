using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace Mori {
 public sealed partial class So1MateApp {
  const string SeatedWaveGentle="gesture.seated-wave.gentle";
  const string SeatedShake="gesture.seated-shake";
  const string SeatedShrug="gesture.seated-shrug";
  const string SeatedThink="gesture.seated-think";

  static readonly Regex[] SpecificMotionNames={
   new("点头|Nod",RegexOptions.IgnoreCase),new("摇头|Shake.?Head",RegexOptions.IgnoreCase),
   new("挥手|挥别|Wave",RegexOptions.IgnoreCase),new("耸肩|摊手|Shrug",RegexOptions.IgnoreCase),
   new("拍手|鼓掌|Clap",RegexOptions.IgnoreCase),new("打寒颤|抱肩发抖|Shiver",RegexOptions.IgnoreCase),
   new("伸懒腰|打哈欠|Yawn",RegexOptions.IgnoreCase),new("鞠躬|欠身行礼|\\bBow\\b",RegexOptions.IgnoreCase)
  };
  static readonly string[] SpecificIntents={"nod","shake","wave","shrug","clap","cold","stretch","bow"};
  static string IntentRole(string intent)=>intent switch{
   "bow"=>"thanks","wave"=>"greet","nod"=>"social","shake" or "shrug"=>"decline","clap"=>"celebrate","cold" or "stretch"=>"mimic",
   _=>intent
  };
  static string MotionIntent(ActionProfile action){
   if(!string.IsNullOrEmpty(action.catalogIntent))return action.catalogIntent;
   string role=GestureMemory.CatalogRole(action);
   if(role==null)return null;
   string label=action.label??"";
   string first=(action.description??"").Split('。','\n')[0];
   for(int i=0;i<SpecificIntents.Length;i++){
    if(IntentRole(SpecificIntents[i])!=role)continue;
    if(SpecificMotionNames[i].IsMatch(label)||SpecificMotionNames[i].IsMatch(first))return SpecificIntents[i];
   }
   return role;
  }

  IEnumerable<MotionCapabilityView> CatalogEntries(string posture){
   var seated=posture=="ledge";
   if(seated||posture=="standing"){
    foreach(var e in DailyEntries(seated))yield return e;
    yield return new MotionCapabilityView{id=DialogueNod,label="轻轻点头",intent="nod",role="social",posture=posture,
     bodyParts="head",strength="gentle",adapter="nod",description="轻点一次，保留当前姿态。"};
   }
   if(seated){
    yield return new MotionCapabilityView{id=SeatedWave,label="窗沿挥手",intent="wave",role="greet",posture="ledge",
     bodyParts="left_arm",strength="normal",adapter="ledge_wave",description="坐稳后抬左手挥两下，腿和落点保持原样。"};
    yield return new MotionCapabilityView{id=SeatedWaveGentle,label="窗沿轻挥手",intent="wave",role="greet",posture="ledge",
     bodyParts="left_arm",strength="gentle",adapter="ledge_wave",description="坐稳后小幅挥一下左手，适合安静道别。"};
    yield return new MotionCapabilityView{id=SeatedShake,label="窗沿摇头",intent="shake",role="decline",posture="ledge",
     bodyParts="head",strength="gentle",adapter="ledge_shake",description="保持坐姿，小幅左右摇头。适合明确拒绝、纠正误解或表达不同意。"};
    yield return new MotionCapabilityView{id=SeatedShrug,label="窗沿摊手",intent="shrug",role="decline",posture="ledge",
     bodyParts="arms",strength="gentle",adapter="ledge_shrug",description="两只手从腿边轻抬、向外摊开再放回去。适合表示没辙、无奈或带玩笑的推辞。"};
    yield return new MotionCapabilityView{id=SeatedThink,label="窗沿歪头想一想",intent="hesitate",role="hesitate",posture="ledge",
     bodyParts="head",strength="gentle",adapter="ledge_think",description="歪头稍停再回正。适合自己在权衡、拿不定主意或需要想一下。"};
   }
   if(posture!="standing")yield break;
   yield return new MotionCapabilityView{id="gesture.bow",label="欠身鞠躬",intent="bow",role="thanks",posture="standing",
    bodyParts="upper_body",strength="gentle",adapter="bow",description="双脚站稳，上身前倾，稍停后抬头。适合正式致谢或行礼。"};
   foreach(var action in memory.Value.actions){
    string intent=MotionIntent(action);
    yield return new MotionCapabilityView{id=action.id,label=action.label,intent=intent,role=IntentRole(intent),
     posture="standing",bodyParts="full_body",strength="clip",adapter="vrma",description=action.description};
   }
  }

  string CatalogPosture=>perched?"ledge":DialoguePosture;

  static bool CatalogPreferred(AvatarProfile avatar,MotionCapabilityView entry)=>
   avatar?.motionPreferences?.Exists(p=>p.variantId==entry.id&&p.intent==entry.intent&&p.posture==entry.posture)==true;

  string CatalogFit(MotionCapabilityView entry,AvatarProfile avatar){
   if(entry.adapter!="vrma")return "built_in";
   return MotionApproved(avatar,entry.id)?"shared":"missing";
  }

  string CatalogState(MotionCapabilityView entry,bool requested,AvatarProfile avatar,bool named=false) {
   if(entry.posture!=CatalogPosture)return "posture_or_busy";
   if(entry.adapter=="daily")return DailyReady(entry)?"ready":"posture_or_busy";
   if(entry.adapter!="vrma"){
    if(!(entry.adapter is "nod" or "bow"?CanNod:CanUseSeatedGesture))return "posture_or_busy";
    return "ready";
   }
   var action=memory.Action(entry.id);
   return ChatMotionState(action,requested,avatar);
  }

  MotionCapabilityView ReadMotionEntry(string id,string posture)=>CatalogEntries(posture).FirstOrDefault(e=>e.id==id);

  MotionDirectoryView ReadMotionDirectory(ControlRequest request){
   var avatar=memory.Avatar(string.IsNullOrEmpty(request.id)?Settings.avatarId:request.id)??throw new ArgumentException("找不到角色。");
   var posture=request.extra is "standing" or "ledge"?request.extra:CatalogPosture=="ledge"?"ledge":"standing";
   var entries=CatalogEntries(posture).ToArray();
   foreach(var entry in entries){
    entry.fit=CatalogFit(entry,avatar);
    entry.preferred=CatalogPreferred(avatar,entry);
    var action=memory.Action(entry.id);
    entry.mode=action?.chatMode??GestureChatMode.Context;
    entry.state=entry.mode==GestureChatMode.Off?"manual_only":entry.fit=="missing"?"missing":
      entry.intent==null||entry.mode==GestureChatMode.Request?"by_request":"ready";
    if(avatar.id==Settings.avatarId&&entry.state=="ready"&&entry.posture==CatalogPosture)
     entry.state=CatalogState(entry,false,avatar);
   }
   return new MotionDirectoryView{ok=true,modelId=avatar.id,modelName=avatar.name,posture=posture,currentPosture=CatalogPosture,entries=entries};
  }

  void SaveMotionPreference(ControlRequest request){
   var avatar=memory.Avatar(request.id)??throw new ArgumentException("找不到角色。");
   if(request.extra is not ("standing" or "ledge"))throw new ArgumentException("请选择站姿或窗沿坐姿。");
   var entry=ReadMotionEntry(request.text,request.extra);
   if(entry?.intent==null)throw new ArgumentException("请先给动作指定意图。");
   if(request.flag&&(CatalogFit(entry,avatar) =="missing"||
      memory.Action(entry.id)?.chatMode is GestureChatMode.Off or GestureChatMode.Request))throw new InvalidOperationException("请确认动作文件可用，并允许在对话中使用。");
   var previous=avatar.motionPreferences;
   avatar.motionPreferences=previous==null?new List<MotionPreference>():new List<MotionPreference>(previous);
   avatar.motionPreferences.RemoveAll(item=>item.intent==entry.intent&&item.posture==entry.posture);
   if(request.flag)avatar.motionPreferences.Add(new MotionPreference{intent=entry.intent,posture=entry.posture,variantId=entry.id});
   try{memory.Save();}catch{avatar.motionPreferences=previous;throw;}
  }

  GestureHint ResolveCatalogMotion(GesturePlan plan,string intent,string preferredId=null,bool broad=false){
   if(plan==null||plan.still||plan.avatarRevision!=gestureAvatarRevision||string.IsNullOrEmpty(intent))return null;
   var avatar=memory.Avatar(Settings.avatarId);
   bool Fits(GestureHint h)=>h.variant!=null&&(h.variant.intent==intent||broad&&h.role==intent)&&CatalogState(h.variant,h.requested,avatar)=="ready";
   var ready=plan.actions.Where(Fits).ToArray();
   var preferred=ready.FirstOrDefault(h=>h.id==preferredId);
   return ready.FirstOrDefault(h=>CatalogPreferred(avatar,h.variant)&&(preferred==null||preferred.variant.intent==h.variant.intent))
    ??preferred??ready.FirstOrDefault();
  }

  bool StartCatalogMotion(GestureHint hint,ResponseRecord response){
   return hint.variant.adapter switch{
    "daily"=>StartDailyHint(hint,response),
    "bow"=>StartDialogueNod(response,true),
    "nod"=>StartDialogueNod(response),
    "ledge_wave"=>StartSeatedGesture(response,hint.id==SeatedWaveGentle?SeatedGesture.GentleWave:SeatedGesture.Wave),
    "ledge_shake"=>StartSeatedGesture(response,SeatedGesture.Shake),
    "ledge_shrug"=>StartSeatedGesture(response,SeatedGesture.Shrug),
    "ledge_think"=>StartSeatedGesture(response,SeatedGesture.Think),
    _=>StartCatalogClip(hint,response)
   };
  }

  ResponseRecord activeDialogueClip;
  bool StartCatalogClip(GestureHint hint,ResponseRecord response){
   SetGestureReceipt(response,"loading");
   activeDialogueClip=response; // Loading also owns the channel and can be interrupted.
   bool started=TryPlay(hint.id,"对话回应",ActionPlayback.Once,
    finished:status=>{if(activeDialogueClip==response)activeDialogueClip=null;SetGestureReceipt(response,status);},
    started:()=>{
     NoteDailyClip(hint.id);
     activeDialogueClip=response;SetGestureReceipt(response,"started");
     bool grouped=GestureMemory.IsActionRole(hint.role);
     lastChatMotion=hint.id;nextChatMotion=UnityEngine.Time.time+(grouped?2.4f:5);lastChatMotionUntil=UnityEngine.Time.time+15;
     if(grouped)recentRoleMotions[hint.id]=UnityEngine.Time.time+35;
    },dialogue:true);
   if(!started){if(activeDialogueClip==response)activeDialogueClip=null;SetGestureReceipt(response,"skipped");}
   return started;
  }
 }
}
