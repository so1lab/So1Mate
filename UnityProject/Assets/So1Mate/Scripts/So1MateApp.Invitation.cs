using System;
using System.Linq;
using UnityEngine;

namespace Mori {
 public sealed partial class So1MateApp {
  // One revocable lead in the current conversation. No second log or pending notification queue.
  sealed class Invitation {
   public TopicThread thread;
   public ResponseRecord turn;
   public string avatar;
   public int generation;
   public float created;
   public bool offered;
  }
  Invitation invitation;
  void DiscardConversation(){
   if(invitation?.offered==true)CancelShare();
   invitation=null;
  }
  static bool CandidateAge(float seconds)=>seconds>=90&&seconds<600;
  bool InvitationCurrent(Invitation c)=>c!=null&&c==invitation&&c.turn==c.thread.tail&&threads.Contains(c.thread)&&
   c.generation==diaryGeneration&&c.thread.persona==memory.CurrentPersonaId&&c.avatar==Settings.avatarId&&
   AllowTalkTopics&&Settings.questionNextUtc<=DateTime.UtcNow.Ticks&&!LifeQuiet&&!ListeningNow&&
   !Settings.shareAwaiting&&desktopObservation?.fullscreen!=true&&Time.realtimeSinceStartup-c.created<600&&
   !string.IsNullOrEmpty(c.thread.subject)&&!c.turn.interruptedLine;
  Invitation EligibleConversation(){
   var c=invitation;
   if(c==null)return null;
   if(!InvitationCurrent(c)||Settings.windows&&desktop.ForegroundIsMarkedGame(DesktopOperations.apps)){
    DiscardConversation();return null;
   }
   if(c.offered||!CandidateAge(Time.realtimeSinceStartup-c.created)||!ShareBudget||
      string.IsNullOrEmpty(c.turn.firstPaintUtc)||c.turn.status=="superseded"||
      !conversation.Any(l=>l.response==c.turn&&l.role=="assistant"))return null;
   return c;
  }
  void RespondToConversation(CoreEvent e,LifeShare offer,float stamp){
   var c=EligibleConversation();
   if(c==null||offer.kind!="session"||c.turn.id!=offer.conversationRef||e.life.conversationRef!=offer.conversationRef||
      offer.ticket!=e.id||!e.life.topicsEnabled||!e.life.allowTalkTopics)return;
   c.offered=true;
   if(testingShare)Debug.Log("WINDOW C decision="+offer.engagement);
   if(offer.engagement!="ask"){
    invitation=null;
    if((offer.engagement=="glance"||offer.engagement=="lean")&&contactBeat==null&&CanShowContact)
     contactBeat=new ContactBeat{source=e,kind="conversation_"+offer.engagement,start=Time.time,
      length=offer.engagement=="lean"?1.7f:1.05f,side=Mouse.x<feet.x?-1:1,weight=.72f};
    return;
   }
   var thread=c.thread;
   string basis=thread.relation=="create"?"一起构思过的作品":thread.relation=="like"?"用户明确说过喜欢的话题":"我们多次聊过的话题，未确认用户喜欢";
   var facts=new ShareFacts{kind="session",theme=thread.relation=="create"?"making":"fiction",
    interest=basis+"《"+thread.subject+"》。我自己还想多了解一点。",
    lens=offer.lens,personality=memory.CurrentPersona.SelfDescription(),topicSource=c.turn.id,
    generation=c.generation,opportunity=c};
   RequestShare(e,stamp,null,facts);
   if(!sharingNow)invitation=null;
  }
 }
}
