using UnityEngine;

namespace Mori {
 public sealed partial class So1MateApp {
  enum FocusEdgePhase { None, Approach, Tucked, Landing, Returning }
  FocusEdgePhase focusEdgePhase;
  int focusEdgeSide;
  float focusPeek,focusPeekUntil,focusSettledAt=-10;
  bool focusEdgeGrip;
  const float FocusPullThreshold=110;

  bool FocusEdgeOwnsPointer=>focusEdgePhase==FocusEdgePhase.Tucked||focusEdgeGrip;
  bool FocusEdgeHidesChat=>focusEdgePhase!=FocusEdgePhase.None;
  bool FocusEdgeWalking=>focusEdgePhase is FocusEdgePhase.Approach or FocusEdgePhase.Returning;
  float FocusRecoverMotion {
   get {
    float elapsed=Time.unscaledTime-focusSettledAt;
    return elapsed<.46f?Mathf.Sin(elapsed*28)*Mathf.Sin(Mathf.PI*elapsed/.46f):0;
   }
  }
  float FocusTuckWeight=>focusEdgePhase==FocusEdgePhase.Tucked&&!dragging?
   Mathf.Lerp(1,.38f,focusPeek):0;
  float FocusEdgeDistance(float x)=>focusEdgeSide<0?x:W-x;
  float FocusSideX(float inset)=>focusEdgeSide<0?inset:W-inset;
  float FocusBodyHeight=>Mathf.Clamp(pet.Root.localScale.x*271,80,225);
  float FocusSafeInset=>Mathf.Min(W*.32f,Mathf.Max(105,FocusBodyHeight*.7f));

  Rect FocusEdgeMarker(float width){
   float height=FocusBodyHeight;
   return new Rect(focusEdgeSide<0?3:W-3-width,Mathf.Clamp(Ground()-height-1,8,792-height),width,height);
  }

  static float FocusRevealWidth(float open)=>Mathf.Lerp(4,61,Mathf.SmoothStep(0,1,open));

  bool FocusEdgeClickable(Vector2 mouse){
   if(!FocusEdgeOwnsPointer||focusEdgeGrip)return false;
   var marker=FocusEdgeMarker(Mathf.Max(13,FocusRevealWidth(focusPeek)+3));
   return marker.Contains(mouse);
  }

  void BeginFocusRetreat(){
   if(!Settings.focus||!overlay||TaskBusy||dragging||avatarLoading||mind.State=="Fall"||Time.time<landingUntil)return;
   if(perched||placedHigh||Mathf.Abs(feet.y-Ground())>3){ReturnGround();return;}
   InterruptDesktopRest("进入专注");
   if(motions.ManualBusy)motions.Stop("进入专注");
   SuspendDesktopEditor();desktopExpanded=false;entryUntil=speechUntil=desktopReplyUntil=0;controlsVisible=false;
   focusEdgeSide=feet.x<=W*.5f?-1:1;
   focusEdgePhase=FocusEdgePhase.Approach;
   focusPeek=0;focusPeekUntil=0;
   mind.Set("FocusTravel","走到桌面边缘陪你专注。",20);
  }

  void LeaveFocusEdge(){
   if(focusEdgePhase is FocusEdgePhase.None or FocusEdgePhase.Landing||focusEdgeGrip)return;
   if(focusEdgePhase==FocusEdgePhase.Approach&&FocusEdgeDistance(feet.x)>=FocusSafeInset){
    focusEdgePhase=FocusEdgePhase.None;
    return;
   }
   focusEdgePhase=FocusEdgePhase.Returning;
   focusPeek=0;
   mind.Set("FocusTravel","从桌边走回来。",20);
  }

  void TickFocusEdge(Vector2 mouse){
   if(!overlay){focusEdgePhase=FocusEdgePhase.None;return;}
   if(focusEdgeGrip)return;
   if(TaskBusy&&focusEdgePhase!=FocusEdgePhase.None){
    if(focusEdgePhase!=FocusEdgePhase.Landing)feet.x=FocusSideX(FocusSafeInset);
    focusEdgePhase=FocusEdgePhase.None;
    return;
   }
   if(focusEdgePhase==FocusEdgePhase.None){BeginFocusRetreat();return;}
   if(focusEdgePhase==FocusEdgePhase.Landing){
    if(dragging||mind.State=="Fall"||Mathf.Abs(feet.y-Ground())>3||Time.time<landingUntil)return;
    focusEdgePhase=FocusEdgePhase.None;
    focusSettledAt=Time.unscaledTime;
    if(Settings.focus)SetFocus(false);
    return;
   }
   if(!Settings.focus&&focusEdgePhase!=FocusEdgePhase.Returning)LeaveFocusEdge();
   if(FocusEdgeWalking){
    bool goingIn=focusEdgePhase==FocusEdgePhase.Returning;
    float target=FocusSideX(goingIn?FocusSafeInset:FocusBodyHeight*.48f);
    dir=target>=feet.x?1:-1;
    float distanceToGoal=Mathf.Abs(target-feet.x);
    float runSpeed=Mathf.Clamp(distanceToGoal*4,65,goingIn?150:185);
    feet=new Vector2(Mathf.MoveTowards(feet.x,target,runSpeed*Time.deltaTime),Ground());
    if(Mathf.Abs(feet.x-target)>.1f)return;
    focusEdgePhase=goingIn?FocusEdgePhase.None:FocusEdgePhase.Tucked;
    mind.Set(goingIn?"Idle":"FocusTucked",goingIn?"已经回到桌面。":"缩在桌边安静陪着。",4);
    if(goingIn&&SafeDaily)StartDaily(11,null,null,dir);
    return;
   }
   if(focusEdgePhase!=FocusEdgePhase.Tucked)return;
   // Capture mode advances by video frames even if the GPU renders faster than real time.
   float clock=Time.captureFramerate>0?Time.time:Time.unscaledTime;
   float dt=Time.captureFramerate>0?Time.deltaTime:Time.unscaledDeltaTime;
   var marker=FocusEdgeMarker(10);
   float distance=FocusEdgeDistance(mouse.x);
   if(distance>=0&&distance<Mathf.Lerp(32,86,focusPeek)&&mouse.y>=marker.yMin-14&&mouse.y<=marker.yMax+15)
    focusPeekUntil=clock+.56f;
   focusPeek=Mathf.MoveTowards(focusPeek,clock<focusPeekUntil?1:0,dt*3.2f);
   float tuckX=FocusSideX(Mathf.Lerp(-FocusBodyHeight*.68f,FocusBodyHeight*.049f,Mathf.SmoothStep(0,1,focusPeek)));
   feet=new Vector2(Mathf.Lerp(feet.x,tuckX,1-Mathf.Exp(-dt*14)),Ground());
  }

  bool TryPressFocusEdge(Vector2 mouse){
   if(!FocusEdgeClickable(mouse)||!Settings.focus)return false;
   focusEdgeGrip=true;focusPeek=1;
   BeginDrag(mouse);
   return true;
  }

  bool FinishFocusEdgeGrip(bool interrupted){
   if(!focusEdgeGrip)return false;
   focusEdgeGrip=false;dragging=false;dragSway=0;
   if(moved)SenseRelease(interrupted||FocusEdgeDistance(lastDragMouse.x)<FocusPullThreshold);
   if(moved&&!interrupted&&FocusEdgeDistance(lastDragMouse.x)>=FocusPullThreshold){
    focusEdgePhase=FocusEdgePhase.Landing;
    StartFall("从桌边被你提了出来。",Mathf.Clamp(dragFollowVelocity.y,-90,160));
   }else if(Settings.focus){
    focusPeek=0;focusPeekUntil=0;
    focusEdgePhase=FocusEdgePhase.Tucked;
    mind.Set("FocusTucked","回到桌边安静陪着。",3);
   }else{
    focusEdgePhase=FocusEdgePhase.Returning;
    mind.Set("FocusTravel","从桌边走回来。",20);
   }
   return true;
  }

  static readonly Color FocusInk=new Color32(24,42,66,255);
  static readonly Color FocusBlue=new Color32(110,156,213,255);
  static readonly Color FocusIvory=new Color32(246,242,229,255);
  static readonly Color FocusHoney=new Color32(255,186,108,255);

  void DrawFocusEdge(){
   if(!FocusEdgeOwnsPointer)return;
   float open=focusEdgeGrip?1:focusPeek;
   var bar=FocusEdgeMarker(3);
   float closed=1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(0,.7f,open));

   // A dark keyline keeps the thin rail legible on pale wallpapers.
   if(closed>.01f){
    PaintFocusDetail(new Rect(bar.x-1.8f,bar.y-1.5f,bar.width+3.6f,bar.height+3),FocusInk,closed*.84f,3.3f);
    PaintFocusDetail(bar,FocusBlue,closed*.88f,1.5f);
    DrawFocusGrip(bar.center.x,bar.center.y,closed);
   }

   if(open<=.01f)return;
   var opening=FocusEdgeMarker(FocusRevealWidth(open));
   const float outside=20;
   // Extend the outer side past the screen so the opening reads as a three-sided frame.
   var outline=new Rect(focusEdgeSide<0?-outside:opening.x,opening.y,
    opening.width+outside+3,opening.height);
   GUI.DrawTexture(outline,white,ScaleMode.StretchToFill,true,0,FocusOpacity(FocusInk,.68f*open),2.7f,10);
   GUI.DrawTexture(outline,white,ScaleMode.StretchToFill,true,0,FocusOpacity(FocusIvory,.86f*open),.9f,10);
   float innerSide=focusEdgeSide<0?outline.xMax:outline.xMin;
   DrawFocusGrip(innerSide,opening.center.y,open);
  }

  void DrawFocusGrip(float center,float y,float opacity){
   PaintFocusDetail(new Rect(center-2.6f,y-9,5.2f,18),FocusInk,opacity*.92f,2.6f);
   PaintFocusDetail(new Rect(center-1.2f,y-6.3f,2.4f,12.6f),FocusHoney,opacity*.95f,1.2f);
  }

  void PaintFocusDetail(Rect bounds,Color color,float alpha,float radius){
   color.a=alpha;
   GUI.DrawTexture(bounds,white,ScaleMode.StretchToFill,true,0,color,0,radius);
  }

  static Color FocusOpacity(Color color,float alpha){color.a=alpha;return color;}
 }
}
