using System;
using System.Linq;
using System.Text.RegularExpressions;

namespace Mori {
 public sealed partial class So1MateApp {
  float lastLineAt=-1;
  string lastCadence;

  // Recover only an intact, unique clause after a short prefix plus an
  // insertion. Never infer a changed word, directional cue or changed fact.
  static string IntactAccent(string line,string quote){
   if(string.IsNullOrEmpty(quote)||quote.Length<7||quote.Length>18||line.Contains(quote))return quote;
   for(int i=1;i<=3&&i+5<=quote.Length;i++){
    string suffix=quote[i..],prefix=quote[..i];
    int p=line.IndexOf(suffix,StringComparison.Ordinal);
    if(p<=0||line.LastIndexOf(suffix,StringComparison.Ordinal)!=p||!"，,；：".Contains(line[p-1]))continue;
    int z=line.LastIndexOf(prefix,p-1,StringComparison.Ordinal);
    if(z<0||p-z>20||line.IndexOf(prefix,StringComparison.Ordinal)!=z)continue;
    if(z>0&&!"。！？；，,!?".Contains(line[z-1]))continue;
    if(line[z..p].Any(c=>char.IsDigit(c)||"零一二三四五六七八九十百千万亿不无没非未否别勿莫休甭禁错改撤。！？!?".Contains(c)))continue;
    if(suffix.Any(char.IsDigit))continue;
    return suffix;
   }
   return quote;
  }

  // Pin an optional Core cue to the exact spoken segment. Never promote it to a clip or a command.
  internal static bool MarkFits(SpeechDirective d,string text){
   if(d==null||d.mode!="allow"||d.focus is not {Length:>=2 and <=18}||!d.focus.Any(char.IsLetter)||
      string.IsNullOrEmpty(text)||text.Length>112||d.lead<0||d.lead>=text.Length||
      d.lead>0&&(d.lead>42||!"。！？!?".Contains(text[d.lead-1])))return false;
   if(d.gesture is not ("nod" or "shake" or "blink" or "tilt" or "shrug")&&!EmptyCue(d.gesture)||
      d.gaze is not ("up" or "down" or "left" or "right" or "self" or "user" or "aside")&&!EmptyCue(d.gaze)||
      EmptyCue(d.gesture)&&EmptyCue(d.gaze))return false;
   var span=d.lead>0?text[..d.lead]:text;
   int first=span.IndexOf(d.focus,StringComparison.Ordinal);
   return first>=0&&first==span.LastIndexOf(d.focus,StringComparison.Ordinal);
  }
  // Procedural movements implemented by ComposeStage. These never start a clip.
  static readonly string[] SpokenMovements={"nod","shake","blink","tilt","shrug","small_laugh","lean_forward"};
  // Core owns the sequence. Only bind it to exact ranges in the final line.
  // Whitespace may separate ranges, but the history keeps the displayed text.
  internal static PerformanceDraft SpeechScore(SpeechDirective d,string text){
   if(d?.mode!="allow"||d.beats is not {Length:>=1 and <=3}||string.IsNullOrWhiteSpace(text)||
      text.Length>112||text.Any(char.IsControl)||text.IndexOfAny(new[]{'/','\\','<','>','*','#','_',(char)96})>=0||
      text.IndexOf("http",StringComparison.OrdinalIgnoreCase)>=0)return null;
   var parts=new TurnSegment[d.beats.Length];
   var beats=new System.Collections.Generic.List<PerformanceBeat>();
   int offset=0;
   for(int i=0;i<parts.Length;i++){
    var item=d.beats[i];
    string words=item?.text?.Trim();
    if(string.IsNullOrEmpty(words)||words.Length>42||!words.Any(char.IsLetterOrDigit)||
       item.pauseMs is <0 or >1000||!EmptyCue(item.style)&&!AllowedVoiceStyle(item.style)||
       !EmptyCue(item.pace)&&item.pace is not ("quick" or "steady" or "gentle")||
       !EmptyCue(item.gesture)&&!SpokenMovements.Contains(item.gesture)||
       !EmptyCue(item.gaze)&&item.gaze is not ("up" or "down" or "left" or "right" or "self" or "user" or "aside")||
       !EmptyCue(item.cue)&&!RoleVocabulary.Known(item.cue))return null;
    if(offset+words.Length>text.Length||string.CompareOrdinal(text,offset,words,0,words.Length)!=0)return null;
    int end=offset+words.Length;
    while(end<text.Length&&char.IsWhiteSpace(text[end]))end++;
    var part=parts[i]=new TurnSegment{id="voice-"+(i+1),text=text[offset..end]};
    offset=end;
    string focus=string.IsNullOrWhiteSpace(item.focus)?null:item.focus;
    if(focus!=null){
     if(focus.Length is <2 or >18||!focus.Any(char.IsLetterOrDigit))return null;
     int at=words.IndexOf(focus,StringComparison.Ordinal);
     if(at<0||at!=words.LastIndexOf(focus,StringComparison.Ordinal))return null;
    }
    string gesture=EmptyCue(item.gesture)?null:item.gesture;
    string gaze=EmptyCue(item.gaze)?null:item.gaze;
    string cue=EmptyCue(item.cue)?null:item.cue;
    if(item.pinned&&(focus==null||gesture==null&&gaze==null))return null;
    if(gesture==null&&gaze==null&&cue==null)continue;
    beats.Add(new PerformanceBeat{id="mark-"+(i+1),segment=part.id,when="on_show",focusQuote=focus,
     gesture=gesture,gaze=gaze,cue=cue,tone=cue==null?null:"catalog"});
   }
   if(offset!=text.Length)return null;
   return new PerformanceDraft{version=2,intent="share",pace=d.pace is "quick" or "gentle"?d.pace:"steady",
    segments=parts,beats=beats.ToArray()};
  }
  static bool SpeechGestureAllowed(GesturePlan plan,string gesture)=>
   EmptyCue(gesture)||!plan.unavailableActions.Any(a=>a.variant?.intent==gesture&&a.state=="excluded_by_user")||
   plan.actions.Any(a=>a.variant?.intent==gesture&&a.state=="ready");
  bool VoiceClipReady(GestureHint h)=>h!=null&&!h.requested&&!h.named&&h.state=="ready"&&
   h.cues?.Length>0&&(h.variant?.adapter=="daily"||h.variant?.adapter=="vrma"&&memory.Action(h.id) is {restSequence:false});
  // A sentence score may promote two well-separated clips. Legacy scores retain one.
  // Keep the original micro gesture if posture, permission or the actor changed.
  void ResolveVoiceClip(PerformanceDraft score,SpeechBeat[] speech,GesturePlan plan,bool sentences=false){
   if(Calm(plan)||plan.still||plan.epoch!=bodyEpoch||plan.avatarRevision!=gestureAvatarRevision||
      (!perched&&DialoguePosture!="standing")||speech.Any(x=>x.pinned)||plan.actions.Any(a=>a.requested||a.named))return;
   int lastClip=-3,clips=0;
   for(int i=0;i<speech.Length;i++){
    if(i-lastClip<2)continue;
    var b=speech[i];
    if(string.IsNullOrEmpty(b.catalogId)||string.IsNullOrEmpty(b.focus)||!RoleVocabulary.Known(b.cue))continue;
    var h=Lookup(plan.actions,b.catalogId);
    if(!VoiceClipReady(h)||!HasCue(h,b.cue)||CatalogState(h.variant,false,memory.Avatar(Settings.avatarId))!="ready")continue;
    var beat=score.beats.FirstOrDefault(x=>x.segment==score.segments[i].id&&x.focusQuote==b.focus);
    if(beat==null)continue;
    beat.actionId=h.id;beat.gesture="clip";
    if(!DirectedEyes(b))beat.gaze=null;
    lastClip=i;
    if(!sentences||++clips>=2)return;
   }
  }
  // IDs from a replaceable Core are preferences, never permission to unlock a face.
  bool ValidVoiceFace(GesturePlan plan,string id,string cue){
   if(plan==null||EmptyCue(id)||!RoleVocabulary.Known(cue)||plan.still||plan.avatarRevision!=gestureAvatarRevision||
      plan.epoch!=bodyEpoch||Calm(plan)||plan.expressions.Any(h=>h.named||h.requested))return false;
   var hint=Lookup(plan.expressions,id);
   return hint!=null&&!hint.explicitFace&&!hint.flatFace&&HasCue(hint,cue)&&AllowedFace(plan,id)!=null;
  }
  bool ResolveVoiceFace(GesturePlan plan,PerformanceBeat beat,string id,string faceCue=null){
   if(beat==null)return false;
   var cue=string.IsNullOrEmpty(faceCue)?beat.cue:faceCue;
   if(!ValidVoiceFace(plan,id,cue))return false;
   beat.expression=id;
   if(!string.IsNullOrEmpty(faceCue)){
    plan.faceCues[beat]=cue;
    if(EmptyCue(beat.tone))beat.tone="catalog";
   }
   return true;
  }
  // Only a Core-validated DSH score can take this path. Validate text and
  // catalog permissions again. Markup is retained in one history record.
  bool TrySentenceStage(ConversationReply r,GesturePlan plan,string prompt,string text,string source){
   var d=DirectiveFor(currentResponse);
   if(d?.sentenceVersion!=1||d.mode!="allow"||d.beats is not {Length:>=1 and <=96}||text.Length>3600||
      r.text!=text||r.textOnly||r.receiptOnly||r.describeAction||plan==null||plan.still||TextConstraint(prompt)||
      holdDialoguePose||QuietCompany||mind.Quiet||Settings.focus||r.company=="quiet"||r.delivery=="quiet"||
      !EmptyCue(r.intent)||!EmptyCue(r.moveId)||!EmptyCue(r.bodyRequest)||!EmptyCue(r.bodyScope)||
      !EmptyCue(r.visualEffect)||r.options?.Length>1||RequestedActionSentence(prompt)!=0||
      plan.actions.Any(x=>x.requested||x.named)||plan.expressions.Any(x=>x.requested||x.named))return false;
   var parts=new TurnSegment[d.beats.Length];
   var marks=new PerformanceBeat[parts.Length];
   var raw=new string[parts.Length];
   bool calm=Calm(plan);
   int cursor=0;
   for(int i=0;i<parts.Length;i++){
    var b=d.beats[i];
    if(b==null||string.IsNullOrWhiteSpace(b.transcript)||b.transcript.Length>text.Length-cursor||
       string.CompareOrdinal(text,cursor,b.transcript,0,b.transcript.Length)!=0||
       b.text!=SpeechBeat.Caption(b.transcript)||string.IsNullOrWhiteSpace(b.text)||b.text.Length>64||
       b.text.Any(char.IsControl)||!b.text.Any(char.IsLetterOrDigit)||b.text.Contains((char)96)||
       b.text.IndexOf("http",StringComparison.OrdinalIgnoreCase)>=0||b.pinned||b.pauseMs is <0 or >650||
       !AllowedVoiceStyle(b.style)||b.pace is not ("steady" or "gentle" or "quick")||
       !SpokenMovements.Contains(b.gesture)||b.gaze is not ("user" or "aside" or "up" or "down" or "self" or "left" or "right")||
       !RoleVocabulary.Known(b.cue))return false;
    if(!string.IsNullOrEmpty(b.focus)&&(b.focus.Length is <2 or >18||!b.text.Contains(b.focus)||
       b.text.IndexOf(b.focus,StringComparison.Ordinal)!=b.text.LastIndexOf(b.focus,StringComparison.Ordinal)))return false;
    raw[i]=b.transcript;cursor+=raw[i].Length;
    var segment=parts[i]=new TurnSegment{id="sentence-"+(i+1),text=b.text};
    string gesture=SpeechGestureAllowed(plan,b.gesture)?b.gesture:null;
    if(calm&&gesture is ("shrug" or "small_laugh"))gesture=null;
    var cue=calm?"comfort":b.cue;
    marks[i]=new PerformanceBeat{id="line-"+(i+1),segment=segment.id,when="on_show",focusQuote=b.focus,
      gesture=gesture,gaze=b.gaze,cue=cue,tone="catalog"};
    if(!calm&&!EmptyCue(b.faceId))ResolveVoiceFace(plan,marks[i],b.faceId,b.faceCue);
   }
   if(cursor!=text.Length)return false;
   var score=new PerformanceDraft{version=2,intent=calm?"comfort":"share",pace=calm?"gentle":"steady",segments=parts,beats=marks};
   bool sound=MaySpeak&&speechPlayer?.options.speechEnabled==true&&speechPlayer.options.speechVolume>0&&!speechPreview;
   if(!calm)ResolveVoiceClip(score,d.beats,plan,sentences:true);
   bool started=TryStage(new ConversationReply{participation="act",performance=score},plan,
     string.Concat(parts.Select(x=>x.text)),source,pinned:true,speech:sound?d.beats:null,transcript:raw);
   if(Environment.GetEnvironmentVariable("SO1MATE_QA_SENTENCES")=="1")
    UnityEngine.Debug.Log($"Sentence stage started={started} free={StageFree} sound={sound} parts={raw.Length} epoch={plan.epoch==bodyEpoch} space={SentenceSpace} visible={DesktopChatVisible} expanded={desktopExpanded} nod={CanNod} body={CanStyleBody} quiet={DesktopObservationQuiet} busy={motions.Busy} placed={placedHigh} task={TaskBusy} state={mind.State} turn={pendingTurnCue!=null} bubble={Settings.connection.desktopBubble} question={pendingQuestion!=null} report={WatchReportOffered} controls={controlsVisible} activeNod={dialogueNodOwner!=null} valid={BeatClock.Valid(score,string.Concat(parts.Select(x=>x.text)),sound?d.beats:null,true)}");
   return started;
  }
  bool TryMarkedSpeech(ConversationReply r,GesturePlan plan,string prompt,string text,string source){
   if(DirectiveFor(currentResponse)?.sentenceVersion==1)return false;
   var d=DirectiveFor(currentResponse);
   bool recall=r.bodyRequest=="recall_activity";
   // A retrospective score has no authority to replay a past action or movement.
   if(recall&&(d?.beats is not {Length:>0}||!EmptyCue(r.bodyScope)||!EmptyCue(r.actionId)||
      !EmptyCue(r.actionIntent)||r.describeAction||!EmptyCue(r.postureOp)||r.participation!="act"||
      d.beats.Any(b=>b==null||b.pinned||!EmptyCue(b.catalogId)||
       !EmptyCue(b.gesture)&&b.gesture is not ("tilt" or "blink" or "nod" or "lean_forward"))))return false;
   if(d==null||plan==null||plan.still||stageMode!="run"||!MaySpeak||speechPlayer?.options.speechEnabled!=true||
      holdDialoguePose||r.textOnly||TextConstraint(prompt)||r.receiptOnly||r.isCorrection||
      r.company=="quiet"||r.delivery=="quiet"||!EmptyCue(r.intent)||!EmptyCue(r.moveId)||
      !EmptyCue(r.visualEffect)||r.options?.Length>1||
      (!recall&&!EmptyCue(r.bodyRequest)&&r.bodyRequest!="perform")||r.text?.Trim()!=text)return false;
   text=text.Replace("\r\n"," ").Replace('\n',' ').Replace('\r',' ');
   if(d.beats is {Length:>0}){
    if(plan.actions.Any(a=>a.requested&&a.id==r.actionId&&!EmptyCue(r.actionId))||
       plan.expressions.Any(e=>e.requested&&e.id==r.expression&&!EmptyCue(r.expression)))return false;
    var score=SpeechScore(d,text);
    if(score==null||d.beats.Any(b=>!SpeechGestureAllowed(plan,b.gesture)))return false;
    // A conversational score cannot replace a dedicated body request.
    if(!recall&&!d.beats.Any(b=>b.pinned)&&(!EmptyCue(r.bodyRequest)||!EmptyCue(r.bodyScope)||!EmptyCue(r.actionId)||
       !EmptyCue(r.actionIntent)||r.describeAction||RequestedSpokenAction(prompt)!=null||RequestedActionSentence(prompt)!=0))return false;
    if(d.beats.Any(b=>!b.pinned&&!EmptyCue(b.gesture)&&(r.actionIntent=="none"||r.participation is "words" or "face")))return false;
    if(!recall&&r.participation!="words"&&!d.beats.Any(b=>b.pinned))
     for(int i=0;i<d.beats.Length;i++){
      var b=d.beats[i];
      if(EmptyCue(b.faceId))continue;
      var segment=score.segments[i].id;
      var mark=score.beats.FirstOrDefault(x=>x.segment==segment);
      if(mark!=null)ResolveVoiceFace(plan,mark,b.faceId,b.faceCue);
      else if(RoleVocabulary.Known(b.faceCue)){
       // A facial accent alone is valid. It must not create a body/eye request.
       var faceOnly=new PerformanceBeat{id="mark-"+(i+1),segment=segment,when="on_show",
        focusQuote=string.IsNullOrWhiteSpace(b.focus)?null:b.focus};
       if(ResolveVoiceFace(plan,faceOnly,b.faceId,b.faceCue))
        score.beats=score.beats.Append(faceOnly).OrderBy(x=>x.segment).ToArray();
      }
     }
    if(!recall&&r.participation is not ("words" or "face")&&r.actionIntent!="none")
     ResolveVoiceClip(score,d.beats,plan);
    return TryStage(new ConversationReply{participation="act",performance=score},plan,text,source,pinned:true,speech:d.beats);
   }
   if(RequestedActionSentence(prompt)!=0||!MarkFits(d,text))return false;
   string word=d.focus,gesture=EmptyCue(d.gesture)?null:d.gesture,gaze=EmptyCue(d.gaze)?null:d.gaze;
   string spoken=d.lead>0?text[..d.lead]:text;
   if(!SpeechGestureAllowed(plan,gesture))return false;
   string accent=RoleVocabulary.Known(r.arc?.accent)?r.arc.accent:ToneCue(r.arc?.accent);
   bool plain=!RoleVocabulary.Known(accent)||r.participation=="words";
   if(plain)accent="listen";
   var marked=new DialogueArc{intent=r.arc?.intent,pace=r.arc?.pace,accent=accent,gesture=gesture,gaze=gaze,
    when="on_show",focusQuote=word};
   var draft=ComposeArc(marked,spoken,Calm(plan)||r.expressionTone=="comfort",DialoguePosture!="standing",false);
   if(draft==null||!draft.beats.Any(b=>b.focusQuote==word&&b.gesture==gesture))return false;
   if(spoken!=text){
    // Keep commentary separate from the quoted sentence, including after
    // line wrapping. Never schedule a second instance of the gesture.
    var comment=text[spoken.Length..];
    if(comment.Length<=42)
     draft.segments=draft.segments.Append(new TurnSegment{id="comment",text=comment}).ToArray();
    else{
     var tail=ComposeArc(new DialogueArc{intent="share",accent="listen"},comment,false,false,true);
     if(tail==null)return false;
     draft.segments=draft.segments.Concat(tail.segments.Select((part,i)=>new TurnSegment{id="comment"+i,text=part.text})).ToArray();
    }
   }
   if(plain)foreach(var beat in draft.beats){beat.cue=null;beat.tone=null;}
   if(!recall&&r.participation!="words"&&RoleVocabulary.Known(r.faceCue))
    ResolveVoiceFace(plan,draft.beats.FirstOrDefault(b=>b.focusQuote==word&&b.gesture==gesture),r.expression,r.faceCue);
   return TryStage(new ConversationReply{participation="act",performance=draft,feelingEvent=r.feelingEvent},plan,text,source,pinned:true);
  }

  // Translate a meaning and an exact quotation into a v2 score. The model
  // never owns timings or the final wording, and cannot manufacture a command.
  internal static PerformanceDraft ComposeArc(DialogueArc a,string line,bool soft,bool seated,bool faceOnly){
   if(a==null||string.IsNullOrEmpty(line)||line.Length>112||line.Any(char.IsControl)||
      !RoleVocabulary.Known(a.accent))return null;
   soft|=a.intent=="comfort";
   if(soft&&!SoftCue(a.accent))return null;
   string pace=soft?"gentle":a.pace is "quick" or "gentle" or "steady"?a.pace:"steady";
   string intent=a.intent is "tease" or "comfort" or "agree" or "curious" or "decline" or "surprise" or "share"?a.intent:"share";
   var pivot=a.pivot?.Trim();
   int cut=0;
   if(!EmptyCue(pivot)){
    int start=line.IndexOf(pivot,StringComparison.Ordinal);
    if(start<0||start!=line.LastIndexOf(pivot,StringComparison.Ordinal))return null;
    // Accept only a genuine clause boundary, not a cut inside a quotation or number.
    if(start>0){
     cut=start;
     while(cut>0&&char.IsWhiteSpace(line[cut-1]))cut--;
     if(cut<2||line.Length-start<2||!"。！？!?，；…—".Contains(line[cut-1]))return null;
     cut=start;
    }
   }
   // An optional attention span is a quote from the final answer, never a command or a screen coordinate.
   string look=faceOnly?null:a.gaze;
   bool directional=look is "down" or "left" or "right" or "self";
   if(!directional&&look is not ("user" or "up" or "aside"))look=null;
   string focus=a.focusQuote?.Trim();
   if(!directional&&look is (null or "user")&&!faceOnly&&!EmptyCue(a.gesture))
    focus=IntactAccent(line,focus);
   bool small=!faceOnly&&a.gesture is ("clip" or "tilt" or "nod" or "blink" or "lean_forward" or "small_laugh" or "shrug" or "shake");
   int at=(look!=null||small)&&focus is {Length:>=2 and <=18}&&focus.Any(char.IsLetterOrDigit)?
    line.IndexOf(focus,StringComparison.Ordinal):-1;
   if(at<0||at!=line.LastIndexOf(focus,StringComparison.Ordinal)){
    if(directional||!EmptyCue(focus))look=null;
    at=-1;
   }
   // Reuse the model's pivot. Otherwise synchronize a late reference at its own clause boundary.
   if(at>=0&&cut==0&&EmptyCue(pivot)&&at>=5){
    int before=line.LastIndexOfAny(new[]{'。','？','！','；','，','…','—','!','?'},at-1)+1;
    if(before>=4&&line.Length-before>=4&&line[..before].Count(char.IsLetterOrDigit)>=3)cut=before;
   }
   // A long clause may need another bubble, but its accent must stay on
   // the original word. Only insert a page break at an existing pause.
   int BreakAt(int from,int to,int protect,int remaining=42){
    int best=int.MaxValue,chosen=0;
    for(int i=Math.Max(Math.Max(from+2,protect),to-remaining);i<=Math.Min(from+42,to-2);i++){
     if(!"。！？!?，；…—".Contains(line[i-1])||"。！？!?，；…—”’》」".Contains(line[i]))continue;
     if(at>=0&&i>at&&i<at+focus.Length)continue;
     int cost=Math.Abs(2*i-from-to)+("。！？!?".Contains(line[i-1])?0:18);
     if(cost<best){best=cost;chosen=i;}
    }
    return chosen;
   }
   if(cut==0&&EmptyCue(pivot)&&line.Length>42){
    cut=BreakAt(0,line.Length,0);
    if(cut==0&&line.Length>84)cut=BreakAt(0,line.Length,0,84);
   }
   var parts=new System.Collections.Generic.List<TurnSegment>();
   bool Clause(string id,int from,int to,int protect){
    if(to-from>42){
     int middle=BreakAt(from,to,protect);
     if(middle==0)return false;
     parts.Add(new TurnSegment{id=id,text=line.Substring(from,middle-from)});
     from=middle;id+="-tail";
    }
    parts.Add(new TurnSegment{id=id,text=line.Substring(from,to-from)});
    return true;
   }
   if(cut>0&&!Clause("lead",0,cut,0))return null;
   if(!Clause("main",cut,line.Length,cut+(EmptyCue(pivot)?0:pivot.Length)))return null;
   var beats=new System.Collections.Generic.List<PerformanceBeat>();
   bool setup=cut>0&&RoleVocabulary.Known(a.setup)&&a.setup!=a.accent&&(!soft||SoftCue(a.setup));
   string gesture=faceOnly?null:a.gesture switch{
    "clip" when !soft&&!seated=>"clip",
    "nod" or "tilt" or "blink" or "lean_forward" =>a.gesture,
    "small_laugh" or "shrug" or "shake" when !soft =>a.gesture,
    "clip" when seated&&!soft =>a.accent switch{
     "tease" or "laugh"=>"small_laugh","decline"=>"shake","sour" or "deadpan"=>"shrug",
     "promise" or "celebrate"=>"nod",_=>"tilt"},
    _=>null
   };
   string gaze=at>=0?null:look;
   bool leadLook=cut>0&&gaze is ("aside" or "up");
   if(setup||leadLook)beats.Add(new PerformanceBeat{id="listen",segment="lead",when="on_show",cue=setup?a.setup:null,
    tone=setup?(soft?"gentle":"catalog"):null,gaze=gaze});
   bool after=a.when=="after_read"&&!soft&&line.Length-cut<=24;
   // Automatic pagination is not a dramatic pivot. Keep an early accent
   // with its spoken phrase instead of moving it to the second bubble.
   string main=!after&&!setup&&at>=0&&EmptyCue(pivot)?
    parts.Find(p=>p.text.Contains(focus))?.id??"main":"main";
   beats.Add(new PerformanceBeat{id="accent",segment=main,when=after?"after_read":"on_show",
    cue=a.accent,tone=soft?"gentle":"catalog",gaze=setup||leadLook?null:gaze,gesture=gesture,pause=after?"half":null});
   if(at>=0){
    var target=parts.Find(p=>p.text.Contains(focus));
    if(target!=null){
     var beat=beats.Find(b=>b.segment==target.id&&b.when=="on_show");
     if(beat==null&&look!=null){
      beat=new PerformanceBeat{id="orient",segment=target.id,when="on_show"};
      beats.Add(beat);
     }
     if(beat!=null&&(look!=null||!EmptyCue(beat.gesture))){beat.gaze=look;beat.focusQuote=focus;}
    }
   }
   return new PerformanceDraft{version=2,pace=pace,intent=intent,segments=parts.ToArray(),beats=beats.ToArray()};
  }

  // Permissions are decided before style. A declined performance cannot authorize a tool.
  static readonly Regex RestrictDisplay=new Regex(
   @"(?:只|仅)(?:要|用|发|回|给|输出|保留|需要|返回|说|显示|给我|回复|提供)*(?:文字|文本|结果|答案|正文|原文|改好|一句话|句子|代码)|(?:别|不要|不用|禁止|不许)(?:再|做|加|用|带|有|显示)*(?:表演|表情|动作|动弹)|(?:只|就)听着",
   RegexOptions.CultureInvariant,TimeSpan.FromMilliseconds(45));
  static bool TextConstraint(string prompt){
   try{return RestrictDisplay.IsMatch(prompt??"");}
   catch(RegexMatchTimeoutException){return true;}
  }
  string AllowedFace(GesturePlan plan,params string[] ids){
   foreach(string id in ids){
    if(string.IsNullOrWhiteSpace(id))continue;
    var hint=plan.expressions.Find(h=>h.id==id&&!h.requested&&h.state=="ready");
    var face=hint==null?null:pet.Expressions.Find(id);
    if(face!=null&&ChatExpressionState(face,false,plan.cue)=="ready")return id;
   }
   return null;
  }

  string WorkFace(GesturePlan plan,ConversationReply r){
   var offers=r.workFaces.Select(label=>plan.expressions.FirstOrDefault(x=>x.state=="ready"&&!x.explicitFace&&!x.named&&!x.requested&&
    (x.label==label||x.name==label||x.id=="custom:"+label||x.id==label))?.id)
    .Where(id=>id!=null&&AllowedFace(plan,id)!=null).Distinct().ToArray();
   return offers.FirstOrDefault(id=>!recentDialogueFaces.TryGetValue(id,out float t)||UnityEngine.Time.time-t>16)??offers.FirstOrDefault();
  }
  void ResolveDelivery(ConversationReply r,GesturePlan plan,string prompt,string text,bool supportsV2,bool ordinary){
   if(plan==null||currentResponse==null)return;
   void Reason(string value)=>currentResponse.presentationReason=value;
   if(!ordinary){Reason("reserved");return;}
   if(plan.still||holdDialoguePose||r.textOnly||TextConstraint(prompt)){
    r.textOnly=true;r.participation="words";r.scene=null;r.visualEffect=null;r.performance=null;
    Reason("text_only");return;
   }
   if(!supportsV2||stageMode!="run"){Reason(QuietCompany?"quiet":"legacy");return;}
   if(r.company=="quiet"||r.delivery=="quiet"||QuietCompany||mind.Quiet||Settings.focus){
    r.performance=null;r.visualEffect=null;r.scene=null;
    if(!QuietCompany&&!mind.Quiet&&!Settings.focus&&r.company!="quiet"&&r.delivery=="quiet"&&
       (r.expressionTone is "contained_laughter" or "shared_joke" or "gratitude")&&CanStyleFace){
     var light=HasCue(Lookup(plan.expressions,r.expression),"sleepy")?AllowedFace(plan,r.expression):
      AllowedFace(plan,"blend:trying-not-to-laugh","blend:shy-smile","preset:happy");
     if(light!=null){
      r.participation="face";r.expression=light;plan.style="subdued";Reason("quiet_face");return;
     }
    }
    if(r.participation!="face")r.participation="words";
    Reason("quiet");return;
   }
   if(!RoleVocabulary.Known(r.performanceCue))r.performanceCue=null;
   // Popups own the timing, but a celebration can still use the chosen body and face.
   // Never replace a resolved clip with a different motion of the same broad intent.
   if(r.visualEffect==ExcitedEffect&&r.participation=="act"&&EmptyCue(r.actionId)&&r.actionIntent!="none"&&
      r.performance?.version==2&&BeatClock.Reconcile(r.performance,text)){
    var beat=r.performance.beats.FirstOrDefault(b=>b.gesture=="clip"&&!EmptyCue(b.actionId));
    var chosen=Lookup(plan.actions,beat?.actionId);
    if(chosen!=null&&chosen.state=="ready"&&!chosen.requested&&chosen.variant!=null){
     r.actionId=chosen.id;r.actionIntent=chosen.variant.intent;r.performanceCue=beat.cue??CueOf(chosen);
     if(EmptyCue(r.expression))r.expression=AllowedFace(plan,beat.expression);
    }
   }
   if(!EmptyCue(r.intent)||!EmptyCue(r.bodyRequest)||!EmptyCue(r.moveId)||!EmptyCue(r.visualEffect)||
      (!EmptyCue(r.actionId)&&r.performance?.version!=2)||r.options?.Length>1||r.describeAction||r.isCorrection){
    Reason("dedicated_path");return;
   }
   // Empty optional JSON objects may be materialized by JsonUtility. A
   // missing arc is not a failed script and must not discard the task pose.
   if(r.arc!=null&&EmptyCue(r.arc.intent)&&EmptyCue(r.arc.focusQuote)&&EmptyCue(r.arc.gesture)&&EmptyCue(r.arc.accent)&&
     (r.responseGoal?.StartsWith("work_")==true||r.responseGoal?.StartsWith("research_")==true))r.arc=null;
   if(r.workFaces is {Length:>0 and <=6}&&r.participation is ("act" or "face")&&
       !plan.expressions.Any(h=>h.named||h.requested)&&EmptyCue(r.bodyRequest)&&EmptyCue(r.actionId)){
    string safe=WorkFace(plan,r);
    if(safe!=null){
     r.expression=safe;
     var motion=r.participation=="act"?PickMove(plan,r.performanceCue,face:safe,clipsOnly:true):null;
     if(motion!=null){
      r.actionId=motion.id;r.actionIntent=motion.variant.intent;Reason("catalog_pair");
     }else{r.participation="face";Reason("work_face");}
     return;
    }
   }
   // Validate the optional facial channel against this snapshot. Never infer
   // a permission from the Core, or replace a specifically requested face.
   string faceCue=null;
   if(!string.IsNullOrEmpty(r.faceCue)&&!plan.expressions.Any(h=>h.named||h.requested)){
    if(ValidVoiceFace(plan,r.expression,r.faceCue))faceCue=r.faceCue;
    else r.expression=null;
   }
   // A comparison belongs to the user, not to the model's guesses about a third party.
   bool compared=r.feelingEvent=="compare"&&!string.IsNullOrEmpty(r.feelingQuote)&&prompt.Contains(r.feelingQuote);
   bool repaired=r.feelingEvent=="repair"&&(Feeling?.mode is "jealous" or "irritated"||r.exchangeMode=="settled");
   // If a line had to be shortened or redacted, do not transfer its stage directions.
   if(r.arc!=null&&r.participation=="words"){
    r.performance=null;r.scene=null;r.expression=null;Reason("words");return;
   }
   if(r.arc!=null&&r.participation is ("act" or "face")&&EmptyCue(r.actionId)&&EmptyCue(r.actionIntent)&&
      r.performance?.version!=2&&text==r.text?.Trim()&&!r.describeAction){
    bool onlyFace=r.participation=="face"&&!r.arc.SpokenLookOnly(text);
    var spoken=ResolveSpokenArc(r.arc,plan,r.expressionTone=="comfort",out string preferredClip);
    var scoreArc=ComposeArc(spoken,text,Calm(plan)||r.expressionTone=="comfort",DialoguePosture!="standing",onlyFace);
    var chosenBeat=scoreArc?.beats.FirstOrDefault(b=>b.gesture=="clip");
    if(chosenBeat!=null)chosenBeat.actionId=preferredClip;
    if(scoreArc!=null&&spoken!=null&&!EmptyCue(r.expression))
     ResolveVoiceFace(plan,scoreArc.beats.FirstOrDefault(b=>b.cue==spoken.accent),r.expression,faceCue);
    if(scoreArc==null){
     // A stale focus invalidates the gesture. An exact, independently validated
     // expression may still be used if the emotional cue itself survived.
     var candidate=Lookup(plan.expressions,r.expression);
     r.participation="words";r.expression=r.scene=r.gestureBeat=null;r.performance=null;
     bool soft=Calm(plan)||r.expressionTone=="comfort"||r.arc.intent=="comfort";
     string accent=faceCue??(RoleVocabulary.Known(r.arc.accent)?r.arc.accent:r.performanceCue);
     if(RoleVocabulary.Known(accent)&&(!soft||SoftCue(accent))){
      var valid=candidate!=null&&!candidate.requested&&!candidate.named&&!candidate.explicitFace&&
       HasCue(candidate,accent)&&AllowedFace(plan,candidate.id)!=null;
      var fallback=PickFace(plan,accent,RoleVocabulary.Tone(accent),valid?candidate.id:null);
      if(fallback!=null&&(!soft||HasCue(Lookup(plan.expressions,fallback),accent))){
       r.expression=fallback;r.participation="face";Reason("arc_fallback_face");return;
      }
     }
     Reason("arc_unavailable");return;
    }
    r.performance=scoreArc;r.participation="act";r.actionIntent=null;r.gestureBeat=null;
   }
   var score=r.performance;
   if(score?.version==2&&score.beats?.Length>0&&r.participation is not ("words" or "face")&&r.actionIntent!="none"){
    if(BeatClock.Reconcile(score,text)){
     // A body beat can use the catalog even when the core supplied only a semantic cue.
     if(score.pace==null&&!score.beats.Any(b=>b.gesture=="clip")&&r.participation=="act"&&r.actionIntent!="none"&&r.expressionStyle!="subdued"){
      var accent=score.beats.LastOrDefault(b=>b.when!="before_show"&&b.cue!=null&&
       b.gesture is not ("nod" or "shake" or "blink")&&
       !SoftCue(b.cue)&&plan.actions.Any(h=>HasCue(h,b.cue)&&h.variant!=null&&RoleVocabulary.Authored(h.variant)));
      if(accent!=null)accent.gesture="clip";
     }
     if(compared||repaired){
      var main=score.beats.FirstOrDefault(b=>b.id=="accent")??score.beats.FirstOrDefault(b=>b.when=="on_show")??score.beats[0];
      main.tone=compared?"pout":"relieved";main.cue=compared?"sour":"relief";main.expression=null;
      main.actionId=null;
      foreach(var b in score.beats){
       if(b!=main&&(b.tone is "mischievous" or "pout"||b.cue is "sour" or "tease")){
        b.tone="neutral";b.cue=b.expression=b.actionId=null;if(b.gesture=="clip")b.gesture=null;
       }
       if(b.gesture=="small_laugh")b.gesture="tilt";
      }
     }
     r.participation="act";r.gestureBeat=null;
     Reason(StageFree?"eligible":"occupied");return;
    }
    Reason("invalid_draft");r.performance=null;
   }
   // Ordinary dialogue can use a semantic beat without a multi-line script.
   // Do not upgrade quiet turns, tools, or a user's explicit text-only request.
   var signal=compared?"sour":repaired?"relief":r.performanceCue;
   var preferred=Lookup(plan.expressions,r.expression);
   bool bodyAllowed=r.participation=="act"||EmptyCue(r.participation)&&r.expressionStyle=="playful";
   if(signal==null&&bodyAllowed)signal=CueOf(preferred)??ToneCue(r.expressionTone);
   if(signal!=null&&!plan.still&&r.actionIntent!="none"&&bodyAllowed&&
      r.expressionTone is not ("firm_decline" or "gentle_decline" or "comfort")&&r.expressionStyle!="subdued"){
     var lookCue=compared||repaired?signal:faceCue??signal;
     var pairedFace=PickFace(plan,lookCue,RoleVocabulary.Tone(lookCue),compared||repaired?null:r.expression);
    var pairedMotion=PickMove(plan,signal,face:pairedFace,clipsOnly:true);
    if(pairedMotion!=null){
     r.actionId=pairedMotion.id;r.actionIntent=pairedMotion.variant.intent;r.expression=pairedFace;r.participation="act";
     r.performanceCue=signal;r.gestureBeat=null;
     Reason("catalog_pair");return;
    }
   }
   string face=compared?PickFace(plan,"sour","playful_decline"):
    repaired?PickFace(plan,"relief","gratitude"):null;
   if(face==null&&(faceCue??signal)!=null&&r.participation=="face")face=PickFace(plan,faceCue??signal,RoleVocabulary.Tone(faceCue??signal),r.expression);
   bool expressive=r.expressionTone is "shared_joke" or "playful_decline" or "gratitude" or "surprise" or "embarrassment" or "contained_laughter";
   if(face==null&&expressive&&r.expressionStyle!="subdued"&&!EmptyCue(r.expression))
   {
    face=AllowedFace(plan,r.expression);
    if(face!=null&&RotateDialogueFace(r.expressionTone)&&UnityEngine.Time.time-LastExpression(face)<24){
     var alternative=SelectDialogueExpression(plan,r);
     if(alternative!=null&&alternative!=face)face=AllowedFace(plan,alternative)??face;
    }
   }
   if(face!=null&&CanStyleFace){
    r.expression=face;r.participation="face";r.gestureBeat=null;
    Reason((currentResponse.presentationReason=="invalid_draft"?"invalid_draft/":"")+
     (compared?"comparison_face":repaired?"repair_face":"expressive_face"));
   }else if(string.IsNullOrEmpty(currentResponse.presentationReason))Reason(r.participation=="words"?"words":"legacy");
  }
 }
}
