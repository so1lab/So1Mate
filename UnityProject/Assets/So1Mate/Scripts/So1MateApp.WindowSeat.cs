using System;
using UnityEngine;

namespace Mori {
 public sealed partial class So1MateApp {
  const float DesktopEdgeInset=95,DropSnapDistance=36,FallAcceleration=1050;
  float landingUntil,seatStarted,seatDuration;
  Vector2 seatOrigin;
  bool seatFromGrip;

  void OnApplicationFocus(bool focused){
   if(!focused&&dragging&&!handGrip&&!liftCheckRunning)EndDrag(interrupted:true);
  }

  void EndDrag(bool interrupted=false){
   if(FinishFocusEdgeGrip(interrupted))return;
   dragging=false;
   dragSway=0;
   if(!moved){
    if(interrupted)return;
    SignalGoal("touch");
    mind.Pet(persist:!desktop.IsolatedContact);
    SendContact(Observe("pat"));
    return;
   }
   SenseRelease(interrupted);
   if(!interrupted&&!TaskBusy&&Settings.windows){
    var target=desktop.WindowNearEdge(bounds=>TrySeatEdge(bounds,out var edge)&&
     Mathf.Abs(edge.y-feet.y)<=DropSnapDistance&&feet.x>=edge.xMin+18&&feet.x<=edge.xMax-18);
    if(target.Handle!=IntPtr.Zero&&TrySeatEdge(target.Bounds,out var edge)){
     StartWindowSeat(target.Handle,target.Title,edge,feet.x,fromGrip:true);
     return;
    }
   }
   StartFall("松手后落下。",Mathf.Clamp(dragFollowVelocity.y,-105,270));
  }

  bool TrySeatEdge(Rect bounds,out Rect edge){
   edge=new Rect(bounds.x/Scale,(Screen.height-bounds.y)/Scale,bounds.width/Scale,1);
   float left=Mathf.Max(edge.xMin+18,DesktopEdgeInset);
   float right=Mathf.Min(edge.xMax-18,W-DesktopEdgeInset);
   return edge.y>=165&&edge.y<=Ground()-12&&right-left>=40;
  }

  void RequestPerch(){
   if(!Settings.windows){Say("请先在「管理 · 能力」开启窗口能力。");return;}
   if(TaskBusy||dragging||avatarLoading||mind.State=="Fall"){Say("等我站稳或完成手上的事再去窗边。");return;}
   if(!overlay){
    StartWindowSeat(IntPtr.Zero,"展示台里的模拟窗口",new Rect(430,500,390,16),625);
    return;
   }
   if(!desktop.RefreshTarget()||!TrySeatEdge(desktop.LastExternal.Bounds,out var edge)){
    Say("先选中一个窗口，将上沿放在屏幕内并留出坐下的空间。",7);
    return;
   }
   var target=desktop.LastExternal;
   StartWindowSeat(target.Handle,target.Title,edge,feet.x);
  }

  void StartWindowSeat(IntPtr window,string title,Rect edge,float x,bool fromGrip=false){
   float left=Mathf.Max(edge.xMin+18,DesktopEdgeInset);
   float right=Mathf.Min(edge.xMax-18,W-DesktopEdgeInset);
   x=Mathf.Clamp(x,left,right);
   InterruptDesktopRest("坐到窗边");
   motions.Stop("坐到窗边");
   ClearSeat();
   perchedWindow=window;perchName=title;perch=edge;perched=true;placedHigh=false;
   perchFraction=(x-edge.xMin)/edge.width;
   seatOrigin=feet;
   seatStarted=Time.time;edgeDrift=0;
   seatFromGrip=fromGrip;
   goal=new Vector2(x,edge.y);
   seatDuration=fromGrip?.34f:Mathf.Clamp(.48f+Vector2.Distance(feet,goal)/3500,.48f,.76f);
   mind.Set("Perch","正坐到窗口上沿。",1000);
  }

  void TickWindowSeat(){
   if(!perched||dragging)return;
   var edge=perch;
   if(overlay&&!dailyTestSeat&&(!Settings.windows||!desktop.QueryWindow(perchedWindow,out var bounds)||!TrySeatEdge(bounds,out edge))){
    StartFall("窗口边缘不再可用，回到桌面。");return;
   }
   float x=edge.x+edge.width*perchFraction;
   if(x<DesktopEdgeInset||x>W-DesktopEdgeInset){
    StartFall("窗口移出了可停靠范围，回到桌面。");return;
   }
   SenseLedge(x-goal.x);
   perch=edge;goal=new Vector2(x,edge.y);
   float progress=Mathf.Clamp01((Time.time-seatStarted)/seatDuration);
   var approach=Vector2.Lerp(seatOrigin,goal,Mathf.SmoothStep(0,1,progress));
   float arc=seatFromGrip?14:Mathf.Clamp(32+(seatOrigin.y-goal.y)*.19f,32,136);
   approach.y-=4*progress*(1-progress)*arc;
   feet=approach;
   if(progress>=1&&mind.Reason=="正坐到窗口上沿。")
    mind.Set("Perch","坐稳了，跟着窗口一起移动。",1000);
  }

  void ClearSeat(){perched=false;perchedWindow=IntPtr.Zero;}
  void ReturnGround()=>StartFall("回到桌面。",perched?-145:0);

  void StartFall(string reason,float initialVelocity=0){
   InterruptDesktopRest(reason);
   ClearSeat();
   placedHigh=false;landingUntil=0;
   feet.x=Mathf.Clamp(feet.x,DesktopEdgeInset,W-DesktopEdgeInset);
   velocity=initialVelocity;
   mind.Set("Fall",reason,2);
  }

  void TickFall(){
   if(dragging||mind.State!="Fall")return;
   float surface=Ground(),dt=Mathf.Min(Time.deltaTime,.05f);
   feet.y=Mathf.Clamp(feet.y+velocity*dt+.5f*FallAcceleration*dt*dt,165,surface);
   velocity+=FallAcceleration*dt;
   if(feet.y<surface||velocity<0)return;
   if(!taskRunning)goal=feet;
   landingUntil=Time.time+.32f;
   mind.Set("Idle","稳稳落在桌面上。",4);
  }
 }
}
