using System;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using UnityEngine;

namespace Mori {
 public sealed partial class So1MateApp {
  // A local observation is anchored to one window. The model can suggest one
  // position inside the approved rectangle, never a screen coordinate/action.
  sealed class VisualPatch {
   internal IntPtr root;
   internal int pid,width,height,left,top,dx,dy;
   internal int aimX,aimY;
   internal GuideRect window;
   internal bool find,tracking;
   internal bool localOnly=>tracking&&!find;
   internal float deadline;
   internal int[] reference;
   internal float nextCheck;
   internal string Id=>tracking?"vision.track":find?"vision.find":"vision.pointer";
  }
  [DllImport("user32.dll",EntryPoint="GetClientRect")] static extern bool VisualClient(IntPtr window,out GuideRect bounds);
  [DllImport("user32.dll",EntryPoint="ClientToScreen")] static extern bool VisualOrigin(IntPtr window,ref GuidePoint point);
  [DllImport("user32.dll",EntryPoint="GetWindow")] static extern IntPtr AbovePatch(IntPtr window,uint command);
  [DllImport("dwmapi.dll",EntryPoint="DwmGetWindowAttribute")] static extern int VisualCloaked(IntPtr window,int attribute,out int value,int size);
  static readonly Regex LocalLook=new Regex(@"看这里|看看这里|看这儿|看一下这里|看这块|看我指|局部看屏|局部识别|看这一块|看一下我指|看鼠标|看看鼠标|看光标|我指的这(?:张|幅|段|块)|(?:鼠标|光标|指着|指的).{0,16}(?:图片|图里|画面|视频|网页|游戏|图案|颜色|文字|写的|写着|这张图|这段字)");
  static readonly Regex SceneFind=new Regex(@"(?:图中|图里|图片|这张图|插图|这幅图|画面|网页(?:上|里|中|内|里的)|视频(?:里|中|内|上)|游戏(?:里|中|内|界面|画面)|这块|这里|这一帧|局部)[^，。！？；\n]{0,32}(?:找|指给|指出|圈出|标出|指一下|在哪|在哪里|哪儿)|(?:帮我找|给我指|帮我指|标出|圈出)[^，。！？；\n]{0,16}(?:图中|图里|图片|这张图|画面|网页|视频|游戏)");
  static readonly Regex NoLocalLook=new Regex(@"(?:不要|别|不许|不用|不准|禁止|无需|停止|取消|拒绝).{0,10}(?:看|识别|读|截|拍|发|传|扫|找|指)|隐私|权限|关闭看屏|如何开启|怎么开启|截图快捷键");
  bool TryVisualGuide(string prompt){
   bool follow=FollowRequest.IsMatch(prompt)&&!FollowStop.IsMatch(prompt);
   bool find=follow?!DirectFollow.IsMatch(prompt):SceneFind.IsMatch(prompt);
   if(!follow&&!find&&!LocalLook.IsMatch(prompt)||NoLocalLook.IsMatch(prompt)||prompt.Contains("全屏")||
      prompt.StartsWith(AttachmentMarker,StringComparison.Ordinal))return false;
   bool Skip(string line){
    ClearGuideInput();ShowChatLine(line,"本机 · 视觉指认");
    RecordTurnEffect(currentResponse,"lookup",VisionLookup,"skipped",line);return true;
   }
   if(Settings.disableScreenVision)return Skip("看屏已关闭。在「能力与扩展」里允许请求看屏后才能指认画面。");
   if(!desktop.Available||!overlay||!desktop.VisibleOnUserDesktop())return Skip("请在我所在的桌面指给我看。");
   var mark=lockedVoiceGuide?voiceMark:CurrentVisualPoint();
   if(!lockedVoiceGuide&&draftMark.root!=0&&GuideProcess(new IntPtr(mark.root),out var editor)!=0&&editor==desktopInputProcess?.Id)mark=draftMark;
   ClearGuideInput();
   var root=new IntPtr(mark.root);
   if(root==IntPtr.Zero||GuideProcess(root,out var pid)==0||pid==GuideHostPid||pid==desktopInputProcess?.Id||
      !GuideVisible(root)||GuideMinimized(root)||!GuideBounds(root,out var win)||!VisualClient(root,out var client))
    return Skip("请把鼠标放在要看的网页、图片或画面上，再说「看这里」。");
   var origin=new GuidePoint();
   var monitor=VisionMonitors().FirstOrDefault(m=>mark.x>=m.left&&mark.y>=m.top&&mark.x<m.right&&mark.y<m.bottom);
   if(monitor==null||!VisualOrigin(root,ref origin))return Skip("没找到你指的窗口，这次不看屏。");
   int l=Math.Max(origin.x,monitor.left),t=Math.Max(origin.y,monitor.top);
   int r=Math.Min(origin.x+client.r,monitor.right),b=Math.Min(origin.y+client.b,monitor.bottom);
   int w=Math.Min(find||follow?960:600,r-l),h=Math.Min(find||follow?640:400,b-t);
   if(w<100||h<80||mark.x<l||mark.x>=r||mark.y<t||mark.y>=b)return Skip("请指在窗口内容里，别指标题栏或边框。");
   int x=Mathf.Clamp(mark.x-w/2,l,r-w),y=Mathf.Clamp(mark.y-h/2,t,b-h);
   var patch=new VisualPatch{tracking=follow,root=root,pid=pid,width=w,height=h,left=x,top=y,window=win,find=find,dx=mark.x-x,dy=mark.y-y};
   if(!PatchOnOverlay(patch)||!PatchValid(patch,false))return Skip("目标不在我能指到的区域，或者被遮住了。请把画面移到我这块屏幕上。");
   return TryScreenVision(prompt,patch);
  }
  CursorMark CurrentVisualPoint(){
   var at=desktop.ToScreen(Mathf.RoundToInt(Mouse.x*Scale),Mathf.RoundToInt(Mouse.y*Scale));
   var p=new GuidePoint{x=(int)at.x,y=(int)at.y};
   return new CursorMark{root=GuideRoot(GuideAt(p),2).ToInt64(),ticks=DateTime.UtcNow.Ticks,x=p.x,y=p.y};
  }
  bool PatchOnOverlay(VisualPatch p){
   var first=desktop.ToOverlay(p.left,p.top)/Scale;
   var last=desktop.ToOverlay(p.left+p.width,p.top+p.height)/Scale;
   return first.x>=0&&first.y>=0&&last.x<=W+.01f&&last.y<=800.01f;
  }
  bool PatchValid(VisualPatch p,bool checkCover){
   if(!GuideVisible(p.root)||GuideMinimized(p.root)||!GuideBounds(p.root,out var win)||
      GuideProcess(p.root,out var pid)==0||pid!=p.pid||!win.Equals(p.window))return false;
   var anchor=new GuidePoint{x=p.left+p.dx,y=p.top+p.dy};
   if(GuideRoot(GuideAt(anchor),2)!=p.root)return false;
   if(!checkCover)return true;
   // Do not silently include notifications, unrelated windows or a new dialog.
   int n=0;
   for(IntPtr h=AbovePatch(p.root,3);h!=IntPtr.Zero;h=AbovePatch(h,3)){
    if(++n>512)return false;
    if(!GuideVisible(h)||GuideMinimized(h)||!GuideBounds(h,out var a)||a.l>=p.left+p.width||a.r<=p.left||
       a.t>=p.top+p.height||a.b<=p.top||a.l>=a.r||a.t>=a.b)continue;
    if(GuideProcess(h,out int process)!=0&&process==GuideHostPid)continue;
    if(VisualCloaked(h,14,out int cloaked,4)==0&&cloaked!=0)continue;
    return false;
   }
   return true;
  }
  ScreenFrame[] ReadPatch(VisualPatch p){
   if(!PatchValid(p,true)||!PatchOnOverlay(p))throw new InvalidOperationException("蓝框被遮挡或窗口发生变化，未发送。");
   if(p.tracking){p.reference=new int[p.width*p.height];p.deadline=Time.realtimeSinceStartup+FollowSeconds;}
   var f=DesktopPixels.ReadLocal(p.left,p.top,p.width,p.height,p.find?-1:p.dx,p.dy,p.reference);
   if(!PatchValid(p,true))throw new InvalidOperationException("窗口发生变化，未发送。");
   return new[]{f};
  }
  void DrawPatchPreview(){
   var p=visionConsent?.patch;
   if(p==null||Time.realtimeSinceStartup>visionConsent.expires||Event.current.type!=EventType.Repaint)return;
   var a=desktop.ToOverlay(p.left,p.top)/Scale;
   var box=new Rect(a.x,a.y,p.width/Scale,p.height/Scale);
   var blue=new Color(.08f,.72f,.99f,.95f);
   GUI.DrawTexture(box,white,ScaleMode.StretchToFill,true,0,blue,2.2f,5);
   if(!p.find){
    var cursor=a+new Vector2(p.dx,p.dy)/Scale;
    // Four small corner marks outside the pointed text.
    for(int i=-1;i<=1;i+=2)for(int j=-1;j<=1;j+=2){
     float x=cursor.x+i*25,y=cursor.y+j*14;
     GUI.DrawTexture(new Rect(x-(i>0?7:0),y-1,7,2),white,ScaleMode.StretchToFill,true,0,blue,0,1);
     GUI.DrawTexture(new Rect(x-1,y-(j>0?6:0),2,6),white,ScaleMode.StretchToFill,true,0,blue,0,1);
    }
   }
  }
  void StartVisualPoint(ScreenRequest request,ConversationReply reply){
   var p=request.patch;
   if(!reply.visualFound||!VisionValid(request,VisionMonitors())||!PatchValid(p,true)||
      QuietCompany||Settings.focus||holdDialoguePose||!CanPerform||StayPut.IsMatch(request.prompt)||
      TextConstraint(request.prompt)||DialogueInterruption.IsStop(request.prompt))return;
   p.aimX=p.dx;p.aimY=p.dy;
   if(p.find){
    if(reply.spotX<1||reply.spotX>999||reply.spotY<1||reply.spotY>999)return;
    p.aimX=reply.spotX*p.width/1000;p.aimY=reply.spotY*p.height/1000;
   }
   if(p.tracking){StartFollow(request);return;}
   guidance=new Guidance{picture=p,target=p.Id,window=p.root.ToInt64(),owner=request.owner,expires=Time.unscaledTime+18};
   TickGuide();
  }
  void TrackVisualPoint(Guidance a,float now){
   var p=a.picture;
   if(a.follow!=null){TickFollow(a,now);return;}
   if(Settings.disableScreenVision||!GuideBounds(p.root,out var bounds)||!bounds.Equals(p.window)||!GuideVisible(p.root)||
     GuideMinimized(p.root)||desktopSession is "locked" or "suspended"||desktop.LeftButtonDown()){
    EndGuide("visual_context_changed");return;
   }
   int x=p.left+p.aimX,y=p.top+p.aimY;
   if(now>=p.nextCheck){
    p.nextCheck=now+.25f;
    if(GuideRoot(GuideAt(new GuidePoint{x=x,y=y}),2)!=p.root||!desktop.VisibleOnUserDesktop()){
     EndGuide("visual_target_hidden");return;
    }
   }
   var center=desktop.ToOverlay(x,y)/Scale;
   float half=p.find?24:15;float width=p.find?32:26;
   var box=Rect.MinMaxRect(Mathf.Max(1,center.x-width),Mathf.Max(1,center.y-half),Mathf.Min(W-1,center.x+width),Mathf.Min(799,center.y+half));
   GuideStep(a,new GuideSpec(p.Id,"刚才的画面",null,null),box,now);
  }
 }
}

