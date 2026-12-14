using System;
using System.Text.RegularExpressions;
using UnityEngine;

namespace Mori {
 internal enum SeatedGesture { None, Wave, GentleWave, Shake, Shrug, Think }

 public sealed partial class So1MateApp {
  const string SeatedWave="gesture.seated-wave";
  SeatedGesture seatedGesture;
  float seatedGestureStart,seatedGestureDuration,chatAttentionUntil,dialogueAttention;
  float SeatedGestureEnd=>seatedGestureStart+seatedGestureDuration;
  readonly System.Collections.Generic.HashSet<string> stoppedPersonas=new();
  bool holdDialoguePose {
   get=>memory!=null&&stoppedPersonas.Contains(memory.CurrentPersonaId);
   set{if(value)stoppedPersonas.Add(memory.CurrentPersonaId);else stoppedPersonas.Remove(memory.CurrentPersonaId);}
  }
  ResponseRecord seatedGestureOwner;
  TurnPlayback pendingTurnCue;
  int gesturePageIndex=-1;
  bool CanUseSeatedGesture=>perched&&mind.State=="Perch"&&CanNod&&!carrying&&Time.time>=watchReportUntil;

  bool HandleDialogueInterruption(string prompt){
   if(!DialogueInterruption.IsStop(prompt))return false;
   SignalGoal("stop");
   FinishLife("rejected","用户叫停");
   InterruptMotionPreviewForChat();
   CancelMaidPerformance("用户要求停下动作");
   if(ProtestVisible)ToggleProtest();
   holdDialoguePose=true;
   if(WaitingActivity){
    if(activity.phase=="returning"&&perched)ReturnGround();
    EndActivity("user_stop");
   }
   if(activeDesktopRest!=null)InterruptDesktopRest("用户要求停下动作");
   if(mind.State=="Sleep")mind.Set("Idle","按你的意思先停住。",4);
   QuietRunningMail();
   InterruptBodyChannels("user_stop");
   dialogueNodUntil=0;
   dialogueNodOwner=null;
   dialogueAttention=0;
   chatAttentionUntil=0;
   if(dialogueWalk!=null)FinishDialogueWalk(false,"user_stop");
   if(!TaskBusy&&activeDesktopRest==null&&motions.Busy)motions.Stop("按你的意思停下动作");
   if(mind.State is "Walk" or "Wave" or "Celebrate" or "Look")mind.Set("Idle","按你的意思先停住。",4);
   if(!expressionPlayback.Manual)expressionPlayback.Clear();
   CancelModelRequest(false);
   if(!DialogueInterruption.IsOnlyStop(prompt))return false;
   ClearQuestion();
   AddChat("user",prompt,"你");
   currentResponse.pendingBody=BodyGoal("hold_pose",null,"none","user_stop");
   currentResponse.actionResult="kept_pose";
   ShowChatLine("好，我先停在这儿。","本机 · 对话动作");
   return true;
  }

  void InterruptMotionPreviewForChat(){
   if(!motions.LoopingPreview&&(previewMotionId==null||!motions.ManualBusy))return;
   const string reason="发送消息，结束动作试播";
   if(activeDesktopRest!=null)InterruptDesktopRest(reason);
   else motions.Stop(reason);
   previewMotionId=null;
  }

  string DialogueAttentionPhase=>holdDialoguePose?"still":
   !CanNod||seatedGesture!=SeatedGesture.None||dialogueNodUntil>Time.time?"idle":
   DesktopWaiting?"thinking":desktopEditing||Time.unscaledTime<chatAttentionUntil?"listening":"idle";

  void UpdateDialoguePerformance(){
   if(seatedGesture!=SeatedGesture.None){
    if(!CanUseSeatedGesture)EndSeatedGesture("interrupted");
    else if(Time.time>=SeatedGestureEnd)
     EndSeatedGesture(seatedGestureOwner?.actionResult=="started"?"completed":"skipped");
   }
   float target=DialogueAttentionPhase switch{"thinking"=>1,"listening"=>-1,_=>0};
   dialogueAttention=holdDialoguePose?0:Mathf.MoveTowards(dialogueAttention,target,Time.unscaledDeltaTime*6);
   if(pendingTurnCue!=null&&(pendingTurnCue.Owner!=currentResponse||holdDialoguePose||
     pendingTurnCue.Candidates.avatarRevision!=gestureAvatarRevision||pendingTurnCue.Text!=desktopReply||
     Time.unscaledTime>=desktopReplyUntil))
    CancelAnchoredGesture();
  }

  bool StartSeatedGesture(ResponseRecord owner,SeatedGesture gesture){
   if(!CanUseSeatedGesture)return false;
   EndSeatedGesture("interrupted");
   if(dialogueNodOwner!=null)SetGestureReceipt(dialogueNodOwner,"interrupted");
   dialogueNodOwner=null;
   dialogueNodUntil=0;
   seatedGestureOwner=owner;
   seatedGesture=gesture;
   seatedGestureStart=Mathf.Max(Time.time,seatStarted+seatDuration);
   seatedGestureDuration=gesture switch{
    SeatedGesture.Wave=>1.55f,SeatedGesture.GentleWave=>1.24f,SeatedGesture.Shake=>1.05f,
    SeatedGesture.Shrug=>1.35f,_=>1.4f
   };
   SetGestureReceipt(owner,"loading");
   return true;
  }

  void EndSeatedGesture(string result){
   SetGestureReceipt(seatedGestureOwner,result);
   seatedGesture=SeatedGesture.None;
   seatedGestureOwner=null;
  }

  (SeatedGesture kind,float progress) SeatedGestureFrame(){
   if(seatedGesture==SeatedGesture.None||Time.time<seatedGestureStart||Time.time>=SeatedGestureEnd||!CanUseSeatedGesture)
    return default;
   float elapsed=Time.time-seatedGestureStart;
   if(elapsed>.06f&&seatedGestureOwner?.actionResult=="loading")SetGestureReceipt(seatedGestureOwner,"started");
   return (seatedGesture,elapsed/seatedGestureDuration);
  }

  void InterruptBodyChannels(string reason){
   bodyEpoch++;
   CancelAnchoredGesture(reason);
   if(activeDialogueClip!=null)SetGestureReceipt(activeDialogueClip,"interrupted",reason);
   if(seatedGestureOwner!=null)SetGestureReceipt(seatedGestureOwner,"interrupted",reason);
   EndSeatedGesture("interrupted");
   if(dialogueNodOwner!=null)SetGestureReceipt(dialogueNodOwner,"interrupted",reason);
   dialogueNodUntil=0;dialogueNodOwner=null;
  }

  void CancelAnchoredGesture(string reason="cue_expired"){
   CancelStage(reason);
   if(pendingTurnCue==null)return;
   SetGestureReceipt(pendingTurnCue.Owner,"interrupted",reason);
   pendingTurnCue=null;
  }

  static readonly Regex StalePause=new Regex(@"(?:^|(?<=[，,。！？；]))\s*我(?:就|先)?(?:不动(?:了)?|先停在这[儿里])(?:[，,。]|$)");
  static string WithoutStalePause(string text){
   string line=StalePause.Replace(text,"").Trim();
   return string.IsNullOrWhiteSpace(line)?"好呀。":line;
  }

  static int RequestedActionSentence(string prompt){
   var m=System.Text.RegularExpressions.Regex.Match(prompt??"",@"最后一句|第\s*([一二两三四五六七八九1-9])\s*句");
   if(!m.Success)return 0;
   if(!m.Groups[1].Success)return -1;
   char n=m.Groups[1].Value[0];
   return n=='两'?2:n>='1'&&n<='9'?n-'0':"一二三四五六七八九".IndexOf(n)+1;
  }
  static int SentenceActionStart(string text,int sentence){
   if(sentence==1)return 0;
   int start=-1,number=1;
   for(int i=0;i+1<text.Length;i++){
    if("。！？!?\n".IndexOf(text[i])<0)continue;
    int next=i+1;
    while(next<text.Length&&(char.IsWhiteSpace(text[next])||"。！？!?”.」』".IndexOf(text[next])>=0))next++;
    if(next>=text.Length)break;
    start=next;number++;i=next-1;
    if(number==sentence)return start;
   }
   return sentence<0?start:-1;
  }

 }
}
