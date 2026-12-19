using System;
using System.Collections;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using UnityEngine;

namespace Mori {
 public sealed partial class So1MateApp {
  const float FollowSeconds=20;
  static readonly Regex FollowRequest=new Regex(@"实时(?:追踪|跟踪|跟随)|(?:追踪|跟踪|盯住|跟着|一直指着|跟随)(?:一下|这个|它|这|我指|鼠标|图中|画面|网页|视频|那个)|(?:图中|图里|网页|画面|视频|鼠标|我指).{0,32}(?:追踪|跟踪|盯住|跟着|跟随|一直指)|^(?:请|帮我|你|麻烦你)*(?:追踪|跟踪|盯住)");
  static readonly Regex FollowStop=new Regex(@"(?:别|不用|不准|不要|停止|结束|取消|关闭|暂停|别再).{0,6}(?:跟踪|追踪|盯|跟着|跟随|指着)|(?:跟踪|追踪).{0,3}(?:停止|取消|结束)");
  static readonly Regex DirectFollow=new Regex(@"我指|指着的|光标|鼠标|看这里|就这个|跟着它|跟踪它|追踪它|盯住它|跟着这个|盯住这个|跟踪这个|追踪这个|只在本机|本地跟踪");
  static readonly bool TraceFollow=Environment.GetCommandLineArgs().Contains("--qa-gesture-speech");
  sealed class FollowState : IDisposable {
   internal DesktopPixels.LocalReader capture;
   internal VisualTemplate template;
   internal Task<VisualTemplate.Hit> match;
   internal float next,until,missedSince=-1,started,lastHit;
   internal Vector2 goal,shown,velocity,previousSpeed;
   internal float captured,previousFrame;
   internal void Observe(Vector2 point,float now){
    float dt=captured-previousFrame;
    var shift=point-goal;
    var speed=visible&&dt>.015f&&dt<.2f&&shift.magnitude<60?shift/dt:Vector2.zero;
    // Only extrapolate after two consistent displacements. A single scroll
    // jump or a stop must never launch the hand past the observed point.
    velocity=Vector2.Dot(speed,previousSpeed)>0&&Vector2.Distance(speed,previousSpeed)<290
     ?Vector2.ClampMagnitude(.55f*speed+.45f*previousSpeed,550):Vector2.zero;
    previousSpeed=speed;previousFrame=captured;
    goal=point;
    if(!visible||Vector2.Distance(shown,goal)>50)shown=goal;
    visible=true;missedSince=-1;lastHit=now;
   }
   internal Vector2 Display(float now,float dt){
    float lookAhead=Mathf.Clamp(now-previousFrame+.022f,0,.105f);
    var intended=goal+Vector2.ClampMagnitude(velocity*lookAhead,42);
    return shown=Vector2.Lerp(shown,intended,1-Mathf.Exp(-65*dt));
   }
   internal int samples;
   internal bool visible,approached;
   internal void Release(){
    if(capture==null)return;
    var pixels=capture.buffer;
    capture.Dispose();capture=null;
    if(match!=null&&!match.IsCompleted)match.ContinueWith(_=>Array.Clear(pixels,0,pixels.Length));
    else Array.Clear(pixels,0,pixels.Length);
    template=null;match=null;
   }
   public void Dispose()=>Release();
  }
  ScreenRequest pendingLocalFollow;
  void CheckFollowCancellation(){
   if(visionConsent?.patch?.tracking==true&&desktop.EscapeDown()){
    RecordTurnEffect(visionConsent.owner,"lookup",VisionLookup,"cancelled","escape");
    ClearQuestion();desktopReply=null;speechUntil=desktopReplyUntil=0;
   }
   if(pendingLocalFollow!=null&&desktop.EscapeDown()){
    RecordTurnEffect(pendingLocalFollow.owner,"lookup",VisionLookup,"cancelled","escape");
    pendingLocalFollow=null;
   }
   if(visionTurn!=null&&currentResponse?.goal=="vision.track"&&!visionTurn.Cancellation.IsCancellationRequested&&desktop.EscapeDown())CancelModelRequest(false);
  }
  bool StopFollowChat(string prompt){
   bool stopping=FollowStop.IsMatch(prompt)||Regex.IsMatch(prompt,@"^(停|停下|停止|取消|别跟了|不用跟了)[了吧。！!]*$");
   bool following=guidance?.picture?.tracking==true||pendingLocalFollow!=null||visionConsent?.patch?.tracking==true||
    visionTurn!=null&&currentResponse?.goal=="vision.track";
   if(!following)return false;
   pendingLocalFollow=null;
   if(guidance?.picture?.tracking==true)EndGuide(stopping?"user_stop":"new_turn");
   if(visionConsent?.patch?.tracking==true)ClearQuestion();
   if(visionTurn!=null&&currentResponse?.goal=="vision.track")CancelModelRequest(false);
   if(!stopping)return false;
   AddChat("user",prompt,"你");ShowChatLine("已停止追踪。","本机 · 视觉追踪");return true;
  }
  IEnumerator StartPointerFollow(ScreenRequest request){
   pendingLocalFollow=request;
   yield return new WaitForSecondsRealtime(.18f);
   if(pendingLocalFollow!=request)yield break;
   pendingLocalFollow=null;
   var p=request.patch;
   if(!VisionValid(request,VisionMonitors())||!PatchValid(p,true)||desktop.EscapeDown()){
    RecordTurnEffect(request.owner,"lookup",VisionLookup,"cancelled","window_changed");
    if(currentResponse==request.owner)ShowChatLine("窗口变了或被挡住，这次没有开始追踪。","本机 · 视觉追踪");
    yield break;
   }
   p.aimX=p.dx;p.aimY=p.dy;
   StartFollow(request);
  }
  void StartFollow(ScreenRequest request){
   var p=request.patch;
   if(!VisionValid(request,VisionMonitors())||!PatchValid(p,true)||desktop.EscapeDown()||!CanPerform||
      Settings.focus||QuietCompany||DesktopObservationQuiet||holdDialoguePose||StayPut.IsMatch(request.prompt)||
      TextConstraint(request.prompt)||DialogueInterruption.IsStop(request.prompt)){
    if(p.reference!=null)Array.Clear(p.reference,0,p.reference.Length);
    p.reference=null;
    RecordTurnEffect(request.owner,"guide",p.Id,"skipped","not_available");
    if(p.localOnly)ShowChatLine("现在无法安全地跟住这个目标，未开始追踪。","本机 · 视觉追踪");
    return;
   }
   var f=new FollowState();
   try{
    f.capture=new DesktopPixels.LocalReader(p.width,p.height);
    if(p.localOnly){p.deadline=Time.realtimeSinceStartup+FollowSeconds;f.capture.Read(p.left,p.top);}
    if(Time.realtimeSinceStartup>=p.deadline)throw new InvalidOperationException("本次追踪时间已到，请重新指一下。");
    f.template=new VisualTemplate(p.reference??f.capture.buffer,p.width,p.height,p.aimX,p.aimY);
    f.goal=f.shown=new Vector2(p.aimX,p.aimY);
    f.until=p.deadline;f.started=Time.realtimeSinceStartup;
   }catch(Exception e){
    f.Release();
    RecordTurnEffect(request.owner,"guide",p.Id,"skipped","no_template");
    ShowChatLine(e is InvalidOperationException?e.Message:"没法读取这一块画面，追踪已停止。","本机 · 视觉追踪");
    return;
   }finally{
    if(p.reference!=null)Array.Clear(p.reference,0,p.reference.Length);
    p.reference=null;
   }
   if(p.localOnly)AddChat("notice","本机追踪已开启，按 Esc 可停止。","本机 · 视觉追踪",request.owner,true);
   RecordTurnEffect(request.owner,"lookup",p.Id,"running","local");
   guidance=new Guidance{picture=p,target=p.Id,window=p.root.ToInt64(),owner=request.owner,
     expires=Time.unscaledTime+FollowSeconds,follow=f};
   TickGuide();
  }
  void TickFollow(Guidance a,float now){
   var p=a.picture;var f=a.follow;float t=Time.realtimeSinceStartup;
   if(t>=f.until||desktop.EscapeDown()||Settings.disableScreenVision||desktopSession is "locked" or "suspended"||
      !GuideVisible(p.root)||GuideMinimized(p.root)||!GuideBounds(p.root,out var bounds)||!bounds.Equals(p.window)){
    EndGuide(t>=f.until?"elapsed":"tracking_stopped");return;
   }
   if(f.match!=null&&f.match.IsCompleted){
    VisualTemplate.Hit hit;
    try{hit=f.match.GetAwaiter().GetResult();}
    catch(Exception){EndGuide("tracking_failed");return;}
    f.match=null;
    if(hit.valid){
     f.Observe(new Vector2(hit.x,hit.y),t);
    }else{
     if(f.missedSince<0)f.missedSince=t;
     f.visible=false;pet.GuideArm=Vector2.zero;pointAtUntil=0;
    }
    if(TraceFollow)Debug.Log("FOLLOW sample "+f.samples+" "+hit.valid+" "+hit.x+" "+hit.y+" "+hit.cost+" "+DateTime.UtcNow.Ticks+" "+a.reached);
   }
   if(f.missedSince>=0&&t-f.missedSince>.48f||t-Mathf.Max(f.started,f.lastHit)>1.2f){
    EndGuide("target_lost");return;
   }
   if(t>=f.next&&f.match==null){
    f.next=t+.061f;
    if(!desktop.VisibleOnUserDesktop()||!PatchOnOverlay(p)||!PatchValid(p,true)){
     EndGuide("target_hidden");return;
    }
    try{
     f.captured=Time.realtimeSinceStartup;
     f.capture.Read(p.left,p.top);
     var data=f.capture.buffer;var template=f.template;
     int x=(int)f.goal.x,y=(int)f.goal.y;
     f.match=Task.Run(()=>template.Find(data,x,y));f.samples++;
    }catch(Exception){EndGuide("capture_failed");return;}
   }
   if(!f.visible)return;
   var shown=f.Display(t,Time.unscaledDeltaTime);
   p.aimX=Mathf.Clamp(Mathf.RoundToInt(shown.x),0,p.width-1);
   p.aimY=Mathf.Clamp(Mathf.RoundToInt(shown.y),0,p.height-1);
   var center=desktop.ToOverlay(p.left+p.aimX,p.top+p.aimY)/Scale;
   GuideStep(a,FollowSpec,new Rect(center.x-32,center.y-24,64,48),now);
   if(TraceFollow&&a.reached)Debug.Log("FOLLOW render "+p.aimX+" "+p.aimY+" "+DateTime.UtcNow.Ticks+" "+pet.GuideArm.x+" "+pet.GuideArm.y);
  }
  static readonly GuideSpec FollowSpec=new GuideSpec("vision.track","正在跟随的目标",null,null);
  void DrawFollowStatus(Guidance a){
   var p=a.picture;var f=a.follow;
   var first=desktop.ToOverlay(p.left,p.top)/Scale;
   var area=new Rect(first.x,first.y,p.width/Scale,p.height/Scale);
   var shade=f.visible?new Color(.1f,.75f,.91f,.8f):new Color(1,.64f,.26f,.85f);
   GUI.DrawTexture(area,white,ScaleMode.StretchToFill,true,0,shade,1,5);
   var tag=new Rect(Mathf.Clamp(first.x,1,W-168),first.y>=26?first.y-25:Mathf.Min(774,area.yMax+2),166,23);
   GUI.DrawTexture(tag,white,ScaleMode.StretchToFill,true,0,new Color(.065f,.18f,.25f,.95f),0,7);
   int left=Mathf.Max(0,Mathf.CeilToInt(f.until-Time.realtimeSinceStartup));
   Label(new Rect(tag.x+9,tag.y+3,tag.width-10,20),(f.visible?"本机追踪":"定位中")+"  "+left+"s    Esc 停止",12,Color.white);
  }
 }
}

