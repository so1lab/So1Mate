using System;
using UnityEngine;

namespace Mori {
 // A single owner for low-amplitude reactions. The host senses edges and
 // applies the Core score; it never interprets or retains a draft's words.
 internal sealed class PresencePlayer {
  TurnPresence score;
  PresenceCue cue;
  float at,entry,lastMeter=-100,lastTyping=-100,firstSound=-1,lastSound=-1,lastReply=-100,lastBackchannel=-100;
  float noise,level,after=-100,anticipatedAt=-100,submit=-100,blinkAt=-100;
  int voiced;
  bool wasEditing,wasVoice,wasWaiting,followed,paused,thought,returned,confirmed,heard,handed;
  string anticipation,tail,reflection;
  internal void Contemplate(string key){
   if(!heard&&!thought&&submit>=0&&score?.cues!=null&&Array.Exists(score.cues,c=>c?.phase==key))reflection=key;
  }
  internal string Phase{get;private set;}="idle";
  internal string Mark=>cue?.phase??"";
  bool quietInput,previewActive;
  internal string Look{get;private set;}
  internal float LookStrength{get;private set;}
  internal void Preview(float now,string key){
   if(!wasVoice||string.IsNullOrEmpty(key))return;
   if(key=="still"||key=="withdraw"){
    if(key=="still"||previewActive)cue=null;
    quietInput=key=="still";previewActive=false;lastBackchannel=now;
    return;
   }
   if(quietInput||key is not ("expect" or "curious" or "bright" or "concern" or "ease" or "surprise" or "affection"))return;
   Fire(key,now);lastBackchannel=now;previewActive=true;followed=true;paused=true;
  }
  internal float Attention,Pitch,Tilt,Lean,Blink,Smile;
  internal Vector2 Eyes;
  internal int Sequence{get;private set;}
  internal bool Bind(TurnPresence next){
   if(!ReferenceEquals(next,score)){
    Reset();score=next;
   }
   return score is {version:1,cues:{Length:>0 and <=32},pauseMs:>=240 and <=900,
    sustainMs:>=500 and <=3000,refractoryMs:>=1600 and <=9000,settleMs:>=400 and <=2500};
  }
  static float Bound(float x,float n)=>float.IsNaN(x)||float.IsInfinity(x)?0:Mathf.Clamp(x,-n,n);
  void Fire(string key,float now){
   if(score?.cues==null)return;
   var next=Array.Find(score.cues,item=>item!=null&&item.phase==key);
   if(next==null)return;
   cue=next;at=now;Sequence++;
   if(cue.blink>0&&now-blinkAt>1.65f)blinkAt=now;
  }
  internal void EndVoice(){
   if(previewActive)cue=null;
   previewActive=quietInput=false;
   firstSound=lastSound=-1;voiced=0;level=noise=0;confirmed=followed=paused=false;
  }
  internal void BeginVoice(float now,bool barge){
   EndVoice();ClearReply();entry=now;wasVoice=true;
   Fire(barge?"yield":"arrive",now);
  }
  internal void Meter(float now,int energy,bool phrase){
   // Estimate the local background floor. A single peak must not cause
   // a reaction. A stale meter reading never becomes a new speech burst.
   float v=Mathf.Clamp(energy,0,100);
   if(now-lastMeter>.55f){voiced=0;noise=Mathf.Min(12,v);}
   lastMeter=now;
   if(v<13||v<noise+4)noise=Mathf.Lerp(noise,v,.22f);
   level=v;confirmed|=phrase;
   if(v<Mathf.Max(confirmed?8:14,noise+6)){voiced=0;return;}
   if(++voiced<2&&!confirmed)return;
   if(firstSound<0||now-lastSound>.64f){firstSound=now;paused=false;}
   lastSound=now;
  }
  internal void Type(float now){lastTyping=now;}
  void ClearReply(){
   after=anticipatedAt=submit=-100;reflection=anticipation=tail=null;
   thought=returned=heard=handed=false;
  }
  internal void Submit(float now){
   ClearReply();EndVoice();submit=now;
   wasWaiting=false;lastTyping=-100;
  }
  internal void Prepare(float now,string kind){
   if(anticipatedAt>=submit||submit<0||heard)return;
   anticipatedAt=now;
   anticipation=kind is "gentle" or "playful" or "reflect"?kind:"ready";
  }
  internal void Finish(float now,string style){
   if(!heard)return;
   after=now;lastReply=now;
   tail=score.warmStyles!=null&&Array.IndexOf(score.warmStyles,style)>=0?"warm":
    score.lingerStyles!=null&&Array.IndexOf(score.lingerStyles,style)>=0?"linger":"rest";
  }
  internal void Reset(){
   ClearReply();EndVoice();wasVoice=wasEditing=wasWaiting=false;
   lastTyping=lastMeter=-100;cue=null;Phase="idle";
   Look=null;LookStrength=0;Attention=Pitch=Tilt=Lean=Blink=Smile=0;Eyes=Vector2.zero;
  }
  internal void Step(float now,float dt,bool editing,bool voice,bool waiting,bool preparing,bool speaking,
                     bool busy,bool soft,bool stage,bool suppressed){
   if(suppressed){Reset();return;}
   float target=0;
   if(!voice&&wasVoice)EndVoice();
   if(voice){
    if(!wasVoice)BeginVoice(now,speaking);
    Phase="listening";
    bool sound=lastSound>=0&&now-lastSound<.29f;
    target=sound?-.74f:now-entry<1?-.62f:-.34f;
    if(quietInput)target=0;
    if(!quietInput&&lastSound>=0&&now-lastMeter<.5f&&now-lastBackchannel>score.refractoryMs*.001f){
     float span=lastSound-firstSound;
     if(!paused&&span>.45f&&now-lastSound>=score.pauseMs*.001f&&level<14){
      Fire("pause",now);paused=true;lastBackchannel=now;
     }else if(!followed&&sound&&span>=score.sustainMs*.001f){
      Fire("follow",now);followed=true;lastBackchannel=now;
     }
    }
   }else if(speaking){
    Phase="speaking";heard=true;after=-100;
    if(cue!=null&&cue.phase!="yield")cue=null;
   }else if(waiting||preparing&&!heard){
    if(!wasWaiting){
     if(submit<0||now-submit>1)Submit(now);
     if(now-lastReply>.35f)Fire("receive",now);
    }
    float age=now-submit;
    Phase="waiting";target=-.51f;
    if(anticipatedAt>=submit||preparing){
     Phase="ready";
     if(!handed){Fire(anticipation??"ready",now);handed=true;}
     // A slow provider may revise a draft; release the anticipatory pose.
     if(age>2.7f&&now-anticipatedAt>1.1f)target=-.20f;
    }else if(age>.41f){
     if(!thought){Fire(soft?"care":reflection??"consider",now);thought=true;}
     target=soft?-.52f:age<1.26f?.25f:-.31f;
    }
    if(age>2.35f&&!returned&&(!handed||now-anticipatedAt>1.1f)){
     Fire("return",now);returned=true;
    }
    if(age>4)target=-.14f;
   }else if(editing&&!busy){
    Phase="listening";
    if(!wasEditing&&!wasVoice){entry=now;Fire("arrive",now);}
    float age=now-lastTyping;
    target=age<1||now-entry<1?-.54f:age<3?-.3f:-.12f;
    if(age<.24f&&now-entry>.45f&&now-at>3.4f){Fire("type",now);}
   }else if(!busy&&!stage&&tail!=null&&now-after<score.settleMs*.001f){
    Phase="settling";target=-.36f*(1-BeatCurve.Rise(now-after,.4f,1.08f));
    if(now-after<.48f)Fire(tail,now);
    tail=null;
   }else{
    Phase=busy||stage?"speaking":now-after<score.settleMs*.001f?"settling":"idle";
    if(Phase=="settling")target=-.36f*(1-BeatCurve.Rise(now-after,.4f,1.08f));
    if(wasWaiting&&!busy&&!stage)cue=null;
   }
   wasVoice=voice;wasEditing=editing;wasWaiting=waiting||preparing&&!heard;
   float t=now-at,weight=0;Blink=0;
   if(cue!=null){
    float rise=Mathf.Clamp(cue.riseMs,90,420)*.001f;
    float release=rise+Mathf.Clamp(cue.holdMs,0,580)*.001f;
    float end=release+Mathf.Clamp(cue.fadeMs,120,720)*.001f;
    weight=BeatCurve.Hold(t,0,rise,release,end);
    if(blinkAt==at&&t<.164f)Blink=Mathf.Clamp01(Bound(cue.blink,1))*Mathf.Sin(Mathf.PI*t/.164f);
    if(t>=end)cue=null;
   }
   // Eyes lead; ease the heavier head and torso separately. A new cue
   // crossfades from the actual current pose rather than snapping to zero.
   float eye=1-Mathf.Exp(-dt*31),head=1-Mathf.Exp(-dt*13),body=1-Mathf.Exp(-dt*9);
   Attention=Mathf.Lerp(Attention,target,head);
   Eyes=Vector2.Lerp(Eyes,new Vector2(Bound(cue?.eyeX??0,.55f),Bound(cue?.eyeY??0,.55f))*weight,eye);
   Pitch=Mathf.Lerp(Pitch,Bound(cue?.pitch??0,5)*weight,head);
   Tilt=Mathf.Lerp(Tilt,Bound(cue?.tilt??0,6)*weight,head);
   Lean=Mathf.Lerp(Lean,Bound(cue?.lean??0,4)*weight,body);
   string look=cue?.look;
   if(Look!=look&&LookStrength<.025f)Look=look;
   LookStrength=Mathf.Lerp(LookStrength,Look==look?Mathf.Max(0,Bound(cue?.expressionGain??0,.65f))*weight:0,head);
   Smile=Mathf.Lerp(Smile,Mathf.Max(0,Bound(cue?.smile??0,.32f))*weight,head);
  }
 }
 public sealed partial class So1MateApp {
  readonly PresencePlayer presence=new();
  string PreviewFace(string role){
   // Same auto-use gate as chat, with soft blendable faces only. Never bypass
   // a manual-only face or flip a binary switch on an unfinished sentence.
   string[] options=role switch{
    "delight"=>new[]{"blend:squint-smile","preset:happy"},
    "bashful"=>new[]{"blend:shy-smile","preset:relaxed"},
    "puzzled"=>new[]{"blend:ponder-up","custom:think","blend:hesitant"},
    "impact"=>new[]{"preset:surprised","blend:lightbulb","custom:surprise"},
    "concern"=>new[]{"blend:worried-pout","preset:sad","blend:apologetic"},
    _=>Array.Empty<string>()
   };
   foreach(var key in options){
    var face=pet.Expressions.Find(key);
    if(face!=null&&!face.binary&&(GestureMemory.Permitted(face.chatMode,false)||
       face.chatMode==GestureChatMode.Auto&&GestureMemory.AutomaticFace(face,default)))return face.id;
   }
   return null;
  }
  // A receipt belongs to one capture, editor and incarnation of the avatar.
  // Carry only cues actually blended into the rig, not speculative proposals.
  ListeningReceipt listeningReceipt;
  string heardSession,heardPersona,heardMark;
  long heardTicks;
  int heardAvatar;
  void StartHearing(ControlRequest input){
   heardSession=input.id;heardTicks=input.voiceStartedTicks;
   heardPersona=memory.CurrentPersonaId;heardAvatar=gestureAvatarRevision;
   heardMark=null;listeningReceipt=null;
  }
  void NoteHearing(){
   if(!ListeningNow||heardMark==null||presence.Mark!=heardMark||
      Mathf.Max(Mathf.Abs(presence.Tilt),Mathf.Abs(presence.Lean))<.8f)return;
   listeningReceipt??=new ListeningReceipt{version=1,first=heardMark};
   listeningReceipt.last=heardMark;listeningReceipt.withdrawn=false;
   heardMark=null;
  }
  ListeningReceipt TakeHearing(ControlRequest input){
   var copy=listeningReceipt;listeningReceipt=null;heardMark=null;
   if(copy==null||heardSession!=input.id||input.voiceCommitTicks<=0||heardTicks!=input.voiceCommitTicks||
      heardPersona!=memory.CurrentPersonaId||heardAvatar!=gestureAvatarRevision||
      DateTime.UtcNow.Ticks-heardTicks>TimeSpan.TicksPerMinute*2||PresenceBlocked)return null;
   return copy;
  }
  string listenId,listenAppearance,listenFace;
  int previewLookAvatarRevision;
  int listenSequence;
  float listenBegan;
  bool listenBusy;
  // Only the local Core with explicit capability negotiation sees partials.
  // One in flight. Drop stale work rather than building a second chat queue.
  void PreviewVoice(ControlRequest request){
   if(listenBusy||PresenceBlocked||!PresenceEnabled||emotionCore.Presence?.previewVersion!=1||
      string.IsNullOrEmpty(listenId)||listenSequence==0&&string.IsNullOrEmpty(request.voicePreview))return;
   string text=request.voicePreview??"";
   if(text.Length>128)return;
   var id=listenId;
   int revision=++listenSequence;
   float sent=Time.unscaledTime;
   int avatar=gestureAvatarRevision;
   listenBusy=true;
   emotionCore.Send(new CoreEvent{id=Guid.NewGuid().ToString("N"),kind="listen_preview",traceId=id,
    text=text,sequence=revision,duration=sent-listenBegan},reply=>{
     if(listenId!=id)return;
     listenBusy=false;
     if(reply==null||reply.kind!="listening"||reply.sequence!=revision||Time.unscaledTime-sent>.35f||
        !ListeningNow||avatar!=gestureAvatarRevision||PresenceBlocked||!PresenceEnabled)return;
     int before=presence.Sequence;
     presence.Preview(Time.unscaledTime,reply.intent);
     if(reply.intent=="withdraw"||reply.intent=="still"){
      heardMark=null;
      if(listeningReceipt!=null)listeningReceipt.withdrawn=true;
     }else if(presence.Sequence!=before)heardMark=presence.Mark;
   });
  }
  int presenceFrame=-1;
  bool PresenceEnabled=>presence.Bind(emotionCore?.Ready==true?emotionCore.Presence:null);
  void PresenceSubmitted(){if(PresenceEnabled)presence.Submit(Time.unscaledTime);}
  bool PresenceBlocked=>holdDialoguePose||Settings.focus||QuietCompany||mind.Quiet||avatarLoading||carrying||
   dragging||Flicking||imitating||nearScene!=null||speechPreview||expressionPlayback.Manual||mind.State=="Fall"||
   ComplaintPoseActive||MaidPerformanceActive||activeDesktopRest!=null;
  void TickPresence(){
   presence.Step(Time.unscaledTime,Time.unscaledDeltaTime,desktopEditing||Time.unscaledTime<chatAttentionUntil,
    ListeningNow,DesktopWaiting,speechPlayer?.Busy==true&&!speechPlayer.Playing&&speechOwner==currentResponse,
    speechPlayer?.Playing==true&&!speechPreview,speechPlayer?.Busy==true,waitingPose=="soft",stage!=null,PresenceBlocked);
   dialogueAttention=CanNod&&stage==null&&dailyId==0&&!PresenceBlocked?presence.Attention:0;
  }
  void ComposePresence(ref Vector2 gaze,ref float nod,ref ContactPose face,ref PetBody.ScreenPose body){
   if(PresenceBlocked||stage!=null&&(stage.playing!=null||presence.Phase!="ready")||!CanNod||dailyId!=0||seatedGesture!=SeatedGesture.None||
      dialogueNodUntil>Time.time||desktopInventoryGaze||SocialGaze||guidance!=null||contactBeat!=null||
      studyLevel>.01f||Time.time<landingUntil)return;
   presenceFrame=Time.frameCount;
   NoteHearing();
   float gain=perched?.74f:1;
   if(presence.Phase is "listening" or "waiting" or "ready" or "settling")
    gaze=Vector2.Lerp(gaze,Vector2.zero,Mathf.Clamp01(Mathf.Abs(presence.Attention)*1.7f));
   // Eyes start first, then settle as the face rig takes over the eyelids.
   float settle=1-Mathf.SmoothStep(0,.86f,Mathf.Clamp01(presence.LookStrength*3.8f));
   body.eyes+=presence.Eyes*settle;
   nod+=presence.Pitch*gain;face.lean+=presence.Tilt*gain;body.bend+=presence.Lean*gain;
   face.blink=Mathf.Max(face.blink,presence.Blink);
   face.smile+=presence.Smile;
   if(presence.LookStrength>.015f&&presence.Look!=null&&face.face==null&&ListeningNow){
    if(listenAppearance!=presence.Look||previewLookAvatarRevision!=gestureAvatarRevision){
     listenAppearance=presence.Look;previewLookAvatarRevision=gestureAvatarRevision;
     listenFace=PreviewFace(presence.Look);
    }
    face.face=listenFace;
    if(face.face!=null)face.weight=presence.LookStrength;
    else body.eyes+=presence.Eyes*(1-settle);
   }
  }
 }
}
