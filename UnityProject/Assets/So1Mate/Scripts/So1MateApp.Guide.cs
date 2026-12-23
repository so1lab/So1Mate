using System;
using System.Linq;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using UnityEngine;

namespace Mori {
 public sealed partial class So1MateApp {
  // Guide targets are capabilities, not arbitrary window text. Only this small
  // catalogue and the semantic ID selected by the user cross the core boundary.
  sealed class GuideSpec {
   internal readonly string id,name,parent,help;
   internal GuideSpec(string id,string name,string parent,string help){
    this.id=id;this.name=name;this.parent=parent;this.help=help;
   }
  }
  static readonly GuideSpec[] Guides={
   new("home","概览",null,"查看状态、待办与最近活动"),
   new("talk","聊天",null,"查看对话记录与待处理建议"),
   new("avatar","角色与表情",null,"管理外观、表情和角色档案"),
   new("motion","动作与行为",null,"试播动作并设置自主行为"),
   new("display","显示与性能",null,"调整帧率、画面质量和光照"),
   new("memory","性格与记忆",null,"角色性格、相处约定和记忆"),
   new("access","能力与扩展",null,"授权电脑能力、语音交互、管理扩展"),
   new("desktop_interaction","桌面互动","access","在能力中心打开桌面互动，可设置窗口、图标和鼠标指向"),
   new("external","Windows 指认","desktop_interaction","允许桌伴在你提问时指认外部按钮和桌面图标，需要另外开启对应的感知权限"),
   new("ai","AI 与连接",null,"配置模型服务、地址与密钥"),
   new("about","关于守一桌伴",null,"版本信息与检查更新"),
   new("quickAvatar","角色与表情","home","概览卡片里的快捷入口，打开角色工作台管理模型、表情与档案"),
   new("quickTalk","去桌面对话","home","打开桌伴旁的输入框"),
   new("quickMotion","打开动作库","home","直接进入动作库"),
   new("quickAI","打开连接设置","home","进入 AI 与连接页"),
   new("focus","专注开关","home","进入或结束专注模式"),
   new("reset","恢复默认","display","把显示选项填回默认值，需要应用后才生效"),
   new("model","角色模型","avatar","切换当前工作台管理的模型，不直接更换桌面角色"),
   new("vrm","导入 VRM","avatar","从本机选取 VRM 角色模型导入工作台"),
   new("faces","表情","avatar","管理当前模型的表情"),
   new("analyze","重新分析表情","faces","对所选模型进行本地表情分析，保留手动设置"),
   new("vrma","导入 VRMA","motion","导入本地 VRMA 动作文件，不是角色模型"),
   new("sync","同步方式","display","垂直同步跟随刷新率，选自选帧率才可手动设目标帧率"),
   new("fps","目标帧率","display","选择活跃时的帧数上限。同步方式选自选帧率，选好后点应用显示设置"),
   new("idle","空闲渲染上限","display","限制空闲时帧率以节省资源，拖拽、对话或播放动作时暂停限帧"),
   new("aa","抗锯齿","display","MSAA 用来平滑模型边缘，较高倍率会增加渲染开销"),
   new("light","全局主光倍率","display","在每个模型自己的亮度上再乘全局光照倍率"),
   new("apply","应用显示设置","display","保存本页显示与性能参数")
  };
  static GuideSpec Spec(string id)=>Guides.FirstOrDefault(g=>g.id==id);
  static string GuidePath(GuideSpec g)=>g.parent==null?g.name:GuidePath(Spec(g.parent))+" → "+g.name;
  [Serializable] sealed class GuideItem {public string id,path,help,state;}
  [Serializable] sealed class GuideQuery {public bool active,external;public string pointed,previous;public GuideItem[] items;}
  [StructLayout(LayoutKind.Sequential)] struct GuideRect {internal int l,t,r,b;}
  [StructLayout(LayoutKind.Sequential)] struct GuidePoint {internal int x,y;}
  [DllImport("user32.dll",EntryPoint="GetWindowRect")] static extern bool GuideBounds(IntPtr h,out GuideRect rect);
  [DllImport("user32.dll",EntryPoint="GetAncestor")] static extern IntPtr GuideRoot(IntPtr h,uint flags);
  [DllImport("user32.dll",EntryPoint="WindowFromPoint")] static extern IntPtr GuideAt(GuidePoint point);
  [DllImport("user32.dll",EntryPoint="IsWindowVisible")] static extern bool GuideVisible(IntPtr h);
  [DllImport("user32.dll",EntryPoint="IsIconic")] static extern bool GuideMinimized(IntPtr h);
  [DllImport("user32.dll",EntryPoint="IsChild")] static extern bool GuideChild(IntPtr parent,IntPtr child);
  [DllImport("user32.dll",EntryPoint="GetWindowThreadProcessId")] static extern uint GuideProcess(IntPtr h,out int pid);
  GuideWindow guideWindow;
  float guideSeen;
  void ReadGuide(GuideWindow next){
   if(next==null||managementProcess==null||managementProcess.HasExited||next.widgets==null||next.widgets.Length>48)return;
   if(GuideProcess(new IntPtr(next.root),out var pid)==0||pid!=managementProcess.Id)return;
   guideWindow=next;guideSeen=Time.unscaledTime;
  }
  bool GuideLive=>guideWindow!=null&&Time.unscaledTime-guideSeen<2&&GuideVisible(new IntPtr(guideWindow.root))&&!GuideMinimized(new IntPtr(guideWindow.root));
  GuideWidget Widget(string id)=>guideWindow?.widgets.FirstOrDefault(w=>w!=null&&id==w.id);
  bool LocateGuide(GuideWidget w,out Rect area,bool hit=false){
   area=default;
   if(w==null||!GuideLive)return false;
   var h=new IntPtr(w.handle);
   if(!GuideVisible(h)||GuideRoot(h,2).ToInt64()!=guideWindow.root||!GuideBounds(h,out var r))return false;
   var a=desktop.ToOverlay(r.l,r.t)/Scale;var b=desktop.ToOverlay(r.r,r.b)/Scale;
   if(a.x<0||a.y<0||b.x>W||b.y>800||b.x<=a.x||b.y<=a.y)return false;
   area=Rect.MinMaxRect(a.x,a.y,b.x,b.y);
   if(hit&&!area.Contains(Mouse))return false;
   var xy=hit?desktop.ToScreen(Mathf.RoundToInt(Mouse.x*Scale),Mathf.RoundToInt(Mouse.y*Scale)):new Vector2((r.l+r.r)/2,(r.t+r.b)/2);
   var top=GuideAt(new GuidePoint{x=(int)xy.x,y=(int)xy.y});
   // WindowFromPoint skips disabled children. Accept their immediate parent, never a covering app.
   return top==h||GuideChild(h,top)||!w.enabled&&GuideChild(top,h)&&GuideRoot(top,2).ToInt64()==guideWindow.root;
  }

  struct GuideSample {internal long utc;internal string id;}
  readonly Queue<GuideSample> guideSamples=new Queue<GuideSample>();
  string hoveredGuide,stableGuide,voiceGuide,editorGuide;
  bool lockedVoiceGuide;
  void ClearGuideInput(){voiceGuide=editorGuide=null;lockedVoiceGuide=false;draftMark=default;}
  float hoverSince,stableAt;
  void SampleGuide(){
   string next=null;
   if(GuideLive){
    var cursor=desktop.ToScreen(Mathf.RoundToInt(Mouse.x*Scale),Mathf.RoundToInt(Mouse.y*Scale));
    var top=GuideAt(new GuidePoint{x=(int)cursor.x,y=(int)cursor.y});
    if(GuideRoot(top,2).ToInt64()==guideWindow.root){
     foreach(var w in guideWindow.widgets){
      if(w==null)continue;
      var h=new IntPtr(w.handle);
      if((h==top||GuideChild(h,top)||!w.enabled)&&LocateGuide(w,out _,true)){next=w.id;break;}
     }
     if(next==null)stableGuide=null;
    }
   }else stableGuide=null;
   var now=DateTime.UtcNow.Ticks;
   if(next!=hoveredGuide||guideSamples.Count==0){
    hoveredGuide=next;hoverSince=Time.unscaledTime;
    guideSamples.Enqueue(new GuideSample{utc=now,id=next});
   }
   while(guideSamples.Count>64)guideSamples.Dequeue();
   if(next!=null&&Time.unscaledTime-hoverSince>.22f){stableAt=Time.unscaledTime;stableGuide=next;}
  }
  void LockVoiceGuide(long ticks){
   lockedVoiceGuide=true;
   voiceMark=cursorTrail.LastOrDefault(p=>p.ticks<=ticks);
   if(voiceMark.root==0&&!Settings.disableScreenVision&&desktop.Available)voiceMark=CurrentVisualPoint();
   var atPress=guideSamples.LastOrDefault(s=>s.utc<=ticks);
   voiceGuide=atPress.utc!=0?atPress.id:hoveredGuide;
   editorGuide=null;
  }
  void LockEditorGuide(){
   ClearGuideInput();
   editorGuide=hoveredGuide??(Time.unscaledTime-stableAt<5?stableGuide:null);
  }
  static readonly Regex UiReference=new Regex(@"鼠标|光标|按钮|控件|指的|指着|给我指|指给我|指一下|指一指|指下|点哪|在哪.{0,3}(改|调|设|开|导入)|帧率|帧数|fps|抗锯齿|主光|垂直同步|导入.{0,5}(角色|模型|动作|vrm)|重新分析表情|显示设置|管理页",RegexOptions.IgnoreCase);
  static readonly Regex Deictic=new Regex(@"这个|那个|这项|那项|这里|这儿|这边|这会|点它|点了|旁边|干嘛|什么用|干啥|这一项");
  GuideQuery CaptureGuide(string prompt){
   var pointer=lockedVoiceGuide?voiceGuide:hoveredGuide??editorGuide;
   ClearGuideInput();
   if(!UiReference.IsMatch(prompt)&&!(pointer!=null&&Deictic.IsMatch(prompt))&&
      !(GuideLive&&Guides.Any(g=>prompt.Contains(g.name))&&Regex.IsMatch(prompt,"哪|怎么|如何|什么|怎样")))return null;
   if(!GuideLive&&!Regex.IsMatch(prompt,"鼠标|光标|控件|按钮|指给我|给我指|指的|指着"))return null;
   if(DialogueInterruption.IsOnlyStop(prompt))return null;
   var previous=Time.unscaledTime-previousGuideAt<90&&previousPersona==memory.CurrentPersonaId?previousGuide:null;
   return new GuideQuery{active=true,previous=previous,pointed=pointer,items=Guides.Select(g=>{
    var w=Widget(g.id);
    return new GuideItem{id=g.id,path=GuidePath(g),help=g.help,state=LocateGuide(w,out _)?w.enabled?"可用":"禁用":"未显示"};
   }).ToArray()};
  }
  GuideQuery pendingGuide;
  string previousGuide,previousPersona;
  float previousGuideAt;
  Vector2 GuideJoint(bool hand,int side){
   var p=camera3d.WorldToScreenPoint(pet.GuideJoint(hand,side));
   return new Vector2(p.x,Screen.height-p.y)/Scale;
  }
  // A reference to someone pointing in a story does not authorise a
  // Windows probe. Leave the whole utterance intact for Core to interpret.
  internal static bool ReportedPointer(string prompt){
   if(string.IsNullOrWhiteSpace(prompt)||!Regex.IsMatch(prompt,"指着|指的|所指|我指|指了指"))return false;
   var visible=Regex.Replace(prompt,"[「“『\"]([^」”』\"\\r\\n]+)[」”』\"]", " ");
   if(Regex.IsMatch(visible,"指着|指的|所指|我指|指了指")&&!Regex.IsMatch(visible,
     @"(?:他|她|它|别人|人家|同事|朋友|同学|老师|孩子|有人|大家|对方|刚才|刚刚|刚在|那时|当时|昨天).{0,12}(?:指着|指的|所指|指了指)|(?:指着|指了指).{0,24}(?:说|问|告诉|笑|喊|解释|提醒)"))return false;
   // A subsequent request, or the user's own real cursor, still works.
   if(Regex.IsMatch(visible,@"(?:帮我|请你|你能|给我|看看|看下|麻烦你).{0,10}(?:我指|光标|鼠标|按钮|图标|屏幕|指一下)|(?:^|[，。！？,!?]\s*)(?:现在|你看|那|再)?(?:我(?:正|现在|用鼠标)?指|鼠标|光标).{0,16}(?:什么|哪个|哪儿|哪里|做啥|怎么|[?？])"))return false;
   return !Regex.IsMatch(visible,@"(?:^|[，。！？,!?]\s*)(?:请|麻烦)?(?:帮我|你来|给我|你能)?(?:找一下|指给我|指一下|指一指|看看屏幕|看一下这里|看这里)");
  }
  bool RouteGuide(string prompt,bool afterChoice){
   if(TryWindowsGuide(prompt,afterChoice))return true;
   var q=CaptureGuide(prompt);
   if(q==null)return false;
   if(!ChatBackendAvailable){
    var target=Spec(q.pointed);
    if(target==null)return false;
    AnswerGuide(target.id,target.name+"，"+target.help+"。","本机 · 控件说明",prompt,q);
   }else{
    pendingGuide=q;
    try{BeginModelRequest(prompt,false,afterChoice);}finally{pendingGuide=null;}
   }
   return true;
  }

  const string GuideMove="move.guide";
  bool GuideJog=>dialogueWalk?.option.id==GuideMove&&Mathf.Abs(dialogueWalk.from-dialogueWalk.option.target)>175;
  sealed class Guidance {
   internal string target,step;
   internal int change;
   internal long window;
   internal ResponseRecord owner;
   internal float expires,since,pointed;
   internal Rect bounds;
   internal bool checkedBack,reached,external;
   internal VisualPatch picture;
   internal FollowState follow;
   internal int side;
  }
  Guidance guidance;
  void AnswerGuide(string id,string text,string source,string prompt,GuideQuery q){
   var g=Spec(id);
   // Two separately positioned shortcuts may share a caption.
   var underCursor=Spec(q?.pointed);
   if(underCursor!=null&&g?.name==underCursor.name&&Deictic.IsMatch(prompt)){
    id=underCursor.id;g=underCursor;
   }
   bool pointerOnly=Regex.IsMatch(prompt,"鼠标|光标|指着|指的")&&!Guides.Any(a=>prompt.Contains(a.name));
   if(g==null||q==null||pointerOnly&&id!=q.pointed){
    ShowChatLine("我没认准你指的这项。把鼠标停在守一管理页的按钮或选框上，再问我吧。","本机 · 指向");return;
   }
   previousGuide=id;previousGuideAt=Time.unscaledTime;previousPersona=memory.CurrentPersonaId;
   if(!text.Contains(g.name))text=g.name+" · "+text;
   ShowChatLine(text,source);
   if(!GuideLive||StayPut.IsMatch(prompt)||DialogueInterruption.IsStop(prompt)||QuietCompany||Settings.focus||!CanPerform||holdDialoguePose)return;
   if(q.pointed==id&&!LocateGuide(Widget(id),out _))return;
   guidance=new Guidance{target=id,window=guideWindow.root,owner=currentResponse,change=guideWindow.change,expires=Time.unscaledTime+20};
   TickGuide();
  }
  void EndGuide(string reason){
   var a=guidance;if(a==null)return;
   guidance=null;
   if(a.external)StopProbe();
   if(a.follow!=null){
    a.follow.Dispose();
    RecordTurnEffect(a.owner,"lookup",a.target,reason=="elapsed"?"completed":"stopped",reason);
    string status=reason switch{
     "elapsed"=>"已到 20 秒，追踪结束。",
     "target_lost"=>"没能继续锁定目标，已停止追踪。",
     "target_hidden"=>"蓝框被遮挡或窗口已变化，已停止追踪。",
     _=>"追踪已停止。"
    };
    if(a.owner==currentResponse)AddChat("notice",status,"本机 · 视觉追踪",a.owner,true);
   }
   if(dialogueWalk?.option.id==GuideMove)FinishDialogueWalk(false,reason);
   pointAtUntil=0;pet.GuideArm=Vector2.zero;
   RecordTurnEffect(a.owner,"guide",a.step??a.target,a.reached?"shown":"interrupted",reason);
   if(Debug.isDebugBuild||Environment.GetCommandLineArgs().Contains("--qa-gesture-speech"))Debug.Log("Guide end "+a.target+" "+reason);
  }
  void TickGuide(){
   var a=guidance;if(a==null)return;
   float now=Time.unscaledTime;
   if(a.picture==null&&!a.external&&(!GuideLive||a.window!=guideWindow.root)||now>=a.expires||a.owner!=currentResponse||!CanPerform||Settings.focus||
      DesktopObservationQuiet||holdDialoguePose||QuietCompany||controlsVisible||motions.ManualBusy||placedHigh||!overlay){
    EndGuide("unavailable");return;
   }
   if(a.picture!=null){TrackVisualPoint(a,now);return;}
   if(a.external){
    if(!ProbeBox(out var outside)||probe.reading.root!=a.window){
     EndGuide("target_lost");return;
    }
    if(outside.Contains(Mouse)&&desktop.LeftButtonDown()){EndGuide("user_click");return;}
    GuideStep(a,new GuideSpec(a.target,probe.reading.kind,null,null),outside,now);
    return;
   }
   var spec=Spec(a.target);
   while(spec!=null&&Widget(spec.id)==null)spec=Spec(spec.parent);
   if(spec==null||!LocateGuide(Widget(spec.id),out var box)){
    EndGuide("hidden");return;
   }
   if(guideWindow.change!=a.change){
    a.change=guideWindow.change;
    if(guideWindow.changed==a.target||guideWindow.changed!=a.step&&guideWindow.changed!=spec.id){
     EndGuide("user_changed_control");return;
    }
   }
   GuideStep(a,spec,box,now);
  }
  void GuideStep(Guidance a,GuideSpec spec,Rect box,float now){
   bool changed=a.step!=spec.id;
   if(changed){
    if(a.step!=null&&!GuidePath(spec).StartsWith(GuidePath(Spec(a.step))+" → ",StringComparison.Ordinal)){EndGuide("left_page");return;}
    if(dialogueWalk?.option.id==GuideMove)FinishDialogueWalk(false,"next_step");
    a.step=spec.id;a.since=now;a.reached=false;a.checkedBack=false;a.side=0;
    a.expires=now+22;pet.GuideArm=Vector2.zero;pointAtUntil=0;
   }
   a.bounds=box;
   // Higher controls need a wider stance so the forearm clears the cheek.
   float height=Mathf.Max(0,feet.y-pet.Root.localScale.y*130-box.center.y);
   float gap=Mathf.Clamp(pet.Root.localScale.x*100+height*.27f,75,180);
   float left=box.xMin-gap,right=box.xMax+gap;
   bool tracking=a.follow!=null;
   if(a.side==0)a.side=feet.x<box.center.x?-1:1;
   if(left<DesktopEdgeInset)a.side=1;
   if(right>W-DesktopEdgeInset)a.side=-1;
   float dest=Mathf.Clamp(a.side<0?left:right,DesktopEdgeInset,W-DesktopEdgeInset);
   if(dialogueWalk?.option.id==GuideMove){
    if(tracking)return; // Do not chase the moving target with the feet.
    dialogueWalk.option.target=goal.x=dest;a.owner.moveTargetX=dest;return;
   }
   bool clear=a.side<0?feet.x<box.xMin-65:feet.x>box.xMax+65;
   // The target can cross the character during a long approach.
   // Once that first walk ends only the gaze and arm should follow it.
   bool reposition=tracking&&(a.reached||a.follow.approached);
   if(reposition&&Mathf.Abs(box.center.x-feet.x)>24)a.side=feet.x<box.center.x?-1:1;
   if(!reposition&&Mathf.Abs(feet.x-dest)>(clear?44:12)){
    if(!CanDialogueWalk()||!StartDialogueWalk(new DialogueWalkOption{id=GuideMove,target=dest},a.owner)){
     EndGuide("body_busy");return;
    }
    if(tracking)a.follow.approached=true;
    a.reached=false;pet.GuideArm=Vector2.zero;pointAtUntil=0;
    return;
   }
   if(!a.reached){
    a.reached=true;a.pointed=now;
    mind.Set("Idle","给你指一下「"+spec.name+"」。",tracking?FollowSeconds+1:a.step==a.target?5:12);
    RecordTurnEffect(a.owner,"guide",a.step,"pointing",null);
   }
   float elapsed=now-a.pointed;
   if(!tracking&&elapsed>(a.step==a.target?4.6f:11)){EndGuide("elapsed");return;}
   iconPoint=box.center;pointAtUntil=Time.time+.15f;
   var shoulder=GuideJoint(false,-a.side);
   var delta=iconPoint-shoulder;
   // Keep the pointing hand and the dotted guide on the same side while
   // a moving subject crosses the shoulder line. Fade down near the switch.
   if(tracking)delta.x=-a.side*Mathf.Max(5,-a.side*delta.x);
   float weight=Mathf.SmoothStep(0,1,(elapsed-.12f)/.42f)*(1-Mathf.SmoothStep(0,1,(elapsed-3.55f)/.8f));
   if(tracking)weight=Mathf.SmoothStep(0,1,(elapsed-.08f)/.36f)*Mathf.SmoothStep(.28f,1,Mathf.Clamp01(Mathf.Abs(iconPoint.x-feet.x)/50));
   pet.GuideArm=new Vector2(delta.x,-delta.y).normalized*weight;
   if(elapsed>=1.1f&&!a.checkedBack&&(!tracking||a.follow.visible)&&SafeDaily&&dailyId==0)
    a.checkedBack=StartDaily(13,null,null,delta.x);
  }
  void DrawGuide(){
   var a=guidance;
   if(a==null)return;
   if(a.follow!=null){DrawFollowStatus(a);if(!a.follow.visible)return;}
   var box=a.bounds;
   float pulse=.5f+.5f*Mathf.Sin((Time.unscaledTime-a.since)*4);
   box.xMin=Mathf.Max(1,box.xMin-4);box.yMin=Mathf.Max(1,box.yMin-4);
   box.xMax=Mathf.Min(W-1,box.xMax+4);box.yMax=Mathf.Min(799,box.yMax+4);
   GUI.DrawTexture(box,white,ScaleMode.StretchToFill,true,0,new Color(.12f,.7f,.88f,.72f+.23f*pulse),2.2f,8);
   if(!a.reached)return;
   var start=GuideJoint(true,-a.side);
   var end=new Vector2(a.side<0?box.xMin-6:box.xMax+6,box.center.y);
   Vector2 head=Vector2.zero;
   float avoid=0;
   if(a.follow!=null){
    head=DesktopHead();
    avoid=Mathf.Clamp((feet.y-head.y)*.49f,20,90);
    // End at the nearest edge along the hand-to-target ray, even overhead.
    var v=start-box.center;
    float ratio=Mathf.Max(Mathf.Abs(v.x)/(box.width*.5f+5),Mathf.Abs(v.y)/(box.height*.5f+5));
    if(ratio<=1)return;
    end=box.center+v/ratio;
   }
   float length=Vector2.Distance(start,end);
   float show=Mathf.Clamp01((Time.unscaledTime-a.pointed-.18f)*2.5f)*Mathf.Clamp01(pet.GuideArm.magnitude*2);
   for(float d=7;d<length*show;d+=12){
    var p=Vector2.Lerp(start,end,d/length);
    if(avoid>0&&(p-head).sqrMagnitude<avoid*avoid)continue;
    GUI.DrawTexture(new Rect(p.x-2,p.y-2,4,4),white,ScaleMode.StretchToFill,true,0,new Color(.12f,.72f,.95f,.85f),0,2);
   }
  }
 }
}

