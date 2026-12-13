using UnityEngine;

namespace Mori {
 public sealed partial class So1MateApp {
  enum Passage { None, Enter, Fold, Open, Exit, ExitDoor }
  sealed class DoorTrip {
   internal Passage kind;
   internal float started,approach,distance,initialYaw,initialSize,gripGap=-1;
   internal Vector3 start;
   internal Quaternion rotation;
   internal bool usedHand,crossed;
  }

  const float Swing=83f;
  static readonly Vector3 LatchStand=new Vector3(1.116f,.078f,-.732f);
  static readonly Vector3 InDoor=new Vector3(.105f,.16f,-.54f);
  static readonly Vector3 DoorPeek=new Vector3(.395f,.165f,-.585f);
  static Vector3 Threshold=>SeasideRoom.Threshold;
  static readonly Quaternion OutsideView=Quaternion.Euler(-8,-13,0);
  float PortalX=>Mathf.Clamp(feet.x-208,108,W-155);
  float PortalY=>Mathf.Min(RoomBottom-23,Ground()-20);
  void StartPassage(Passage kind){
   var r=room;
   bool exterior=kind==Passage.Enter;
   bool fromDoor=kind is Passage.Open or Passage.ExitDoor;
   var trip=new DoorTrip{kind=kind,started=Time.time,initialYaw=r.angle,initialSize=pet.Root.localScale.y,
    rotation=pet.Root.rotation,start=exterior?pet.Root.position:r.pos};
   r.trip=trip;r.waveUntil=0;r.hover=r.pressed=RoomHit.None;
   if(fromDoor)return;
   if(exterior){
    PlaceCabin(0,0);
    trip.distance=Vector3.Distance(trip.start,r.house.Root.TransformPoint(Threshold+LatchStand));
    trip.approach=.67f+trip.distance/2.54f;
   }else{
    trip.distance=Vector3.Distance(trip.start,Threshold+LatchStand);
    trip.approach=.4f+trip.distance/2.8f;
   }
  }
  // Rotate and unfold around the sill. The arch stays continuous even at a screen edge.
  void PlaceCabin(float reveal,float compact){
   var root=room.house.Root;
   float scale=Mathf.Lerp(Mathf.Lerp(74,43,compact),RoomUnit,reveal)/95;
   var outside=World(Vector2.Lerp(new Vector2(PortalX,PortalY),new Vector2(DoorCenter,RoomBottom-33),compact));
   var inside=World(new Vector2(RoomCenter,RoomBottom-36-2.37f*RoomUnit))+RoomView*(Threshold*(RoomUnit/95));
   root.localScale=Vector3.one*scale;
   root.rotation=Quaternion.Slerp(Quaternion.Slerp(OutsideView,Quaternion.Euler(-7,6,0),compact),RoomView,reveal);
   root.position=Vector3.Lerp(outside,inside,reveal)-root.rotation*(Threshold*scale);
  }
  void AnimatePassage(){
   var r=room;var trip=r.trip;var root=r.house.Root;
   bool entering=trip.kind==Passage.Enter,folding=trip.kind==Passage.Fold;
   bool fromDoor=trip.kind is Passage.Open or Passage.ExitDoor;
   bool goingInside=entering||trip.kind==Passage.Open;
   float age=Time.time-trip.started;
   float t=age-trip.approach;
   // Timeline relative to reaching the handle. The compact view starts with her already inside.
   if(fromDoor)t+=1.21f;
   float u=CloseEase(0,trip.approach+.0001f,age);
   float reach=CloseEase(-.15f,.29f,t)*(1-CloseEase(.75f,.99f,t));
   if(fromDoor)reach=CloseEase(1.21f,1.57f,t)*(1-CloseEase(1.79f,2.05f,t));
   float press=CloseEase(.25f,.46f,t)*(1-CloseEase(.69f,.91f,t));
   float pull=CloseEase(.43f,1.21f,t);
   float cross=CloseEase(1.11f,2.2f,t);
   float unfold=CloseEase(1.91f,2.95f,t);
   float outStep=CloseEase(2.63f,4.09f,t);
   float shut=CloseEase(3.22f,3.96f,t);
   float reveal=goingInside?unfold:trip.kind==Passage.ExitDoor?0:1-unfold;
   float compact=folding?unfold:fromDoor?1-unfold:0;
   PlaceCabin(reveal,compact);
   float angle=fromDoor?Mathf.Lerp(47,Swing,CloseEase(1.58f,2.33f,t)):Swing*pull+2.4f*ClosePulse(t,1.14f,1.27f,1.45f);
   if(folding)angle=Mathf.Lerp(angle,47,CloseEase(2.47f,3.1f,t));
   else angle=angle*(1-shut)+2.8f*ClosePulse(t,3.91f,4,4.12f);
   float show=entering?CloseEase(0,.44f,age)+.044f*ClosePulse(age,.34f,.46f,.62f):1;
   if(!goingInside&&!folding)show*=1-CloseEase(3.73f,4.2f,t);
   Vector3 point=LatchStand;
   float yaw=120,speed=0;
   if(t<0&&!fromDoor){
    if(entering){
     var goal=Threshold+LatchStand;
     point=Vector3.Lerp(root.InverseTransformPoint(trip.start)-Threshold,LatchStand,u);
     float face=trip.start.x>root.TransformPoint(goal).x?84:-84;
     yaw=Mathf.LerpAngle(face,120,CloseEase(.63f,1,u));
    }else{
     Vector3 a=trip.start-Threshold;
     point=Vector3.Lerp(a,LatchStand,u);
     if(a.x< -1.15f){
      // Step off the bed at its foot before heading across the rug.
      var corner=new Vector3(-.84f,.11f,-1.82f)-Threshold;
      point=u<.34f?Vector3.Lerp(a,corner,u/.34f):Vector3.Lerp(corner,LatchStand,(u-.34f)/.66f);
      if(u<.34f)point.y+=.34f*Mathf.Sin(Mathf.PI*u/.34f);
     }
     var d=LatchStand-point;
     float facing=Mathf.Atan2(-d.x,-d.z)*Mathf.Rad2Deg;
     yaw=Mathf.LerpAngle(Mathf.LerpAngle(trip.initialYaw,facing,CloseEase(0,.22f,u)),120,CloseEase(.72f,1,u));
    }
    speed=107*CloseEase(0,.23f,u)*(1-CloseEase(.76f,1,u));
   }else if(fromDoor){
    // From the other side she pushes against the inside face of the panel.
    float push=CloseEase(1.21f,1.79f,t);
    point=Vector3.Lerp(DoorPeek,new Vector3(.3f,.135f,-.984f),push);
    point=Vector3.Lerp(point,new Vector3(.07f,.11f,-1.21f),CloseEase(1.79f,2.62f,t));
    speed=64*ClosePulse(t,1.23f,1.49f,1.81f);
    yaw=Mathf.Lerp(12,-6,unfold)+reach*24;
   }else{
    // Follow the arc of the brass lever; release once the door has momentum.
    float track=Mathf.Min(42,angle);
    point+=r.house.LatchTravel(track);
    point+=new Vector3(-.34f,0,-.28f)*CloseEase(.80f,1.17f,t);
    float retreat=CloseEase(.35f,.88f,t);
    speed=82*ClosePulse(t,.42f,.79f,1.07f);
    yaw=120+20*retreat;
    point=Vector3.Lerp(point,InDoor,cross);
    point.y+=.098f*ClosePulse(t,1.55f,1.86f,2.19f);
    speed+=107*CloseEase(1.08f,1.38f,t)*(1-CloseEase(1.95f,2.28f,t));
    yaw=Mathf.LerpAngle(yaw,173,CloseEase(.88f,1.49f,t));
    // Pivot inside the doorway, then emerge on the other side.
    yaw=Mathf.Lerp(yaw,folding?12:-6,CloseEase(2.08f,2.80f,t));
    if(folding)point=Vector3.Lerp(point,DoorPeek,unfold);
   }
   if(t>=2.63f&&!folding){
    Vector3 target=goingInside?RoomSpot(RoomHit.Rug)-Threshold:root.InverseTransformPoint(World(feet))-Threshold;
    point=Vector3.Lerp(point,target,outStep);
    point.y+=.089f*ClosePulse(t,2.75f,3.03f,3.36f);
    float heading=goingInside?-8:Mathf.Clamp(Mathf.Atan2(-target.x,-target.z)*Mathf.Rad2Deg,-86,86);
    yaw=Mathf.LerpAngle(yaw,heading,CloseEase(2.63f,3,t));
    yaw=Mathf.LerpAngle(yaw,goingInside?-29:-7,CloseEase(3.67f,4.09f,t));
    speed=114*CloseEase(2.63f,2.9f,t)*(1-CloseEase(3.78f,4.09f,t));
   }
   // Detect crossing the front edge of the welcome mat in local coordinates.
   if(angle>60&&Mathf.Abs(point.x)<.8f&&(fromDoor?point.z< -1.04f:point.z>-.82f))
    trip.crossed=true;
   r.pos=Threshold+point;r.angle=yaw;
   float small=fromDoor?1-CloseEase(1.62f,2.94f,t):CloseEase(1.57f,2.24f,t)*(folding?1:1-CloseEase(2.35f,3.10f,t));
   float scale=root.localScale.x*Mathf.Lerp(.92f,.685f,small);
   if(entering)scale=Mathf.Lerp(trip.initialSize,scale,u);
   if(!goingInside&&!folding)scale=Mathf.Lerp(scale,memory.Avatar(Settings.avatarId).size,outStep);
   var rotation=root.rotation*Quaternion.Euler(0,yaw,0);
   if(entering)rotation=Quaternion.Slerp(trip.rotation,rotation,CloseEase(0,.33f,age));
   if(!goingInside&&!folding)rotation=Quaternion.Slerp(rotation,Quaternion.Euler(0,-7,0),CloseEase(3.7f,4.15f,t));
   r.house.Pose(Time.time,r.dusk,reveal,r.pos,angle,press,show);
   float lean=fromDoor?reach*.7f:ClosePulse(t,-.07f,.32f,.86f);
   pet.Root.localScale=Vector3.one*scale;
   pet.Root.position=root.TransformPoint(r.pos)+root.up*pet.SoleLift*scale*(entering?u:1)*(goingInside||folding?1:1-outStep);
   pet.Root.rotation=rotation;
   pet.Animate(Time.time,speed>6?"Walk":"Idle",new Vector2(.24f*reach,-.68f*lean),1,false,speed,
    nod:lean*9,headTilt:press*6+small*7,screen:new PetBody.ScreenPose{bend=9*lean-4*press});
   pet.Root.rotation=rotation;
   if(reach>0){
    float gap=pet.TouchDoor(fromDoor?r.house.InnerPanel:r.house.Grip,reach,fromDoor);
    if(reach>.99f&&gap>=0){
     trip.gripGap=Mathf.Max(trip.gripGap,gap);
     trip.usedHand=true;
    }
   }
   if(t<(folding?3.16f:4.22f))return;
   r.trip=null;
   if(!goingInside&&!folding){LeaveRoom();return;}
   r.folded=folding;r.next=Time.time+11;r.arrived=Time.time;r.logged=false;
   r.target=RoomHit.Rug;r.pending=false;
   if(!folding)AddEvent("进入小房间");
  }
 }
}