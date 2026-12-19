using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Mori {
 public sealed partial class So1MateApp {
  // Session-only working set. Never save a second transcript or replay an old command.
  [Serializable] sealed class ThreadView {
   public string id,phase,origin,latest,assistant,attitude,firstReply,previousReply;
   public bool interrupted;
   public string[] corrections;
  }
  sealed class TopicThread {
   public string id,persona,origin,latest,attitude;
   public string subject,relation;
   public int discussions;
   public ResponseRecord first,tail,previous;
   public List<string> corrections=new();
   public float at;
  }
  readonly List<TopicThread> threads=new();
  ThreadView[] ThreadContext(){
   if(!Settings.connection.includeMemory||!DiaryAI)return null;
   threads.RemoveAll(x=>x.persona!=memory.CurrentPersonaId||Time.realtimeSinceStartup-x.at>1800);
   string Delivered(ResponseRecord record){
    var text=conversation.LastOrDefault(l=>l.response==record&&l.role=="assistant")?.text;
    if(string.IsNullOrWhiteSpace(text)||session.History.Any(l=>l.superseded&&l.content==text))return null;
    return Limit(text,128);
   }
   return threads.Select((x,i)=>new ThreadView{
    id=x.id,phase=i==0?"current":"paused",origin=x.origin,latest=x.latest,attitude=x.attitude,
    corrections=x.corrections.ToArray(),assistant=Delivered(x.tail),
    interrupted=x.tail?.interruptedLine==true,
    previousReply=x.previous==null||x.previous==x.first?null:Delivered(x.previous),
    firstReply=x.first==x.tail?null:Delivered(x.first)
   }).ToArray();
  }
  void AcceptThread(ConversationTurn turn,ConversationReply reply){
   var owner=currentResponse;
   if(owner==null||turn.traceId!=owner.id||!DiaryAI||!Settings.connection.includeMemory||
      owner.personaId!=memory.CurrentPersonaId||turn.AfterChoice||turn.screens!=null)return;
   if(reply.topicRelation=="drop"){
    foreach(var thread in threads.Where(x=>x.id==reply.threadId||x.subject==reply.topicSeed))thread.subject=null;
    DiscardConversation();return;
   }
   var op=reply.threadOp;
   var quote=reply.threadQuote?.Trim();
   threads.RemoveAll(x=>x.persona!=owner.personaId||Time.realtimeSinceStartup-x.at>1800);
   var link=threads.Find(x=>x.id==reply.threadId);
   if(reply.feelingEvent=="repair"||reply.exchangeMode=="settled"){
    // End the comparison, not the relationship or an unrelated unfinished task.
    foreach(var social in threads.Where(x=>x.attitude=="sparring"))social.attitude="settled";
    // Making peace is not a correction to an unrelated decision.
    if(link==null||link.attitude!="settled")return;
   }
   if(reply.answerKind is ("movement" or "gesture" or "position" or "operation" or "autonomy"))return;
   if(op is not ("open" or "resume" or "correct" or "close")||
      string.IsNullOrWhiteSpace(quote)||quote.Length>100||!turn.Prompt.Contains(quote))return;
   if(op=="open"){
    link=new TopicThread{first=owner,id=owner.id.Substring(0,12),persona=owner.personaId,origin=quote};
   }else if(link==null)return;
   owner.threadId=link.id;owner.threadOp=op;
   owner.parentId=link.tail?.id??owner.parentId;
   owner.traceId=link.tail?.traceId??owner.id;
   threads.Remove(link);
   if(invitation?.thread==link)DiscardConversation();
   if(op=="close")return;
   // A correction supersedes a detail, not every other fact from its source turn.
   if(op=="correct"||reply.isCorrection){
    if(link.corrections.Count>=4){
     // Retire stale evidence rather than revive an earlier, evicted correction.
     link.origin=null;link.first=owner;link.previous=null;link.corrections.Clear();
    }
    link.corrections.Add(quote);
   }
   if(reply.exchangeMode=="settled"||reply.feelingEvent=="repair")link.attitude="settled";
   else if(reply.feelingEvent=="compare")link.attitude="sparring";
   if(link.first!=owner&&link.tail!=null&&conversation.Any(l=>l.response==link.tail&&l.role=="assistant"))
    link.previous=link.tail;
   link.latest=quote;link.tail=owner;link.at=Time.realtimeSinceStartup;
   threads.Insert(0,link);
   if(AllowTalkTopics&&link.attitude==null&&op!="correct"&&!reply.isCorrection&&
      reply.sourceMode!="hypothesis"&&EmptyCue(reply.intent)&&EmptyCue(reply.moveId)){
    string seed=reply.topicSeed;
    if(!string.IsNullOrEmpty(seed)&&seed.Length>=2&&seed.Length<=12&&seed.All(char.IsLetter)&&
       turn.Prompt.Contains(seed)&&reply.topicRelation is "like" or "curious" or "create"&&
       (op=="open"||link.subject==null)){
     link.subject=seed;link.relation=reply.topicRelation;
    }
    if(link.subject!=null&&++link.discussions>=2&&op=="resume")
     invitation=new Invitation{thread=link,turn=owner,avatar=Settings.avatarId,created=link.at,generation=diaryGeneration};
   }
   if(threads.Count>4)threads.RemoveAt(threads.Count-1);
  }
 }
}
