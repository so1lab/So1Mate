using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using UnityEngine;
using Process=System.Diagnostics.Process;
namespace Mori {
 public sealed partial class So1MateApp {
  const string MineId="so1lab.mines";
  sealed class ArcadeBoard {
   public int version,revision,size,mines,last;
   public string round,game,state,cells;
  }
  sealed class StudioCue {
   public int version;
   public string goal,label,streak,onWin,onLoss;
   public float baseZoom,lockZoom,impactZoom,reachZoom,readZoom,settleZoom,ease,flightEase,hold;
   public bool Valid()=>version==1&&baseZoom>=1&&baseZoom<=3.4f&&lockZoom>=1&&lockZoom<=3.4f&&
    impactZoom>=1&&impactZoom<=1.48f&&reachZoom>=1&&reachZoom<=3&&readZoom>=1&&readZoom<=3.4f&&
    settleZoom>=1&&settleZoom<=3.4f&&ease>=.12f&&ease<=1&&flightEase>=.05f&&flightEase<=.3f&&hold>=0&&hold<=2&&
    goal?.Length<=10&&label?.Length<=10&&streak?.Length<=12&&onWin?.Length<=10&&onLoss?.Length<=10;
  }
  sealed class ArcadeChoice {
   public StudioCue studio;
   public int version,revision,index,risk,solutions;
   public int[] flags;
   public string round,source,reason,text,mood,impact;
   public float delay,reach,hesitate;
   public string beat,face,impactFace,gesture,context,temper;
   public int run,previousRun;
   public float intensity;
   public int compare;
   public bool celebrate,glanceBack;
   public bool requested;
   public int showVersion,alternate;
   public float window;
   public string hook;
   public AirCue direction;
  }
  // Only this shipped adapter can be started. Neither the ZIP nor Core can specify a file or arguments.
  sealed class GamePort : IDisposable {
   readonly Process worker;
   readonly CancellationTokenSource cancel=new CancellationTokenSource();
   internal CancellationToken Token=>cancel.Token;
   internal GamePort(){
    string exe=Path.Combine(Path.GetDirectoryName(WorkerCall.CorePath),"So1MateMines.exe");
    worker=Process.Start(new System.Diagnostics.ProcessStartInfo(exe){UseShellExecute=false,CreateNoWindow=true,
     RedirectStandardInput=true,RedirectStandardOutput=true,StandardOutputEncoding=new UTF8Encoding(false)});
   }
   internal Task<ArcadeBoard> Send(string round,int revision,int index){
    string msg=JsonConvert.SerializeObject(new {version=1,round,revision,op=index<0?"start":"open",index});
    var token=Token;
    return Task.Run(()=>{
     using var guard=CancellationTokenSource.CreateLinkedTokenSource(token);
     guard.CancelAfter(2500);
     using var abort=guard.Token.Register(Stop);
     var input=worker.StandardInput.BaseStream;
     var bytes=Encoding.UTF8.GetBytes(msg+"\n");input.Write(bytes,0,bytes.Length);input.Flush();
     string line=worker.StandardOutput.ReadLine();
     if(line==null||line.Length>1024)throw new IOException();
     var b=JsonConvert.DeserializeObject<ArcadeBoard>(line);
     if(b==null||b.version!=1||b.game!="mines"||b.round!=round||b.size!=5||b.mines!=5||b.cells?.Length!=25||
        b.last!=index||b.revision!=revision+(index<0?0:1)||b.state is not ("playing" or "won" or "lost")||
        (b.state=="lost"&&(index<0||b.cells[index]!='!')))throw new InvalidDataException();
     return b;
    },token);
   }
   void Stop(){try{if(!worker.HasExited)worker.Kill();}catch(InvalidOperationException){}catch(System.ComponentModel.Win32Exception){}}
   public void Dispose(){cancel.Cancel();Stop();worker.Dispose();cancel.Dispose();}
  }
  sealed class ArcadeSession {
   public readonly string round=Guid.NewGuid().ToString("N");
   public GamePort game;
   public Rect rect;
   public float x,start,changed,until,captionUntil;
   public Task<ArcadeBoard> observed;
   public Task<ArcadeChoice> planned;
   public ArcadeBoard board;
   public ArcadeChoice choice,prior;
   public StudioCue cameraPlan;
   public string caption,error;
   public int calls,peakRisk;
   public float tick;
   public bool external;
   public readonly AudienceTurn audience=new();
   public string owner;
   public ArcadeReceipt verdict,pendingLine;
   public string pendingWords,pendingHook,voteResult;
   public float voteUntil;
   public float liveSpoke=-100,liveBeat=-100;
   public AirCue air;
   public float airBegin,airVoice;
   public bool airAccent,airCatch;
   public bool offered;
   public LivePoll poll;
   public readonly BoardStage stage=new BoardStage();
   public bool ownsVoice,ended;
   public string face;
   public float faceWeight;
  }
  ArcadeSession arcade;
  const float BoardScale=.66f;
  int previousStart=-1;
  float nextArcade;
  bool arcadeOffered;
  bool CanOfferArcade=>arcade==null&&!ArcadeBlocked&&CanChooseLife&&dailyId==0&&!PointerClose&&
   (mind.State is "Idle" or "Look")&&speechPlayer?.Busy!=true&&desktopObservation is {fullscreen:false,idleSeconds:>=60}&&
   (!Settings.windows||!desktop.ForegroundIsMarkedGame(DesktopOperations.apps))&&
   extensions?.Find(MineId) is {enabled:true,automatic:true};
  void OfferArcade(CoreEvent e){
   if(desktopObservation is {idleSeconds:>=0 and <10})arcadeOffered=false;
   if(!arcadeOffered&&Time.unscaledTime>=nextArcade&&CanOfferArcade)e.selection=MineId;
  }
  // Raw receipts only. Core reconstructs the streak, affect, and expression choices.
  sealed class ArcadeReceipt {
   public string round,kind,gesture,face,text,quote,hook,side,outcome,reason,viewer;
   public bool changed;
   public string segment;
   public int risk,steps,votesA,votesB;
  }
  readonly System.Collections.Generic.Queue<ArcadeReceipt> gameReceipts=new();
  string gameOwner;
  string sessionKeyArcade;
  bool sessionStudio;
  float lastReceiptAt;
  ArcadeReceipt ArcadeRecord(ArcadeSession a,string kind){
   var receipt=new ArcadeReceipt{round=a.round,kind=kind,risk=a.peakRisk,steps=a.board.revision};
   gameReceipts.Enqueue(receipt);lastReceiptAt=Time.unscaledTime;
   while(gameReceipts.Count>192)gameReceipts.Dequeue();
   return receipt;
  }
  int arcadeNumber;
  bool ArcadeBlocked=>ArcadeUnavailable||motions.ManualBusy;
  bool ArcadeUnavailable=>Settings.focus||dragging||avatarLoading||perched||placedHigh||imitating||desktopEditing||desktopExpanded||
   DesktopWaiting||TaskBusy||stage!=null||room!=null||nearScene!=null||encore!=null||dialogueWalk!=null||
   holdDialoguePose||ListeningNow||desktopSession is "locked" or "suspended"||Flicking&&!arcadeImpact;
  string ToggleArcade(){
   if(arcade!=null){CloseArcade();return "已收起扫雷。";}
   if(extensions.Find(MineId)?.enabled!=true)return "请先启用扫雷扩展。";
   if(ArcadeBlocked||living!=null||activity!=null||sharingNow||mind.State is not ("Idle" or "Look")||speechPlayer?.Busy==true){
    Activity(MineId,"扫雷","暂缓","等桌伴回到地面空闲时再试。");return "等桌伴回到地面空闲时再试。";
   }
   try{
    EndDaily("interrupted");
    var owner=memory.CurrentPersonaId;
    if(gameOwner!=owner||Time.unscaledTime-lastReceiptAt>1800){
     gameReceipts.Clear();roomPort?.receipts.Clear();gameOwner=owner;previousStart=-1;
    }
    if(sessionKeyArcade==null||sessionStudio!=LiveActive||gameReceipts.Count==0){
     sessionKeyArcade=Guid.NewGuid().ToString("N");sessionStudio=LiveActive;
    }
    var a=arcade=new ArcadeSession{x=feet.x,start=Time.unscaledTime,owner=owner};
    a.rect=new Rect(Mathf.Clamp(feet.x>W/2?feet.x-358:feet.x+135,8,W-338*BoardScale-8),Mathf.Clamp(feet.y-444*BoardScale-8,10,800-444*BoardScale-12),338*BoardScale,444*BoardScale);
    PrepareArcadeSound();
    a.stage.cursor=a.rect.center;
    a.game=new GamePort();
    a.observed=a.game.Send(a.round,0,-1);
    arcadeNumber++;arcadeOffered=true;nextArcade=Time.unscaledTime+1200;
    mind.Set("Idle","在桌边玩扫雷。",4);
    Activity(MineId,"扫雷","开始","第 "+arcadeNumber+" 局");
    return "已开始扫雷，按 Esc 收起。";
   }catch(Exception){CloseArcade();Activity(MineId,"扫雷","失败","找不到可用的扫雷组件。");return "无法打开扫雷组件。";}
  }
  void CloseArcade(){
   var a=arcade;if(a==null)return;
   EndCommentEditor();arcade=null;
   if(arcadeImpact)EndFlick(false);
   if(a.ownsVoice&&speechPlayer?.Busy==true&&speechOwner==null&&stage==null&&!speechPreview)StopSpeech(false,"arcade");
   arcadeAudio?.Stop();a.game?.Dispose();
   if(a.board?.state=="playing"&&a.error==null)Activity(MineId,"扫雷","已收起","本局未结算。");
   if(mind.State=="Idle"&&mind.Reason=="在桌边玩扫雷。")mind.Set("Idle","收起棋盘。",2);
  }
  Task<ArcadeChoice> DecideArcade(ArcadeSession a){
   string exe=WorkerCall.CorePath;
   var persona=memory.CurrentPersona;
   string msg=JsonConvert.SerializeObject(new {board=a.board,profile=Settings.connection,directory=profileDirectory,
    roomVersion=2,ballotSeconds=voteDuration,persona=LiveActive?"守一大肥鱼 · 直播扫雷":persona.name+" · "+persona.tone+" "+Limit(persona.SelfDescription(),260),trace=gameReceipts.ToArray(),peakRisk=a.peakRisk,affect=Feeling,
    faces=pet.Expressions.Profiles.Select(f=>f.id).Take(512).ToArray(),
    directing=1,unanswered=a.audience.queue.Count,voiceGap=Time.unscaledTime-a.liveSpoke,beatGap=Time.unscaledTime-a.liveBeat,
    live=LiveActive&&!LiveLayout.hideBoard,offered=a.offered||!InputReady,acting=1,previousStart,marked=a.stage.marked.ToArray(),calls=a.calls,silent=QuietCompany||mind.Quiet||speechPlayer?.Busy==true});
   var token=a.game.Token;
   return Task.Run(()=>JsonConvert.DeserializeObject<ArcadeChoice>(WorkerCall.Run(exe,"--arcade-v1",msg,9500,token,line=>{
    var cue=JsonConvert.DeserializeObject<BoardPreview>(line);
    if(cue!=null&&cue.round==a.round&&cue.revision==a.board.revision)a.stage.pending=cue;
   })),token);
  }
  void ArcadeReact(ArcadeSession a,ArcadeChoice d){
   string id=ArcadeFace(d.face);
   var face=id==null?null:pet.Expressions.Find(id)??pet.Expressions.Find(d.mood switch{
    "surprised" or "startled"=>"preset:surprised","pout"=>"preset:sad",_=>"preset:happy"});
   if(face!=null){
    a.face=face.id;a.faceWeight=face.binary?1:.84f;
    expressionPlayback.Show(a.face,a.faceWeight,2.75f,false,.14f,.32f);
   }
   ArcadeReceipt record=a.verdict;
   if(record!=null||d.reason is "risk" or "opening"||!string.IsNullOrEmpty(d.text)){
    record??=ArcadeRecord(a,d.reason);
    record.gesture=d.gesture;record.face=face?.id;
    Debug.Log($"ARCADE act phase={d.reason} run={d.previousRun}->{d.run} context={d.context} feeling={d.temper} gesture={d.gesture} face={face?.id} wanted={d.face} intensity={d.intensity:F2} affect={Feeling?.mode}");
   }
   if(string.IsNullOrWhiteSpace(d.text)||d.text.Length>22||QuietCompany||mind.Quiet)return;

   a.caption=d.text;a.captionUntil=Time.unscaledTime+Mathf.Max(2.25f,d.text.Length*.19f);
   var v=speechPlayer;
   if(!roomMute&&v!=null&&MaySpeak&&v.options.speechEnabled&&v.options.speechVolume>0&&!v.Busy&&AllowedVoiceStyle(d.mood)){
    v.Speak(d.text,d.mood,"steady",0,null);a.ownsVoice=v.Busy;
   }
   StartAirCue(a,d.direction,record);
   TrackArcadeLine(a,record,d.text,d.hook);
   Debug.Log($"ARCADE react mood={d.mood} face={face?.id} speech={a.ownsVoice} text={d.text}");
  }
  void TickArcade(){
   var a=arcade;if(a==null)return;
   if(airCheck?.session==a)return; // QA holds one board still while TickAudience runs.
   float now=Time.unscaledTime;
   float dt=a.tick<=0?0:Mathf.Max(0,now-a.tick);a.tick=now;
   bool quit=desktop.EscapeDown()||Input.GetKeyDown(KeyCode.Escape);
   if(a.owner!=memory.CurrentPersonaId||Settings.focus||dragging||avatarLoading||perched||placedHigh||imitating||room!=null||nearScene!=null||encore!=null||dialogueWalk!=null||motions.ManualBusy||
      desktopSession is "locked" or "suspended"||Flicking&&!arcadeImpact||quit&&!desktopEditing||now-a.start>240||extensions.Find(MineId)?.enabled!=true){CloseArcade();return;}
   a.external=roomPaused||controlsVisible||desktopEditing||desktopExpanded||DesktopWaiting||TaskBusy||stage!=null||holdDialoguePose||ListeningNow||
    mind.State is not ("Idle" or "Look" or "Flick")||(!a.ownsVoice&&speechPlayer?.Busy==true);
   if(a.external&&!arcadeImpact){
    HoldBoard(a,dt);a.audience.until+=dt;a.audience.since+=dt;
    if(audienceEditor!=null&&!AudienceEditorOpen)EndCommentEditor();
    return;
   }
   if(audienceEditor!=null&&!AudienceEditorOpen)EndCommentEditor();
   if(a.ownsVoice&&speechPlayer?.Busy!=true)a.ownsVoice=false;
   if(a.ownsVoice&&a.face!=null&&speechPlayer.Playing&&expressionPlayback.ActiveId==null)
    expressionPlayback.Show(a.face,a.faceWeight,1.2f,false,.10f,.23f);
   TickAirCue(a,now);
   if(controlsVisible)return;
   var s=a.stage;
   if(arcadeImpact&&flickPhase==FlickPhase.Down&&!s.thud){
    s.thud=true;PlayCue(tapSound,.15f,.52f);
   }
   if(a.error!=null||a.ended){if(now>a.until&&!a.ownsVoice&&!arcadeImpact)CloseArcade();return;}
   try{
    if(a.observed!=null){
     if(!a.observed.IsCompleted)return;
     var b=a.board=a.observed.GetAwaiter().GetResult();a.observed=null;a.changed=now;
     s.preview=null;s.pending=null;s.stepAt=now;s.readyAt=0;
     a.prior=a.choice;a.choice=null;
     if(b.revision>0){
      a.air=null;s.hit=now;ObserveVote(a,b);
      if(b.state!="playing"||roomPort?.receipts.LastOrDefault()?.steps==b.revision)SaveFanEvidence(a);
      a.peakRisk=Math.Max(a.peakRisk,a.prior?.risk??0);
      if(b.state=="lost"){
       a.caption=null;PlayCue(blastSound,.65f,1.08f);PlayCue(zipSound,.58f,1.12f);
       Debug.Log($"ARCADE burst rev={b.revision} frame={Time.frameCount} audio={arcadeAudio?.isPlaying}");
      }else PlayCue(tapSound,.24f,1.04f+.035f*(b.revision%4));
     }
     if(b.state!="playing"){
      a.verdict=ArcadeRecord(a,b.state);
      string result=b.state=="lost"?"踩雷":"全清";
      var log=Activity(MineId,"扫雷",result,$"第 {arcadeNumber} 局 · {b.revision} 步 · 翻开 {b.cells.Count(char.IsDigit)}/20");
      log.subjectRound=new SubjectRound{owner=a.owner,session=sessionKeyArcade,utc=DateTime.UtcNow.ToString("o"),
       activity="扫雷",outcome=b.state=="lost"?"lost":"won",steps=b.revision,opened=b.cells.Count(char.IsDigit),total=20,studio=sessionStudio};
      SkillEvent("mines",b.state=="lost"?0:1,log.id,a.owner);
      AddEvent("我玩扫雷，"+b.revision+" 步后"+result+"。");
      if(b.state=="lost"&&a.prior?.impact=="startled"){
       var face=pet.Expressions.Find(ArcadeFace(a.prior.impactFace)??"preset:surprised")??pet.Expressions.Find("preset:surprised");
       if(face!=null)expressionPlayback.Show(face.id,1,2.2f,false,.04f,.26f);
       LaunchFlick(a.prior.impact);
      }
     }
     a.planned=DecideArcade(a);
     return;
    }
    if(a.planned!=null){
     if(!AdvanceSurvey(a,now)||!a.planned.IsCompleted||a.ownsVoice||s.pending!=null)return;
     if(arcadeImpact&&flickPhase!=FlickPhase.Return)return;
     var d=a.planned.GetAwaiter().GetResult();a.planned=null;
     var b=a.board;
     if(d==null||d.version!=1||d.round!=a.round||d.revision!=b.revision||
       (b.state=="playing"?(d.index<0||d.index>=25||b.cells[d.index]!='?'):d.index!=-1))throw new InvalidDataException();
     a.choice=d;if(d.studio?.Valid()==true)a.cameraPlan=d.studio;if(d.requested)a.calls++;
     Debug.Log($"ARCADE game={arcadeNumber} rev={b.revision} cells={b.cells} pick={d.index} reason={d.reason} risk={d.risk} source={d.source}");
     if(b.revision==0)previousStart=d.index;
     s.decided=now;s.readyAt=0;s.poseAt=-1;
     if(!(d.intensity>=0&&d.intensity<=1.2f)||!(d.reach>0&&d.reach<=1.5f)||!(d.hesitate>=0&&d.hesitate<=3)||d.compare< -1||d.compare>=25||
      (d.index>=0&&(s.marked.Contains(d.index)||s.preview==null)))throw new InvalidDataException();
     if(!(d.delay>=0&&d.delay<=10))throw new InvalidDataException();
     a.until=Mathf.Max(now+d.hesitate,a.changed+d.delay-d.reach);
     if(d.hesitate>0)Debug.Log($"ARCADE weigh {d.index} vs {d.compare} ({d.risk}%)");
     if(b.state!="playing"){
      a.ended=true;a.until=now+4.15f;
     }
     ArcadeReact(a,d);
     return;
    }
    if(a.airCatch)return;
    if(PollBoard(a,now)){HoldBoard(a,dt);return;}
    if(a.poll==null&&TickAudience(a,now)){HoldBoard(a,dt);return;}
    if(a.choice==null||now<a.until||a.ownsVoice||a.audience.phase!=null)return;
    if(s.readyAt<=0){s.readyAt=now;return;}
    if(now<s.readyAt+a.choice.reach)return;
    Debug.Log($"ARCADE tap i={a.choice.index} frame={Time.frameCount} hand={s.extend:F2}");
    a.observed=a.game.Send(a.round,a.board.revision,a.choice.index);
   }catch(Exception ex){
    a.error="本局中止 · 请检查游戏与核心版本";a.until=now+4;
    Debug.LogWarning("ARCADE error "+ex.GetType().Name+" "+ex.Message);
    Activity(MineId,"扫雷","中止",a.error);
   }
  }
 }
}
