using UnityEngine;
namespace Mori {
 public sealed partial class So1MateApp {
  AffectView latestAffect;
  AffectView Feeling=>emotionCore?.AffectiveState==true&&emotionCore.Ready&&latestAffect?.persona==memory.CurrentPersonaId?latestAffect:null;
  void ReceiveFeeling(CoreEvent e,AffectView info){
   if(!Current(e)||e.persona!=info.persona||string.IsNullOrEmpty(info.mode))return;
   latestAffect=info;
   if(CurrentLifeView!=null)lifeSnapshot.affect=info;
  }
  string FeelingForChat(){
   var v=Feeling;
   if(v==null)return null;
   // The model sees an interpretation, not persistence keys or raw psychological scores.
   return v.feeling+(string.IsNullOrEmpty(v.source)?"":"，"+v.source)+
    (v.fatigue>.65f?"，精力偏低":"")+(v.attachment>.55f&&v.security>.6f?"，和对方相处很自在":"");
  }
  void AcceptDialogueFeeling(ConversationTurn turn,ConversationReply reply){
   var v=Feeling;
   if(v==null||reply.feelingEvent is not ("repair" or "compare" or "praise" or "celebrate")||
      string.IsNullOrWhiteSpace(reply.feelingQuote)||!turn.Prompt.Contains(reply.feelingQuote))return;
   var context=JsonUtility.FromJson<ChatContext>(turn.Context);
   if(context==null||context.personaTrial||context.selfPersonaId!=v.persona||context.feelingVersion!=v.revision)return;
   var ev=Observe("feeling");ev.selection=reply.feelingEvent;ev.affectRevision=v.revision;
   int generation=diaryGeneration;
   emotionCore.Send(ev,r=>DiarySocial(ev,r,v.revision,reply,generation));
  }
  float feelingBlend;
  string feelingFace,feelingFaceModel;
  int feelingFaceVersion=-1;
  void ApplyFeeling(ref ContactPose pose){
   var v=Feeling;
   if(v==null||!CanShowContact||contactBeat!=null||expressionPlayback.ActiveId!=null||mind.State!="Idle"||
      Time.unscaledTime<desktopReplyUntil||living?.choice.kind is "listen" or "observe"){
    feelingBlend=0;return;
   }
   // Low-amplitude idle cues only. Never take the arms, a task or a dialogue slot.
   float unrest=Mathf.Max(v.irritation,v.jealousy);
   feelingBlend=Mathf.MoveTowards(feelingBlend,unrest,Time.deltaTime*.72f);
   if(feelingBlend>.05f){
    if(feelingFaceModel!=Settings.avatarId||feelingFaceVersion!=gestureAvatarRevision){
     feelingFaceModel=Settings.avatarId;feelingFaceVersion=gestureAvatarRevision;
     feelingFace=ContactFace("pout");
    }
    pose.face=feelingFace;pose.weight=Mathf.Min(.52f,feelingBlend*.65f);
    pose.lean=feelingBlend*3.2f;pose.dip=-1.8f*feelingBlend;
   }else{
    pose.smile=Mathf.Max(0,v.pleasure-.54f)*.72f;
    pose.dip=Mathf.Max(0,v.fatigue-.64f)*5;
   }
  }
 }
}
