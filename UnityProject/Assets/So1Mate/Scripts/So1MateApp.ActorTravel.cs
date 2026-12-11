using System;
using System.Collections;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine;
namespace Mori {
 public sealed partial class So1MateApp {
  const string PeerMove="move.peer";
  ResponseRecord PeerReferent=>!Settings.windows?null:conversation.LastOrDefault(l=>l.personaId==memory.CurrentPersonaId&&!string.IsNullOrEmpty(l.response?.actorRef))?.response;
  void BindPeer(ResponseRecord row,ActorDescription peer,string alias){
   if(row==null||peer==null||!Settings.windows)return;
   row.actorRef="dsh:"+peer.id;row.actorName=peer.name;row.actorAlias=alias;
  }
  [Serializable] sealed class TalkTarget { public string id,name,alias,source,lastWords,previousStance; }
  TalkTarget ConversationTarget(){
   var r=PeerReferent;
   if(r==null)return null;
   var line=conversation.LastOrDefault(l=>l.role=="assistant"&&l.personaId==memory.CurrentPersonaId&&l.response?.id==r.id);
   var stance=conversation.LastOrDefault(l=>l.role=="assistant"&&l.personaId==memory.CurrentPersonaId&&l.response?.actorRef==r.actorRef&&
    (l.response.actorStanceKind is "affect" or "preference")&&!string.IsNullOrEmpty(l.response.actorStanceQuote)&&l.text.Contains(l.response.actorStanceQuote));
   return new TalkTarget{previousStance=stance?.response.actorStanceQuote,id=r.actorRef,name=r.actorName,alias=r.actorAlias,source="previous_dialogue",lastWords=line?.text};
  }
  bool CanTravelToActor=>overlay&&Settings.windows&&!Settings.focus&&!FocusEdgeHidesChat&&!dragging&&!avatarLoading&&
   !controlsVisible&&!TaskBusy&&!carrying&&!QuestionPinned&&!DesktopObservationQuiet&&!holdDialoguePose&&
   mind.State!="Fall"&&!motions.ManualBusy&&activeDesktopRest==null;
  Task<int[]> ReadSprite(long hwnd){
   return Task.Run(()=>{
    using var proc=System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(ManagerPath,"--peer-sprite "+hwnd){
     UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true});
    var output=proc.StandardOutput.ReadToEndAsync();
    if(!proc.WaitForExit(2200)){proc.Kill();return null;}
    var fields=output.GetAwaiter().GetResult().Trim().Split(' ');
    var rect=new int[4];
    if(fields.Length!=4)return null;
    for(int i=0;i<4;i++)if(!int.TryParse(fields[i],out rect[i]))return null;
    return rect;
   });
  }

  bool RouteActorMove(ConversationReply reply,GesturePlan plan,string prompt){
   if(reply.bodyRequest!="move"&&reply.moveId!=PeerMove)return false;
   var referent=PeerReferent;
   if(string.IsNullOrEmpty(reply.targetActor)&&reply.moveId!=PeerMove&&reply.moveDirection!="peer")return false;
   var owner=currentResponse;
   if(referent==null||(!string.IsNullOrEmpty(reply.targetActor)&&reply.targetActor!=referent.actorRef)){
    PublishBodyResult("我还不能确定你指的是哪位同伴。","本机 · 同伴移动");return true;
   }
   owner.actorRef=referent.actorRef;owner.actorName=referent.actorName;owner.actorAlias=referent.actorAlias;
   owner.goal="到同伴身边";owner.pendingBody=BodyGoal("arrive_beside_actor",owner.actorRef,"none","user_request");
   if(plan==null||plan.epoch!=bodyEpoch||StayPut.IsMatch(prompt)||!CanTravelToActor){
    owner.movementReason="body_unavailable";SetDialogueWalkReceipt(owner,PeerMove,"skipped",feet.x,feet.x);
    PublishBodyResult("我现在走不开，先不动。","本机 · 同伴移动");return true;
   }
   SetDialogueWalkReceipt(owner,PeerMove,"locating",feet.x,feet.x);
   StartCoroutine(TravelToActor(owner,bodyEpoch));return true;
  }
  IEnumerator TravelToActor(ResponseRecord owner,int epoch){
   DialogueWalk trip=null;float from=feet.x;long handle=0;
   int side=0;float deadline=Time.unscaledTime+35;
   while(currentResponse==owner&&epoch==bodyEpoch&&CanTravelToActor&&Time.unscaledTime<deadline){
    var handles=new System.Collections.Generic.List<long>();var wins=desktop.ReadCompanionWindows(handles);
    var peer=ReadSingleDshPeer();
    if(wins==null||handles.Count!=1||peer==null||"dsh:"+peer.id!=owner.actorRef||(handle!=0&&handle!=handles[0])){
     owner.movementReason="target_unavailable";break;
    }
    handle=handles[0];
    var read=ReadSprite(handle);
    while(!read.IsCompleted)yield return null;
    if(read.IsFaulted)_=read.Exception;
    if(currentResponse!=owner||epoch!=bodyEpoch||!CanTravelToActor||(trip!=null&&dialogueWalk!=trip))break;
    var bounds=read.Status==TaskStatus.RanToCompletion?read.Result:null;
    if(bounds==null){owner.movementReason="sprite_unavailable";break;}
    var left=desktop.ToOverlay(bounds[0],bounds[1])/Scale;var right=desktop.ToOverlay(bounds[2],bounds[3])/Scale;
    float gap=Mathf.Max(26,60*pet.Root.localScale.x)+8;
    if(side==0)side=feet.x<(left.x+right.x)/2?-1:1;
    float x=side<0?left.x-gap:right.x+gap;
    if(x<DesktopEdgeInset||x>W-DesktopEdgeInset){side=-side;x=side<0?left.x-gap:right.x+gap;}
    if(x<DesktopEdgeInset||x>W-DesktopEdgeInset||right.y<165||left.y>=800||right.x<=0||left.x>=W){
     owner.movementReason="outside_workarea";break;
    }
    Vector2 destination=new Vector2(x,Mathf.Clamp(right.y-DesktopSoleLift,165,Ground()));
    owner.moveTargetX=x;owner.moveTargetY=destination.y;owner.peerBounds=bounds;
    if(Vector2.Distance(feet,destination)<=6){
     if(trip!=null)FinishDialogueWalk(true);else SetDialogueWalkReceipt(owner,PeerMove,"arrived",from,feet.x);
     owner.moveToY=feet.y;owner.movementResult="arrived";
     PublishBodyResult("到啦，我在"+peer.name+"旁边了。你看看我们俩。","本机 · 到达回执");yield break;
    }
    if(trip==null){
     ClearSeat();placedHigh=false;trip=new DialogueWalk{option=new DialogueWalkOption{id=PeerMove},response=owner,from=from,deadline=deadline};
     dialogueWalk=trip;mind.Set("Walk","正在跑向同桌的位置。",36);
     SetDialogueWalkReceipt(owner,PeerMove,"started",from,feet.x);
     PublishBodyResult("我去找同桌。","本机 · 同伴移动");
    }
    goal=destination;trip.option.target=x;
    yield return new WaitForSecondsRealtime(.28f);
    if(dialogueWalk!=trip)yield break;
   }
   if(trip!=null&&dialogueWalk==trip)FinishDialogueWalk(false,owner.movementReason??"interrupted");
   else if(trip==null&&owner.movementResult=="locating"){owner.movementReason??="interrupted";SetDialogueWalkReceipt(owner,PeerMove,"skipped",from,feet.x);}
   if(currentResponse==owner&&epoch==bodyEpoch)PublishBodyResult(owner.movementReason=="target_unavailable"?"我没有找到能对应上这位同桌的可见窗口，就先停在这里了。":
    owner.movementReason=="sprite_unavailable"?"能看到她的窗口，但没能定位她的身影。":"还没走到她身边，我先停下了。","本机 · 移动回执");
  }
 }
}