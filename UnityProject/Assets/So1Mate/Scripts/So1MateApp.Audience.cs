using System;
using System.Linq;
using System.Collections.Generic;
using System.Threading.Tasks;
using Newtonsoft.Json;
using UnityEngine;
namespace Mori {
 public sealed partial class So1MateApp {
  sealed class LocalComment {
   public string id=Guid.NewGuid().ToString("N"),text;
   public float at;
   public long stamp;
   public bool enter;
   public string viewer;
  }
  sealed class AudienceCue {
   public int version,revision,candidates,support;
   public string screen,alias,lessonPattern,lessonStamp,lessonScene,lessonReview;
   public Newtonsoft.Json.Linq.JObject relation;
   public string round,mode,id,text,source,face,gesture,mood,hook;
   public float retry,intensity,settle;
   public AirCue direction;
  }
  sealed class AudienceTurn {
   public readonly List<LocalComment> queue=new();
   public LocalComment[] batch;
   public Task<AudienceCue> waiting;
   public AudienceCue cue;
   public AudiencePort port;
   public LearnedRoutine[] offered;
   public ArcadeReceipt response;
   public bool delivered,credited,voice;
   public string phase,quote;
   public int revision,target,lastRevision=-1;
   public float since,until,next,look;
  }
  string audienceEditor;
  float audienceLast=-1000;
  bool PostComment(ArcadeSession a,string text,string participant="local"){
   if(roomPaused||roomPort!=null||a==null||a!=arcade||a.board?.state!="playing"||a.error!=null||string.IsNullOrWhiteSpace(text))return false;
   text=text.Trim();
   string vote=text.ToUpperInvariant();
   if(vote=="A"||vote=="B")return Vote(a,vote,participant);
   return EnqueueChat(a,text,"u0");
  }
  bool EnqueueChat(ArcadeSession a,string text,string viewer,bool entry=false){
   var x=a.audience;var list=x.queue;float now=Time.unscaledTime;
   if(text.Length>96||text.Any(char.IsControl)||list.Any(c=>c.viewer==viewer&&c.text==text))return false;
   // A message supersedes a pending entrance, including one being considered by Core.
   // In particular, never greet someone after they have requested silence.
   if(entry&&(list.Any(c=>c.viewer==viewer)||x.batch?.Any(c=>c.viewer==viewer)==true))return false;
   if(!entry){
    list.RemoveAll(c=>c.viewer==viewer&&c.enter);
    if(x.phase is "check" or "beat"&&x.batch?.Any(c=>c.enter&&c.viewer==viewer)==true){
     list.InsertRange(0,x.batch.Where(c=>c.viewer!=viewer));
     if(list.Count>95)list.RemoveRange(0,list.Count-95);
     ResetAudience(a);
    }
   }
   if(list.Count(c=>c.viewer==viewer)>=3||list.Count(c=>c.text==text)>=12)return false;
   if(list.Count==0)x.next=Mathf.Max(x.next,now+.48f);
   if(list.Count>=96)list.RemoveAt(0);
   list.Add(new LocalComment{text=text,viewer=viewer,at=now,enter=entry});
   return true;
  }
  void OpenCommentEditor(ArcadeSession a){
   if(roomPort!=null||roomPaused||desktopEditing||!string.IsNullOrEmpty(desktopDraft)||a.board?.state!="playing")return;
   OpenDesktopEditor();
   if(desktopEditing)audienceEditor=desktopEditorSession;
  }
  bool AudienceEditorOpen=>desktopEditing&&audienceEditor!=null&&audienceEditor==desktopEditorSession;
  void EndCommentEditor(){
   if(audienceEditor==null)return;
   if(audienceEditor==desktopEditorSession){
    desktopDraft="";desktopEditorSession=null;SuspendDesktopEditor();ClearGuideInput();
   }
   audienceEditor=null;
  }
  void ResetAudience(ArcadeSession a){
   var x=a.audience;
   x.response=null;x.offered=null;x.port=null;
   x.phase=null;x.cue=null;x.waiting=null;x.batch=null;x.quote=null;
  }
  bool AudienceStudio(ArcadeSession a)=>LiveActive||airCheck?.session==a&&agentCheck&&desktop.IsolatedContact;
  bool CurrentAudienceLesson(ArcadeSession a,AudienceCue cue){
   if(string.IsNullOrEmpty(cue.lessonPattern))return string.IsNullOrEmpty(cue.lessonStamp);
   bool Match(LearnedRoutine p)=>p.pattern==cue.lessonPattern&&p.stamp==cue.lessonStamp;
   return a==arcade&&a.owner==memory.CurrentPersonaId&&!roomPaused&&a.audience.port==roomPort&&
    AudienceStudio(a)&&a.audience.offered?.Any(Match)==true&&LiveGrants().Any(Match);
  }
  // A prepared cue isn't evidence. Only one successful display or completed voice
  // for this same reply can commit, even when the caption is painted every frame.
  void AudienceDelivered(ArcadeSession a,ArcadeReceipt receipt,string text,bool voice=false){
   if(a==null||a!=arcade||a.owner!=memory.CurrentPersonaId||roomPaused||a.external||a.error!=null||
      receipt==null||string.IsNullOrWhiteSpace(text))return;
   var x=a.audience;var cue=x.cue;
   if(x.phase!="reply"||x.delivered||x.voice!=voice||x.response!=receipt||cue==null||cue.mode=="look"||cue.text!=text||
      cue.round!=a.round||cue.revision!=a.board?.revision||!CurrentAudienceLesson(a,cue))return;
   x.delivered=true;
   if(!string.IsNullOrEmpty(cue.lessonPattern)&&cue.lessonReview=="verified")
    x.credited=MarkLiveLesson(cue.lessonPattern,cue.lessonStamp,cue.lessonScene,cue.id,roomPort==null);
  }
  // Move deadlines with the suspension. Network I/O may finish, but only the owner can consume the reply.
  static void HoldBoard(ArcadeSession a,float seconds){
   var s=a.stage;
   a.start+=seconds;a.changed+=seconds;a.until+=seconds;
   s.stepAt+=seconds;s.decided+=seconds;
   if(s.poseAt>=0)s.poseAt+=seconds;
   if(s.readyAt>0)s.readyAt+=seconds;
  }
  void AudienceSay(ArcadeSession a,bool reply,float now){
   var x=a.audience;var cue=x.cue;
   x.phase=reply?"reply":"read";x.since=now;
   string line=reply?cue.text:x.quote;
   string id=reply?cue.face:ContactFace("puzzled");
   var face=pet.Expressions.Find(id);
   a.face=face?.id;
   if(face!=null){
    a.faceWeight=face.binary?1:reply?.88f:.57f;
    expressionPlayback.Show(face.id,a.faceWeight,Mathf.Max(2.55f,line.Length*.21f),false,.18f,.26f);
   }
   string tone=reply?cue.mood:"gentle";
   var v=speechPlayer;
   if(!roomMute&&!string.IsNullOrEmpty(line)&&v!=null&&MaySpeak&&v.options.speechEnabled&&v.options.speechVolume>0&&!v.Busy){
    v.Speak(line,tone,"steady",0,null);a.ownsVoice=v.Busy;
   }
   x.until=now+(a.ownsVoice?.6f:Mathf.Clamp(.42f+line.Length*.17f,1.5f,5));
   if(reply){
    bool welcome=cue.mode=="welcome";
    x.voice=a.ownsVoice;
    var receipt=x.response=ArcadeRecord(a,welcome?"welcome":"audience");
    if(welcome){welcomeCount++;welcomeAt=now;}
    receipt.gesture=cue.gesture;receipt.face=a.face;receipt.quote=welcome?null:x.quote;receipt.viewer=x.batch.FirstOrDefault(m=>m.id==cue.id)?.viewer;
    StartAirCue(a,cue.direction,receipt);
    TrackArcadeLine(a,receipt,line,cue.hook);
    if(desktop.IsolatedContact&&airCheck==null)Debug.Log($"SHOW answer mode={cue.mode} input={x.quote} output={line}");
   }
   Debug.Log($"AUDIENCE {x.phase} game={arcadeNumber} rev={x.revision} target={x.target} mode={cue.mode} source={cue.source} voice={a.ownsVoice} face={a.face} pose={cue.gesture}");
  }
  bool TickAudience(ArcadeSession a,float now){
   var x=a.audience;var d=a.choice;var b=a.board;
   if(b?.state!="playing"||d==null||a.observed!=null||a.ended||a.error!=null)return false;
   if(x.phase==null){
    if(x.lastRevision==b.revision||x.queue.Count==0||now<x.next||a.ownsVoice||speechPlayer?.Busy==true||a.stage.readyAt>0||QuietCompany||mind.Quiet)return false;
    x.queue.RemoveAll(m=>now-m.at>18);
    if(x.queue.Count==0)return false;
    x.revision=b.revision;x.target=d.index;
    bool arrival=x.queue.All(t=>t.enter);
    x.batch=x.queue.Where(t=>t.enter==arrival).ToArray();x.queue.RemoveAll(t=>t.enter==arrival);
    var persona=memory.CurrentPersona;
    var simulation=airCheck?.session==a?airCheck:null;
    bool studio=AudienceStudio(a);
    x.delivered=x.credited=false;x.port=roomPort;
    var grants=x.offered=studio?LiveGrants():Array.Empty<LearnedRoutine>();
    var payload=JsonConvert.SerializeObject(new {board=b,roomVersion=2,lessonPatterns=grants.Select(p=>p.pattern).ToArray(),
     lessonPolicies=grants.Select(p=>new{p.stamp,p.pattern,p.publicPolicy}).ToArray(),profile=Settings.connection,directory=profileDirectory,live=studio,directing=1,
     persona=studio?"守一大肥鱼 · 直播扫雷":persona.name+" · "+persona.tone+" "+Limit(persona.SelfDescription(),260),trace=gameReceipts.ToArray(),
     affect=Feeling,faces=pet.Expressions.Profiles.Select(f=>f.id).Take(512).ToArray(),peakRisk=a.peakRisk,
     marked=a.stage.marked.ToArray(),target=x.target,risk=d.risk,sinceComment=now-audienceLast,
     lastCommentRevision=x.lastRevision,fan=simulation?.fan??FanContext(x.batch.Select(v=>v.viewer)),publicVotes=PublicEvidence(x.batch),comments=x.batch.Select(c=>new{c.id,c.text,c.viewer,c.enter,age=now-c.at}).ToArray()});
    var token=simulation?.stop.Token??a.game.Token;var exe=WorkerCall.CorePath;
    x.waiting=Task.Run(()=>JsonConvert.DeserializeObject<AudienceCue>(WorkerCall.Run(exe,"--arcade-chat-v1",payload,9500,token)),token);
    a.air=null;x.phase="check";x.since=now;
   }
   if(x.revision!=b.revision||x.target!=d.index||QuietCompany||mind.Quiet||a.owner!=memory.CurrentPersonaId||
      x.cue!=null&&!CurrentAudienceLesson(a,x.cue)){
    if(x.phase=="reply")SilenceArcade();
    ResetAudience(a);return false;
   }
   if(x.phase=="check"){
    if(!x.waiting.IsCompleted)return true;
    try{x.cue=x.waiting.GetAwaiter().GetResult();}
    catch(Exception e){
     if(airCheck?.session==a)airCheck.error=e.GetType().Name;
     Debug.LogWarning("AUDIENCE unavailable "+e.GetType().Name);ResetAudience(a);return false;
    }
    var c=x.cue;
    if(airCheck?.session==a)airCheck.result=c;
    if(c==null||c.version!=1||c.round!=b.round||c.revision!=x.revision){ResetAudience(a);return false;}
    if(c.mode=="later"){
     x.queue.InsertRange(0,x.batch);
     if(x.queue.Count>96)x.queue.RemoveRange(0,x.queue.Count-96);
     x.next=now+Mathf.Clamp(c.retry,1,12);
    }
    var selected=x.batch.FirstOrDefault(m=>m.id==c.id);
    if(c.mode is not ("pause" or "aside" or "look" or "welcome")||selected==null||selected.enter!=(c.mode=="welcome")||now-selected.at>22||!AllowedVoiceStyle(c.mood)||
       (c.mode!="look"&&(string.IsNullOrWhiteSpace(c.text)||c.text.Length>24||c.text.Any(char.IsControl)))||
       !(c.intensity>=0&&c.intensity<=1.2f&&c.settle>=.2f&&c.settle<=2)){
     Debug.Log("AUDIENCE ignore/defer "+c.mode);ResetAudience(a);return false;
    }
    if(!CurrentAudienceLesson(a,c)){ResetAudience(a);return false;}
    x.quote=c.screen??selected.text;
    if(x.quote.Length>32||x.quote.Any(char.IsControl)){ResetAudience(a);return false;}
    if(desktop.IsolatedContact&&airCheck==null)Debug.Log($"ROOM pick game={arcadeNumber} batch={x.batch.Length} distinct={x.batch.Select(t=>t.viewer).Distinct().Count()} shortlist={c.candidates} support={c.support} selected={selected.viewer} mode={c.mode} text={x.quote}");
    if(desktop.IsolatedContact&&airCheck==null&&c.relation!=null)Debug.Log($"FAMILIAR game={arcadeNumber} id={selected.viewer} facts={c.relation.ToString(Formatting.None)}");
    x.lastRevision=b.revision;
    a.caption=null;
    if(c.mode=="pause")AudienceSay(a,false,now);
    else{x.phase="beat";x.since=now;x.until=now+Mathf.Clamp(.32f+x.quote.Length*.058f,.75f,1.8f);}
   }else if(!a.ownsVoice&&!a.airCatch&&now>=x.until){
    if(x.phase=="read"){x.phase="beat";x.until=now+.24f;}
    else if(x.phase=="beat"){
     AudienceSay(a,true,now);
    }
    else if(x.phase=="reply"){
     a.air=null;x.phase="return";x.since=now;x.until=now+x.cue.settle;
     audienceLast=now;
    }else if(x.phase=="return"){
     Debug.Log($"AUDIENCE resume game={arcadeNumber} rev={b.revision} target={d.index} round={b.round}");
     ResetAudience(a);
     return false;
    }
   }
   return true;
  }
 }
}
