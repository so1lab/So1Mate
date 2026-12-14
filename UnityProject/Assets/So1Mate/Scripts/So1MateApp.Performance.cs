using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Mori {
 // Pure validation and exposure clock. A repaint is evidence of display, not proof of reading.
 internal sealed class BeatClock {
  internal enum Phase { Prepare, Reveal, Reading, Pause, Finish }
  internal Phase phase;
  internal int index;
  internal float elapsed;
  internal bool shown;
  readonly PerformanceDraft draft;
  internal TurnSegment Part=>draft.segments[index];
  internal PerformanceBeat At(string moment)=>Array.Find(draft.beats,b=>b.segment==Part.id&&b.when==moment);
  internal BeatClock(PerformanceDraft plan){draft=plan;phase=At("before_show")==null?Phase.Reveal:Phase.Prepare;}
  static bool Id(string value)=>!string.IsNullOrEmpty(value)&&value.Length<=24&&value.All(c=>char.IsLetterOrDigit(c)||c=='-'||c=='_');
  static bool Has(string list,string value)=>Array.IndexOf(list.Split('|'),value??"")>=0;
  // Align punctuation only when word boundaries stay unambiguous. Never touch numbers,
  // punctuation inside Latin tokens, or any non-separator character.
  static bool Align(TurnSegment[] parts,string text){
   string original=string.Concat(parts.Select(p=>p.text));
   if(original==text)return true;
   const string separators=" ，、,　—";
   string Plain(string s)=>new string(s.Where(ch=>!separators.Contains(ch)).ToArray());
   if(original.Any(char.IsDigit)||text.Any(char.IsDigit)||original.Any(ch=>ch<128&&char.IsLetter(ch))||
      text.Any(ch=>ch<128&&char.IsLetter(ch))||Plain(original)!=Plain(text))return false;
   var aligned=new string[parts.Length];
   int cursor=0;
   for(int i=0;i<parts.Length;i++){
    int start=cursor,needed=Plain(parts[i].text).Length;
    if(needed==0)return false;
    while(cursor<text.Length&&needed>0)if(!separators.Contains(text[cursor++]))needed--;
    while(cursor<text.Length&&separators.Contains(text[cursor]))cursor++;
    if(needed!=0||cursor-start>42)return false;
    aligned[i]=text.Substring(start,cursor-start);
   }
   if(cursor!=text.Length)return false;
   for(int i=0;i<parts.Length;i++)parts[i].text=aligned[i];
   return true;
  }
  // The displayed wording is authoritative. Only keep beats on intact clauses.
  // Missing or rewritten clauses may not move a beat to a different line.
  internal static bool Reconcile(PerformanceDraft d,string text){
   if(d?.version!=2||d.segments==null||d.segments.Length is <1 or >12||
      d.beats==null||d.beats.Length is <1 or >4||string.IsNullOrWhiteSpace(text)||text.Length>84||text.Any(char.IsControl))return false;
   var ids=new HashSet<string>();
   foreach(var p in d.segments)
    if(p==null||!Id(p.id)||!ids.Add(p.id)||string.IsNullOrWhiteSpace(p.text)||p.text.Length>42||p.text.Any(char.IsControl))return false;
   if(d.intent=="celebrate")d.intent="share";
   if(!Align(d.segments,text)){
    // Keep a matching prefix only up to a complete sentence boundary. A changed
    // number, question or negation in the same sentence invalidates its beats.
    var keep=new List<TurnSegment>();int offset=0,end=0,count=0;
    foreach(var p in d.segments){
     if(!text.Substring(offset).StartsWith(p.text,StringComparison.Ordinal))break;
     keep.Add(p);offset+=p.text.Length;
     if("。！？!?".Contains(p.text.Last())){end=offset;count=keep.Count;}
    }
    if(count==0||text.Length-end>42)return false;
    keep=keep.Take(count).ToList();
    var live=new HashSet<string>(keep.Select(p=>p.id));
    d.beats=d.beats.Where(b=>b!=null&&live.Contains(b.segment)).ToArray();
    if(end<text.Length){
     string id="tail";while(ids.Contains(id))id+="x";
     keep.Add(new TurnSegment{id=id,text=text.Substring(end)});
    }
    d.segments=keep.ToArray();
   }
   var kept=new List<PerformanceBeat>();var slots=new HashSet<string>();var unique=new HashSet<string>();
   foreach(var b in d.beats){
    if(b==null||!Id(b.id)||!ids.Contains(b.segment)||!Has("before_show|on_show|after_read",b.when)||
       b.when=="before_show"&&b.segment!=d.segments[0].id)continue;
    if(!RoleVocabulary.Known(b.cue))b.cue=null;
    if(b.expression=="none")b.expression=null;
    if(!Has("|tilt|nod|shrug|lean_forward|small_laugh|shake|blink|clip",b.gesture)){
     if(RoleVocabulary.Known(b.gesture)){b.cue??=b.gesture;b.gesture="clip";}
     else b.gesture=null;
    }
    if(!Has("|neutral|mischievous|happy|shy|thinking|surprised|gentle|pout|relieved",b.tone))b.tone=null;
    if(!Has("|user|aside|up",b.gaze))b.gaze=null;
    if(b.pause!="half"||b.when!="after_read")b.pause=null;
    if(!string.IsNullOrEmpty(b.actionId)&&b.actionId!="none"&&b.actionId.Length<=120)b.gesture="clip";
    if(b.gesture=="clip"&&b.when=="before_show")b.gesture=null;
    if(string.IsNullOrEmpty(b.tone)&&(!string.IsNullOrEmpty(b.expression)||b.cue!=null))b.tone="catalog";
    if(string.IsNullOrEmpty(b.gesture+b.gaze+b.tone)||!unique.Add(b.id)||!slots.Add(b.segment+"/"+b.when))continue;
    kept.Add(b);
   }
   d.beats=kept.ToArray();
   return Valid(d,text);
  }
  internal static bool Valid(PerformanceDraft d,string text){
   if(d?.version!=2||d.segments==null||d.segments.Length is <1 or >12||d.beats==null||d.beats.Length is <1 or >4||
      !Has("tease|comfort|agree|curious|decline|surprise|share",d.intent)||string.IsNullOrEmpty(text)||text.Length>84)return false;
   var ids=new HashSet<string>();
   foreach(var p in d.segments)
    if(p==null||!Id(p.id)||!ids.Add(p.id)||string.IsNullOrWhiteSpace(p.text)||p.text.Length>42||p.text.Any(char.IsControl))return false;
   if(text.Any(char.IsControl)||!Align(d.segments,text))return false;
   var beats=new HashSet<string>();var slots=new HashSet<string>();
   foreach(var b in d.beats){
    if(b==null||!Id(b.id)||!beats.Add(b.id)||!ids.Contains(b.segment)||!slots.Add(b.segment+"/"+b.when)||
       !Has("before_show|on_show|after_read",b.when)||b.when=="before_show"&&b.segment!=d.segments[0].id||
       !Has("|half",b.pause)||b.pause=="half"&&b.when!="after_read"||
       !Has("|tilt|nod|shrug|lean_forward|small_laugh|shake|blink|clip",b.gesture)||
       !Has("|neutral|mischievous|happy|shy|thinking|surprised|gentle|pout|relieved|catalog",b.tone)||
       !Has("|user|aside|up",b.gaze)||string.IsNullOrEmpty(b.gesture+b.tone+b.gaze))return false;
   }
   return true;
  }
  // Repeated exposure and old-page callbacks cannot rewind a beat.
  internal void Advance(float seconds,bool visible,bool lastPage,Action<string> fire,Action reveal){
   float dt=Math.Max(0,seconds);
   switch(phase){
    case Phase.Prepare:
     if((elapsed+=dt)<.22f)return;
     phase=Phase.Reveal;elapsed=0;reveal();return;
    case Phase.Reveal:
     if(!visible)return;
     shown=true;phase=Phase.Reading;fire("on_show");return;
    case Phase.Reading:
     if(!visible||!lastPage||(elapsed+=dt)<Mathf.Clamp(.66f+Part.text.Length*.091f,1.08f,3.15f))return;
     elapsed=0;phase=Phase.Pause;return;
    case Phase.Pause:
     if(!visible||!lastPage)return;
     var after=At("after_read");
     if(after!=null){
      if((elapsed+=dt)<(after.pause=="half"?.38f:.04f))return;
      phase=Phase.Finish;elapsed=0;fire("after_read");return;
     }
     phase=Phase.Finish;elapsed=1.25f;return;
    case Phase.Finish:
     if(visible)elapsed+=dt;
     return;
   }
  }
  internal bool Done=>phase==Phase.Finish&&elapsed>=1.2f;
  internal bool Next(){
   if(!Done||index+1>=draft.segments.Length)return false;
   index++;phase=Phase.Reveal;elapsed=0;shown=false;return true;
  }
 }

 public sealed partial class So1MateApp {
  sealed class Stage {
   internal ResponseRecord owner;
   internal BeatClock clock;
   internal GesturePlan catalog;
   internal string posture,source;
   internal ChatLine line;
   internal int frame=-10;
   internal float hidden,age,duration;
   internal bool lastPage,usedClip;
   internal TurnEffect clip;
   internal string faceId,stopReason;
   internal PerformanceBeat playing;
   internal readonly List<TurnEffect> channels=new();
  }
  Stage stage;
  static readonly string stageMode=Environment.GetEnvironmentVariable("SO1MATE_PERFORMANCE")??"run";
  bool StageFree=>(stage?.clip!=null?CanPerform&&CanStyleFace&&!holdDialoguePose&&!placedHigh&&!motions.Walking:CanNod)&&!Settings.focus&&!QuietCompany&&DesktopChatVisible&&!desktopExpanded&&Settings.connection.desktopBubble&&
    (!motions.Busy||stage?.clip!=null)&&!carrying&&!desktopInventoryGaze&&!ComplaintPoseActive&&!MaidPerformanceActive&&
    encore==null&&nearScene==null&&pendingQuestion==null&&!WatchReportOffered&&dialogueWalk==null&&
    pendingTurnCue==null&&seatedGestureOwner==null&&dialogueNodOwner==null;
  static bool EmptyCue(string value)=>string.IsNullOrWhiteSpace(value)||value=="none";
  // Only receipts that reached the body can bias a new turn. No global random rerolls.
  IEnumerable<ResponseRecord> RecentShows()=>conversation.AsEnumerable().Reverse()
   .Where(l=>l.role=="assistant"&&l.response!=null&&l.response!=currentResponse&&l.personaId==memory.CurrentPersonaId)
   .Select(l=>l.response).GroupBy(r=>r.id).Take(3).Select(g=>g.First());
  static string[] PlayedChannels(ResponseRecord owner)=>owner.effects?
   .Where(e=>(e.channel is "action" or "expression" or "gaze") && (e.state is "completed" or "shown" or "started"))
   .Select(e=>e.channel+"="+((e.channel=="expression"||e.channel=="action"&&
     (Guid.TryParseExact(e.variantId,"N",out _)||DesktopMotions.BuiltInIndex(e.variantId??"")>=0))&&!string.IsNullOrEmpty(e.variantId)?e.variantId:e.target)).ToArray()??Array.Empty<string>();
  void VaryDelivery(PerformanceDraft d){
   if(d.intent is not ("tease" or "curious" or "share" or "surprise"))return;
   var used=RecentShows().SelectMany(PlayedChannels).ToArray();
   foreach(var b in d.beats){
    if(b.when!="on_show"||b.gesture is not ("tilt" or "lean_forward" or "small_laugh")||!used.Contains("action="+b.gesture))continue;
    var alternatives=d.intent=="tease"?new[]{"shrug","lean_forward","tilt"}:new[]{"lean_forward","tilt"};
    var alt=alternatives.FirstOrDefault(g=>!used.Contains("action="+g)&&!d.beats.Any(x=>x.gesture==g));
    if(alt!=null){b.gesture=alt;break;}
   }
  }
  bool TryStage(ConversationReply reply,GesturePlan catalog,string text,string source){
   var draft=reply.performance;
   if(stageMode=="off"||currentResponse==null||stage!=null||catalog==null||catalog.still||catalog.epoch!=bodyEpoch||
      catalog.avatarRevision!=gestureAvatarRevision||currentResponse.delivery=="quiet"||!StageFree||
      reply.delivery=="quiet"||reply.company=="quiet"||reply.participation!="act"||reply.actionIntent=="none"||
      !EmptyCue(reply.moveId)||!EmptyCue(reply.bodyRequest)||!EmptyCue(reply.intent)||reply.describeAction||
      !BeatClock.Valid(draft,text))return false;
   if((catalog.style=="subdued"||draft.intent=="comfort")&&draft.beats.Any(b=>
      b.gesture is "small_laugh" or "shrug"||b.tone is "mischievous" or "happy"))return false;
   if(stageMode=="observe"){Debug.Log("Performance v2 observed: "+draft.intent+" beats="+draft.beats.Length);return false;}
   if(catalog.style!="subdued"&&reply.feelingEvent is not ("compare" or "repair"))VaryDelivery(draft);
   currentResponse.presentationReason="stage";
   StopContact();peerLookUntil=0;expressionPlayback.Clear();
   var plan=new TurnPlan{version=2,performanceIntent=draft.intent,segments=Array.Empty<TurnSegment>(),beats=draft.beats};
   currentResponse.requestPosture=DialoguePosture;
   AttachTurnPlan(currentResponse,plan);
   var run=stage=new Stage{owner=currentResponse,clock=new BeatClock(draft),catalog=catalog,posture=DialoguePosture,source=source};
   run.owner.effects??=new List<TurnEffect>();
   foreach(var beat in draft.beats){
    void Add(string channel,string target){
     if(!string.IsNullOrEmpty(target))run.owner.effects.Add(new TurnEffect{id=run.owner.id+"/"+beat.id+"/"+channel,
       channel=channel,target=target,state="scheduled",segmentId=beat.segment});
    }
    Add("action",beat.gesture);Add("expression",beat.tone);Add("gaze",beat.gaze);
   }
   // The backend returned the whole turn. Only the revealed prefix belongs in history.
   session.UseDisplayedReply("");
   if(run.clock.phase==BeatClock.Phase.Prepare)StartBeat("before_show");
   else RevealPart();
   return true;
  }
  void RevealPart(){
   var run=stage;var part=run.clock.Part;
   run.frame=-10;run.hidden=0;
   var plan=run.owner.plan;
   plan.segments=plan.segments.Append(part).ToArray();
   if(run.line==null){
    AddChat("assistant",part.text,run.source,run.owner);
    run.line=conversation.Last();
   }else{
    run.line.text+=part.text;chatReply=Limit(run.line.text,150);
    SetDesktopReply(part.text,memory.CurrentPersona.name,8);
   }
   speechUntil=0;session.UseDisplayedReply(run.line.text);StageChanged();
  }
  void StageChanged(){chatRevision++;chatHistoryDirty=Settings.saveLocalConversation;}
  void StagePainted(){
   if(stage==null||stage.line==null||!pagedDesktopReply||pagedReply!=stage.clock.Part.text||Event.current.type!=EventType.Repaint)return;
   stage.frame=Time.frameCount;stage.lastPage=replyPageIndex+1==replyPages.Count;
  }
  void TickStage(){
   var run=stage;if(run==null)return;
   if(run.owner!=currentResponse||run.owner.personaId!=memory.CurrentPersonaId||run.catalog.avatarRevision!=gestureAvatarRevision||
      run.catalog.epoch!=bodyEpoch||!StageFree||expressionPlayback.ActiveId!=null&&expressionPlayback.ActiveId!=run.faceId||run.posture!=DialoguePosture||run.line!=null&&desktopReply!=run.clock.Part.text){
    CancelStage("context_changed");return;
   }
   float dt=Mathf.Min(Time.unscaledDeltaTime,.1f);
   bool visible=Time.frameCount-run.frame<=1;
   if(visible)run.hidden=0;
   else if(run.line!=null&&(run.hidden+=Time.unscaledDeltaTime)>1.5f){CancelStage("bubble_hidden");return;}
   if(run.playing!=null)run.age+=dt;
   if(run.clip!=null){
    if(run.age>12){CancelStage("clip_timeout");return;}
    if(run.clock.phase==BeatClock.Phase.Reading&&run.clock.elapsed<1f)
     run.clock.Advance(dt,visible,run.lastPage,StartBeat,RevealPart);
    return;
   }
   if(run.playing!=null&&run.age>=run.duration)EndBeat(null);
   run.clock.Advance(dt,visible,run.lastPage,StartBeat,RevealPart);
   if(run.clock.Done&&run.playing==null){
    if(run.clock.Next())RevealPart();
    else {run.owner.completionPosture=DialoguePosture;stage=null;StageChanged();}
   }
  }
  void CancelStage(string reason){
   var run=stage;if(run==null)return;
   if(run.clip!=null){run.stopReason=reason;motions.Stop(reason);}
   EndBeat(reason);
   if(run.line==null)session.DiscardUnshownReply();
   foreach(var e in run.owner.effects.Where(e=>e.state=="scheduled"))FinishEffect(e,"skipped",reason);
   stage=null;StageChanged();
  }
  static void FinishEffect(TurnEffect e,string status,string reason){
   e.state=status;e.detail=reason;e.endedUtc=DateTime.UtcNow.ToString("o");
  }

  static string StageCue(string tone)=>tone switch{
   "mischievous"=>"tease","pout"=>"sour","relieved"=>"relief","happy"=>"celebrate","thinking"=>"hesitate",
   "shy"=>"shy","gentle"=>"comfort","surprised"=>"startle",_=>null
  };
  string StageFace(string tone){
   var cue=StageCue(tone);
   return PickFace(stage.catalog,cue,RoleVocabulary.Tone(cue));
  }
  void StartBeat(string moment){
   var run=stage;var b=run.clock.At(moment);if(b==null)return;
   EndBeat("next_beat");run.playing=b;run.age=0;
   run.duration=moment=="before_show"?.22f:moment=="after_read"?1.16f:1.02f;
   var lookup=Lookup(run.catalog.expressions,b.expression);
   var cue=b.cue??CueOf(lookup)??CueOf(Lookup(run.catalog.actions,b.actionId))??StageCue(b.tone);
   string face=b.tone=="neutral"?"neutral":string.IsNullOrEmpty(b.tone)?null:
    b.cue==null&&lookup==null&&EmptyCue(b.actionId)?StageFace(b.tone):PickFace(run.catalog,cue,RoleVocabulary.Tone(cue),b.expression);
   bool wantsClip=b.gesture=="clip";
   var clip=wantsClip&&!run.usedClip&&run.posture=="standing"&&!run.catalog.still&&!Calm(run.catalog)?
    PickMove(run.catalog,cue,b.actionId,face,clipsOnly:true):null;
   TurnEffect clipEffect=null;
   foreach(var e in run.owner.effects.Where(e=>e.state=="scheduled"&&e.id.StartsWith(run.owner.id+"/"+b.id+"/",StringComparison.Ordinal))){
    if(e.channel=="action"&&wantsClip){
     if(clip==null){
      // Only use small postural moves that make sense while seated.
      var micro=cue switch{"listen" or "hesitate" or "compare" or "blank"=>"tilt","decline"=>"shake",
       "laugh" or "tease"=>"small_laugh","sour" or "deadpan"=>"shrug","grateful" or "promise"=>"nod",_=>null};
      if(micro==null||Calm(run.catalog)){FinishEffect(e,"skipped","no_matching_clip");continue;}
      e.target=micro;
     }else{clipEffect=e;continue;}
    }
    e.variantId=e.channel=="expression"?face:run.posture+"."+e.target;
    if(e.variantId==null){FinishEffect(e,"skipped","face_unavailable");continue;}
    if(clip!=null&&e.channel=="gaze"){FinishEffect(e,"skipped","clip_owns_head");continue;}
    run.channels.Add(e);
   }
   if(clipEffect!=null)StartStageClip(run,clip,clipEffect);
   StageChanged();
  }
  void StartStageClip(Stage run,GestureHint clip,TurnEffect effect){
   var owner=run.owner;
   run.usedClip=true;run.clip=effect;
   effect.target=clip.variant.intent;effect.variantId=clip.id;
   owner.action=clip.id;owner.actionResult="loading";
   void Finish(string status){
    if(run.clip!=effect)return;
    run.clip=null;
    if(run.faceId!=null&&expressionPlayback.ActiveId==run.faceId&&!expressionPlayback.Manual)expressionPlayback.Clear();
    run.faceId=null;
    FinishEffect(effect,status,run.stopReason);owner.actionResult=status;owner.bodyReason=run.stopReason;
    StageChanged();
   }
   void Started(){
    if(stage!=run||run.clip!=effect)return;
    effect.state=owner.actionResult="started";effect.startedUtc=DateTime.UtcNow.ToString("o");
    NoteDailyClip(clip.id);
    lastChatMotion=clip.id;nextChatMotion=Time.time+2.4f;lastChatMotionUntil=Time.time+15;
    recentRoleMotions[clip.id]=Time.time+35;
    var face=run.channels.Find(e=>e.channel=="expression");
    if(face!=null&&face.variantId!="neutral"){
     var f=pet.Expressions.Find(face.variantId);
     if(f!=null&&CanStyleFace){
      float length=motions.Playback.length/Mathf.Max(.1f,motions.Playback.speed);
      expressionPlayback.Show(f.id,f.binary?1:memory.CurrentPersona.expressionStrength,Mathf.Clamp(length,1f,3.6f),false,.12f,.25f);
      run.faceId=owner.expression=f.id;owner.expressionResult="shown";face.state="started";
      face.startedUtc=effect.startedUtc;recentDialogueFaces[f.id]=Time.time;
     }
    }
    StageChanged();
   }
   if(!TryPlay(clip.id,"对话演出",ActionPlayback.Once,Finish,Started))Finish("skipped");
  }
  void EndBeat(string reason){
   var run=stage;
   foreach(var e in run.channels){
    bool applied=e.state=="started";
    FinishEffect(e,!applied?"skipped":reason==null?"completed":"interrupted",applied?reason:"not_rendered");
    if(applied&&e.channel=="action"){run.owner.actionResult=e.state;run.owner.bodyReason=reason;}
   }
   run.channels.Clear();run.playing=null;StageChanged();
  }
  void ComposeStage(ref Vector2 gaze,ref float nod,ref ContactPose pose,ref (SeatedGesture kind,float progress) arms,ref PetBody.ScreenPose screen){
   var run=stage;if(run?.playing==null)return;
   float t=Mathf.Clamp01(run.age/run.duration);
   float w=CloseEase(0,.24f,t)*(1-CloseEase(.62f,1,t));
   float body=perched?.78f:1;
   foreach(var e in run.channels){
    if(e.channel=="expression"){
     pose.face=e.target=="neutral"?null:e.variantId;
     pose.weight=w*(e.target=="gentle"?.44f:.91f);
     pose.smile*=1-w;
    }else if(e.channel=="gaze"){
     var aim=e.target=="aside"?new Vector2(-.92f,.08f):e.target=="up"?new Vector2(.22f,.82f):Vector2.zero;
     gaze=Vector2.Lerp(gaze,aim,w);
    }else switch(e.target){
     case "nod": nod+=body*(10*ClosePulse(t,0,.32f,.7f)-2*ClosePulse(t,.55f,.76f,1));break;
     case "tilt": pose.lean+=w*10*body;break;
     case "lean_forward":screen.bend+=w*9*body;nod-=3*w;break;
     case "small_laugh":
      float pulse=ClosePulse(t,0,.23f,.49f)+.66f*ClosePulse(t,.36f,.57f,.91f);
      screen.bend+=body*(3*w+3*pulse);nod+=4*pulse;pose.lean-=w*5;break;
     case "blink":pose.blink=Mathf.Max(pose.blink,ClosePulse(t,.05f,.16f,.32f));break;
     case "shrug":arms=(SeatedGesture.Shrug,t);pose.lean-=w*5;break;
     case "shake":arms=(SeatedGesture.Shake,t);break;
    }
    if(e.state!="scheduled"||w<=.02f||e.target=="blink"&&pose.blink<=.02f)continue;
    e.state="started";e.startedUtc=DateTime.UtcNow.ToString("o");
    if(e.channel=="action"){run.owner.action=e.target=="nod"?DialogueNod:"gesture."+e.target;run.owner.actionResult="started";}
    if(e.channel=="expression"){
     run.owner.expression=e.variantId;run.owner.expressionResult="shown";
     if(e.variantId!="neutral")recentDialogueFaces[e.variantId]=Time.time;
    }
    StageChanged();
   }
  }
 }
}
