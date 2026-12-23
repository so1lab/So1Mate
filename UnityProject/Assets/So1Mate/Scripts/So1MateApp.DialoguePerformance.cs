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
   bool preserveSeat=seatReached&&!seatLeaving&&conversationSeat!=null;
   if(!preserveSeat)EndListeningSession();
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
   if(!preserveSeat&&activeDesktopRest!=null)InterruptDesktopRest("用户要求停下动作");
   if(mind.State=="Sleep")mind.Set("Idle","按你的意思先停住。",4);
   QuietQueries();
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

  float attendStarted,attendUntil;
  string waitingPose;
  void BeginAttention(){
   waitingPose=null;
   PresenceSubmitted();
   attendStarted=Time.unscaledTime;
   attendUntil=attendStarted+(emotionCore?.Ready==true?emotionCore.AttendMs:0)*.001f;
  }
  bool LiveAttention=>attendUntil>attendStarted&&!Settings.focus&&!QuietCompany&&!holdDialoguePose&&
   !carrying&&!avatarLoading&&stage==null&&nearScene==null&&CanNod;
  float WaitingAttention(){
   if(!LiveAttention)return 1;
   float elapsed=Time.unscaledTime-attendUntil;
   if(elapsed<0)return -1;
   float returnToUser=Mathf.SmoothStep(0,1,Mathf.Clamp01((elapsed-1.06f)/.43f));
   if(waitingPose=="soft")return -.62f;
   if(waitingPose=="ready")return -.73f;
   float consider=waitingPose=="consider"?.74f:.52f;
   return Mathf.Lerp(consider,-.38f,returnToUser);
  }
  string DialogueAttentionPhase=>holdDialoguePose?"still":
   !CanNod||seatedGesture!=SeatedGesture.None||dialogueNodUntil>Time.time?"idle":
   ListeningNow?"listening":DesktopWaiting?"thinking":desktopEditing||Time.unscaledTime<chatAttentionUntil?"listening":"idle";

  void UpdateDialoguePerformance(){
   if(seatedGesture!=SeatedGesture.None){
    if(!CanUseSeatedGesture)EndSeatedGesture("interrupted");
    else if(Time.time>=SeatedGestureEnd)
     EndSeatedGesture(seatedGestureOwner?.actionResult=="started"?"completed":"skipped");
   }
   if(PresenceEnabled)TickPresence();
   else{
   float target=DialogueAttentionPhase switch{"thinking"=>WaitingAttention(),"listening"=>-1,_=>0};
   if(LiveAttention&&Time.unscaledTime<attendUntil&&!ListeningNow&&DesktopWaiting)target=-1;
   dialogueAttention=holdDialoguePose?0:Mathf.MoveTowards(dialogueAttention,target,Time.unscaledDeltaTime*(target<0?7f:4.8f));
   }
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

  void InterruptBodyChannels(string reason,long started=0){
   MarkInterruption(stage?.owner??dailyOwner??pendingTurnCue?.Owner??activeDialogueClip??seatedGestureOwner??dialogueNodOwner??dialogueWalk?.response??(session.WaitingForReply?currentResponse:null),reason,started);
   EndDaily("interrupted");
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
   SetGestureReceipt(pendingTurnCue.Owner,"skipped",reason);
   pendingTurnCue=null;
  }

  static readonly Regex StalePause=new Regex(@"(?:^|(?<=[，,。！？；]))\s*我(?:就|先)?(?:不动(?:了)?|先停在这[儿里])(?:[，,。]|$)");
  static string WithoutStalePause(string text){
   string line=StalePause.Replace(text,"").Trim();
   return string.IsNullOrWhiteSpace(line)?"好呀。":line;
  }

  static int RequestedActionSentence(string prompt){
   var clauses=Regex.Matches(prompt??"",@"最后一句|第\s*([一二两三四五六七八九1-9])\s*句");
   if(clauses.Count==0)return 0;
   // Attach the ordinal to the gesture clause, not to an earlier spoken instruction.
   var m=clauses[clauses.Count-1];
   for(int i=0;i<clauses.Count;i++){
    int start=clauses[i].Index+clauses[i].Length;
    int end=i+1<clauses.Count?clauses[i+1].Index:prompt.Length;
    string clause=prompt.Substring(start,end-start).TrimStart(' ','再','才','时','候','，',',','：',':');
    if(RequestedSpokenAction(clause)!=null){m=clauses[i];break;}
   }
   if(!m.Groups[1].Success)return -1;
   char n=m.Groups[1].Value[0];
   return n=='两'?2:n>='1'&&n<='9'?n-'0':"一二三四五六七八九".IndexOf(n)+1;
  }
  // A model may deliver two short independent beats separated by a comma.
  // Promote a safe clause boundary, preserving all words. Never split decimals or quoted material.
  static string AlignDialogueClauses(string text,int sentence){
   if(string.IsNullOrEmpty(text)||sentence!=2||SentenceActionStart(text,2)>=0||text.Length>88||
      text.IndexOfAny(new[]{'“','”','"','「','」','《','》','（','）','(',')'})>=0)return text;
   int seam=-1;
   for(int i=1;i<text.Length-1;i++){
    if("，；;,".IndexOf(text[i])<0)continue;
    if(seam>=0||char.IsDigit(text[i-1])&&char.IsDigit(text[i+1]))return text;
    seam=i;
   }
   if(seam<2||text[..seam].Trim().Length<2||text[(seam+1)..].Trim(' ','。','！','？','!','?').Length<2)return text;
   return text[..seam]+"。"+text[(seam+1)..];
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
   return sentence<0?(start<0&&text.Length>0?0:start):-1;
  }

 }
}
