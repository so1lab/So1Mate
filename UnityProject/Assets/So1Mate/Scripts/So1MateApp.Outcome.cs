using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

namespace Mori {
 public sealed partial class So1MateApp {
  delegate bool ProbeWindow(IntPtr hwnd,IntPtr param);
  [DllImport("user32.dll")] static extern bool EnumWindows(ProbeWindow cb,IntPtr param);
  [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hwnd,out uint pid);
  [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr hwnd);
  [DllImport("user32.dll")] static extern bool IsIconic(IntPtr hwnd);
  [DllImport("user32.dll")] static extern IntPtr SendMessageTimeoutW(IntPtr hwnd,uint msg,IntPtr w,IntPtr l,uint flags,uint millis,out IntPtr result);
  static DesktopOperationResult Evidence(string observation,string detail)=>new DesktopOperationResult{observation=observation,detail=detail};
  static DesktopOperationResult WaitForWindow(Process process,string name,CancellationToken token){
   using(process){
    var timer=Stopwatch.StartNew();bool seen=false;IntPtr previous=IntPtr.Zero;
    uint target=(uint)process.Id;
    while(timer.ElapsedMilliseconds<6500){
     token.ThrowIfCancellationRequested();
     if(process.HasExited){
      if(!seen&&process.ExitCode!=0)return Evidence("app_exited","「"+name+"」在窗口就绪前异常退出。");
      return Evidence("unobserved","「"+name+"」的启动进程已退出，无法确认是否由其他窗口接管。");
     }
     IntPtr found=IntPtr.Zero;
     EnumWindows((h,p)=>{
      GetWindowThreadProcessId(h,out uint owner);
      if(owner!=target||!IsWindowVisible(h)||IsIconic(h))return true;
      seen=true;
      // WM_NULL checks only this launched process, never reads a title or pixels.
      if(SendMessageTimeoutW(h,0,IntPtr.Zero,IntPtr.Zero,2,120,out _) == IntPtr.Zero)return true;
      found=h;return false;
     },IntPtr.Zero);
     if(found!=IntPtr.Zero&&previous==found&&timer.ElapsedMilliseconds>=600&&!process.HasExited)
      return Evidence("window_ready","「"+name+"」窗口已打开，响应正常。");
     previous=found;
     if(token.WaitHandle.WaitOne(180))token.ThrowIfCancellationRequested();
    }
    return Evidence("unobserved","已创建「"+name+"」进程，但没有确认到可响应的窗口。");
   }
  }
  void StartWindowCheck(CapabilityJob job,DesktopAppAuthorization app){
   try{
    string executable=DesktopFileOperations.Executable(app.path);
    var process=Process.Start(new ProcessStartInfo(executable){UseShellExecute=false,WorkingDirectory=Path.GetDirectoryName(executable)});
    if(process==null){VerifyEvidence(job,null);return;}
    job.cancellation=new CancellationTokenSource();
    var token=job.cancellation.Token;
    job.desktopTask=Task.Run(()=>WaitForWindow(process,app.name,token));
   }catch(Exception error)when(error is ArgumentException or IOException or InvalidOperationException or UnauthorizedAccessException or System.ComponentModel.Win32Exception){
    VerifyEvidence(job,Evidence("unobserved","无法核实应用启动结果，未重复启动。"));
   }
  }

  void StartMediaCheck(CapabilityJob job,string binding){
   string target="";
   if(IsSequenceRun(job.run)){
    var seq=taskSequence;
    var prior=seq.receipts.Take(seq.receipts.Count-1).Select(id=>capabilityJournal.Find(id))
     .LastOrDefault(x=>x!=null&&IsAppTool(x.toolId)&&x.status=="succeeded");
    if(prior!=null){
     var app=DesktopApps.Find(x=>AppToolId(x)==prior.toolId&&x.grant==prior.grantId);
     if(app==null||prior.observation!="window_ready"){
      VerifyEvidence(job,Evidence("unobserved","目标播放器没有通过检查，未操作其他媒体会话。"));return;
     }
     target=Path.GetFileName(app.path);
    }
   }
   job.cancellation??=new CancellationTokenSource();
   var token=job.cancellation.Token;
   job.checkingMusic=Settings.senseMusic;
   string direction=job.run.toolId==PlayTool?"Play":job.run.toolId==NextTrackTool?"Next":"Previous";
   string shell=Path.Combine(Environment.SystemDirectory,"WindowsPowerShell/v1.0/powershell.exe");
   string source=ApplicationAsset("So1Mate-windows-media.ps1");
   string args=" -Transport "+direction+(job.checkingMusic?" -Verify":"")+
    " -Target64 '"+Convert.ToBase64String(Encoding.UTF8.GetBytes(target))+"'";
   if(binding!=null)args+=" -RetryBinding '"+Convert.ToBase64String(Convert.FromBase64String(binding))+"'";
   job.desktopTask=Task.Run(()=>{
    token.ThrowIfCancellationRequested();
    var script=Convert.ToBase64String(Encoding.Unicode.GetBytes("& {\n"+File.ReadAllText(source)+"\n}"+args));
    var raw=WorkerCall.Run(shell,"-NoLogo -NoProfile -NonInteractive -EncodedCommand "+script,"",12000,token);
    return JsonUtility.FromJson<DesktopOperationResult>(raw);
   },token);
  }
  static string CheckGoal(string id)=>IsAppTool(id)?"open":id==PlayTool?"play":"skip";
  bool MayRepair(CapabilityJob job){
   if(job.run.response==null||job.run.response!=currentResponse||!SameOwner(job)||job.run.verificationAttempts!=1||
      !IsCapabilityAuthorized(job.run,true)||job.deadline<=DateTime.UtcNow||operationSuggestion!=null)return false;
   if(IsSequenceRun(job.run)&&(!SequenceGrants(taskSequence)||taskSequence.stop!=null||taskSequence.owner!=currentResponse))return false;
   return job.run.toolId==PlayTool?Settings.senseMusic&&job.checkingMusic&&!string.IsNullOrEmpty(job.evidence.binding):
    IsAppTool(job.run.toolId)&&(job.recovery!=null||IsSequenceRun(job.run)&&taskSequence.failedRun==null);
  }
  void VerifyEvidence(CapabilityJob job,DesktopOperationResult result){
   job.evidence=result??Evidence("unobserved","没有得到可靠的执行结果，未继续操作。");
   job.run.observation=job.evidence.observation;
   job.run.verificationAttempts++;
   job.decision=null;
   if(emotionCore?.Ready!=true||!emotionCore.VerifyOutcomes){job.decision="unknown";return;}
   var check=new CoreEvent{id=Guid.NewGuid().ToString("N"),kind="verify_result",persona=job.persona,
    state=CheckGoal(job.run.toolId),outcome=job.run.observation,sequence=job.run.verificationAttempts,available=MayRepair(job)};
   emotionCore.Send(check,r=>{
    if(!capabilityJobs.Contains(job)||job.run.verificationAttempts!=check.sequence)return;
    job.decision=r?.id==check.id&&r.kind=="verification"?r.intent??"unknown":"unknown";
   });
  }
  void PollVerification(CapabilityJob job){
   if(job.decision==null)return;
   var run=job.run;var evidence=job.evidence;
   string goal=CheckGoal(run.toolId);
   if(job.decision=="resume"&&goal=="play"&&run.observation=="paused"&&MayRepair(job)){
    job.evidence=null;job.decision=null;
    UpdateCapability(job,"running","播放器仍暂停，正在核对原曲目并尝试恢复一次。");
    StartMediaCheck(job,evidence.binding);return;
   }
   bool matched=goal=="open"?run.observation=="window_ready":goal=="play"?run.observation=="playing":run.observation=="track_changed";
   bool verified=matched&&job.decision=="verified";
   bool replace=job.decision=="replace"&&goal=="open"&&run.observation=="app_exited"&&MayRepair(job);
   bool failed=replace||job.decision=="failed"&&(run.observation is "paused" or "rejected" or "app_exited");
   run.verification=verified?"verified":replace?"recoverable":failed?"not_met":"unknown";
   string detail=run.verificationAttempts>1&&verified?"第一次仍是暂停，重试后已确认正在播放。":
    run.verificationAttempts>1&&run.observation=="paused"?"再次尝试后播放器仍暂停，没有继续重试。":evidence.detail;
   if(!verified&&!failed&&matched)detail="观察到状态变化，但核心未核实结果，后续未执行。";
   FinishCapability(job,verified?"succeeded":failed?"failed":"unverified",detail);
   ReportCapability(job.run,detail,verified);
  }
 }
}
