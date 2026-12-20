using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Mori {
 public sealed partial class So1MateApp {
  BondView Bond=>emotionCore?.BondLearning==true&&emotionCore.Ready?CurrentLifeView?.bond:null;
  bool ChatBond=>Bond!=null&&Settings.connection?.includeMemory==true;
  string BondSummary(){
   if(!ChatBond||Bond.items==null)return null;
   var notes=new List<string>();
   foreach(var item in Bond.items){
    if(item.direction==0)continue;
    notes.Add((item.confirmed?"用户明确的偏好":"不确定的观察，仅调整分寸")+" · "+item.title+" · "+item.summary);
   }
   return string.Join(" / ",notes);
  }
  void SendBond(string origin,string key,string outcome,int revision,float seconds=0,string ticket=null,string bridge=null){
   var e=Observe("bond",origin);
   e.text=key;e.outcome=outcome;e.bondRevision=revision;e.duration=seconds;e.topicTicket=ticket;e.topicBridge=bridge;
   emotionCore.Send(e,r=>AcceptLifeView(e,r));
  }
  void ObserveBond(string outcome,string id,float seconds=0){
   if(Bond==null||Bond.paused)return;
   SendBond("observed",id,outcome,Bond.revision,seconds);
  }
  string EditBond(ControlRequest req){
   var b=Bond;
   if(b?.items==null||req.id!=memory.CurrentPersonaId||req.bondRevision!=b.revision)
    throw new InvalidOperationException("相处印象刚有变化，请刷新后再试。");
   bool all=req.extra is "pause" or "resume" or "reset";
   if(!all&&(!b.items.Any(i=>i.key==req.text&&(req.extra=="forget"||!string.IsNullOrEmpty(i.positive)))||
      req.extra is not ("more" or "less" or "forget")))throw new InvalidOperationException("这条印象已变化，请刷新。");
   CancelShare();ClearShareObservation();
   if(req.extra=="reset"||req.extra=="forget"&&req.text=="banter")ClearRelationship(req.extra!="reset");
   SendBond("manager",req.text,req.extra,b.revision);
   return "已提交，更新后的印象会显示在这里。";
  }

  // A reply can only attach to the first turn following a visible share on this desktop.
  string openSharePersona,openShareKind,openShareAvatar,shareTurn,openTopicTicket;
  float shareOpened;
  void ClearShareObservation(){openSharePersona=openShareKind=openShareAvatar=shareTurn=openTopicTicket=null;}
  void MarkShownShare(string kind,string ticket=null){
   ClearShareObservation();
   if(!ChatBond||Bond.paused||!ShareDesktop())return;
   openSharePersona=memory.CurrentPersonaId;openShareAvatar=Settings.avatarId;
   openShareKind=kind;openTopicTicket=ticket;shareOpened=Time.realtimeSinceStartup;
  }
  string ShareTopic=>openSharePersona==memory.CurrentPersonaId&&openShareAvatar==Settings.avatarId&&
    shareTurn!=null&&shareTurn==currentResponse?.id?openShareKind:null;
  void TrackShareAnswer(bool talking=false){
   if(openShareKind==null)return;
   var age=Time.realtimeSinceStartup-shareOpened;
   if(!ChatBond||Bond.paused||!Settings.shareLife||openSharePersona!=memory.CurrentPersonaId||
      openShareAvatar!=Settings.avatarId||age>220||!ShareDesktop()){
    ClearShareObservation();return;
   }
   if(talking){
    if(shareTurn!=null||age>120)ClearShareObservation();
    else shareTurn=currentResponse?.id;
    return;
   }
   if(shareTurn!=null)return;
   if(LifeQuiet||!Settings.shareAwaiting||desktopObservation==null||desktopObservation.fullscreen||
      desktopObservation.reading||desktopObservation.idleSeconds>=180||desktopObservation.idleSeconds<0||
      Settings.windows&&desktop.ForegroundIsMarkedGame(DesktopOperations.apps)){
    ClearShareObservation();return;
   }
   // No reply is unknown. The existing shareAwaiting gate still prevents a follow-up.
   if(age>=120)ClearShareObservation();
  }
  static bool SupportedQuote(string prompt,string quote,int min)=>!string.IsNullOrWhiteSpace(quote)&&
   quote.Trim().Length>=min&&quote.Length<=120&&prompt.Contains(quote);
  void LearnBond(ConversationTurn turn,ConversationReply reply){
   if(!ChatBond||Bond.paused||turn.Test||turn.AfterChoice||turn.Prompt.StartsWith(AttachmentMarker,StringComparison.Ordinal))return;
   var c=JsonUtility.FromJson<ChatContext>(turn.Context);
   if(c==null||c.personaTrial||!c.learnBond||c.selfPersonaId!=memory.CurrentPersonaId||c.bondVersion!=Bond.revision)return;
   var edits=new HashSet<string>();
   int version=c.bondVersion;
   if(reply.bondFeedback!=null)foreach(var edit in reply.bondFeedback){
    if(edits.Count>=3||edit==null||edit.direction is not ("more" or "less")||
      !SupportedQuote(turn.Prompt,edit.quote,4)||!Bond.items.Any(i=>i.key==edit.key&&!string.IsNullOrEmpty(i.positive))||
      !edits.Add(edit.key))continue;
    SendBond("chat",edit.key,edit.direction,version++);
   }
   if(ShareTopic!=null&&ShareTopic==c.shareTopic&&SupportedQuote(turn.Prompt,reply.shareReplyQuote,2)&&edits.Count==0)
    SendBond("observed",ShareTopic,"engaged",Bond.revision,Time.realtimeSinceStartup-shareOpened,
     TopicsEnabled?openTopicTicket:null,SupportedQuote(reply.shareReplyQuote,reply.topicBridge,1)?reply.topicBridge:null);
   else ObserveBond("conversation",null);
   ClearShareObservation();
  }
 }
}
