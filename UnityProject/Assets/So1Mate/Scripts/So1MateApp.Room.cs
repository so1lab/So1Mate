using System;
using UnityEngine;

namespace Mori {
 public sealed partial class So1MateApp {
  enum RoomHit { None, Pet, Bed, Computer, Fish, Rug, Door, Lamp, Leave }
  sealed class RoomVisit {
   internal SeasideRoom house;
   internal PetBody actor;
   internal bool folded,night,pending,logged;
   internal DoorTrip trip;
   internal float arrived,angle,dusk,waveUntil,next;
   internal Vector3 pos=new Vector3(-.25f,.11f,1.55f);
   internal RoomHit target=RoomHit.Rug,hover,pressed;
   internal Vector2 press;
   internal string last;
  }
  RoomVisit room;
  static readonly Quaternion RoomView=Quaternion.AngleAxis(-19,Vector3.right)*Quaternion.AngleAxis(24,Vector3.up);
  float RoomUnit=>Mathf.Min(56,(W-28)/10.95f);
  float RoomCenter=>Mathf.Clamp(feet.x,RoomUnit*5.43f+6,W-RoomUnit*5.43f-6);
  float RoomBottom=>Mathf.Clamp(Ground()-8,568,784);
  float DoorCenter=>Mathf.Clamp(feet.x,94,W-94);
  Vector2 RoomPoint(Vector3 p){
   var px=camera3d.WorldToScreenPoint(p);
   return new Vector2(px.x/Scale,(Screen.height-px.y)/Scale);
  }
  void EnterRoom(){
   if(room!=null)return;
   if(nearScene!=null||!overlay||avatarLoading||dragging||carrying||TaskBusy||DesktopWaiting||
      Settings.focus||FocusEdgeHidesChat||mind.State=="Fall"||Time.time<landingUntil||
      desktopSession is "locked" or "suspended"||MaidPerformanceActive||ProtestVisible){
    Say("等我站稳、忙完手上的事再进小屋吧。",3);return;
   }
   var shader=Resources.Load<Shader>("So1Room");
   if(shader==null||!shader.isSupported){Say("小屋材质加载失败。");return;}
   var house=new SeasideRoom(shader);
   StopContact();CancelShare();EndActivity("回到小屋");FinishLife("interrupted","进入小屋");
   InterruptDesktopRest("进屋");InterruptBodyChannels("room");FinishDialogueWalk(false,"room");
   motions.Stop("回到小屋");requestedWalk=requestedFocusJog=false;expressionPlayback.Clear();
   SuspendDesktopEditor();controlsVisible=desktopExpanded=ringAnchored=false;ringPage=RingPage.Main;
   pressedRingButton=-1;entryUntil=desktopReplyUntil=speechUntil=0;
   if(perched||placedHigh){ClearSeat();placedHigh=false;feet.y=Ground();}
   room=new RoomVisit{actor=pet,house=house,night=DateTime.Now.Hour is >=19 or <6};
   pet.SetFacing(0);
   mind.Set("Idle","回到自己的小房间。",60);
   outsideClickWasDown=desktop.LeftButtonDown();
   StartPassage(Passage.Enter);
   RoomPose(Mouse);
  }
  void LeaveRoom(){
   var r=room;if(r==null)return;
   room=null;r.house.Dispose();
   if(r.actor==pet&&pet.Root!=null){
    ApplyAvatar(memory.Avatar(Settings.avatarId));
    pet.Root.SetPositionAndRotation(World(feet),Quaternion.identity);
    if(mind.State=="Idle")mind.Set("Idle","从小屋回到桌面。",4);
   }
   outsideClickWasDown=desktop.LeftButtonDown();
   desktopEngagedUntil=Time.unscaledTime+.6f;
   if(!string.IsNullOrEmpty(r.last))RememberEvent("activity","room","刚才在自己的小房间里"+r.last+"，后来回到了桌面。","完成");
  }
  static Vector3 RoomSpot(RoomHit hit)=>hit switch {
   RoomHit.Computer=>new Vector3(.605f,.07f,.65f),
   RoomHit.Bed=>new Vector3(-2.4f,1.03f,-1.56f),
   RoomHit.Fish=>new Vector3(1.34f,.11f,-1.95f),
   _=>new Vector3(.05f,.11f,-.88f)
  };
  static string RoomAction(RoomHit hit)=>hit switch {
   RoomHit.Computer=>"看了小电脑里的小鱼",RoomHit.Bed=>"坐在床沿打了个盹",
   RoomHit.Fish=>"在鱼缸边看了会儿鱼",_=>"在地毯上歇了一会儿"
  };
  void RoomSelect(RoomHit hit){
   var r=room;if(r==null)return;
   if(r.trip!=null)return;
   if(hit==RoomHit.Leave){StartPassage(r.folded?Passage.ExitDoor:Passage.Exit);return;}
   if(hit==RoomHit.Door){
    StartPassage(r.folded?Passage.Open:Passage.Fold);
   }else if(hit==RoomHit.Lamp)r.night=!r.night;
   else if(hit==RoomHit.Pet){r.waveUntil=Time.time+2;r.next=Mathf.Max(r.next,r.waveUntil+3);}
   else if(hit!=RoomHit.None){
    r.target=hit;r.pending=true;r.waveUntil=0;r.logged=false;
   }
  }
  Rect RoomButton(RoomHit hit){
   if(room.folded)return new Rect(DoorCenter+(hit==RoomHit.Leave?3:-78),RoomBottom-26,75,24);
   return new Rect(RoomCenter+(hit==RoomHit.Door?-119:hit==RoomHit.Lamp?-36:40),RoomBottom-26,hit==RoomHit.Lamp?69:78,24);
  }
  RoomHit RoomPick(Vector2 p){
   if(room.trip!=null){
    var h=RoomPoint(pet.HeadWorld);var b=RoomPoint(pet.Root.position);
    return new Rect(h.x-52,h.y-45,104,Mathf.Max(88,b.y-h.y+45)).Contains(p)?RoomHit.Pet:RoomHit.None;
   }
   if(RoomButton(RoomHit.Leave).Contains(p))return RoomHit.Leave;
   if(RoomButton(RoomHit.Door).Contains(p))return RoomHit.Door;
   if(!room.folded&&RoomButton(RoomHit.Lamp).Contains(p))return RoomHit.Lamp;
   if(room.folded)return new Rect(DoorCenter-58,RoomBottom-181,137,149).Contains(p)?RoomHit.Door:RoomHit.None;
   var ray=camera3d.ScreenPointToRay(new Vector3(p.x*Scale,Screen.height-p.y*Scale,0));
   var root=room.house.Root;
   var local=new Ray(root.InverseTransformPoint(ray.origin),root.InverseTransformDirection(ray.direction));
   var best=RoomHit.None;float depth=float.PositiveInfinity;
   void Test(RoomHit h,Vector3 at,Vector3 dims){
    if(new Bounds(at,dims).IntersectRay(local,out float d)&&d<depth){depth=d;best=h;}
   }
   var head=root.InverseTransformPoint(pet.HeadWorld);
   Test(RoomHit.Pet,head,Vector3.one*1.08f);
   Test(RoomHit.Pet,room.pos+Vector3.up*.67f,new Vector3(.88f,1.46f,.88f));
   Test(RoomHit.Fish,new Vector3(3.05f,1,-1.8f),new Vector3(1.78f,2,1.2f));
   Test(RoomHit.Bed,new Vector3(-2.61f,.78f,.49f),new Vector3(2.44f,1.65f,4.16f));
   Test(RoomHit.Lamp,new Vector3(3.36f,1.95f,2.13f),new Vector3(.88f,1.05f,.82f));
   Test(RoomHit.Computer,new Vector3(2.42f,1,2.06f),new Vector3(2.96f,2.36f,1.54f));
   Test(RoomHit.Door,new Vector3(Threshold.x,1.73f,2.7f),new Vector3(2.2f,3.46f,.43f));
   Test(RoomHit.Rug,new Vector3(.12f,.05f,-.87f),new Vector3(3.5f,.16f,3.5f));
   return best;
  }
  void RoomPointer(Vector2 p,bool down,bool wasDown){
   var r=room;if(r==null)return;
   r.hover=RoomPick(p);
   if(down&&!wasDown){r.pressed=r.hover;r.press=p;}
   if(r.pressed==RoomHit.Pet&&(p-r.press).sqrMagnitude>=25){
    var start=r.press;var floor=RoomPoint(pet.Root.position);
    LeaveRoom();
    feet=new Vector2(Mathf.Clamp(floor.x,90,W-90),Mathf.Clamp(floor.y,165,Ground()));
    pet.Root.position=World(feet);
    BeginDrag(start);UpdateDrag(p);if(!down)EndDrag();
    return;
   }
   if(!down&&wasDown){
    var hit=r.pressed;r.pressed=RoomHit.None;
    if(hit!=RoomHit.None&&hit==r.hover)RoomSelect(hit);
   }
  }
  bool TickRoom(Vector2 mouse){
   var r=room;if(r==null)return false;
   bool menu=desktop.EmergencyReturn();
   if(pet!=r.actor||avatarLoading||Settings.focus||!overlay||desktopEditing||TaskBusy||controlsVisible||
      desktopSession is "locked" or "suspended"||motions.ManualBusy||mind.State=="Fall"||DesktopWaiting||
      desktop.EscapeDown()||Input.GetKeyDown(KeyCode.Escape)||menu&&!hotkeyWasDown||Input.GetMouseButtonDown(1)){
    LeaveRoom();return false;
   }
   hotkeyWasDown=menu;
   bool down=desktop.LeftButtonDown();
   RoomPointer(mouse,down,outsideClickWasDown);
   if(room==null)return false;
   outsideClickWasDown=down;
   desktop.HitTest(r.hover!=RoomHit.None||r.pressed!=RoomHit.None);
   RoomPose(mouse);
   emotionCore.Pump();TickPortrait();TickExtensions();TickDisplay(mouse,r.trip!=null||r.hover!=RoomHit.None||r.pending);
   return true;
  }
  void RoomPose(Vector2 mouse){
   var r=room;float t=Time.time,dt=Mathf.Min(.08f,Time.deltaTime);
   var root=r.house.Root;
   r.dusk=Mathf.MoveTowards(r.dusk,r.night?1:0,dt*1.9f);
   portraitLight.intensity=DisplayLight(memory.Avatar(Settings.avatarId).light)*(1-r.dusk*.28f);
   if(r.trip!=null){AnimatePassage();return;}
   PlaceCabin(r.folded?0:1,r.folded?1:0);
   float scale=root.localScale.x;
   bool wave=t<r.waveUntil;
   if(Settings.autonomous&&!r.pending&&!r.folded&&!wave&&r.pressed==RoomHit.None&&t>=r.next){
    // A small local routine, limited to this visit. Night favours the bed.
    RoomSelect(r.target switch{
     RoomHit.Rug=>r.night?RoomHit.Bed:RoomHit.Fish,
     RoomHit.Bed=>RoomHit.Fish,
     RoomHit.Fish=>RoomHit.Computer,
     _=>r.night?RoomHit.Bed:RoomHit.Rug
    });
   }
   var destination=RoomSpot(r.target);
   var waypoint=destination;
   if(r.target==RoomHit.Bed&&r.pos.z>-.99f&&r.pos.x>-.98f)waypoint=new Vector3(-.98f,.11f,-1.38f);
   if(r.target!=RoomHit.Bed&&r.pos.x<-.99f)waypoint=new Vector3(-.93f,.11f,-1.53f);
   var delta=waypoint-r.pos;
   float yaw=r.target switch {RoomHit.Computer=>-129,RoomHit.Fish=>-84,RoomHit.Bed=>-12,_=>-29};
   if(r.pending&&!r.folded&&!wave){
    var next=Vector3.MoveTowards(r.pos,waypoint,dt*2.25f);
    if((next-destination).sqrMagnitude<.001f){
     r.pending=false;r.arrived=t;r.next=t+(r.target==RoomHit.Bed?50:r.target==RoomHit.Rug?11:24);
     next=destination;
    }else yaw=Mathf.Atan2(-delta.x,-delta.z)*Mathf.Rad2Deg;
    r.pos=next;
   }
   bool sit=r.target==RoomHit.Bed&&!r.pending&&!r.folded;
   bool nap=sit&&!wave&&t-r.arrived>1.25f;
   bool walking=r.pending&&!wave&&!r.folded;
   if(!r.pending&&!r.folded&&!r.logged&&!wave&&t-r.arrived>1.65f){
    r.last=RoomAction(r.target);r.logged=true;
    AddEvent("小房间 · "+r.last);
   }
   // Ease into a short hop at the mattress instead of walking up a diagonal slope.
   var point=r.folded?Threshold+DoorPeek:r.pos;
   if(!r.folded&&walking&&point.y>.11f){
    float progress=Mathf.InverseLerp(.11f,1.03f,point.y);
    point.y+=.45f*Mathf.Sin(progress*Mathf.PI);
    yaw=Mathf.LerpAngle(yaw,-12,CloseEase(.13f,.91f,progress));
   }
   if(r.folded)yaw=14+Mathf.Sin(t*1.8f)*5;
   else if(wave)yaw=-29;
   r.angle=Mathf.LerpAngle(r.angle,yaw,1-Mathf.Exp(-dt*9));
   float k=scale*(r.folded?.685f:.92f);
   pet.Root.localScale=Vector3.one*k;
   pet.Root.position=root.TransformPoint(point)+root.up*pet.SoleLift*k;
   float look=Mathf.Sin(t*1.6f);
   bool watch=r.target==RoomHit.Fish||r.target==RoomHit.Computer;
   Vector2 gaze=watch&&!wave&&!walking?new Vector2(.48f*look,r.target==RoomHit.Fish?-.72f:-.28f):
     Vector2.ClampMagnitude((mouse-RoomPoint(pet.HeadWorld))*new Vector2(.004f,-.004f),1);
   pet.Root.rotation=root.rotation*Quaternion.Euler(0,r.angle,0);
   pet.Animate(Time.time,sit?"Perch":wave?"Wave":walking?"Walk":"Idle",gaze,1,false,walking?109:0,
    nod:nap?3*look:0,perchProgress:sit?1:0,headTilt:r.folded?12:watch?5*look:0,
    seatedGesture:sit&&wave?(SeatedGesture.GentleWave,Mathf.Clamp01(1-(r.waveUntil-t)/2)):default,dozing:nap);
   pet.Root.rotation=root.rotation*Quaternion.Euler(0,r.angle,0);
   r.house.Pose(t,r.dusk,r.folded?0:1,point,r.folded?47:0);
  }
  void DrawRoom(){
   var r=room;
   if(r.trip!=null)return;
   void Chip(RoomHit h,string caption,string icon,Color tint){
    var rect=RoomButton(h);
    var face=PaintRingButton(rect,r.hover==h?RingTint:RingPaper,r.pressed==h&&r.hover==h);
    var badge=new Rect(face.x+5,face.y+4,16,16);
    GUI.DrawTexture(badge,white,ScaleMode.StretchToFill,true,0,tint,0,7);
    ringIcon.normal.textColor=ringText.normal.textColor=RingInk;
    GUI.Label(badge,icon,ringIcon);
    GUI.Label(new Rect(face.x+25,face.y,face.width-26,face.height),caption,ringText);
   }
   Chip(RoomHit.Door,r.folded?"开门":"收起小屋","\uE80F",RingMint);
   if(!r.folded)Chip(RoomHit.Lamp,r.night?"开灯":"关灯",r.night?"\uE706":"\uE708",RingBlue);
   Chip(RoomHit.Leave,"回桌面","\uE72B",RingRose);
   string hint=r.hover switch{
    RoomHit.Bed=>"坐在床沿打盹",RoomHit.Fish=>"看看小鱼",RoomHit.Computer=>"看看小电脑",
    RoomHit.Pet=>"打招呼 · 拖动带我出门",RoomHit.Rug=>"回地毯",_=>null
   };
   if(hint!=null)DrawRingTooltip(hint,new Rect(Mouse.x-12,Mouse.y-15,24,30));
  }
 }
}
