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
  readonly SpeechBeat[] speech;
  internal SpeechBeat Speech=>speech?[index];
  internal SpeechBeat NextSpeech=>speech!=null&&index+1<speech.Length?speech[index+1]:null;
  internal string Pace=>Speech?.pace is "quick" or "steady" or "gentle"?Speech.pace:draft.pace;
  internal float Tempo=>Pace=="quick"?.80f:Pace=="gentle"?1.22f:1f;
  internal float Hold=>Mathf.Clamp(.66f+Part.text.Length*.091f,1.08f,3.15f)*Tempo;
  readonly PerformanceDraft draft;
  internal TurnSegment Part=>draft.segments[index];
  internal PerformanceBeat At(string moment)=>Array.Find(draft.beats,b=>b.segment==Part.id&&b.when==moment);
  internal BeatClock(PerformanceDraft plan,SpeechBeat[] speech=null){
   draft=plan;this.speech=speech;
   phase=At("before_show")==null?Phase.Reveal:Phase.Prepare;
  }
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
      d.beats==null||d.beats.Length is <1 or >4||string.IsNullOrWhiteSpace(text)||text.Length>112||text.Any(char.IsControl))return false;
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
    if(!Has("|user|aside|up|left|right|down|self",b.gaze))b.gaze=null;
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
  internal static bool Valid(PerformanceDraft d,string text,SpeechBeat[] speech=null){
   if(d?.version!=2||d.segments==null||d.segments.Length is <1 or >12||d.beats==null||d.beats.Length>4||
      (speech==null?d.beats.Length==0:speech.Length!=d.segments.Length)||
      !Has("tease|comfort|agree|curious|decline|surprise|share",d.intent)||string.IsNullOrEmpty(text)||text.Length>112)return false;
   var ids=new HashSet<string>();
   foreach(var p in d.segments)
    if(p==null||!Id(p.id)||!ids.Add(p.id)||string.IsNullOrWhiteSpace(p.text)||
       (speech==null?p.text:p.text.TrimEnd()).Length>42||p.text.Any(char.IsControl))return false;
   if(text.Any(char.IsControl)||(speech==null?!Align(d.segments,text):string.Concat(d.segments.Select(p=>p.text))!=text))return false;
   var beats=new HashSet<string>();var slots=new HashSet<string>();
   foreach(var b in d.beats){
    if(b==null||!Id(b.id)||!beats.Add(b.id)||!ids.Contains(b.segment)||!slots.Add(b.segment+"/"+b.when)||
       !Has("before_show|on_show|after_read",b.when)||b.when=="before_show"&&b.segment!=d.segments[0].id||
       !Has("|half",b.pause)||b.pause=="half"&&b.when!="after_read"||
       !Has("|tilt|nod|shrug|lean_forward|small_laugh|shake|blink|clip",b.gesture)||
       !Has("|neutral|mischievous|happy|shy|thinking|surprised|gentle|pout|relieved|catalog",b.tone)||
       !Has("|user|aside|up|left|right|down|self",b.gaze)||string.IsNullOrEmpty(b.gesture+b.tone+b.gaze))return false;
   }
   return true;
  }
  // Repeated exposure and old-page callbacks cannot rewind a beat.
  internal void Advance(float seconds,bool visible,bool lastPage,Action<string> fire,Action reveal,bool speaking=false,bool played=false){
   float dt=Math.Max(0,seconds);
   switch(phase){
    case Phase.Prepare:
     if((elapsed+=dt)<.22f)return;
     phase=Phase.Reveal;elapsed=0;reveal();return;
    case Phase.Reveal:
     if(!visible)return;
     shown=true;phase=Phase.Reading;fire("on_show");return;
    case Phase.Reading:
     if(!visible||!lastPage)return;
     elapsed+=dt;
     if(speaking||elapsed<Hold&&!(Speech!=null&&played))return;
     elapsed=0;phase=Phase.Pause;return;
    case Phase.Pause:
     if(!visible||!lastPage)return;
     // The inter-segment pause starts at audio end and overlaps the gesture release.
     if(Speech!=null&&index+1<speech.Length&&(elapsed+=dt)<Speech.pauseMs*.001f)return;
     var after=At("after_read");
     if(after!=null){
      if((elapsed+=dt)<(after.pause=="half"?.38f*Tempo:.04f))return;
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
   internal int fullLength;
   internal ResponseRecord owner;
   internal BeatClock clock;
   internal GesturePlan catalog;
   internal string posture,source;
   internal ChatLine line;
   internal int frame=-10;
   internal float hidden,age,duration;
   internal bool lastPage,usedClip,muteRemaining,preparedNext;
   internal float heard,lookDelay,gestureDelay,focusDeadline;
   internal bool seekFocus,aligned;
   internal int interveningUnits;
   internal bool shortLead;
   internal TurnEffect clip,pendingEffect;
   internal TurnEffect[] speechEffects;
   internal TurnEffect CurrentSpeech=>speechEffects?[clock.index];
   internal GestureHint pendingClip;
   internal float clipStart;
   internal string faceId,stopReason;
   internal PerformanceBeat playing;
   internal readonly List<TurnEffect> channels=new();
  }
  Stage stage;
  static readonly string stageMode=Environment.GetEnvironmentVariable("SO1MATE_PERFORMANCE")??"run";
  bool StageFree=>!ListeningNow&&(stage?.clip!=null&&dailyDone==null?CanPerform&&CanStyleFace&&!holdDialoguePose&&!placedHigh&&!motions.Walking:CanNod)&&!Settings.focus&&!QuietCompany&&DesktopChatVisible&&!desktopExpanded&&Settings.connection.desktopBubble&&
    (!motions.Busy||stage?.clip!=null)&&!carrying&&!ComplaintPoseActive&&!MaidPerformanceActive&&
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
  bool TryStage(ConversationReply reply,GesturePlan catalog,string text,string source,bool pinned=false,SpeechBeat[] speech=null){
   var draft=reply.performance;
   if(stageMode=="off"||currentResponse==null||stage!=null||catalog==null||catalog.still||catalog.epoch!=bodyEpoch||
      catalog.avatarRevision!=gestureAvatarRevision||currentResponse.delivery=="quiet"||!StageFree||
      reply.delivery=="quiet"||reply.company=="quiet"||reply.participation!="act"||reply.actionIntent=="none"||
      !EmptyCue(reply.moveId)||!EmptyCue(reply.bodyRequest)||!EmptyCue(reply.intent)||reply.describeAction||
      !BeatClock.Valid(draft,text,speech))return false;
   if((catalog.style=="subdued"||draft.intent=="comfort")&&draft.beats.Any(b=>
      b.gesture is "small_laugh" or "shrug"||b.tone is "mischievous" or "happy"))return false;
   if(stageMode=="observe"){Debug.Log("Performance v2 observed: "+draft.intent+" beats="+draft.beats.Length);return false;}
   if(!pinned&&catalog.style!="subdued"&&reply.feelingEvent is not ("compare" or "repair"))VaryDelivery(draft);
   currentResponse.presentationReason="stage";
   StopContact();peerLookUntil=0;expressionPlayback.Clear();
   var plan=new TurnPlan{version=2,pace=draft.pace,performanceIntent=draft.intent,segments=Array.Empty<TurnSegment>(),
    beats=speech==null?draft.beats:Array.Empty<PerformanceBeat>()};
   currentResponse.requestPosture=DialoguePosture;
   AttachTurnPlan(currentResponse,plan);
   var run=stage=new Stage{owner=currentResponse,clock=new BeatClock(draft,speech),catalog=catalog,posture=DialoguePosture,source=source};
   PrepareStageEffects(run,draft,speech);
   // The backend returned the whole turn. Only the revealed prefix belongs in history.
   run.fullLength=draft.segments.Length;
   session.UseDisplayedReply("");
   if(run.clock.phase==BeatClock.Phase.Prepare)StartBeat("before_show");
   else RevealPart();
   return true;
  }
  static void PrepareStageEffects(Stage run,PerformanceDraft draft,SpeechBeat[] speech){
   var owner=run.owner;
   owner.effects??=new List<TurnEffect>();
   if(speech!=null){
    run.speechEffects=draft.segments.Select((part,i)=>new TurnEffect{
     traceId=owner.traceId??owner.id,parentId=owner.id,id=owner.id+"/speech/"+part.id,segmentId=part.id,
     channel="speech",target="reply",variantId=speech[i].style,state="scheduled",preparedUtc=DateTime.UtcNow.ToString("o")
    }).ToArray();
    owner.effects.AddRange(run.speechEffects);
   }
   foreach(var beat in draft.beats){
    void Add(string channel,string target){
     if(!string.IsNullOrEmpty(target))run.owner.effects.Add(new TurnEffect{traceId=run.owner.traceId??run.owner.id,parentId=run.owner.id,id=run.owner.id+"/"+beat.id+"/"+channel,
       channel=channel,target=target,state="scheduled",preparedUtc=DateTime.UtcNow.ToString("o"),segmentId=beat.segment});
    }
    Add("action",beat.gesture);Add("expression",speech==null?beat.tone:beat.cue);Add("gaze",beat.gaze);
   }
  }
  static void FinishStageSpeech(TurnEffect e,string state,int played,int total,string reason){
   if(e==null||e.state is not ("scheduled" or "started"))return;
   if(played>0)e.startedUtc??=DateTime.UtcNow.ToString("o");
   if(state=="completed"&&(total<=0||played<total))state="failed";
   FinishEffect(e,state,state=="completed"?null:reason??(state=="interrupted"?"replaced":"engine"));
  }
  void SetStageSpeechResult(ResponseRecord owner,string state,int played,int total,string reason){
   if(stage!=null&&stage.owner==owner)FinishStageSpeech(stage.CurrentSpeech,state,played,total,reason);
  }
  void CancelNextSpeech(Stage run){
   if(!run.preparedNext)return;
   run.preparedNext=false;speechPlayer?.CancelPreparation();
  }
  void PrepareNextSpeech(Stage run,bool visible){
   var next=run.clock.NextSpeech;
   if(next==null||run.muteRemaining||speechPreview||!MaySpeak||run.owner.delivery=="quiet"||
      speechPlayer?.Ready!=true||!speechPlayer.options.speechEnabled||
      speechPlayer.options.speechVolume<=0||speechPlayer.Error!=null){
    CancelNextSpeech(run);return;
   }
   if(run.preparedNext||!visible||!run.lastPage||run.clock.phase!=BeatClock.Phase.Reading||
      !AllowedVoiceStyle(next.style)||next.pace is not ("steady" or "gentle" or "quick"))return;
   if(speechPlayer.Busy){
    if(!Voicing(run.owner)||run.CurrentSpeech.state!="started")return;
    // A new synthesis supersedes the worker's async locator. Wait until
    // this score has resolved the word or neither channel can still retime.
    if(run.playing!=null&&run.seekFocus&&(run.age<run.lookDelay||run.age<run.gestureDelay))return;
   }else if(run.CurrentSpeech.state!="completed")return;
   run.preparedNext=speechPlayer.PrepareNext(next);
  }
  static void AppendStagePart(Stage run){
   var part=run.clock.Part;
   // Exposure belongs to the host, never trust or reuse a model-supplied timestamp.
   part.paintedUtc=null;part.firstPage=0;
   var plan=run.owner.plan;
   plan.segments=plan.segments.Append(part).ToArray();
   if(run.CurrentSpeech!=null&&run.clock.At("on_show") is PerformanceBeat beat)plan.beats=plan.beats.Append(beat).ToArray();
  }
  void RevealPart(){
   var run=stage;var part=run.clock.Part;
   run.frame=-10;run.hidden=0;run.heard=0;
   AppendStagePart(run);
   if(run.line==null){
    AddChat("assistant",part.text,run.source,run.owner);
    run.line=conversation.Last();
   }else{
    run.line.text+=part.text;CommitDeliveredValues(run.line);chatHistoryDirty=Settings.saveLocalConversation;chatReply=Limit(run.line.text,150);
    SetDesktopReply(part.text,memory.CurrentPersona.name,8);
    if(run.owner.delivery!="quiet"){
     if(run.preparedNext)speechPlayer.RevealSegment(run.clock.Speech,()=>SpeakReply(part.text,run.owner));
     else SpeakReply(part.text,run.owner);
    }
   }
   if(run.CurrentSpeech?.state=="scheduled"&&!Voicing(run.owner))
    FinishStageSpeech(run.CurrentSpeech,"skipped",0,0,run.owner.speech?.reason??"unavailable");
   if(run.preparedNext){
    if(Voicing(run.owner))run.preparedNext=false;else CancelNextSpeech(run);
   }
   lastLineAt=Time.realtimeSinceStartup;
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
   // Preserve pre-speech anticipation, but never spend a spoken beat during model warmup.
   // A silent, stopped or failed generation immediately returns to the reading clock.
   bool speaking=Voicing(run.owner);
   var voice=run.CurrentSpeech;
   if(voice!=null)PrepareNextSpeech(run,visible);
   if(speaking&&voice?.state=="scheduled"&&speechPlayer.Audible){
    voice.state="started";voice.startedUtc=DateTime.UtcNow.ToString("o");StageChanged();
   }
   if(speaking&&run.clock.phase==BeatClock.Phase.Reveal&&!speechPlayer.Audible)return;
   float bodyDt=dt;
   if(speaking&&run.clock.phase==BeatClock.Phase.Reading){
    float heard=speechPlayer.SpokenSeconds;
    dt=Mathf.Clamp(heard-run.heard,0,.12f);
    run.heard=heard;
    // Use the absolute sample cursor. Rendering stalls and buffering must not
    // accumulate drift, and late alignment must never replay an existing beat.
    if(run.clip==null&&run.playing?.when=="on_show"){
     // A measured pause is stronger than a character-count estimate. Do
     // not move channels which have already started. A later aligned word
     // may still replace this provisional bound for the pending channels.
     if(run.seekFocus&&speechPlayer.FocusSeconds<0)
      HoldPendingFocus(run,heard,speechPlayer.Remaining,speechPlayer.NeedsPauseContext);
     if(run.seekFocus||run.aligned)
      UpdateSpokenFocus(run,heard,speechPlayer.FocusSeconds,speechPlayer.FocusFloorSeconds);
     bodyDt=Mathf.Max(0,heard-run.age);
    }
   }
   if(run.playing!=null)run.age+=bodyDt;
   if(run.pendingClip!=null){
    if(!speaking||run.age>=run.gestureDelay){
     var clip=run.pendingClip;var effect=run.pendingEffect;
     run.pendingClip=null;run.pendingEffect=null;
     // Selection grants no right to play an action after a permission or posture change.
     if(!speaking||CatalogState(clip.variant,false,memory.Avatar(Settings.avatarId))!="ready")
      FinishEffect(effect,"skipped",!speaking?"speech_ended":"clip_unavailable");
     else StartStageClip(run,clip,effect);
    }
   }
   if(run.clip!=null){
    if(run.age-run.clipStart>12){CancelStage("clip_timeout");return;}
    if(run.clock.phase==BeatClock.Phase.Reading&&run.clock.elapsed<run.clock.Hold-.11f)
     run.clock.Advance(dt,visible,run.lastPage,StartBeat,RevealPart,speaking);
    return;
   }
   bool holdFace=speaking&&run.playing?.when=="on_show"&&run.channels.Exists(e=>e.channel=="expression");
   if(voice!=null&&!speaking&&run.playing!=null){
    // An estimated mark can land beyond the final sample. Do not introduce
    // a new gesture in the silence, or flash the face again after its fade.
    if(CloseSpeechTail(run))StageChanged();
    if(run.channels.Count==0)EndBeat(null);
   }
   if(run.playing!=null&&run.age>=run.duration+Mathf.Max(run.lookDelay,run.gestureDelay)&&!holdFace)EndBeat(null);
   else if(CloseStageChannels(run))StageChanged();
   run.clock.Advance(dt,visible,run.lastPage,StartBeat,RevealPart,speaking,voice?.state=="completed");
   if(run.clock.Done&&run.playing==null&&!(speechPlayer?.Busy==true&&!speechPreview)){
    if(run.clock.Next())RevealPart();
    else {run.owner.completionPosture=DialoguePosture;lastLineAt=Time.realtimeSinceStartup;stage=null;StageChanged();}
   }
  }
  void CancelStage(string reason){
   var run=stage;if(run==null)return;
   CancelNextSpeech(run);
   if(!speechPreview)StopSpeech(false,reason);
   if(run.clip!=null){run.stopReason=reason;if(dailyDone!=null)EndDaily("interrupted");else motions.Stop(reason);}
   MarkInterruption(run.owner,reason);
   EndBeat(reason);
   run.owner.interruptedLine=run.line==null||run.owner.plan.segments.Length<run.fullLength;
   if(run.line==null)session.DiscardUnshownReply();
   SkipStageRemainder(run,reason);
   stage=null;StageChanged();
  }
  static void SkipStageRemainder(Stage run,string reason){
   foreach(var e in run.owner.effects.Where(e=>e.state=="scheduled"))FinishEffect(e,"skipped",reason);
  }
  static bool CloseSpeechTail(Stage run){
   bool changed=false;
   var voice=run.CurrentSpeech;
   for(int i=run.channels.Count-1;i>=0;i--){
    var e=run.channels[i];
    if(e.channel=="expression"&&voice.state is ("completed" or "interrupted" or "failed")){
     if(e.state!="started")FinishEffect(e,"skipped","not_rendered");
     else FinishEffect(e,voice.state=="completed"?"completed":"interrupted",voice.detail);
    }else if(e.state=="scheduled"&&run.playing.focusQuote!=null&&e.channel is ("action" or "gaze"))
     FinishEffect(e,"skipped","speech_ended");
    else continue;
    run.channels.RemoveAt(i);changed=true;
   }
   return changed;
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
  static readonly char[] SpokenSeparators="。！？，；…—!?,、：:".ToCharArray();
  // A pause between the first two syllables can look like the boundary
  // before the emphasis. Give the CPU locator one more bounded opportunity.
  // Extend only a still-pending channel, never audio or the end of a line.
  static void HoldPendingFocus(Stage run,float heard,float remaining,bool shortBuffer){
   float limit=run.focusDeadline;
   if(run.shortLead&&shortBuffer)limit=Mathf.Max(limit,.76f);
   if(limit<=0||remaining<=.25f)return;
   float guard=Mathf.Min(limit,heard+Mathf.Min(.082f,remaining-.25f));
   if(run.age<run.lookDelay)run.lookDelay=Mathf.Max(run.lookDelay,guard);
   if(run.age<run.gestureDelay)run.gestureDelay=Mathf.Max(run.gestureDelay,guard);
  }
  static void SetSpokenFocus(Stage run,float seconds){
   // Account for each envelope's time to first visible movement. The
   // eyelid and head have different attack times; eyes orient first.
   float lead=run.playing.gesture switch{
    "clip"=>.24f,"blink"=>.089f,"nod" or "shake"=>.058f,
    "lean_forward"=>.038f,"small_laugh" or "shrug"=>.044f,_=>.05f
   };
   run.lookDelay=Mathf.Max(0,seconds-.094f);
   run.gestureDelay=EmptyCue(run.playing.gesture)?0:Mathf.Max(0,seconds-lead);
  }
  // A positive floor is measured from a matched breath in this segment.
  // Corrections can replace the syllable estimate but cannot cross that
  // pause or restart a channel that has already begun.
  static void UpdateSpokenFocus(Stage run,float heard,float word,float floor){
   bool align=run.seekFocus&&word>=0;
   if(!align&&floor<=0)return;
   float gaze=run.lookDelay,gesture=run.gestureDelay;
   bool eyes=run.age<gaze,body=run.age<gesture;
   if(align){
    if(eyes||body){
     SetSpokenFocus(run,word);
     run.lookDelay=eyes?Mathf.Max(heard,run.lookDelay):gaze;
     run.gestureDelay=body?Mathf.Max(heard,run.gestureDelay):gesture;
     run.aligned=true;
    }
    run.seekFocus=false;
   }
   if(floor<=0)return;
   float earliest=floor+run.interveningUnits*.12f;
   if(eyes)run.lookDelay=Mathf.Max(run.lookDelay,earliest-.04f);
   if(body)run.gestureDelay=Mathf.Max(run.gestureDelay,earliest-.018f);
  }
  void StartBeat(string moment){
   var run=stage;var b=run.clock.At(moment);if(b==null)return;
   EndBeat("next_beat");run.playing=b;run.age=0;
   run.duration=moment=="before_show"?.22f:moment=="after_read"?1.16f:1.02f;
   if(moment=="on_show"&&run.clock.Pace!=null)
    run.duration=Mathf.Clamp(run.clock.Hold-.05f,.73f,1.65f);
   // Short procedural movements settle independently of sentence length.
   if(run.clock.Speech!=null)run.duration=(b.gesture is "shake" or "shrug"?1.1f:.94f)*run.clock.Tempo;
   run.lookDelay=run.gestureDelay=run.focusDeadline=0;run.aligned=run.seekFocus=run.shortLead=false;run.interveningUnits=0;
   if(b.focusQuote is {Length:>=2 and <=18}&&moment=="on_show"){
    var line=run.clock.Part.text;
    int index=line.IndexOf(b.focusQuote,StringComparison.Ordinal);
    if(index==0&&run.clock.Speech!=null&&Voicing(run.owner))run.aligned=true;
    if(index>0&&index==line.LastIndexOf(b.focusQuote,StringComparison.Ordinal)){
     int units=line[..index].Count(char.IsLetterOrDigit);
     if(Voicing(run.owner)&&units>0){
      run.seekFocus=speechPlayer.FocusSeconds<0;
      run.aligned=!run.seekFocus;
       // Recognition needs the next syllable too. Allow a bounded grace
       // window for the second packet when an early cue is still uncertain.
      float estimate=units*.19f;
       if(run.seekFocus&&speechPlayer.TimingAvailable)
        estimate+=units<4?(units==1?.075f:.145f):Mathf.Min(.17f,(units-3)*.07f);
      bool pause=false;
      foreach(char ch in line[..index]){
       if(char.IsLetterOrDigit(ch)){pause=false;continue;}
       if(pause)continue;
       if("。！？，；…—!?,".Contains(ch)){estimate+="，,；".Contains(ch)?.18f:.38f;pause=true;}
      }
      // For a short interjection a single decoded packet may still end
      // in the pause. Leave one more packet a chance to locate the word.
      // This affects only the fallback gesture, never the audio clock.
      run.shortLead=pause&&units<=2;
      if(run.shortLead)estimate=Mathf.Max(estimate,.66f);
      int split=line[..index].IndexOfAny(SpokenSeparators);
      if(split>=0){
       run.interveningUnits=Mathf.Min(6,line[(split+1)..index].Count(char.IsLetterOrDigit));
       // For multi-word phrases the first timestamp often arrives one
       // audio packet later. This short grace applies to an estimate only.
       if(run.interveningUnits>0)estimate+=.15f;
      }
       estimate=Mathf.Min(estimate,units*.24f+.45f);
       // Short prefixes have the highest relative uncertainty. A known
       // word immediately replaces this deadline, even on the next frame.
       if(run.seekFocus&&speechPlayer.TimingAvailable)
        run.focusDeadline=estimate+(run.shortLead?.30f:units<=2?.25f:.08f);
       SetSpokenFocus(run,run.aligned?speechPlayer.FocusSeconds:estimate);
       UpdateSpokenFocus(run,0,-1,speechPlayer.FocusFloorSeconds);
     }else if(units>0)SetSpokenFocus(run,Mathf.Min(units*.155f*run.clock.Tempo,Mathf.Max(0,run.clock.Hold-.72f)));
    }
   }
   var lookup=Lookup(run.catalog.expressions,b.expression);
   var cue=b.cue??CueOf(lookup)??CueOf(Lookup(run.catalog.actions,b.actionId))??StageCue(b.tone);
   string face=b.tone=="neutral"?"neutral":string.IsNullOrEmpty(b.tone)?null:
    b.cue==null&&lookup==null&&EmptyCue(b.actionId)?StageFace(b.tone):PickFace(run.catalog,cue,RoleVocabulary.Tone(cue),b.expression);
   bool wantsClip=b.gesture=="clip";
   var clip=wantsClip&&!run.usedClip&&(run.posture=="standing"||perched)&&!run.catalog.still&&!Calm(run.catalog)?
    PickMove(run.catalog,cue,b.actionId,face,clipsOnly:true):null;
   TurnEffect clipEffect=null;
   foreach(var e in run.owner.effects.Where(e=>e.state=="scheduled"&&e.id.StartsWith(run.owner.id+"/"+b.id+"/",StringComparison.Ordinal))){
    if(run.CurrentSpeech!=null&&!Voicing(run.owner)&&b.focusQuote!=null&&e.channel is ("action" or "gaze")){
     FinishEffect(e,"skipped","speech_unavailable");continue;
    }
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
   if(clipEffect!=null){
    if(run.gestureDelay>0&&Voicing(run.owner)){
     run.pendingClip=clip;run.pendingEffect=clipEffect;
    }else StartStageClip(run,clip,clipEffect);
   }
   StageChanged();
  }
  static bool FinishStageClip(Stage run,TurnEffect effect,string status){
   if(run.clip!=effect)return false;
   run.clip=null;
   // Loading can be cancelled before the animation ever reaches the avatar.
   if(status is ("interrupted" or "completed")&&string.IsNullOrEmpty(effect.startedUtc))status="skipped";
   FinishEffect(effect,status,run.stopReason);
   run.owner.actionResult=status;run.owner.bodyReason=run.stopReason;
   return true;
  }
  void StartStageClip(Stage run,GestureHint clip,TurnEffect effect){
   var owner=run.owner;
   run.usedClip=true;run.clip=effect;run.clipStart=run.age;
   effect.target=clip.variant.intent;effect.variantId=clip.id;
   owner.action=clip.id;owner.actionResult="loading";
   void Finish(string status){
    if(!FinishStageClip(run,effect,status))return;
    if(run.faceId!=null&&expressionPlayback.ActiveId==run.faceId&&!expressionPlayback.Manual)expressionPlayback.Clear();
    run.faceId=null;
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
      float length=clip.variant.adapter=="daily"?dailyPose.Length:motions.Playback.length/Mathf.Max(.1f,motions.Playback.speed);
      expressionPlayback.Show(f.id,f.binary?1:Mathf.Min(memory.CurrentPersona.expressionStrength,FitExpression(f,1)),Mathf.Clamp(length,1f,3.6f),false,.12f,.25f);
      run.faceId=owner.expression=f.id;owner.expressionResult="shown";face.state="started";
      face.startedUtc=effect.startedUtc;NoteExpression(f.id);
     }
    }
    StageChanged();
   }
   if(clip.variant.adapter=="daily"){
    if(StartDailyHint(clip,owner,Finish))Started();else Finish("skipped");
    return;
   }
   if(!TryPlay(clip.id,"对话演出",ActionPlayback.Once,Finish,Started))Finish("skipped");
  }
  // A sustained face can outlast both the glance and the gesture. Retire each
  // rendered channel once, leaving authored clips to the motion callbacks.
  const float StageBlinkEnd=.32f;
  static bool CloseStageChannels(Stage run,bool endBeat=false,string reason=null){
   bool changed=false;
   for(int i=run.channels.Count-1;i>=0;i--){
    var e=run.channels[i];
    if(!endBeat){
     if(e.channel is not ("action" or "gaze"))continue;
     float delay=e.channel=="gaze"?run.lookDelay:run.gestureDelay;
     float duration=e.target=="blink"?run.duration*StageBlinkEnd:run.duration;
     if(run.age<delay+duration)continue;
    }
    run.channels.RemoveAt(i);changed=true;
    bool applied=e.state=="started"&&!string.IsNullOrEmpty(e.startedUtc);
    FinishEffect(e,!applied?"skipped":reason==null?"completed":"interrupted",applied?reason:"not_rendered");
    if(applied&&e.channel=="action"){run.owner.actionResult=e.state;run.owner.bodyReason=reason;}
   }
   return changed;
  }
  void EndBeat(string reason){
   var run=stage;
   if(run.pendingEffect!=null)FinishEffect(run.pendingEffect,"skipped",reason??"speech_ended");
   run.pendingEffect=null;run.pendingClip=null;
   CloseStageChannels(run,true,reason);
   run.playing=null;StageChanged();
  }
  static void CheckStageChannelReceipts(Action<bool,string> check){
   var run=new Stage{owner=new ResponseRecord{actionResult="started"},duration=1,lookDelay=.25f,gestureDelay=.5f};
   TurnEffect Rendered(string channel,string target)=>new TurnEffect{channel=channel,target=target,
    state="started",startedUtc=DateTime.UtcNow.ToString("o")};
   var gaze=Rendered("gaze","up");var nod=Rendered("action","nod");var face=Rendered("expression","thinking");
   run.channels.AddRange(new[]{gaze,nod,face});
   run.age=1.25f;
   check(CloseStageChannels(run)&&gaze.state=="completed"&&nod.state=="started"&&face.state=="started",
    "spoken gaze finishes before delayed gesture");
   run.age=1.5f;
   check(CloseStageChannels(run)&&nod.state=="completed"&&run.owner.actionResult=="completed"&&face.state=="started",
    "spoken gesture completes while expression sustains");
   var ended=nod.endedUtc;
   CloseStageChannels(run,true,"voice_start");
   check(face.state=="interrupted"&&nod.state=="completed"&&nod.endedUtc==ended&&gaze.state=="completed"&&
    run.owner.actionResult=="completed"&&run.owner.bodyReason==null,"barge-in preserves completed channels");
   var unseen=new TurnEffect{channel="action",target="nod",state="scheduled"};
   run.channels.Add(unseen);
   check(CloseStageChannels(run)&&unseen.state=="skipped"&&unseen.detail=="not_rendered"&&unseen.startedUtc==null,
    "elapsed time alone never confirms a gesture");
   var blink=Rendered("action","blink");run.channels.Add(blink);run.age=.85f;
   check(CloseStageChannels(run)&&blink.state=="completed","blink ends with its own pulse");
   var clip=run.clip=Rendered("action","wave");run.owner.actionResult="started";run.age=6;
   run.channels.Add(Rendered("expression","happy"));
   check(!CloseStageChannels(run)&&run.clip.state=="started"&&run.owner.actionResult=="started",
    "only the motion callback can complete an authored clip");
   check(FinishStageClip(run,clip,"completed")&&!FinishStageClip(run,clip,"interrupted")&&clip.state=="completed",
    "late clip callback cannot rewrite completion");
   run.clip=new TurnEffect{channel="action",target="wave",state="scheduled"};run.stopReason="voice_start";
   check(FinishStageClip(run,run.clip,"interrupted")&&run.owner.actionResult=="skipped"&&run.owner.bodyReason=="voice_start",
    "clip cancelled during loading did not play");
  }
  static Vector2 StageAim(string target,bool faceLeft,float yaw,bool seated)=>target switch{
   "left"=>new Vector2(-1,0),"right"=>new Vector2(1,0),"up"=>new Vector2(.12f,1),
   "down"=>new Vector2(.06f,-1),"self"=>new Vector2(-.18f,-.68f),
   "aside"=>new Vector2(faceLeft?-.84f:.84f,-.12f),
   // A zero head target follows the body's idle turn, not the camera.
   // Counter the small rest yaw (the seat adds 3° of spine and 4° of head).
   "user"=>new Vector2(Mathf.Clamp((Mathf.DeltaAngle(0,yaw)+(seated?7:0))/21f,-.45f,.45f),.04f),
   _=>Vector2.zero
  };
  static void ProjectGlance(Vector2 aim,string gesture,string target,float eyeT,float w,float body,
                           ref Vector2 gaze,ref float nod,ref ContactPose pose,ref PetBody.ScreenPose screen){
   // Eye target remains readable even when the neck is busy nodding or shaking.
   // Let the eyes move first and transfer less rotation to an occupied joint.
   float yaw=gesture=="shake"?.14f:1;
   float pitch=gesture switch{"nod"=>.32f,"small_laugh" or "lean_forward"=>.55f,_=>1};
   float head=CloseEase(.048f,.30f,eyeT)*(1-CloseEase(.59f,.98f,eyeT));
   float torso=CloseEase(.15f,.41f,eyeT)*(1-CloseEase(.56f,.97f,eyeT))*body;
   var follow=new Vector2(aim.x*yaw,aim.y*pitch);
   screen.eyes=(aim-.42f*head*follow)*(w*body);
   gaze=Vector2.Lerp(gaze,follow,head);
   screen.turn=-follow.x*torso*5.5f;
   screen.bend+=Mathf.Max(0,-follow.y)*torso*(gesture=="lean_forward"?1.6f:target=="self"?4f:6f);
   nod-=follow.y*head*body*(follow.y<0?6:3);
   pose.lean+=follow.x*torso*(gesture=="tilt"?.65f:2.3f);
  }
  void ComposeStage(ref Vector2 gaze,ref float nod,ref ContactPose pose,ref (SeatedGesture kind,float progress) arms,ref PetBody.ScreenPose screen){
   var run=stage;if(run?.playing==null)return;
   float t=Mathf.Clamp01((run.age-run.gestureDelay)/run.duration);
   float faceT=Mathf.Clamp01((run.age-(run.clock.Speech==null?0:run.lookDelay))/run.duration);
   // Give the eyes a lead, let the face settle last. All channels use the same beat.
   float envelope=CloseEase(0,.24f,t)*(1-CloseEase(.62f,1,t));
   float body=(perched?.78f:1)*(run.clock.Pace=="gentle"?.64f:1f);
   // A separate scan can own the eyes without owning the words, arms or face.
   if(desktopInventoryGaze||SocialGaze||guidance?.reached==true){
    var eye=run.channels.Find(e=>e.channel=="gaze");
    if(eye!=null){
     FinishEffect(eye,eye.state=="started"?"interrupted":"skipped",desktopInventoryGaze?"desktop_scan":SocialGaze?"peer_gaze":"guide");
     run.channels.Remove(eye);StageChanged();
    }
   }
   foreach(var e in run.channels){
    float eyeT=Mathf.Clamp01((run.age-run.lookDelay)/run.duration);
    float w=e.channel=="gaze"?CloseEase(0,.105f,eyeT)*(1-CloseEase(.46f,.78f,eyeT)):
     e.channel=="expression"?CloseEase(.025f,.22f,faceT)*(1-CloseEase(.72f,1,faceT)):
     e.target=="blink"?ClosePulse(t,.05f,.16f,StageBlinkEnd):envelope;
    // Keep a softer expression across longer speech without stretching the physical gesture.
    if(e.channel=="expression"&&run.playing.when=="on_show"&&Voicing(run.owner)){
     float sustain=CloseEase(.025f,.22f,faceT)*(.97f-.38f*CloseEase(.53f,1,faceT));
     w=Mathf.Max(w,sustain)*Mathf.SmoothStep(0,1,Mathf.Clamp01(speechPlayer.Remaining/.18f));
    }
    if(e.state=="started"){
     if(w>=.9f&&e.accentUtc==null)e.accentUtc=DateTime.UtcNow.ToString("o");
     if(e.accentUtc!=null&&w<.9f&&e.releasedUtc==null)e.releasedUtc=DateTime.UtcNow.ToString("o");
    }
    if(e.channel=="expression"){
     pose.face=e.target=="neutral"?null:e.variantId;
     pose.weight=w*FitExpression(pet.Expressions.Find(pose.face),e.target=="gentle"||run.clock.Speech?.style=="gentle"?.44f:.91f);
     pose.smile*=1-w;
    }else if(e.channel=="gaze"){
     var aim=StageAim(e.target,feet.x>W/2,e.target=="user"?pet.Root.localEulerAngles.y:0,perched);
     ProjectGlance(aim,run.playing.gesture,e.target,eyeT,w,body,ref gaze,ref nod,ref pose,ref screen);
    }else switch(e.target){
     case "nod": nod+=body*(10*ClosePulse(t,0,.32f,.7f)-2*ClosePulse(t,.55f,.76f,1));break;
     case "tilt": pose.lean+=w*10*body;break;
     case "lean_forward":screen.bend+=w*9*body;nod-=3*w;break;
     case "small_laugh":
      float pulse=ClosePulse(t,0,.23f,.49f)+.66f*ClosePulse(t,.36f,.57f,.91f);
      screen.bend+=body*(3*w+3*pulse);nod+=4*pulse;pose.lean-=w*5;break;
     case "blink":pose.blink=Mathf.Max(pose.blink,w);break;
     case "shrug":arms=(SeatedGesture.Shrug,t);pose.lean-=w*5;break;
     case "shake":arms=(SeatedGesture.Shake,t);break;
    }
    if(e.state!="scheduled"||w<=.02f)continue;
    e.state="started";e.startedUtc=DateTime.UtcNow.ToString("o");
    if(w>=.9f)e.accentUtc=e.startedUtc;
    if(e.channel=="action"){run.owner.action=e.target=="nod"?DialogueNod:"gesture."+e.target;run.owner.actionResult="started";}
    if(e.channel=="expression"){
     run.owner.expression=e.variantId;run.owner.expressionResult="shown";
     if(e.variantId!="neutral")NoteExpression(e.variantId);
    }
    StageChanged();
   }
  }
 }
}
