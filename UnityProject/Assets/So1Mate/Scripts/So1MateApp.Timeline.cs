using System;
using System.Linq;
using UnityEngine;

namespace Mori {
 public sealed partial class So1MateApp {
  System.Collections.IEnumerator PrepareAnchoredRig(ConversationTurn turn,GesturePlan plan){
   yield return null;
   if(!turn.Cancellation.IsCancellationRequested&&session.WaitingForReply&&currentResponse?.id==turn.traceId&&
     !ListeningNow&&!carrying&&plan.epoch==bodyEpoch&&plan.avatarRevision==gestureAvatarRevision)
    motions.PrepareDialogueRig();
  }

  string recordingSession;
  long recordingStart;
  bool ListeningNow=>desktopEditing&&recordingStart>0&&recordingSession==desktopEditorSession;
  static bool ValidVoiceTime(long ticks,long now)=>ticks>0&&ticks<=now+TimeSpan.TicksPerSecond&&
    ticks>=now-60*TimeSpan.TicksPerSecond;
  void ObserveVoice(ControlRequest request){
   // Editor session identity has already been checked. A draft is never a command.
   if(request.action!="desktop_editor_draft"||!request.voiceCapturing){
    if(request.voiceUnclear&&request.action=="desktop_editor_draft"&&recordingSession==request.id&&desktopEditing&&
       !QuietCompany&&!Settings.focus&&!mind.Quiet&&!perched&&CanNod)StartDaily(3);
    if(recordingSession!=null)presence.EndVoice();
    recordingSession=null;recordingStart=0;return;
   }
   if(!desktopEditing||!ValidVoiceTime(request.voiceStartedTicks,DateTime.UtcNow.Ticks))return;
   if(recordingSession==request.id&&request.voiceStartedTicks<recordingStart)return;
   bool same=recordingSession==request.id&&request.voiceStartedTicks==recordingStart;
   bool releaseArms=dailyOwner!=null||activeDialogueClip!=null||seatedGestureOwner!=null;
   bool yielding=!same&&(speechPlayer?.Busy==true||releaseArms||stage!=null||DesktopWaiting);
   if(PresenceEnabled){
    if(!same)presence.BeginVoice(Time.unscaledTime,yielding);
    presence.Meter(Time.unscaledTime,request.voiceEnergy,request.voicePhrase);
   }
   if(!same){
    StartHearing(request);listenAppearance=null;
    listenId=Guid.NewGuid().ToString("N");listenSequence=0;
    listenBegan=Time.unscaledTime;listenBusy=false;
   }
   PreviewVoice(request);
   if(same)return;
   StopSpeech(false,"voice_start");
   LockVoiceGuide(request.voiceStartedTicks);
   recordingStart=request.voiceStartedTicks;recordingSession=request.id;
   CancelShare();
   bool clip=activeDialogueClip!=null;
   InterruptBodyChannels("voice_start",recordingStart);
   if(clip)motions.Stop("语音输入");
   if((!PresenceEnabled||releaseArms)&&!QuietCompany&&!Settings.focus&&!mind.Quiet&&CanNod)StartDaily(perched?15:1);
   if(!expressionPlayback.Manual)expressionPlayback.Clear();
   // Keep the task and any verified result. Do not submit or act on partial transcripts.
  }
  void MarkInterruption(ResponseRecord owner,string reason,long started=0){
   if(owner==null||!string.IsNullOrEmpty(owner.interruptSource))return;
   owner.commitLesson=null;
   var received=DateTime.UtcNow;
   owner.interruptReceivedUtc=received.ToString("o");
   owner.interruptUtc=ValidVoiceTime(started,received.Ticks)?
    new DateTime(Math.Min(started,received.Ticks),DateTimeKind.Utc).ToString("o"):owner.interruptReceivedUtc;
   owner.interruptSource=reason;chatHistoryDirty=Settings.saveLocalConversation;
  }

  // Only Repaint certifies exposure. Layout, elapsed time and old page visits cannot fire effects.
  void ObservePaintedSegment(){
   var last=conversation.LastOrDefault();
   if(last?.role!="assistant"||last.response?.plan?.segments==null)return;
   var owner=last.response;
   var cue=pendingTurnCue;
   TurnSegment part=null;
   if(stage?.line==last&&stage.clock.Part.text==pagedReply)part=stage.clock.Part;
   else if(last.text==pagedReply){
    if(cue!=null&&cue.Owner==owner&&cue.Text==pagedReply&&gesturePageIndex==replyPageIndex){
     part=owner.plan.segments.FirstOrDefault(x=>x.id==owner.plan.actionSegmentId);
     if(part!=null&&cue.paintedRevision!=replyPageRevision){
      cue.paintedRevision=replyPageRevision;
      cue.eligibleAt=Time.unscaledTime+.055f;
     }
    }else if(replyPageIndex==0)part=owner.plan.segments.FirstOrDefault();
   }
   if(part==null||!string.IsNullOrEmpty(part.paintedUtc))return;
   part.paintedUtc=DateTime.UtcNow.ToString("o");part.firstPage=replyPageIndex+1;
   chatHistoryDirty=Settings.saveLocalConversation;
  }
 }
}
