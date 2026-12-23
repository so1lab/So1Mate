using System;
using System.Collections;
using System.IO;
using System.Linq;
using UnityEngine;

namespace Mori {
 public sealed partial class So1MateApp {
  bool agentCheck;
  // QA only. Never creates the normal user pairing or handles permission requests.
  IEnumerator CheckAgentBridge(string dir){
   agentCheck=true;
   // Keep the profile path fixed while recording a separate run for each restart.
   // Only the isolated QA launcher supplies a precreated sibling of _profiles.
   string run=Environment.GetEnvironmentVariable("SO1MATE_QA_RUN_DIRECTORY");
   if(!string.IsNullOrWhiteSpace(run)){
    var profile=new DirectoryInfo(dir);
    var runDir=new DirectoryInfo(run);
    if(!runDir.Exists||profile.Parent?.Name!="_profiles"||runDir.Name=="_profiles"||
       !string.Equals(runDir.Parent?.FullName,profile.Parent.Parent?.FullName,StringComparison.OrdinalIgnoreCase)||
       (runDir.Attributes&FileAttributes.ReparsePoint)!=0||File.Exists(Path.Combine(runDir.FullName,"pair.json"))){
     Debug.LogError("DSH QA invalid output directory");Application.Quit(7);yield break;
    }
    dir=runDir.FullName;
   }
   float start=Time.realtimeSinceStartup;
   while((emotionCore?.Ready!=true||!DesktopChatVisible||extensionPipe==null)&&Time.realtimeSinceStartup-start<18)yield return null;
   if(!DesktopChatVisible||emotionCore?.AgentNotices!=true||!emotionCore.Ready){
    Debug.LogError("DSH QA bridge not ready");Application.Quit(4);yield break;
   }
   const string id="so1lab.dsh";
   if(extensions.Find(id)==null){
    var preview=InspectExtension(new ControlRequest{action="extension_inspect",id="dsh"});
    if(preview.manifest?.id!=id){Debug.LogError("DSH QA sample: "+preview.error);Application.Quit(5);yield break;}
    extensions.Install(preview.ticket,true);
   }
   var auth=PairExtension(id);
   if(string.IsNullOrEmpty(auth.token)){Debug.LogError("DSH QA pair error");Application.Quit(6);yield break;}
   mind.Autonomous=false;
   string pair=Path.Combine(dir,"pair.json");
   File.WriteAllText(pair,JsonUtility.ToJson(auth));
   Debug.Log("DSH QA ready model="+Settings.avatarId+" "+memory.Avatar(Settings.avatarId)?.name+" core="+emotionCore.AgentNotices);
   string script=Environment.GetEnvironmentVariable("SO1MATE_QA_DELEGATE");
   if(!string.IsNullOrEmpty(script)){
    yield return CheckDelegation(dir,script);
    start=-1000;
   }
   int count=0;
   string seen=null;
   while(Time.realtimeSinceStartup-start<720&&!File.Exists(Path.Combine(dir,"stop.qa"))){
    yield return new WaitForSecondsRealtime(.22f);
    if(File.Exists(Path.Combine(dir,"quiet.qa"))!=Settings.focus)SetFocus(!Settings.focus);
    if(File.Exists(Path.Combine(dir,"revoke.qa"))){
     File.Delete(Path.Combine(dir,"revoke.qa"));
     ExtensionControl(new ControlRequest{action="extension_revoke",id=id});
    }
    var job=agentQuestion??agentJobs.LastOrDefault(j=>j.state=="shown");
    if(job==null||job.receipt.id==seen)continue;
    yield return new WaitForSecondsRealtime(.48f);
    var hud=GetChatHud();
    if(job.state=="asking"&&hud.agent!=job||job.state=="shown"&&(extensionBubbleOwner!=id||hud.panel.width==0))continue;
    seen=job.receipt.id;count++;
    if(job.state=="asking"||job.state=="shown"){
     Debug.Log("DSH QA frame "+count+" status="+job.kind+" panel="+hud.panel+" headClear="+!hud.panel.Contains(DesktopHead()));
     ScreenCapture.CaptureScreenshot(Path.Combine(dir,"frame-"+count.ToString("D2")+"-"+job.kind+".png"));
    }
    if(job==agentQuestion){
     yield return new WaitForSecondsRealtime(1.15f);
     if(job!=agentQuestion)continue;
     string choice=Environment.GetEnvironmentVariable("SO1MATE_QA_AGENT_PREFERENCE");
     int index=Array.IndexOf(job.options,choice);
     if(index<0&&choice!="@skip")continue;
     hud=GetChatHud();if(hud.agent!=job)continue;
     var at=AgentButton(hud,index).center;
     HandleDesktopChatEvent(hud,new Event{type=EventType.MouseDown,button=0,mousePosition=at});
     yield return new WaitForSecondsRealtime(.15f);
     HandleDesktopChatEvent(GetChatHud(),new Event{type=EventType.MouseUp,button=0,mousePosition=at});
     Debug.Log("DSH QA clicked index="+index+" label="+choice+" result="+job.state);
    }
   }
   ExtensionControl(new ControlRequest{action="extension_revoke",id=id});
   if(File.Exists(pair))File.Delete(pair);
   Debug.Log("DSH QA closed frames="+count);
   Application.Quit();
  }
  IEnumerator CheckDelegation(string dir,string script){
   var config=new ModelProfile{enabled=true,includeMemory=false,desktopBubble=true};
   SaveModelProfile(config,null);
   Debug.Log("DSH TASK setup core="+emotionCore.AgentDelegation+" followup="+emotionCore.AgentFollowup+" chat="+ChatBackendAvailable+" model="+config.model);
   if(!ChatBackendAvailable||!emotionCore.AgentDelegation)yield break;
   float readyDeadline=Time.realtimeSinceStartup+32;
   while((!DelegationAvailable||!delegateReady||!LedgerReady)&&Time.realtimeSinceStartup<readyDeadline)
    yield return new WaitForSecondsRealtime(.15f);
   if(!LedgerReady)Debug.LogWarning("DSH QA ledger restore timed out");
   yield return new WaitForSecondsRealtime(1);
   Debug.Log("DSH QA ledger ready="+LedgerReady+" saved="+receiptVersions.Count+
     " local="+Settings.saveLocalConversation+" auto="+AutomaticDelegation);
   int i=0;
   foreach(string row in script.Split('|')){
    if(File.Exists(Path.Combine(dir,"stop.qa")))yield break;
    int split=row.IndexOf(':');if(split<1)continue;
    string mode=row.Substring(0,split),prompt=row.Substring(split+1);
    if(mode=="reset")ResetChat();
    float deadline=Time.realtimeSinceStartup+32;
    while((!DelegationAvailable||!delegateReady||DelegateOccupied)&&Time.realtimeSinceStartup<deadline)
     yield return new WaitForSecondsRealtime(.2f);
    if(!DelegationAvailable||!delegateReady||DelegateOccupied){Debug.LogError("DSH TASK not ready");yield break;}
    if(mode=="auto"&&!AutomaticDelegation||mode=="manual"&&AutomaticDelegation)
     Debug.Log("DSH TASK "+ConfigureDelegation(new ControlRequest{flag=mode=="auto",extra=delegateLease,id=Harness}));
    int n=conversation.Count;
    string file=Path.Combine(dir,"chat-"+(++i).ToString("D2"));
    float began=Time.realtimeSinceStartup;
    Debug.Log("DSH TASK begin "+i+" mode="+mode+" text="+prompt+" t="+began.ToString("F3"));
    desktopEngagedUntil=Time.unscaledTime+32;
    BeginChat(prompt);
    TraceDelegate("routed="+(session.Active?.delegateSession!=null)+" ready="+delegateReady);
    deadline=Time.realtimeSinceStartup+53;
    while(modelStatusLive.pending&&Time.realtimeSinceStartup<deadline)yield return null;
    yield return new WaitForSecondsRealtime(.65f);
    if(delegateOffer!=null){
     var panel=GetChatHud();
     if(panel.question==null){Debug.LogError("DSH TASK missing question");yield break;}
     ScreenCapture.CaptureScreenshot(file+"-preview.png");
     yield return new WaitForSecondsRealtime(.65f);
     if(mode=="read"||mode=="reset")Debug.LogError("DSH TASK unexpected offer on read-only turn");
     var at=(mode=="decline"||mode=="read"||mode=="reset"?panel.secondChoice:panel.firstChoice).center;
     HandleDesktopChatEvent(GetChatHud(),new Event{type=EventType.MouseDown,button=0,mousePosition=at});
     yield return new WaitForSecondsRealtime(.12f);
     HandleDesktopChatEvent(GetChatHud(),new Event{type=EventType.MouseUp,button=0,mousePosition=at});
    }
    if(mode=="focus"&&delegateTask!=null){
     SetFocus(true);
     deadline=Time.realtimeSinceStartup+36;
     while(delegateTask!=null&&Time.realtimeSinceStartup<deadline)yield return new WaitForSecondsRealtime(.15f);
     yield return new WaitForSecondsRealtime(2);
     Debug.Log("DSH TASK focus held="+DelegateOccupied);SetFocus(false);
    }
    deadline=Time.realtimeSinceStartup+60;
    while(DelegateOccupied&&Time.realtimeSinceStartup<deadline&&!File.Exists(Path.Combine(dir,"stop.qa")))yield return new WaitForSecondsRealtime(.16f);
    yield return new WaitForSecondsRealtime(.27f);
    var hud=GetChatHud();
    Debug.Log("DSH TASK end "+i+" pending="+DelegateOccupied+" headClear="+!hud.panel.Contains(DesktopHead())+
      " after="+(Time.realtimeSinceStartup-began).ToString("F3")+
      " saved="+receiptVersions.Count+" pages="+replyPages.Count+" elapsed="+modelStatusLive.milliseconds+" tokens="+modelStatusLive.inputTokens+
      " lines="+string.Join(" / ",conversation.Skip(n).Select(l=>l.source+" · "+l.text.Replace("\n"," "))));
    ScreenCapture.CaptureScreenshot(file+"-result.png");
    yield return new WaitForSecondsRealtime(1.55f);
   }
  }
 }
}
