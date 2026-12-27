using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using UnityEngine;

namespace Mori {
 public sealed partial class So1MateApp {
  const string ExternalId="windows.control",IconId="windows.icon";
  static readonly Regex AskPointer=new Regex("(?:鼠标|光标).{0,14}(?:哪|什么|啥|下面|指|停|旁边|这|那里|那儿)|我指|指着|指的|所指|这(?:个|项|里|儿|边|颗|块).{0,8}(?:按钮|菜单|选项|图标|按键|开关|控件|啥用|干嘛|干啥|做什么|什么用|是什么)|这个[呢嘛？?]?$|这是什么|这里点|点这里");
  static readonly Regex FindControl=new Regex(@"[「“『""](?<label>[^」”』""\r\n]{1,64})[」”』""]\s*(?<type>图标|按钮|选项|菜单|控件|复选框|单选按钮)");
  static readonly Regex PlainLabel=new Regex(@"(?:窗口里(?:的)?|找一下|找找|指一下|指指|帮我找|带我找|^(?!.*(?:窗口里|找一下|找找|指一下|指指|帮我找|带我找)))(?<label>[\p{L}\p{N}]{1,18}?)(?:的)?(?:按钮|复选框|单选按钮|菜单项)(?:在哪|在哪里|呢|吧|[？?！!，,。]|$)");
  static readonly Regex FindIcon=new Regex(@"(?:桌面(?:上)?(?:的)?|找到|指一下|指指|找找|找一下|指给我看)\s*(?<label>[^「」“”。，！？?！]{1,48}?)\s*(?:的)?图标");
  static readonly Regex AskLocation=new Regex("哪|找|指|位置|过去|带我");
  struct CursorMark {internal long root,ticks;internal int x,y;}
  readonly Queue<CursorMark> cursorTrail=new Queue<CursorMark>();
  CursorMark voiceMark,draftMark;
  ProbeTrack probe;
  static readonly int GuideHostPid=System.Diagnostics.Process.GetCurrentProcess().Id;
  sealed class ProbeTrack {
   internal Process process;
   internal ResponseRecord owner;
   internal Task<string> line;
   internal float deadline;
   internal ProbeReading reading;
   internal string state="missing";
   internal bool done;
  }
  // Only a short local history of positions. UI Automation is started by a
  // question, never by passive hover, and receives just the selected sample.
  void SampleExternal(){
   if(!Settings.guideExternal||!desktop.Available||!overlay){cursorTrail.Clear();return;}
   var v=desktop.ToScreen(Mathf.RoundToInt(Mouse.x*Scale),Mathf.RoundToInt(Mouse.y*Scale));
   var p=new GuidePoint{x=(int)v.x,y=(int)v.y};
   var root=GuideRoot(GuideAt(p),2);
   var now=DateTime.UtcNow.Ticks;
   cursorTrail.Enqueue(new CursorMark{root=root.ToInt64(),ticks=now,x=p.x,y=p.y});
   while(cursorTrail.Count>360||cursorTrail.Peek().ticks<now-2*TimeSpan.TicksPerSecond)cursorTrail.Dequeue();
  }
  string excerptConsent,excerptQuestion;
  float excerptUntil;
  bool TryExcerpt(string prompt){
   if(!Regex.IsMatch(prompt,@"^(?:(?:请|你|帮我|给我|麻烦|一下|能不能|可以|把|，|\s)){0,8}(?:划词解释|(?:解释|讲讲|翻译|读懂|分析|看)(?:一下|下|看)?(?:我|这|当前|的|刚才)*选(?:区|中|取|文)|(?:我|这|当前|刚才)*选(?:中|区|文).{0,15}(?:意思|解释|看懂|怎么理解))")||
      Regex.IsMatch(prompt,"不要|不用|别|不许|禁止|如果|假如|转述|[「“]"))return false;
   if(!Settings.guideExternal||!Settings.windows||Settings.focus||DesktopObservationQuiet){
    ShowChatLine("请先开启窗口感知和 Windows 指认，退出专注后再试。","本机 · 划词");return true;
   }
   if(!ChatBackendAvailable||Settings.connection.provider!="deepseek"){
    ShowChatLine("解释选文需要先连接 DeepSeek。","本机 · 划词");return true;
   }
   var mark=lockedVoiceGuide?voiceMark:cursorTrail.LastOrDefault();
   if(!lockedVoiceGuide&&draftMark.root!=0&&GuideProcess(new IntPtr(mark.root),out var pid)!=0&&pid==desktopInputProcess?.Id)mark=draftMark;
   if(mark.root==0||GuideProcess(new IntPtr(mark.root),out var targetPid)==0||targetPid==GuideHostPid||targetPid==desktopInputProcess?.Id||targetPid==managementProcess?.Id){
    ShowChatLine("鼠标放在选中的正文上，再叫我解释吧。","本机 · 划词");return true;
   }
   StartCoroutine(ProbeWindowsGuide(new ProbeRequest{selection=true,windows=true,root=mark.root,x=mark.x,y=mark.y},prompt,false));
   return true;
  }
  void AnswerExcerpt(string option){
   var text=excerptConsent;var prompt=excerptQuestion;
   ClearQuestion();editorQuestionId=null;
   ReadProbe();
   if(option!="first"||!Settings.windows||!Settings.guideExternal||!ProbeBox(out _)||probe.reading.label!=text||
      Time.unscaledTime>excerptUntil||currentResponse?.personaId!=memory.CurrentPersonaId||
      !ChatBackendAvailable||Settings.connection.provider!="deepseek"){
    StopProbe();ShowChatLine("未发送选文。","本机 · 划词");return;
   }
   workOwner=currentResponse.id;workWindow=null;workUntil=Time.unscaledTime+3;
   try{BeginModelRequest(prompt,false,excerpt:text);}
   catch(Exception){StopProbe();ShowChatLine("这次没能连接模型。","本机 · 划词");}
  }
  bool TryWindowsGuide(string prompt,bool afterChoice){
   if(!desktop.Available||!overlay||DialogueInterruption.IsStop(prompt)||prompt.Contains("看屏")||prompt.Contains("截屏")||prompt.Contains("截图"))return false;
   if(Regex.IsMatch(prompt,"(?:桌面|守一|桌伴).{0,3}管理页")||prompt.Contains("Windows 指认"))return false;
   var named=FindControl.Match(prompt);
   bool icon=named.Success&&named.Groups["type"].Value=="图标";
   // An explicit control name takes precedence over the hovered element,
   // including "这个窗口里…" where "这个" modifies the window.
   if(!named.Success&&AskLocation.IsMatch(prompt)){
    var candidate=PlainLabel.Match(prompt);
    var name=candidate.Groups["label"].Value;
    if(candidate.Success&&!Regex.IsMatch(name,"^(?:这|那|哪个|什么|我指|鼠标|光标|我的|下面|旁边|一个|当前|刚才)")&&
       !name.Contains("指着")&&!name.Contains("指的"))named=candidate;
   }
   if(!named.Success&&prompt.Contains("图标")&&AskLocation.IsMatch(prompt)&&!Regex.IsMatch(prompt,"走到|走向|走去")){
    named=FindIcon.Match(prompt);icon=named.Success;
   }
   var mark=lockedVoiceGuide?voiceMark:cursorTrail.LastOrDefault();
   if(!lockedVoiceGuide&&draftMark.root!=0&&GuideProcess(new IntPtr(mark.root),out var inputPid)!=0&&inputPid==desktopInputProcess?.Id)
    mark=draftMark;
   var own=lockedVoiceGuide?voiceGuide:hoveredGuide??editorGuide;
   if(!icon&&GuideLive&&(mark.root==guideWindow.root||!string.IsNullOrEmpty(own)))return false;
   if(!named.Success&&!AskPointer.IsMatch(prompt))return false;
   bool explicitRef=Regex.IsMatch(prompt,"鼠标|光标|我指|指着|所指|这个按钮|这个图标")||named.Success;
   if(!Settings.guideExternal){
    if(!explicitRef||!icon&&GuideLive)return false;
    ShowChatLine("想让我认外面的按钮或图标，可以在「能力与扩展」打开「Windows 指认」。","本机 · 指向");return true;
   }
   if(!named.Success&&Regex.IsMatch(prompt,"鼠标(?:坏|灵敏度|速度|品牌|推荐|买)|鼠标垫|移动鼠标|控制鼠标"))return false;
   if(!icon&&GuideLive&&Regex.IsMatch(prompt,"守一|桌伴管理|目标帧率|导入 VRM|重新分析表情"))return false;
   if(!icon&&(mark.root==0||GuideProcess(new IntPtr(mark.root),out var pid)==0||
       pid==GuideHostPid||pid==desktopInputProcess?.Id||pid==managementProcess?.Id)){
    // Never substitute our own settings catalogue for an obscured outside window.
    ClearGuideInput();
    ShowChatLine("这里被挡住了。先让按钮露出来，把鼠标放上去再问我吧。","本机 · Windows 指认");return true;
   }
   if(Settings.focus||DesktopObservationQuiet){
    ClearGuideInput();
    ShowChatLine("现在处于免打扰状态，我先不看其他窗口。","本机 · Windows 指认");return true;
   }
   ClearGuideInput();
   var req=new ProbeRequest{root=mark.root,x=mark.x,y=mark.y,windows=Settings.windows,icons=Settings.icons,desktop=icon,
    name=named.Success?named.Groups["label"].Value.Trim():null};
   StartCoroutine(ProbeWindowsGuide(req,prompt,afterChoice));
   return true;
  }
  void StopProbe(){
   var p=probe;probe=null;
   if(p?.process==null)return;
   try{if(!p.process.HasExited)p.process.Kill();}catch(Exception){}
   p.process.Dispose();p.process=null;
  }
  void DisableExternal(){
   if(guidance?.external==true)EndGuide("permission_changed");
   if(probe!=null&&probe.owner==currentResponse&&modelStatusLive?.pending==true)CancelModelRequest(false);
   StopProbe();cursorTrail.Clear();voiceMark=draftMark=default;
  }
  void ReadProbe(){
   var p=probe;if(p==null||p.done)return;
   if(p.owner!=currentResponse||!Settings.guideExternal||Settings.focus||DesktopObservationQuiet){StopProbe();return;}
   try{
    for(int i=0;i<8&&p.line.IsCompleted;i++){
     var line=p.line.GetAwaiter().GetResult();
     if(string.IsNullOrEmpty(line)||line.Length>2048){p.done=true;break;}
     var r=JsonUtility.FromJson<ProbeReading>(line);
     p.state=r.status;
     if(r.status!="ok"||!AllowedReading(r)){p.done=true;break;}
     p.reading=r;p.deadline=Time.unscaledTime+1.3f;
     p.line=p.process.StandardOutput.ReadLineAsync();
    }
    if(Time.unscaledTime>p.deadline)p.done=true;
   }catch(Exception){p.done=true;}
   if(p.done&&excerptConsent!=null){
    ClearQuestion();StopProbe();ShowChatLine("选区已变化，没发出去。","本机 · 划词");return;
   }
   if(p.done&&p.process!=null){
    try{if(!p.process.HasExited)p.process.Kill();}catch(Exception){}
    p.process.Dispose();p.process=null;
   }
  }
  bool AllowedReading(ProbeReading r)=>r!=null&&Settings.guideExternal&&(r.icon?Settings.icons:Settings.windows);
  bool ProbeBox(out Rect box){
   box=default;
   var r=probe?.reading;if(!AllowedReading(r)||probe.done||probe.owner!=currentResponse)return false;
   var root=new IntPtr(r.root);
   if(!GuideVisible(root)||GuideMinimized(root))return false;
   var a=desktop.ToOverlay(r.l,r.t)/Scale;var b=desktop.ToOverlay(r.r,r.b)/Scale;
   if(a.x<0||a.y<0||b.x>W||b.y>800||a.x>=b.x||a.y>=b.y)return false;
   box=Rect.MinMaxRect(a.x,a.y,b.x,b.y);
   return true;
  }
  static string RegionOf(ProbeReading r){
   if(!GuideBounds(new IntPtr(r.root),out var w)||w.r<=w.l||w.b<=w.t)return "";
   float x=((r.l+r.r)*.5f-w.l)/(w.r-w.l),y=((r.t+r.b)*.5f-w.t)/(w.b-w.t);
   string side=x<.33f?"左":x>.67f?"右":"";
   string level=y<.33f?"上":y>.67f?"下":"";
   string suffix=(side.Length+level.Length) switch {2=>"角",1=>"方",_=>"中间"};
   return (r.icon?"桌面":"窗口")+side+level+suffix;
  }
  IEnumerator ProbeWindowsGuide(ProbeRequest request,string prompt,bool afterChoice){
   StopProbe();
   var p=probe=new ProbeTrack{owner=currentResponse,deadline=Time.unscaledTime+3};
   try{
    p.process=Process.Start(new ProcessStartInfo(ManagerPath,"--guide-probe"){
     UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,RedirectStandardOutput=true,StandardOutputEncoding=Encoding.UTF8});
    p.process.StandardInput.WriteLine(Convert.ToBase64String(Encoding.UTF8.GetBytes(JsonUtility.ToJson(request))));
    p.process.StandardInput.Close();
    p.line=p.process.StandardOutput.ReadLineAsync();
   }catch(Exception){p.done=true;}
   while(probe==p&&!p.done&&p.reading==null)yield return null;
   if(probe!=p||currentResponse!=p.owner)yield break;
   if(request.selection){
    if(!ProbeBox(out _)||p.reading?.kind!="selection"){
     StopProbe();ShowChatLine("没读到选文。请把鼠标留在选中的正文上，最长 320 字。输入框和不支持划词的窗口读不到。","本机 · 划词");yield break;
    }
    var text=p.reading.label;
    AskQuestion("将鼠标处选中的 "+text.Length+" 字发给 DeepSeek 解释？",new[]{"发送选文","取消"},permission:true);
    excerptQuestion=prompt;excerptConsent=text;excerptUntil=Time.unscaledTime+30;
    yield break;
   }
   if(!ProbeBox(out _)){
    var reason=p.state=="private"?"输入区域里的内容我不读。指一下旁边的按钮试试？":
     p.state=="denied"?"请先在「能力与扩展」开启相应的窗口感知或桌面图标感知。":
     p.state=="ambiguous"?"我找到了几个同名控件，鼠标指到具体那个再问我吧。":
     "我没认出可见的按钮或桌面图标。要认图片，可以指着它说「看这里」，确认后只发蓝框内的画面。";
    StopProbe();ShowChatLine(reason,"本机 · Windows 指认");yield break;
   }
   var r=p.reading;
   string id=r.icon?IconId:ExternalId;
   // Arbitrary desktop file names stay local. Only system icons have shareable descriptions.
   bool localIcon=r.icon&&!new[]{"回收站","此电脑","网络","Recycle Bin","This PC"}.Contains(r.label);
   if(localIcon){
    // Keep the file label out of the persisted conversation and follow-up model history.
    PresentProbe(id,"这是"+RegionOf(r)+"的一个桌面图标。","本机 · Windows 指认",prompt,true);yield break;
   }
   if(!ChatBackendAvailable){
    PresentProbe(id,"这是"+r.kind+"「"+r.label+"」。"+(r.enabled?"":"目前不可用。"),"本机 · Windows 指认",prompt);yield break;
   }
   pendingGuide=new GuideQuery{active=true,external=true,pointed=id,items=new[]{
    new GuideItem{id=id,path=r.label,help=r.kind+"，位于"+RegionOf(r),state=r.enabled?"可用":"禁用"}}};
   try{BeginModelRequest(prompt,false,afterChoice);}
   catch(Exception){StopProbe();ShowChatLine("这一回没能连接模型，稍后再问我吧。","本机 · Windows 指认");}
   finally{pendingGuide=null;}
  }
  void PresentProbe(string id,string text,string source,string prompt,bool localLabel=false){
   var r=probe?.reading;
   if(!ProbeBox(out _)||id!=(r.icon?IconId:ExternalId)){
    StopProbe();ShowChatLine("刚才那一项现在没办法确认了，请再指一次。","本机 · Windows 指认");return;
   }
   if(!localLabel&&!text.Contains(r.label))text="「"+r.label+"」"+text;
   ShowChatLine(text,source);
   if(localLabel&&PresentationNow.DialogueSpeech&&Settings.connection.desktopBubble)
    Say(RegionOf(r)+"的「"+Limit(r.label,48)+"」。",5);
   if(StayPut.IsMatch(prompt)||DialogueInterruption.IsStop(prompt)||QuietCompany||Settings.focus||!CanPerform||holdDialoguePose){
    StopProbe();return;
   }
   guidance=new Guidance{external=true,target=id,owner=currentResponse,window=r.root,expires=Time.unscaledTime+22};
   TickGuide();
  }
 }
}

