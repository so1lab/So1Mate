using System;
using System.Linq;
using System.Collections.Generic;
using System.Threading.Tasks;
using Newtonsoft.Json;
using UnityEngine;

namespace Mori {
 public sealed partial class So1MateApp {
  sealed class BallotResult {
   public int version,revision,target,alternate,index,left,right;
   public string round,poll,reason;
  }
  // Only observations and the final anonymous votes travel to Core. No private account identifiers.
  sealed class PublicPoll {
   public string round,cells,state;
   public int steps,a,b;
   public Dictionary<string,string> positions;
  }
  object[] PublicEvidence(LocalComment[] batch){
   if(roomPort?.talking!=true)return Array.Empty<object>();
   var requested=new HashSet<string>(batch.Select(m=>m.viewer));
   return roomPort.receipts.Select(v=>(object)new{v.round,v.cells,v.state,v.steps,v.a,v.b,
    positions=v.positions.Where(z=>requested.Contains(z.Key)).ToDictionary(z=>z.Key,z=>z.Value)}).ToArray();
  }
  sealed class LivePoll {
   public AudiencePort owner;
   public string id=Guid.NewGuid().ToString("N");
   public int revision,first,second;
   public float deadline;
   public long opened;
   public int seconds;
   public List<LocalComment> votes=new();
   public Task<BallotResult> task;
   public BallotResult selected;
  }
  bool Vote(ArcadeSession a,string key,string participant,long stamp=0){
   var p=a.poll;
   if(p==null||p.task!=null||p.revision!=a.board.revision||!LiveActive||Time.unscaledTime>=p.deadline)return false;
   var existing=p.votes.FirstOrDefault(x=>x.id==participant);
   if(existing==null){
    if(p.votes.Count>=1024)return false;
    existing=new LocalComment{id=participant};p.votes.Add(existing);
   }
   if(stamp<existing.stamp)return false;
   existing.stamp=stamp;existing.at=Time.unscaledTime;existing.text=key;
   return true;
  }
  string PollNotice(ArcadeSession a){
   var p=a.poll;
   if(p==null)return Time.unscaledTime<a.voteUntil?a.voteResult:null;
   if(p.selected!=null)return "准备点 "+(p.selected.index==p.first?"A":"B");
   if(p.task!=null)return "正在核对选择";
   return "选 A 或 B  ·  "+Mathf.CeilToInt(Mathf.Max(0,p.deadline-Time.unscaledTime))+" 秒";
  }
  bool PollBoard(ArcadeSession a,float now){
   var d=a.choice;var b=a.board;var p=a.poll;
   if(d==null||b==null||b.state!="playing"||a.stage.readyAt>0)return false;
   if(p?.selected!=null)return false;
   if(!LiveActive||!InputReady||LiveLayout.hideBoard||mind.Quiet||QuietCompany){a.poll=null;return false;}
   if(p==null){
    if(a.offered||d.showVersion!=1||d.alternate<0||!(d.window>=2&&d.window<=15))return false;
    if(a.ownsVoice||a.audience.phase!=null)return false;
    a.offered=true;
    if(d.alternate>=25||d.index==d.alternate||b.cells[d.alternate]!='?'||a.stage.marked.Contains(d.alternate))return false;
    p=a.poll=new LivePoll{owner=roomPort?.talking==true?roomPort:null,first=d.index,second=d.alternate,revision=b.revision,seconds=Mathf.RoundToInt(d.window),opened=DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),deadline=now+d.window};
    Debug.Log($"SHOW offer game={arcadeNumber} rev={p.revision} A={p.first} B={p.second} risk={d.risk}");
   }
   if(p.task==null){
    if(now<p.deadline)return true;
    var msg=JsonConvert.SerializeObject(new{board=b,roomVersion=2,ballotSeconds=p.seconds,live=true,target=p.first,alternate=p.second,poll=p.id,
     comments=p.votes.Select(v=>new{v.id,v.text,poll=p.id,age=p.deadline-v.at}).ToArray()});
    var token=a.game.Token;var exe=WorkerCall.CorePath;
    p.task=Task.Run(()=>JsonConvert.DeserializeObject<BallotResult>(WorkerCall.Run(exe,"--arcade-ballot-v1",msg,2500,token)),token);
    return true;
   }
   if(!p.task.IsCompleted)return true;
   try{
    var r=p.task.GetAwaiter().GetResult();
    if(r==null||r.version!=1||r.round!=b.round||r.poll!=p.id||r.revision!=p.revision||p.revision!=b.revision||
       r.target!=d.index||r.target!=p.first||r.alternate!=p.second||(r.index!=p.first&&r.index!=p.second)||
       b.cells[r.index]!='?'||a.stage.marked.Contains(r.index)||r.left<0||r.right<0||r.left+r.right!=p.votes.Count||
       r.reason is not ("adopt" or "agree" or "tie" or "alone"))throw new InvalidOperationException();
    p.selected=r;d.index=r.index;d.compare=-1;d.hesitate=0;a.stage.decided=now;
    a.until=now+.62f;
    Debug.Log($"SHOW plan game={arcadeNumber} rev={b.revision} A={r.left} B={r.right} reason={r.reason} initial={p.first} pick={d.index}");
   }catch(Exception ex){
    a.poll=null;Debug.LogWarning("SHOW ballot discarded "+ex.GetType().Name);
   }
   return false;
  }
  void ObserveVote(ArcadeSession a,ArcadeBoard b){
   var p=a.poll;a.poll=null;
   if(roomPort?.talking==true)foreach(var v in roomPort.receipts)
    if(v.round==b.round){v.state=b.state;v.cells=b.cells;}
   var r=p?.selected;
   if(r==null||r.round!=b.round||r.revision+1!=b.revision||b.last!=r.index)return;
   var h=ArcadeRecord(a,"choice");
   if(roomPort?.talking==true&&p.owner==roomPort&&p.votes.Count>0){
    var queue=roomPort.receipts;
    queue.Enqueue(new PublicPoll{round=b.round,steps=b.revision,cells=b.cells,state=b.state,a=p.first,b=p.second,
     positions=p.votes.ToDictionary(v=>v.id,v=>v.text)});
    while(queue.Count>12)queue.Dequeue();
   }
   h.votesA=r.left;h.votesB=r.right;
   h.changed=b.last!=p.first;h.reason=r.reason;h.side=h.changed?"B":"A";h.outcome=b.state=="lost"?"踩雷":"安全";
   a.voteResult=(h.reason=="adopt"?"听劝选 B":h.reason=="agree"?"多数选 A":h.reason=="tie"?"平票选 A":"自己选 A")+" · "+h.outcome;
   a.voteUntil=Time.unscaledTime+2.4f;
   Debug.Log($"SHOW actual game={arcadeNumber} rev={b.revision} last={b.last} side={h.side} changed={h.changed} reason={h.reason} outcome={h.outcome}");
  }

  // Only an acknowledged voice or an actually displayed caption becomes first-person evidence.
  void TrackArcadeLine(ArcadeSession a,ArcadeReceipt record,string text,string hook){
   if(record==null||string.IsNullOrWhiteSpace(text))return;
   if(a.ownsVoice){a.pendingLine=record;a.pendingWords=text;a.pendingHook=hook;}
   else if(roomMute||speechPlayer?.options.speechEnabled!=true||!MaySpeak||speechPlayer.options.speechVolume==0){
    record.text=text;record.hook=hook;a.liveSpoke=Time.unscaledTime;SaveFanEvidence(a,record);
   }
  }
  void ConfirmArcadeLine(string state,int played,int total){
   var a=arcade;
   if(a?.pendingLine==null)return;
   var rec=a.pendingLine;a.pendingLine=null;
   if(state=="completed"&&played>0){
    if(total>0&&played>=total)AudienceDelivered(a,rec,a.pendingWords,true);
    rec.text=a.pendingWords;rec.hook=a.pendingHook;SaveFanEvidence(a,rec);
    a.liveSpoke=Time.unscaledTime;
   }
   if(desktop.IsolatedContact)Debug.Log($"SHOW delivered game={arcadeNumber} rev={rec.steps} kind={rec.kind} state={state} samples={played} hook={rec.hook} quote={rec.quote} text={rec.text}");
   if(state!="completed"||played<=0){a.air=null;a.airCatch=false;}
   else if(a.air!=null){
    a.until=Mathf.Max(a.until,Time.unscaledTime+a.air.linger);
    if(a.audience.phase=="reply")a.audience.until=Mathf.Max(a.audience.until,Time.unscaledTime+a.air.linger);
   }
   a.pendingWords=a.pendingHook=null;
  }
 }
}
