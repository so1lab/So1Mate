using System;
using System.Collections;
using System.Linq;
using UnityEngine;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace Mori {
 public sealed partial class So1MateApp {
  const string DesktopLayoutLookup="mori.windows.desktop.inspect";
  const string DesktopLayoutSource="本机 · 桌面观察";
  ResponseRecord desktopLayoutOwner;
  bool desktopInventoryGaze;

  static readonly Regex DesktopLayoutSubject=new Regex(@"(?:电脑|Windows|系统)?桌面",RegexOptions.IgnoreCase);
  // Read icons only for an observation about the desktop. Merely mentioning a
  // destination somewhere else in a sentence about checking work is insufficient.
  const string DesktopNoun=@"\s*(?:(?:我的?|当前的?|现在的?|这[张个]|电脑的?|Windows|系统的?)\s*){0,3}桌面";
  static readonly Regex DesktopLayoutRequest=new Regex(
   @"(?:看[看下]|看一下|瞧[瞧下]|检查|观察)(?:一下)?"+DesktopNoun+
   @"|桌面[^，。；！？,;!?\r\n]{0,12}(?:整洁|乱不乱|凌乱|杂乱|清爽|摆得|布局|怎么样|什么样)|图标.*(?:多|少|几|怎么排)|(?:几|多少).*图标",RegexOptions.IgnoreCase);
  static readonly Regex DesktopDestination=new Regex(
   @"(?:存|放|写入?|导出|下载|生成|复制|移|搬|传|发|输出|新建|创建)(?:一份|文件)?(?:至|到|在|于)"+DesktopNoun,RegexOptions.IgnoreCase);
  static readonly Regex DesktopLayoutOtherTask=new Regex(@"(?:打开|移动|删除|清理|整理|排列|重排|归类|改名)\s*(?:(?:我的?|电脑)\s*)?桌面|桌面(?:的)?(?:截图|壁纸|背景)|桌面(?:上|里).*?(?:文件内容|文档内容|截图|壁纸|背景)|(?:怎么|如何)\s*(?:让|把|整理|清理)|(?:不要|不用|别)\s*(?:查看|看看|读取|检查|观察)");
  static readonly Regex DesktopInventoryQuestion=new Regex(@"桌面.{0,12}(?:有什么|有啥|有哪些|有谁)|(?:看看|观察|扫描)(?:一下)?(?:我的?|当前的?)?桌面[。！？?! ]*$");

  static bool WantsDesktopLayout(string prompt)=>DesktopLayoutSubject.IsMatch(prompt)&&!DesktopDestination.IsMatch(prompt)&&
    DesktopLayoutRequest.IsMatch(prompt)&&!DesktopLayoutOtherTask.IsMatch(prompt);

  static bool SceneQuestion(string prompt){
   if(prompt.Contains("桌面")&&Regex.IsMatch(prompt,@"有(?:点|一些)?(?:乱|整洁)|整洁|布局|图标.{0,4}(?:排|多|少)|桌面.{0,4}什么样"))return false;
   return prompt.Contains("桌面")&&Regex.IsMatch(prompt,@"有什么|有啥|有哪些|有谁|什么东西|看到什么|看见什么|几只|同伴|伙伴|桌宠|大肥鱼|(?:感知|观察|扫描|看看)(?:一下)?(?:我的?|当前的?)?桌面[。！？?! ]*$")||
    Regex.IsMatch(prompt,@"(?:另一只|另外一只|2[dD]的?|二维的?)(?:大肥鱼|桌宠|小鱼).{0,12}(?:在哪|在不在|在吗|看见|看到)|(?:看见|看得到|看到|有没有).{0,6}(?:另一只|另外一只|2[dD]|二维).{0,4}(?:大肥鱼|桌宠)");
  }
  // Consume the complete location question. A locative phrase followed by
  // another predicate belongs to the conversation, not the desktop sensor.
  static readonly Regex SelfPosition=new Regex(@"你(?:自己)?(?:现在|目前)?(?:站|坐|待|躲)?在(?:我的?|这个)?(?:桌面|屏幕|显示器)?(?:上|的)?(?:哪(?:里|儿|边|一?侧|一?角|一?块|个角落|个位置|个地方|个屏幕|个显示器|一?个屏)?|什么位置)(?:呢|呀|啊|啦|吗|哦|了|来着|嘛|哇)*\s*(?=$|[，,。！？?!；;…])");
  string observedCompanions;
  float companionsObservedAt;
  string OwnScreenRegion(DesktopMonitor[] monitors)=>ScreenRegion(desktop.ToScreen(
   Mathf.RoundToInt(feet.x*Scale),Mathf.RoundToInt(feet.y*Scale)),monitors);
  float desktopScanStart=-10,desktopScanEnd=-10;
  void StartDesktopScan(){desktopScanStart=Time.unscaledTime;desktopScanEnd=float.PositiveInfinity;}
  void EndDesktopScan(){desktopScanEnd=Time.unscaledTime;desktopInventoryGaze=false;}
  bool TryDesktopScanGaze(out Vector2 gaze,out float weight){
   gaze=Vector2.zero;weight=0;
   if(!desktopInventoryGaze||desktopLayoutOwner==null||holdDialoguePose||Settings.focus||QuietCompany||
      dragging||carrying||motions.ManualBusy||controlsVisible)return false;
   float age=Time.unscaledTime-desktopScanStart;
   float t=Mathf.Clamp01(age/.86f);
   gaze=new Vector2(-Mathf.Sin(t*2*Mathf.PI)*.31f,Mathf.Sin(t*Mathf.PI)*.12f);
   weight=Mathf.SmoothStep(0,1,age/.22f);
   return true;
  }
  void DrawDesktopScan(){
   float now=Time.unscaledTime;
   if(!overlay||now>=desktopScanEnd+.46f)return;
   float strength=Mathf.SmoothStep(0,1,(now-desktopScanStart)/.25f)*Mathf.SmoothStep(0,1,1-(now-desktopScanEnd)/.46f);
   for(int i=0;i<9;i++){
    float inset=i*2.1f;
    GUI.DrawTexture(new Rect(inset,inset,W-inset*2,800-inset*2),white,ScaleMode.StretchToFill,true,0,
     new Color(.24f,.67f,1f,.66f*strength*Mathf.Pow(1-i/9f,2)),2.4f,0);
   }
  }

  static string ScreenRegion(Vector2 at,DesktopMonitor[] monitors){
   var m=monitors.FirstOrDefault(x=>at.x>=x.left&&at.x<x.right&&at.y>=x.top&&at.y<x.bottom);
   if(m==null)return "屏幕边缘附近";
   float x=(at.x-m.left)/(m.right-m.left),y=(at.y-m.top)/(m.bottom-m.top);
   return (monitors.Length>1?(m.primary?"主屏":"副屏"):"屏幕")+
    (y<.33f?(x<.33f?"左上方":x>.67f?"右上方":"上方中央"):
     y>.67f?(x<.33f?"左下方":x>.67f?"右下方":"下方中央"):(x<.33f?"左侧":x>.67f?"右侧":"中央"));
  }

  bool TryDesktopLayoutChat(string prompt,bool grounded=false){
   bool self=!grounded&&SelfPosition.IsMatch(prompt),scene=SceneQuestion(prompt)&&!DesktopLayoutOtherTask.IsMatch(prompt)&&!DesktopDestination.IsMatch(prompt);
   if(!scene&&!self&&!WantsDesktopLayout(prompt))return false;
   var owner=currentResponse;
   owner.goal="inspect_desktop";
   if(!desktop.Available||!scene&&!self&&!Settings.icons){
    RecordTurnEffect(owner,"lookup",DesktopLayoutLookup,"skipped",Settings.icons?"Windows 桌面不可用。":"桌面图标感知未开启。");
    ShowChatLine(Settings.icons?"我现在连不上 Windows 桌面。":"我还没有读取图标的权限。你可以在「能力与扩展」打开桌面图标感知，再问我一次。",DesktopLayoutSource);
    return true;
   }
   desktopLayoutOwner=owner;StartDesktopScan();
   desktopInventoryGaze=scene&&DesktopInventoryQuestion.IsMatch(prompt);
   if(desktopInventoryGaze&&mind.State=="Walk"&&dialogueWalk==null){
    motions.StopAutomatic();
    mind.Set("Look","停下脚步看看桌面。",1.5f);
   }
   RecordTurnEffect(owner,"lookup",DesktopLayoutLookup,"running");
   StartCoroutine(ReadDesktopLayout(owner,scene,self,desktopInventoryGaze));
   return true;
  }

  bool CancelDesktopLayout(bool notify=false){
   var owner=desktopLayoutOwner;
   if(owner==null)return false;
   desktopLayoutOwner=null;EndDesktopScan();
   RecordTurnEffect(owner,"lookup",owner.goal=="inspect_actor"?"mori.actors.inspect":DesktopLayoutLookup,"cancelled");
   if(notify)AddChat("notice","已停止等待桌面读取。",DesktopLayoutSource,owner);
   chatHistoryDirty=Settings.saveLocalConversation;
   chatRevision++;
   return true;
  }

  IEnumerator ReadDesktopLayout(ResponseRecord owner,bool scene,bool self,bool reactToMaid){
   bool needIcons=!self||scene;
   var read=needIcons&&Settings.icons?ReadDesktopIconInventory():null;
   // Keep the desktop border readable for short native queries and sample positions at the end.
   float minimumScan=reactToMaid?.85f:.44f;
   while(desktopLayoutOwner==owner&&(Time.unscaledTime-desktopScanStart<minimumScan||read!=null&&!read.IsCompleted))yield return null;
   if(read?.IsFaulted==true)_=read.Exception;
   if(desktopLayoutOwner!=owner)yield break;
   if(currentResponse!=owner||owner.personaId!=memory.CurrentPersonaId||!scene&&!self&&!Settings.icons){CancelDesktopLayout();yield break;}
   var inventory=read?.Status==TaskStatus.RanToCompletion&&Settings.icons?read.Result:null;
   var monitors=desktop.ReadMonitors();
   bool iconsOK=inventory?.status=="available"&&inventory.items!=null;
   ActorDescription maid=null;
   string text;
   if(scene||self){
    text=(dragging?"我正被你提在":perched?"我坐在":"我在")+OwnScreenRegion(monitors)+"。";
    if(scene){
     actorTopic=true;lastActorScene=null;
     if(Settings.windows){
      var others=SocialWindows();
      var seen=others?.Where(v=>monitors.Any(m=>v.x>=m.left&&v.x<m.right&&v.y>=m.top&&v.y<m.bottom)).ToArray();
      observedCompanions=seen==null?"这次没读到同伴的窗口信息。":seen.Length==0?"当前桌面没发现 2D 大肥鱼的窗口。":
       seen.Length==1?"还有一只 2D 大肥鱼，它的窗口在"+ScreenRegion(seen[0],monitors)+"。":
       $"还有 {seen.Length} 个 2D 大肥鱼桌宠窗口，分别在"+string.Join("、",seen.Select(v=>ScreenRegion(v,monitors)))+"。";
      if(seen?.Length==1){
       var peer=ReadSingleDshPeer();
       BindPeer(owner,peer,peer!=null&&PeerReferent?.actorRef=="dsh:"+peer.id?PeerReferent.actorAlias:null);
       if(reactToMaid&&peer?.appearance==ReviewedMaidAppearance)maid=peer;
      }
      companionsObservedAt=Time.unscaledTime;
      text+=observedCompanions;
     }else text+="窗口感知未开启，我还看不到其他桌宠。";
     if(iconsOK)text+=inventory.truncated?$"另外，至少有 {inventory.items.Count} 个可见图标。":$"另外，有 {inventory.items.Count} 个可见图标。";
     else text+=Settings.icons?"这次没读到图标数量。":"图标感知未开启。";
    }
   }else text=iconsOK?DescribeDesktopLayout(inventory,monitors):"我这次没读到 Windows 的桌面图标，暂时没法判断。过一会儿可以再问我。";
   desktopLayoutOwner=null;EndDesktopScan();
   RecordTurnEffect(owner,"lookup",DesktopLayoutLookup,scene||self||iconsOK?"succeeded":"failed",text);
   if(maid!=null){
    yield return PlayMaidReaction(owner,maid.id,text);
    yield break;
   }
   if(reactToMaid)RecordMaidReaction(owner,"skipped",Settings.windows?"本次扫描没有确认到女仆大肥鱼的窗口和造型":"窗口感知已关闭");
   ShowChatLine(text,DesktopLayoutSource);
  }

  internal static string DescribeDesktopLayout(DesktopIcons inventory,DesktopMonitor[] monitors){
   int total=inventory.items.Count;
   if(total==0)return "我没看到可见的桌面图标，图标这一层看起来很清爽。";
   var primary=monitors.FirstOrDefault(m=>m.primary)??monitors.FirstOrDefault();
   string count=inventory.truncated?$"我读到了至少 {total} 个可见图标。":$"我刚数了下，桌面有 {total} 个可见图标。";
   if(primary==null||primary.right<=primary.left)return count+" 这次没有拿到屏幕边界，图标的分布还判断不了。";
   var items=inventory.items.Where(i=>InsideScreen(i,primary)).ToArray();
   if(items.Length==0)return count+" 主屏上没有读到图标，其余屏幕要单独看。";
   int width=primary.right-primary.left;
   int[] bands=new int[3];
   foreach(var icon in items){
    int band=(int)((long)(icon.x-primary.left)*3/width);
    bands[band]++;
   }
   string scope=monitors.Length>1?$"其中主屏 {items.Length} 个。 ":" ";
   int most=bands.Max();
   int side=Array.IndexOf(bands,most);
   string region=side==0?"左侧":side==1?"中间":"右侧";
   // Cluster nearby horizontal positions as columns, independent of taskbar and DPI.
   int tolerance=Math.Clamp(width/100,8,24);
   int aligned=0,columnCount=0,anchor=0,occupants=0;
   foreach(int x in items.Select(i=>i.x).OrderBy(x=>x)){
    if(occupants>0&&x-anchor>tolerance){
     if(occupants>=2){aligned+=occupants;columnCount++;}
     occupants=0;
    }
    if(occupants==0)anchor=x;
    occupants++;
   }
   if(occupants>=2){aligned+=occupants;columnCount++;}
   string distribution=most*3>=items.Length*2?
    $"{most} 个集中在{region}。":$"左、中、右分别有 {bands[0]}、{bands[1]}、{bands[2]} 个。";
   string layout=items.Length<4?"图标不多，整体挺清爽。":
    aligned*4>=items.Length*3?$"大多沿 {columnCount} 列排着，{(items.Length>=30?"数量偏多，但排布挺规整。":"排布挺规整。")}":
    most*3>=items.Length*2?"多数图标集中在一块，其余位置比较空。":"图标分得比较开，想留更多空白的话，可以把常用图标集中到一侧。";
   return count+scope+distribution+layout;
  }

  static bool InsideScreen(DesktopIcon icon,DesktopMonitor screen)=>icon.x>=screen.left&&icon.x<screen.right&&
    icon.y>=screen.top&&icon.y<screen.bottom;
 }
}
