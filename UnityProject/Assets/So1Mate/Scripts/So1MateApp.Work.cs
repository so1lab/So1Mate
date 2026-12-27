using System;
using UnityEngine;
namespace Mori {
 public sealed partial class So1MateApp {
  WorkDesk workDesk;
  DeskPose workPose;
  ConversationTurn notebookTurn;
  ModelProgress workCue;
  string[] workScore;
  string workBeat;
  float opening,workStart,phraseStart,lastChange;
  int deskAvatar;
  bool workBlocked;
  float releaseAt;
  System.Collections.IEnumerator StowBeforeReply(ConversationTurn owner,Action done){
   float until=Time.realtimeSinceStartup+.56f;
   while(opening>.10f&&Time.realtimeSinceStartup<until&&session.Active==owner&&!dragging)
    yield return null;
   if(session.Active==owner&&!owner.Cancellation.IsCancellationRequested)done();
  }
  void ReceiveWork(ConversationTurn owner,ModelProgress f){
   if(f.workSeq<1||string.IsNullOrEmpty(f.workBeats)||f.workBeats.Length>128||!(f.workRate>=.5f&&f.workRate<=1.6f))return;
   if(owner==notebookTurn&&workCue!=null&&f.workSeq<=workCue.workSeq)return;
   if(owner!=notebookTurn||workCue==null){
    workStart=Time.time;notebookTurn=owner;deskAvatar=gestureAvatarRevision;lastChange=-1;workBlocked=false;
   }
   workCue=f;workScore=f.workBeats.Split(' ');phraseStart=Time.time;
   if(filmingWork)Debug.Log("WORK sdk "+f.workSeq+" "+f.attention+" "+f.style+" "+f.workBeats);
  }
  void UpdateWork(bool occupied){
   if(workCue==null&&opening<=0)return;
   bool same=deskAvatar==gestureAvatarRevision;
   bool live=same&&notebookTurn!=null&&notebookTurn==session.Active&&!notebookTurn.Cancellation.IsCancellationRequested&&notebookTurn.traceId==currentResponse?.id&&modelStatusLive.pending;
   bool lifted=dragging&&moved||mind.State=="Dragged";
   bool block=!same||occupied||lifted||perched||carrying||Flicking||avatarLoading||Settings.focus||QuietCompany||holdDialoguePose||
     ListeningNow||Time.time<landingUntil||mind.State is "Fall" or "Sleep"||taskRunning||placedHigh||dailyId!=0&&pet.daily!=null;
   if(!live){notebookTurn=null;workCue=null;}
   if(block&&opening>0){
    if(!workBlocked){
     if(filmingWork)Debug.Log("WORK yield "+mind.State);
     workBlocked=true;releaseAt=Time.time;
    }
    if(lifted&&same&&Time.time-releaseAt<.18f){
     float tuck=Mathf.SmoothStep(0,1,(Time.time-releaseAt)/.18f);
     workPose.amount=Mathf.Min(workPose.amount,1-tuck);
     workPose.hinge=Mathf.Min(workPose.hinge,1-2*Mathf.Min(.5f,tuck));
     workPose.seat=Mathf.Min(workPose.seat,1-tuck);
     workPose.tap=0;workDesk.Set(workPose,false);return;
    }
    opening=0;workPose=default;workDesk?.Hide();return;
   }
   bool want=live&&!block&&stage==null&&Time.time-workStart>.32f;
   if(workBlocked&&opening>0){opening=0;workPose=default;workDesk?.Hide();}
   if(want&&opening==0){
    if(workDesk==null||!workDesk.deck||workDesk.deck.parent!=pet.Root){
     workDesk?.Hide();workDesk=new WorkDesk(pet.Root);
    }
    if(filmingWork)Debug.Log("WORK "+(workBlocked?"resume ":"start ")+workCue.attention);
    workBlocked=false;workBeat=workScore[0];lastChange=Time.time;phraseStart=Time.time;
   }
   if(!want&&opening==0)return;
   float dt=Mathf.Min(Time.deltaTime,.08f);
   opening=Mathf.MoveTowards(opening,want?1:0,dt/(want?1.22f:.56f));
   if(opening<=0){
    workDesk.Hide();workPose=default;workBlocked=false;return;
   }
   var phase=WorkDesk.Sample(opening);
   workPose.amount=phase.x;workPose.seat=phase.y;workPose.hinge=phase.z;workPose.place=phase.w;
   float now=Time.time;
   if(want){
    string next=workScore[(int)(Mathf.Max(0,now-phraseStart-1)*workCue.workRate/3.35f)%workScore.Length];
    if(workBeat!=next&&now-lastChange>1.90f&&opening>=.99f){lastChange=now;workBeat=next;}
   }
   float fade=want?Mathf.SmoothStep(0,1,Mathf.InverseLerp(.78f,1,opening)):0;
   float Ease(float v,bool active)=>Mathf.MoveTowards(v,active?fade:0,dt*(want?3.3f:7));
   float effort=workBeat=="tap"?1.2f:.88f;
   workPose.time+=dt*effort*(workCue?.workRate??1);
   workPose.tap=Ease(workPose.tap,workBeat is "tap" or "type");
   workPose.scroll=Ease(workPose.scroll,workBeat=="scroll");
   workPose.lean=Ease(workPose.lean,workBeat is "lean" or "puzzle" or "tap");
   workPose.chin=Ease(workPose.chin,workBeat is "chin" or "puzzle");
   workPose.scratch=Ease(workPose.scratch,workBeat=="scratch");
   workPose.glance=Ease(workPose.glance,workBeat=="glance"&&now-lastChange<1.38f);
   workPose.stretch=Ease(workPose.stretch,workBeat=="stretch");
   workPose.trouble=Ease(workPose.trouble,workBeat is "puzzle" or "scratch");
   workPose.scan=Ease(workPose.scan,workBeat is "scan" or "scroll");
   workPose.check=Ease(workPose.check,workCue?.attention=="check");
   workDesk.Set(workPose,!filmingWork&&speechPlayer?.options.speechEnabled==true&&speechPlayer.options.speechVolume>0);
  }
  void WorkPosture(ref Vector2 gaze,ref float nod,ref PetBody.ScreenPose body,ref ContactPose face){
   var w=workPose;if(w.amount<=0)return;
   float t=w.time;
   body.workSit=w.seat;
   body.flickYaw+=w.amount*55;
   body.bend=Mathf.Lerp(body.bend,2*w.lean-10*w.stretch+w.tap*1.1f*Mathf.Sin(t*10),w.amount);
   body.turn+=w.amount*(9*(1-w.place)-w.glance*17+2*w.scan*Mathf.Sin(t*2));
   face.lean+=w.amount*(-3+7*w.chin-5*w.glance+3*w.trouble+1.6f*Mathf.Sin(t*1.7f));
   nod=Mathf.Lerp(nod,4.5f+1.4f*w.lean+1.6f*Mathf.Sin(2.4f*t)+w.tap*.95f*Mathf.Sin(10*t)-w.glance*10-w.stretch*13+w.check*2*Mathf.Sin(6*t),w.amount);
   gaze=Vector2.Lerp(gaze,new Vector2(.32f*(1-w.place)+w.scan*.44f*Mathf.Sin(t*3.6f)-.53f*w.glance,-.74f+.94f*w.glance+.86f*w.stretch+.11f*Mathf.Cos(t*3)),w.amount);
   body.eyes=Vector2.Lerp(body.eyes,gaze*.85f,w.amount);
   face.smile=Mathf.Max(face.smile,.24f*w.glance+.16f*w.check);
   if(w.trouble>.01f){face.face=ContactFace("puzzled");face.weight=w.trouble*.7f;}
  }
 }
}
