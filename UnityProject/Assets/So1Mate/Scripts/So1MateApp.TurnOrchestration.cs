using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Mori {
 public sealed partial class So1MateApp {
  // A turn owns its semantic segments and channel receipts. Layout only signals exposure.
  static TurnPlan BuildTurnPlan(string text,PerformanceDraft draft=null,string legacyAnchor=null,int sentence=0,
   string action=null,string expression=null,bool stayStill=false) {
   var segments=new List<TurnSegment>();
   string cue=null;
   bool structured=draft?.version==1&&draft.segments!=null&&draft.segments.Length is >0 and <=12&&
    draft.segments.All(s=>s!=null&&!string.IsNullOrWhiteSpace(s.id)&&s.id.Length<=24&&!string.IsNullOrWhiteSpace(s.text))&&
    draft.segments.Select(s=>s.id).Distinct(StringComparer.Ordinal).Count()==draft.segments.Length&&
    string.Concat(draft.segments.Select(s=>s.text)).Trim()==text;
   if(structured){
    segments.AddRange(draft.segments.Select(s=>new TurnSegment{id=s.id,text=s.text}));
    if(segments.Any(s=>s.id==draft.actionSegmentId))cue=draft.actionSegmentId;
   }else{
    int split=0;
    string anchor=legacyAnchor?.Trim();
    if(!string.IsNullOrEmpty(anchor)&&anchor.Length is >=2 and <=32){
     int match=text.IndexOf(anchor,StringComparison.Ordinal);
     if(match>0&&text.IndexOf(anchor,match+anchor.Length,StringComparison.Ordinal)<0)
      split=text.LastIndexOfAny(new[]{'。','！','？','!','?','\n'},match-1)+1;
    }
    if(split>0&&split<text.Length){
     segments.Add(new TurnSegment{id="s1",text=text[..split]});
     segments.Add(new TurnSegment{id="s2",text=text[split..]});cue="s2";
    }else segments.Add(new TurnSegment{id="s1",text=text});
   }
   // The user's positional instruction takes priority over either wire format.
   if(sentence!=0){
    int split=SentenceActionStart(text,sentence);
    if(split>0&&split<text.Length){
     int boundary=0;
     cue=null;
     for(int i=0;i<segments.Count;i++){
      int end=boundary+segments[i].text.Length;
      if(split>=boundary&&split<end){
       var part=segments[i];
       if(boundary==split&&i>0)cue=part.id;
       else{
        cue="host-cue";while(segments.Exists(item=>item.id==cue))cue+="-";
        int cut=split-boundary;
        segments[i]=new TurnSegment{id=part.id,text=part.text[..cut]};
        segments.Insert(i+1,new TurnSegment{id=cue,text=part.text[cut..]});
       }
       break;
      }
      boundary=end;
     }
    }else cue=split==0?segments[0].id:null;
   }
   return new TurnPlan{version=1,segments=segments.ToArray(),actionId=action,expressionId=expression,
    actionSegmentId=action==null?null:cue??(sentence==0?segments[0].id:null),stayStill=stayStill};
  }

  internal static void RecordTurnEffect(ResponseRecord owner,string channel,string target,string state,string detail=null,string segmentId=null,string variant=null){
   if(owner==null||string.IsNullOrEmpty(target)||state=="none")return;
   if(owner.effects==null)owner.effects=new List<TurnEffect>();
   // Same gesture in two segments is two effects. Re-delivery of one segment is idempotent.
   var item=owner.effects.Find(r=>r.channel==channel&&r.target==target&&r.segmentId==segmentId);
   if(item==null&&segmentId!=null)item=owner.effects.Find(r=>r.channel==channel&&r.target==target&&r.segmentId==null);
   if(item==null){
    item=new TurnEffect{traceId=owner.traceId??owner.id,parentId=owner.id,id=owner.id+"/"+channel+"/"+target+"/"+owner.effects.Count,channel=channel,target=target,segmentId=segmentId};
    owner.effects.Add(item);
   }
   if(item.state is "completed" or "interrupted" or "failed" or "skipped" or "succeeded" or "cancelled" or "timed_out" or "arrived")return;
   item.state=state;item.detail=detail;
   if(variant!=null)item.variantId=variant;
   if(item.segmentId==null)item.segmentId=segmentId;
   string now=DateTime.UtcNow.ToString("o");
   if(state is "queued" or "loading" or "scheduled")item.preparedUtc??=now;
   if(state is "started" or "shown" or "running")item.startedUtc??=now;
   if(state is "completed" or "interrupted" or "failed" or "skipped" or "succeeded" or "cancelled" or "timed_out" or "arrived" or "shown")
    item.endedUtc??=now;
  }

  static BodyContract BodyGoal(string condition,string target,string substitution,string basis)=>
   new BodyContract{successCondition=condition,requestedTarget=target,substitution=substitution,basis=basis};

  static void AttachTurnPlan(ResponseRecord owner,TurnPlan plan){
   plan.body=owner.pendingBody??owner.plan?.body;
   owner.plan=plan;plan.goal=owner.goal;plan.delivery=owner.delivery;plan.operationId=owner.operationId;
   if(owner.effects!=null&&plan.actionSegmentId!=null)
    foreach(var item in owner.effects.Where(item=>item.channel=="action"&&item.segmentId==null))
     item.segmentId=plan.actionSegmentId;
  }

  sealed class TurnPlayback {
   internal readonly ResponseRecord Owner;
   internal readonly GesturePlan Candidates;
   internal readonly string Text,Prompt;
   internal readonly int Split;
   internal int paintedRevision=-1;
   internal float eligibleAt;
   internal TurnPlayback(ResponseRecord owner,GesturePlan candidates,string text,int split,string prompt){
    Owner=owner;Candidates=candidates;Text=text;Split=split;Prompt=prompt;
   }
  }

  bool TryQueueTurnCue(TurnPlayback turn) {
   if(turn.Split<0||turn.Candidates==null||holdDialoguePose||ListeningNow||!DesktopChatVisible||
     (!Settings.connection.desktopBubble&&!DesktopEngaged))return false;
   pendingTurnCue=turn;
   pagedReply=null; // Identical consecutive replies still need a fresh layout and exposure.
   SetGestureReceipt(turn.Owner,"queued");
   return true;
  }

  void PlayTurnCue(ChatHud hud){
   var turn=pendingTurnCue;
   if(turn==null||!hud.replyPage||hud.question!=null||!pagedDesktopReply||pagedReply!=turn.Text||
     gesturePageIndex<0||replyPageIndex!=gesturePageIndex)return;
   if(turn.paintedRevision!=replyPageRevision||Time.unscaledTime<turn.eligibleAt)return;
   if(Voicing(turn.Owner)&&!speechPlayer.CueReady)return;
   pendingTurnCue=null; // A page revisited by the user cannot start the cue twice.
   turn.Owner.actionPage=replyPageIndex+1;
   DispatchTurnCue(turn);
  }

  void DispatchTurnCue(TurnPlayback turn){
   if(turn.Owner!=currentResponse||holdDialoguePose||ListeningNow||carrying||
      turn.Owner.personaId!=memory.CurrentPersonaId||turn.Candidates?.epoch!=bodyEpoch||
      turn.Candidates.avatarRevision!=gestureAvatarRevision){
    SetGestureReceipt(turn.Owner,"skipped","stale_cue");return;
   }
   var plan=turn.Owner.plan;
   var candidates=turn.Candidates;
   string action=plan.actionSegmentId==null?null:plan.actionId;
   var planned=candidates.actions.Find(item=>item.id==action)?.variant;
   if(action!=null&&planned!=null&&planned.posture!=CatalogPosture){
    candidates=PlanGestures(turn.Prompt??"");
    action=plan.body?.substitution=="none"?null:ResolveCatalogMotion(candidates,planned.intent??plan.actionIntent)?.id;
    if(action==null&&plan.body?.substitution=="any_ready")action=AvailablePerformance(candidates)?.id;
   }
   if(action!=null&&plan.body?.substitution=="same_intent"&&
      candidates.actions.Find(item=>item.id==action)?.variant?.intent!=plan.body.requestedTarget)
    action=ResolveCatalogMotion(candidates,plan.body.requestedTarget)?.id;
   if(action==null&&plan.actionId!=null&&turn.Owner.actionResult!="skipped")SetGestureReceipt(turn.Owner,"skipped","variant_unavailable");
   ApplyChatGesture(candidates,plan.expressionId,action);
  }
 }
}
