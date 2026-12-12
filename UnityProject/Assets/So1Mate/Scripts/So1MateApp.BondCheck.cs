using System;
using System.Collections;
using System.Linq;
using UnityEngine;
namespace Mori {
 public sealed partial class So1MateApp {
  IEnumerator CheckBond(bool restart){
   bool ok=true;
   void Verify(bool condition,string name){
    Debug.Log("BOND "+(condition?"PASS ":"FAIL ")+name+" v="+Bond?.revision);
    ok&=condition;
   }
   Impression Row(string key)=>Bond?.items?.FirstOrDefault(i=>i.key==key);
   IEnumerator WaitFor(Func<bool> ready,float seconds=4){
    float until=Time.realtimeSinceStartup+seconds;
    while(!ready()&&Time.realtimeSinceStartup<until)yield return null;
   }
   IEnumerator Ask(string question){
    int n=conversation.Count;
    BeginChat(question);
    yield return WaitFor(()=>!modelStatusLive.pending,85);
    yield return new WaitForSecondsRealtime(.9f);
    var last=conversation.LastOrDefault();
    Verify(conversation.Count>n&&last?.role=="assistant"&&last?.source=="deepseek-flash"&&desktopReply==last.text,
     question+" => "+last?.text+" source="+last?.source);
    Debug.Log("BOND NOTES "+BondSummary());
   }
   IEnumerator Touch(string intent){
    yield return WaitFor(()=>CanShowContact&&contactBeat==null,18);
    if(!CanShowContact)Debug.Log("BOND touch busy quiet="+QuietCompany+" hold="+holdDialoguePose+" state="+mind.State+" desktop="+DesktopEngaged+" pending="+(pendingQuestion!=null));
    BeginDrag(BackGripOnScreen());EndDrag();
    yield return WaitFor(()=>contactBeat?.rendered==true);
    Verify(contactBeat?.kind==intent&&contactBeat.rendered,"pat expected "+intent+" actual "+contactBeat?.kind+" strength="+contactBeat?.weight+" duration="+contactBeat?.length);
    yield return new WaitForSecondsRealtime(.65f);
   }
   IEnumerator Edit(string key,string op){
    var rev=Bond.revision;
    HandleControl(new ControlRequest{action="life_bond",id=memory.CurrentPersonaId,text=key,extra=op,bondRevision=rev});
    yield return WaitFor(()=>Bond.revision>rev);
    Verify(Bond.revision>rev,"manager "+op+" "+key);
   }
   yield return new WaitForSecondsRealtime(3);
   if(!desktop.HasStartupVirtualDesktop||Settings.avatarId!="builtin"||SelfManagedChat||Bond?.items?.Length<9||Bond==null||
      !restart&&conversation.Count!=0){
    Debug.LogError("BOND wrong profile or core");Application.Quit(1);yield break;
   }
   Debug.Log("BOND "+memory.Avatar(Settings.avatarId).name+" restart="+restart+" status="+CurrentLifeView.status);
   var config=ModelEndpoint.Normalize(new ModelProfile{enabled=true,desktopBubble=true,includeMemory=true});
   SaveModelProfile(config,null);
   if(!hasApiKey||config.provider!="deepseek"){Debug.LogError("BOND no key");Application.Quit(1);yield break;}
   Settings.windows=false;mind.Autonomous=false;
   if(!restart){
    float first=Time.realtimeSinceStartup;
    yield return Touch("nuzzle");
    Verify(Row("pat").direction==0&&!Row("pat").confirmed&&Row("pat").basis.Contains("1 次"),"single event insufficient");
    yield return Ask("我平时很喜欢你跟我互相吐槽，以后可以多跟我开点玩笑。");
    Verify(Row("banter").direction==1&&Row("banter").confirmed,"banter preference");
    yield return Ask("今天这道算术题就认真回答，不用搞笑。三乘七是多少？");
    Verify(Row("banter").direction==1,"temporary request not permanent");
    yield return WaitFor(()=>Time.realtimeSinceStartup-first>=47,48);
    yield return Touch("nuzzle");
    Verify(Row("pat").direction==1&&!Row("pat").confirmed,"second encounter is tentative");
    yield return Touch("nuzzle");
    Verify(contactBeat!=null&&contactBeat.length>1.32f,"spontaneous warmer response");
    yield return Ask("有个长期的小偏好，今后我摸你头的时候，只要轻轻眨眨眼就好，我不喜欢你凑上来蹭。");
    Verify(Row("pat").direction==-1&&Row("pat").confirmed,"explicit touch preference");
    yield return Touch("blink");
    Verify(Row("pat").direction==-1,"touch did not overwrite");
   }else{
    Verify(CurrentLifeView.status=="restored"&&Row("pat").direction==-1&&Row("banter").direction==1,"fresh process restored both");
    yield return Touch("blink");
    int recalled=Bond.revision;
    yield return Ask("摸头这件事，你还记得我喜欢你怎么回应吗？");
    Verify(Row("pat").direction==-1&&Bond.revision==recalled,"question did not change impression");
    yield return Ask("我改变主意啦，今后摸头我还是更爱你凑过来蹭我，别光眨眼了。");
    Verify(Row("pat").direction==1&&Row("pat").confirmed,"new preference wins");
    yield return Touch("nuzzle");
    Debug.Log("BOND UI ready");
    yield return new WaitForSecondsRealtime(13);
    yield return Edit("pat","less");
    yield return Touch("blink");
    yield return Edit("pat","forget");
    Verify(!Row("pat").confirmed&&Row("pat").direction==0&&Row("banter").direction==1,"forget one only");
    yield return Edit("","pause");
    int before=Bond.revision;
    yield return Touch("nuzzle");
    Verify(Bond.paused&&before==Bond.revision,"paused, default behavior");
    yield return Edit("","resume");
   }
   Debug.Log("BOND END "+ok);Application.Quit(ok?0:1);
  }
 }
}
