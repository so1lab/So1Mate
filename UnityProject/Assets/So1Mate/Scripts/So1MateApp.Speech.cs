using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEngine;

namespace Mori {
 public sealed partial class So1MateApp {
  LocalSpeech speechPlayer;
  string speechSettings,speechError,previewVoiceFallback;
  bool speechPreview;
  string speechHint;
  float speechHintUntil;
  string SpeechPhase=>speechError!=null?"error":speechHint!=null&&Time.realtimeSinceStartup<speechHintUntil?speechHint:
   speechPlayer?.Phase=="playing"&&speechPreview?"preview":speechPlayer?.Phase??"off";
  void SpeechHint(string value){
   speechHint=value;speechHintUntil=Time.realtimeSinceStartup+2;
  }
  bool MaySpeak=>!ListeningNow&&!Settings.focus&&!QuietCompany&&!avatarLoading&&
   (desktopObservation?.fullscreen!=true||Settings.allowFullscreenActivity)&&
   desktopSession!="locked"&&desktopSession!="suspended";
  static string SpeechRoot(string app){
   var specified=Environment.GetEnvironmentVariable("SO1MATE_QWEN_ROOT");
   if(!string.IsNullOrWhiteSpace(specified))return specified;
   var bundled=Path.Combine(app,"Voice","Qwen");
   var history=Directory.GetParent(app)?.Parent;
   if(Directory.Exists(bundled)||history?.Name!="History"||history.Parent==null)return bundled;
   var storage=history.Parent;
   var local=Path.Combine(storage.FullName,"Work","QwenVoice");
   if(Directory.Exists(local)||storage.Name!="HostStorage"||!File.Exists(Path.Combine(app,"So1Mate.preview")))return local;
   // The standalone pilot lives in Core/Work/<project>/HostStorage.
   // Only this developer layout may use the local sibling Main's Qwen install.
   var work=storage.Parent?.Parent;
   var core=work?.Parent;
   if(work?.Name!="Work"||core?.Name!="Core"||core.Parent==null)return local;
   var shared=Path.Combine(core.Parent.FullName,"Main","Work","QwenVoice");
   return Directory.Exists(shared)?shared:local;
  }
  void InitializeSpeech(string[] args,string test){
   var home=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"So1Mate");
   speechSettings=Path.Combine(string.IsNullOrEmpty(test)?home:test,"voice-v1.json");
   if(meetAuto&&!File.Exists(speechSettings)){
    try{
     Directory.CreateDirectory(Path.GetDirectoryName(speechSettings));
     using var init=new StreamWriter(new FileStream(speechSettings,FileMode.CreateNew,FileAccess.Write,FileShare.None));
     init.Write("{\"enabled\":false,\"speechEnabled\":false,\"speechSpeaker\":\"So1Fish\"}");
    }catch(IOException){}catch(UnauthorizedAccessException){}
   }
   // The preview used to save its switches via the manager in LocalAppData
   // while Unity read only its own empty directory. Read the old choices until
   // the first local change. Never inherit settings in an isolated test.
   previewVoiceFallback=vaultHome==null&&profileScope.Channel=="agent-preview"&&Settings.firstMeet?.version!=1?Path.Combine(home,"voice-v1.json"):null;
   string app=Path.GetFullPath(Path.Combine(Application.dataPath,".."));
   string root=SpeechRoot(app);
   bool check=test!=null&&args.Contains("--qa-speech-output");
   var profile=Resources.Load<TextAsset>("SpeechProfiles");
   var voices=profile==null?null:JsonUtility.FromJson<SpeechMouth.Profile>(profile.text);
   if(check&&File.Exists(Path.Combine(test,"Vivian0.wav")))voices=CalibrateSpeech(test);
   speechPlayer=new LocalSpeech(camera3d.gameObject,expressionPlayback.Mouth,root,Path.Combine(app,"Voice","qwen_speech.py"),voices);
   speechPlayer.Ended=SpeechEnded;
   ReloadSpeech(false);
   if(speechPlayer.options.speechEnabled&&!speechPlayer.OnDemand&&speechPlayer.Installed)StartCoroutine(PrimeVoiceRig());
   if(check)StartCoroutine(CheckSpeechOutput(test));
   else if(!string.IsNullOrEmpty(test)&&args.Contains("--qa-speech-film"))StartCoroutine(FilmSpokenChat(test));
  }
  void ReloadSpeech(bool preview,string audition=null){
   speechError=speechHint=null;
   var v=speechPlayer;
   if(v==null){speechError="语音引擎还未准备好。";return;}
   try{
    var opt=new LocalSpeech.Options();
    var file=File.Exists(speechSettings)?speechSettings:previewVoiceFallback;
    if(file!=null&&File.Exists(file))JsonUtility.FromJsonOverwrite(File.ReadAllText(file),opt);
    else if(previewVoiceFallback!=null){
     opt.speechEnabled=true;opt.speechSpeaker="So1Fish";
    }
    if(vaultQA)opt.speechEnabled=false;
    opt.speechSpeaker=LocalSpeech.ResolveSpeaker(opt.speechSpeaker);
    bool disabling=v.options.speechEnabled&&!opt.speechEnabled;
    if(disabling||opt.speechSpeaker!=v.options.speechSpeaker){
     if(stage!=null)stage.muteRemaining=true;
     StopSpeech(false,disabling?"disabled":"speaker_change");speechHint=null;
     if(LocalSpeech.Designed(opt.speechSpeaker)!=LocalSpeech.Designed(v.options.speechSpeaker))v.Dispose();
    }
    v.options=opt;
   }catch(Exception){v.Dispose();v.options.speechEnabled=false;speechError="无法读取语音设置。";return;}
   if(!preview&&!v.options.speechEnabled){if(!speechPreview||!v.Busy)v.Dispose();return;}
   if(!v.Installed){speechError=LocalSpeech.Designed(v.options.speechSpeaker)?"缺少 Base 少女声线包，请先安装。":"缺少 CustomVoice 语音包，请先安装。";return;}
   if(preview&&ListeningNow){SpeechHint("listening");return;}
   v.AllowRetry();
   if(!preview&&v.OnDemand&&!v.Busy){v.Dispose();return;}
   // A real preview takes priority over speculative work on a cold engine.
   v.Wake(!preview);
   if(preview){
    if(stage!=null)stage.muteRemaining=true;
    StopSpeech(false,"preview");speechHint=null;
    speechPreview=true;
    // One-off auditions use the normal synth and lip sync, outside the chat and memory pipeline.
    switch(audition){
     case "happy":v.Speak("看见没？就差这一格。哼，我就说这局扫雷还得靠我吧！","happy");break;
     case "mischievous":v.Speak("你这文件叫最终版？那旁边那六个，谁才是最后一个呀？","mischievous","quick");break;
     case "shy":v.Speak("那个，桌上的米饭嘛……我就尝了一口。好吧，碗是我舔干净的。","shy");break;
     case "gentle":v.Speak("眼睛都揉红了。你先趴一会儿吧，我就在这儿，陪你。","gentle","gentle");break;
     default:v.Speak("听得到吗？以后我就用这个声音陪你聊天啦。");break;
    }
   }
   speechError=v.Error;
  }
  bool ColdVoiceIdle=>speechPlayer?.Loading==true&&speechPlayer.options.speechEnabled&&
   !speechPlayer.OnDemand&&!speechPlayer.Busy&&!speechPreview&&MaySpeak&&
   pet?.Expressions!=null&&motions!=null&&!motions.Busy&&!motions.Walking&&!carrying&&!dragging&&
   !DesktopWaiting&&!desktopEditing&&!controlsVisible&&!TaskBusy&&!expressionPlayback.Manual&&
   stage==null&&nearScene==null&&encore==null&&room==null;
  static void WarmVoiceMessages(){
   // Touch the serializer's type tables with empty DTOs only. ModelContext
   // would read the desktop, memory and grants. No turn or job is submitted.
   var sample=new ChatContext{motionMenu=new[]{new MotionOffer()},
    unavailableActions=new[]{new GestureDirectoryGroup()},actions=new(){new GestureHint()}};
   _=JsonUtility.ToJson(new ModelJob{context=JsonUtility.ToJson(sample)});
   _=JsonUtility.FromJson<ModelProgress>("{}");
   _=JsonUtility.FromJson<ModelWireResult>("{\"reply\":{},\"speech\":{\"beats\":[{}]}}");
  }
  System.Collections.IEnumerator PrimeVoiceRig(){
   // Build the hidden VRM only during cold voice loading, before the first
   // utterance. Never replace a playing avatar or start a motion as a warmup.
   yield return new WaitForSecondsRealtime(.8f);
   // Loading the model, restoring a profile, or a brief fullscreen window
   // can make the first idle check fail. Retry only during cold synthesis.
   // A user's first turn always takes priority over preparing this rig.
   while(speechPlayer?.Loading==true&&speechPlayer.options.speechEnabled&&!speechPlayer.OnDemand&&
         !DesktopWaiting&&!speechPreview&&!ColdVoiceIdle)
    yield return new WaitForSecondsRealtime(.2f);
   if(ColdVoiceIdle){
    motions.PrepareDialogueRig();
    if(liveDialogueCheck)Debug.Log("FILM idle voice rig prepared before interaction");
    yield return null;
    if(ColdVoiceIdle){
     // This plan never becomes a live offer. Every real turn must resolve
     // the current avatar, permissions and posture again.
     var plan=PlanGestures(String.Empty);
     yield return null;
     if(ColdVoiceIdle&&plan.epoch==bodyEpoch&&plan.avatarRevision==gestureAvatarRevision){
      OfferMotions(plan);
      GestureDirectory(plan.unavailableActions);
      GestureDirectory(plan.unavailableExpressions);
     }
    }
    yield return null;
    if(ColdVoiceIdle)WarmVoiceMessages();
   }
   // Some profiles load after the avatar. Only use the negotiated local
   // protocol while TTS itself is warming, never start an online request.
   while(speechPlayer?.Loading==true&&speechPlayer.options.speechEnabled&&!DesktopWaiting){
    if(ColdVoiceIdle&&emotionCore?.Ready==true&&emotionCore.ModelPipe&&emotionCore.PerformanceV2&&
       Settings.connection is {enabled:true,desktopBubble:true,provider:"deepseek"} profile&&
       hasApiKey&&!SelfManagedChat&&profile.agentRuntime!="dsh"&&stageMode!="off"){
     string core=WorkerCall.CorePath;
     string scope=ModelConnection.PipeScope(profileDirectory,memory.CurrentPersonaId,profile);
     _=System.Threading.Tasks.Task.Run(()=>WorkerCall.PrimeModelPipe(core,scope));
     yield break;
    }
    yield return new WaitForSecondsRealtime(.25f);
   }
  }
  SpeechDirective speechDirective;
  ConversationTurn preparingTurn;
  float preparationDeadline;
  void CancelPreparedLine(){
   if(preparingTurn==null)return;
   preparingTurn=null;
   speechPlayer?.CancelPreparation();
  }
  void HandleSpeechProgress(ConversationTurn turn,ModelProgress frame){
   if(!MaySpeak)return;
   if(frame.kind=="attention"&&frame.attention is "remember" or "weigh" or "check"){
    if(PresenceEnabled&&LiveAttention)presence.Contemplate(frame.attention);
    return;
   }
   if(frame.kind=="attention"&&frame.attention is "attend" or "soft" or "consider"){
    if(LiveAttention)waitingPose=frame.attention;
    return;
   }
   var v=speechPlayer;
   if(frame.kind!="prepare"||!turn.prepareAudio||speechPreview||v==null||v.Busy||!v.options.speechEnabled||
      v.options.speechVolume<=0||preparingTurn!=null&&preparingTurn!=turn||frame.text is not {Length:>=2 and <=42}||
      !frame.text.Any(char.IsLetter)||frame.text.Any(char.IsControl)||frame.text.IndexOfAny(new[]{'/','\\','<','>','*','#','_',(char)96})>=0||
      !AllowedVoiceStyle(frame.style)||frame.pace is not ("steady" or "quick" or "gentle"))return;
   // A prebuffer cannot animate or make sound. Its eligibility does not
   // depend on whether the avatar can nod in this particular frame.
   if(LiveAttention)waitingPose="ready";
   if(PresenceEnabled&&DesktopWaiting)presence.Prepare(Time.unscaledTime,frame.attention);
   if(v.Prepare(frame.text,frame.style,frame.pace)){
    preparingTurn=turn;preparationDeadline=Time.realtimeSinceStartup+9;
    if(liveDialogueCheck)Debug.Log($"FILM silent prepare at {Time.realtimeSinceStartup:F3} tone={frame.style} len={frame.text.Length}");
   }
  }
  ResponseRecord speechOwner;
  string speechStopReason;
  static bool ValidDirective(SpeechDirective d,string turn,int revision)=>
   d!=null&&d.version==1&&d.mode is ("allow" or "silent")&&!string.IsNullOrEmpty(turn)&&d.turn==turn&&d.revision==revision;
  SpeechDirective DirectiveFor(ResponseRecord r)=>r!=null&&!string.IsNullOrEmpty(r.id)&&speechDirective?.turn==r.id?speechDirective:null;
  static void SkipSpeech(ResponseRecord r,string reason){
   if(r==null)return;
   var a=r.speech??=new SpeechReceipt{expected=1};
   if(a.state is "interrupted" or "failed")return;
   a.state=a.playedMs>0?"partial":"skipped";a.reason=reason;
  }
  static void SettleSpeech(SpeechReceipt a,string state,int played,int total,string reason){
   if(a==null||a.state!="pending")return;
   if(played>0)a.playedMs+=Math.Max(1,played*1000/SpeechMouth.Rate);
   if(state=="completed"&&total>0&&played>=total){
    a.completed++;
    a.state=a.completed==a.expected?"completed":"partial";a.reason=null;
   }else{
    a.state=state=="interrupted"?"interrupted":"failed";
    a.reason=reason??(a.state=="interrupted"?"replaced":"engine");
   }
  }
  void SpeechEnded(string state,int played,int total){
   ConfirmArcadeLine(state,played,total);
   var owner=speechOwner;speechOwner=null;
   if(owner==null)return;
   SettleSpeech(owner.speech,state,played,total,speechStopReason);
   if(owner.commitLesson!=null&&owner.speech?.state=="completed"&&owner.speech.playedMs>0&&!owner.speech.filtered)
    ConfirmStudyDelivery(conversation.LastOrDefault(l=>l.role=="assistant"&&l.response==owner));
   if(PresenceEnabled&&currentResponse==owner&&owner.speech?.state=="completed"&&state=="completed"&&!speechPreview)
    presence.Finish(Time.unscaledTime,speechPlayer?.Style);
   SetStageSpeechResult(owner,state,played,total,speechStopReason);
   chatHistoryDirty=Settings.saveLocalConversation;chatRevision++;
  }
  static bool AllowedVoiceStyle(string value)=>value is "mischievous" or "happy" or "pout" or "shy" or "gentle" or
   "thinking" or "surprised" or "relieved" or "dry" or "neutral";
  bool Voicing(ResponseRecord owner)=>owner!=null&&owner==speechOwner&&!speechPreview&&speechPlayer?.Busy==true;
  static string VoiceStyle(string cue)=>cue switch{
   "tease" or "proud" or "laugh" or "self"=>"mischievous",
   "celebrate" or "idea" or "expect"=>"happy",
   "sour"=>"pout","caught" or "shy"=>"shy",
   "comfort" or "hug" or "hush" or "sleepy"=>"gentle",
   "listen" or "hesitate" or "compare"=>"thinking",
   "startle" or "blank"=>"surprised","grateful" or "relief"=>"relieved",
   "decline" or "deadpan"=>"dry",_=>"neutral"
  };
  string ResolveVoiceStyle(ResponseRecord owner,Stage run){
   if(run!=null){
    var beat=run.clock.At("on_show")??run.clock.At("before_show");
    if(!string.IsNullOrEmpty(beat?.tone)&&beat.tone!="catalog")return beat.tone;
    var cue=beat?.cue??CueOf(Lookup(run.catalog.expressions,beat?.expression))??
     CueOf(Lookup(run.catalog.actions,beat?.actionId));
    if(cue!=null)return VoiceStyle(cue);
    return run.owner.plan.performanceIntent switch{
     "comfort"=>"gentle","tease"=>"mischievous","surprise"=>"surprised","curious"=>"thinking",_=>"neutral"
    };
   }
   if(RoleVocabulary.Known(owner?.reactionCue))return VoiceStyle(owner.reactionCue);
   var face=pet?.Expressions?.Find(nearScene?.face??owner?.expression??expressionPlayback.ActiveId);
   return face==null?"neutral":VoiceStyle(RoleVocabulary.Face(face).FirstOrDefault());
  }
  void SpeakReply(string text,ResponseRecord owner=null){
   var v=speechPlayer;
   var d=DirectiveFor(owner);
   var run=stage!=null&&stage.owner==owner?stage:null;
   string skip=AcceptedSchedule?.allowSpeech==false?"core_"+AcceptedSchedule.reason:d?.mode=="silent"?"core_silent":run?.muteRemaining==true?"stopped":
    v==null||!v.options.speechEnabled?"disabled":v.options.speechVolume<=0?"volume":!MaySpeak?"context":
    string.IsNullOrWhiteSpace(text)?"empty":v.Error!=null&&!v.RetryDue?"engine":null;
   if(skip!=null){CancelPreparedLine();SkipSpeech(owner,skip);return;}
   string line=Regex.Replace(text,@"(?s)\x60{3}.*?\x60{3}|https?://\S+|[A-Za-z]:\\\S+|[\x60*_#]"," ").Trim();
   if(line.Length>140){
    int cut=line.LastIndexOfAny(new[]{'。','？','！','…','\n'},139);
    if(cut<1){CancelPreparedLine();SkipSpeech(owner,"length");return;}
    line=line.Substring(0,cut+1);
   }
   if(!line.Any(char.IsLetterOrDigit)){CancelPreparedLine();SkipSpeech(owner,"filtered");return;}
   // Synchronous Ended must settle the previous owner before binding this generation.
   if(v.Busy)StopSpeech(false,"replaced");
   speechError=speechHint=null;speechPreview=false;
   // Only align a delayed cue if sanitation preserved the original text exactly.
   int anchor=0;
   if(pendingTurnCue!=null&&pendingTurnCue.Owner==owner&&text==line&&pendingTurnCue.Text==line){
    int split=pendingTurnCue.Split;
    if(split>0&&split<line.Length&&!char.IsLowSurrogate(line[split])&&
       line[..split].Any(char.IsLetterOrDigit)&&line[split..].Any(char.IsLetterOrDigit))
     anchor=split-line[..split].Count(char.IsLowSurrogate);
   }
   speechOwner=owner;
   string focus=null;
   if(run!=null&&line==text.Trim()&&line==run.clock.Part.text.Trim()){
    string q=run.clock.Speech?.focus??run.clock.At("on_show")?.focusQuote;
    if(q is {Length:>=2 and <=18}&&line.IndexOf(q,StringComparison.Ordinal)>0&&
       line.IndexOf(q,StringComparison.Ordinal)==line.LastIndexOf(q,StringComparison.Ordinal))focus=q;
   }
   var style=run?.clock.Part.id=="lead"&&AllowedVoiceStyle(d?.leadStyle)?d.leadStyle:d?.style;
   var pace=d?.pace is "gentle" or "steady" or "quick"?d.pace:owner?.plan?.pace;
   if(AllowedVoiceStyle(run?.clock.Speech?.style))style=run.clock.Speech.style;
   if(run?.clock.Speech?.pace is "steady" or "gentle" or "quick")pace=run.clock.Speech.pace;
   if(owner!=null){
    var a=owner.speech??=new SpeechReceipt();
    a.expected=Math.Max(run?.fullLength??1,++a.submitted);
    a.filtered|=line!=text.Trim();a.state="pending";a.reason=null;
   }
   if(preparingTurn!=null&&(owner?.id!=preparingTurn.traceId||d?.revision!=preparingTurn.inputCount))CancelPreparedLine();
   preparingTurn=null;
   if(liveDialogueCheck)Debug.Log($"FILM start part={run?.clock.Part.id} tone={style} len={line.Length} anchor={anchor}");
   v.Speak(line,AllowedVoiceStyle(style)?style:ResolveVoiceStyle(owner,run),pace,anchor,focus);
   if(!v.Busy&&speechOwner!=null)SpeechEnded("failed",0,0);
  }
  string SpeechDetail(){
   if(speechError!=null)return speechError;
   if(speechPreview||speechPlayer?.Busy!=true)return null;
   var tone=speechPlayer.Style switch{
    "mischievous"=>"调皮","happy"=>"开心","pout"=>"小别扭","shy"=>"害羞","gentle"=>"温柔",
    "thinking"=>"思索","surprised"=>"惊讶","relieved"=>"放松","dry"=>"一本正经",_=>"自然"
   };
   return stage!=null&&stage.fullLength>1&&Voicing(stage.owner)?
    $"{tone} · 第 {stage.clock.index+1}/{stage.fullLength} 段":tone;
  }
  void StopSpeech(bool manual=false,string reason=null){
   CancelPreparedLine();
   var v=speechPlayer;
   if(v==null)return;
   if(manual&&stage!=null)stage.muteRemaining=true;
   if(manual||speechPreview&&v.Busy)SpeechHint("stopped");
   speechStopReason=manual?"user_stop":reason;
   if(manual&&v.Loading)v.Dispose();else v.Stop();
   speechStopReason=null;
   speechPreview=false;
  }
  void TickSpeech(){
   var v=speechPlayer;if(v==null)return;
   if(preparingTurn!=null&&(preparingTurn.Cancellation.IsCancellationRequested||currentResponse?.id!=preparingTurn.traceId||
      !MaySpeak||!v.options.speechEnabled||v.options.speechVolume<=0||Time.realtimeSinceStartup>preparationDeadline))
    CancelPreparedLine();
   if(v.Busy&&(ListeningNow||avatarLoading||!speechPreview&&!MaySpeak)){
    if(stage!=null&&!speechPreview)stage.muteRemaining=true;
    StopSpeech(false,ListeningNow?"voice_start":"context");
   }
   bool finishing=speechPreview&&v.Busy;
   v.Tick();
   if(finishing&&!v.Busy){
    speechPreview=false;
    if(v.Error==null)SpeechHint("finished");
   }
   if(v.Error!=null&&speechError!=v.Error){
    speechError=v.Error;Debug.LogWarning("Local speech unavailable. Text remains enabled.");
   }
   if(v.Busy&&!speechPreview&&desktopReply!=null&&desktopReplyUntil>Time.unscaledTime)desktopReplyUntil=Mathf.Max(desktopReplyUntil,Time.unscaledTime+1);
  }
 }
}
