using System;
using System.Collections;
using System.Linq;
using UnityEngine;
namespace Mori {
 public sealed partial class DesktopBridge {
  internal bool OfferIdeaLedge(){
   var window=OpenIsolatedLedge();
   if(window==IntPtr.Zero)return false;
   var area=WorkArea;
   if(!SetWindowPos(window,IntPtr.Zero,(int)(area.x+area.width*.54f),(int)(area.yMax-279),
    (int)(area.width*.42f),250,0x0040|0x0010|0x0004)||!QueryWindow(window,out var bounds))return false;
   LastExternal=new WindowTarget{Handle=window,Title="隔离活动测试窗",Bounds=bounds};return true;
  }
 }
 public sealed partial class So1MateApp {
  bool testingIdeas;
  IEnumerator CheckIdeas(){
   var args=Environment.GetCommandLineArgs();
   bool cloud=args.Contains("--idea-cloud"),remove=args.Contains("--idea-remove"),stop=args.Contains("--idea-stop");
   lifeAfter=Time.unscaledTime+4;
   yield return new WaitForSecondsRealtime(2);
   if(!desktop.HasStartupVirtualDesktop||Settings.avatarId!="builtin"||!SupportsIdeas||conversation.Count!=0||!desktop.IsolatedContact){
    Debug.LogError("IDEAS missing isolated setup");Application.Quit(1);yield break;
   }
   testingIdeas=testingShare=true;
   // The user's input on other desktops must not drive an isolated exercise.
   nextDesktopObservation=Time.unscaledTime+160;
   desktopObservation=new DesktopObservation{idleSeconds=20,windowAvailable=true};
   Debug.Log("IDEAS fixture simulated idle=20s; isolated ledge and real animation");
   Settings.autonomous=mind.Autonomous=true;Settings.windows=true;scanAt=Time.time+240;
   if(!desktop.OfferIdeaLedge()){Debug.LogError("IDEAS no ledge");Application.Quit(1);yield break;}
   if(cloud){
    SaveModelProfile(ModelEndpoint.Normalize(new ModelProfile{enabled=true,includeMemory=true,desktopBubble=true}),null);
    HandleControl(new ControlRequest{action="life_idea",extra="cloud",id=memory.CurrentPersonaId,flag=true});
   }
   Debug.Log("IDEAS "+memory.Avatar(Settings.avatarId).name+" cloud="+cloud+" removal="+remove+" stop="+stop+" "+IdeaStatus());
   float deadline=Time.realtimeSinceStartup+145,next=0;
   string last=null,key=null;
   bool lifted=false,closed=false,stopped=false,paused=false;
   LifeSession seen=null;
   int actual=0;
   while(Time.realtimeSinceStartup<deadline){
    var v=CurrentLifeView?.idea;
    if(Time.realtimeSinceStartup>next){
     next=Time.realtimeSinceStartup+7;
     Debug.Log("IDEAS status "+Time.time+" "+mind.State+" ready="+CanChooseLife+" ledge="+LifeSeat(out _)+" idle="+desktopObservation?.idleSeconds+" quiet="+LifeQuiet+" model="+CanPlanNow+" state="+CurrentLifeView?.goal?.detail);
    }
    if(v!=null&&v.progress!=last){
     last=v.progress;key=key??v.id;Debug.Log("IDEAS stage "+Time.time+" "+JsonUtility.ToJson(v));
     if(v.id!=key){Debug.LogError("IDEAS ticket changed");Application.Quit(1);yield break;}
     if(v.phase=="paused"||lifted&&v.phase=="deferred"&&actual>v.done)paused=true;
    }
    if(v!=null&&v.phase=="ready"&&remove&&!closed&&v.route.Contains("坐窗沿")){
     closed=desktop.CloseIsolatedLedge();Debug.Log("IDEAS removed ledge="+closed);
    }
    if(v!=null&&living?.entry!=null&&living.choice.planned&&living!=seen){
     seen=living;actual++;
     Debug.Log("IDEAS rendered "+seen.choice.kind+" body="+mind.State+" seated="+pet.LooksSeated()+" gaze="+seen.rendered);
     if(stop&&!stopped){
      HandleControl(new ControlRequest{action="life_idea",id=memory.CurrentPersonaId,text=v.id,extra="drop"});stopped=true;
     }else if(!lifted&&!remove&&cloud){
      yield return new WaitForSecondsRealtime(.25f);
      liftCheckRunning=true;var pos=BackGripOnScreen();
      BeginDrag(pos);UpdateDrag(pos+new Vector2(34,-65));
      lifted=moved&&mind.State=="Dragged";
      // Sample during the lift too. The next snapshot after landing may already be deferred.
      float liftedUntil=Time.realtimeSinceStartup+.85f;
      while(Time.realtimeSinceStartup<liftedUntil){
       if(CurrentLifeView?.idea?.id==key&&CurrentLifeView.idea.phase=="paused")paused=true;
       yield return null;
      }
      EndDrag();liftCheckRunning=false;Debug.Log("IDEAS lifted="+lifted);
     }
    }
    if(v!=null&&v.phase=="closed"){
     bool ok=conversation.Count==0&&living==null&&actual>0&&(stop?stopped&&v.done==0:v.done==v.total&&v.total>=2)&&
       (!remove||closed&&v.changes==1)&&(!cloud||lifted&&paused&&v.origin=="DeepSeek"&&Settings.ideaCount==1&&!IdeaBudget);
     Debug.Log("IDEAS END "+ok+" actual="+actual+" paused="+paused+" chat="+conversation.Count+" calls="+Settings.ideaCount);
     if(cloud&&ok){
      BeginChat("你刚才给自己安排了什么？我中途把你提起来以后，后来做完了吗？");
      float until=Time.time+80;
      while((modelStatusLive.pending||stage!=null||conversation.LastOrDefault()?.role!="assistant")&&Time.time<until)yield return null;
      var answer=conversation.LastOrDefault();
      Debug.Log("IDEAS recall "+answer?.source+" "+answer?.text);
      ok&=answer?.source=="deepseek-flash"&&answer.text==desktopReply;
     }
     desktop.CloseIsolatedLedge();Application.Quit(ok?0:1);yield break;
    }
    yield return null;
   }
   Debug.LogError("IDEAS timeout");Application.Quit(1);
  }
 }
}
