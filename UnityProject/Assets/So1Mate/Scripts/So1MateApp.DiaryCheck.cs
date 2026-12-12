using System;
using System.Collections;
using System.Linq;
using UnityEngine;
namespace Mori {
 public sealed partial class So1MateApp {
  IEnumerator CheckDiary(bool restart){
   bool ok=true,offline=Environment.GetCommandLineArgs().Contains("--diary-offline");
   bool growth=Environment.GetCommandLineArgs().Contains("--qa-diary-growth");
   if(offline)Settings.disableDiaryAI=true;
   void Test(bool value,string label){ok&=value;Debug.Log("DIARY "+(value?"PASS ":"FAIL ")+label);}
   IEnumerator WaitFor(Func<bool> ready,float seconds=6){
    float until=Time.realtimeSinceStartup+seconds;
    while(!ready()&&Time.realtimeSinceStartup<until)yield return null;
   }
   IEnumerator Ask(string prompt){
    int n=conversation.Count;
    BeginChat(prompt);
    yield return WaitFor(()=>!modelStatusLive.pending,75);
    yield return new WaitForSecondsRealtime(.85f);
    var line=conversation.LastOrDefault();
    Test(conversation.Count>n&&line?.role=="assistant"&&line?.source=="deepseek-flash"&&desktopReply==line.text,
     prompt+" => "+line?.text+" source="+line?.source);
   }
   mind.Autonomous=false;Settings.windows=false;nextDesktopObservation=Time.unscaledTime+230;
   yield return new WaitForSecondsRealtime(3);
   if(!desktop.HasStartupVirtualDesktop||Settings.avatarId!="builtin"||!desktop.IsolatedContact||Diary?.status!="ok"||SelfManagedChat){
    Debug.LogError("DIARY invalid setup "+Diary?.status+" "+Diary?.stamp);Application.Quit(1);yield break;
   }
   Debug.Log("DIARY "+memory.Avatar(Settings.avatarId).name+" restart="+restart+" rows="+Diary.entries.Length);
   if(!offline)SaveModelProfile(ModelEndpoint.Normalize(new ModelProfile{enabled=true,includeMemory=true,desktopBubble=true}),null);
   if(!offline&&(!hasApiKey||Settings.connection.provider!="deepseek")){Debug.LogError("DIARY no key");Application.Quit(1);yield break;}
   ResetChat();
   if(growth)Test(Diary.traits?.Any(t=>t.topic=="listen"&&t.days==4)==true,"multi-day trait loaded");
   if(!restart){
    for(int i=0;i<2;i++){
     var pos=BackGripOnScreen();liftCheckRunning=true;
     BeginDrag(pos);UpdateDrag(pos+new Vector2(26,-65));yield return new WaitForSecondsRealtime(.55f);
     EndDrag();liftCheckRunning=false;yield return new WaitForSecondsRealtime(2.3f);
    }
    yield return WaitFor(()=>Diary.entries.Any(x=>x.category=="handling"));
    Test(Diary.entries.Where(x=>x.category=="handling").Sum(x=>x.count)==2,"two lifts "+string.Join(" | ",Diary.entries.Where(x=>x.category=="handling").Select(x=>x.fact+" x"+x.count)));
    if(!offline){
    yield return WaitFor(()=>Diary.insights.Any(x=>x.judgment!="pending"),18);
    Test(Diary.insights.Any(x=>x.judgment!="pending"),"reflection "+Diary.insights.FirstOrDefault()?.judgment);
    if(growth)yield return Ask("你这几天慢慢养成了什么小爱好呀，怎么喜欢上的？是我叫你做的吗？");
    yield return Ask("咱俩昨天碰到的那位是啥造型呀？");
    yield return Ask(growth?"我手还没松开，你现在还悬着吧？":"我还没把你放下来对不对？");
    }else Test(!DiaryAI&&Diary.insights.Any(x=>x.judgment=="pending"),"local only");
    ResetChat();
   }else{
    Test(RecentEpisodes()==null&&Diary.entries.Any(x=>x.category=="handling"&&x.count==2)&&Diary.insights.Any(x=>offline||x.judgment!="pending"),"cold start without recent buffer");
    if(!offline){
    yield return Ask("今天我有把你抓起来挪过地方吗，一共几回？");
    string Answer()=>conversation.LastOrDefault()?.text??"";
    bool Two()=>System.Text.RegularExpressions.Regex.IsMatch(Answer(),@"[两二2]\s*[次回下趟]");
    Test(Two(),"two occurrences, not one row");
    if(growth){
     yield return Ask("今儿咱俩玩了几趟举高高来着？");
     Test(Two(),"paraphrase count");
    }
    yield return Ask("昨天歇脚你自己相中了哪儿呀，最后都歇成了吗？");
    yield return Ask("昨天的同桌现在还在旁边吗？你能确定吗？");
    }
    ResetChat();
    if(growth){
     string kept=Diary.entries.First(x=>x.category=="handling").id;
     HandleControl(new ControlRequest{action="diary",extra="pin",text=kept,id=memory.CurrentPersonaId});
     yield return WaitFor(()=>Diary.entries.Any(x=>x.pinned));
     Test(Diary.entries.Any(x=>x.id==kept&&x.pinned),"pin from management");
     int size=Diary.entries.Length;
     HandleControl(new ControlRequest{action="diary",extra="dismiss",text="listen",id=memory.CurrentPersonaId});
     yield return WaitFor(()=>Diary.traits.Length==0);
     Test(Diary.traits.Length==0&&Diary.entries.Length==size&&!Diary.insights.Any(x=>x.topic=="listen"),"relearn without erasure");
    }
    var evidence=Diary.insights.FirstOrDefault()?.evidence?.FirstOrDefault();
    if(evidence!=null)HandleControl(new ControlRequest{action="diary",extra="delete",text=evidence,id=memory.CurrentPersonaId});
    yield return WaitFor(()=>Diary.insights.Length==0);
    Test(Diary.insights.Length==0,"withdraw after deletion");
    HandleControl(new ControlRequest{action="diary",extra="reset",id=memory.CurrentPersonaId});
    yield return WaitFor(()=>Diary.entries.Length==0);
    Test(Diary.entries.Length==0,"empty");
    if(!offline)yield return Ask("你还记得昨天见过的同伴穿什么吗？");
   }
   HandleControl(new ControlRequest{action="diary",extra="enabled",flag=false,id=memory.CurrentPersonaId});
   int retained=Diary.entries.Length;
   RememberEvent("handling","lift","仅用于隔离测试");
   yield return new WaitForSecondsRealtime(.75f);
   Test(!DiaryAI&&!DiaryOn&&Diary.entries.Length==retained,"pause blocks collection and retrieval");
   HandleControl(new ControlRequest{action="diary",extra="enabled",flag=true,id=memory.CurrentPersonaId});
   Debug.Log("DIARY done "+ok);
   yield return new WaitForSecondsRealtime(4);
   Application.Quit(ok?0:1);
  }
 }
}
