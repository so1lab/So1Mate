using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

namespace Mori {
 public sealed partial class So1MateApp {
  const string DesktopToolsProvider="windows";
  const string NextTrackTool="mori.windows.music.next", PreviousTrackTool="mori.windows.music.previous";
  const string OrganizeTool="mori.windows.folder.organize";

  DesktopOperationSettings DesktopOperations=>Settings.desktopOperations??=new DesktopOperationSettings();
  static bool IsDesktopTool(string id)=>(id is NextTrackTool or PreviousTrackTool or OrganizeTool)||IsAppTool(id);

  IEnumerable<CapabilityDefinition> DesktopToolCatalog(){
   var config=DesktopOperations;
   yield return DesktopTool(NextTrackTool,"下一首","切到当前 Windows 媒体播放器的下一首。只用于用户要求换歌或跳过当前曲目。","当前媒体播放器",config.mediaGrant,config.media);
   yield return DesktopTool(PreviousTrackTool,"上一首","切到当前 Windows 媒体播放器的上一首。只用于用户明确要上一首。","当前媒体播放器",config.mediaGrant,config.media);
   foreach(var app in DesktopApps)
    yield return DesktopTool(AppToolId(app),"打开 "+app.name,"仅启动授权应用「"+app.name+"」。只在用户要求打开这款应用时使用。",app.name,app.grant,app.enabled);
   yield return DesktopTool(OrganizeTool,"整理指定文件夹","根据文件类型预览已授权目录顶层的移动计划。用户确认清单后才移动。只用于用户要求实际整理那个目录，讨论整理方案时不用。","已授权整理的文件夹",config.folderGrant,config.folder);
  }

  CapabilityDefinition DesktopTool(string id,string name,string description,string scope,string grant,bool enabled)=>new CapabilityDefinition{
   grantId=grant,scope=scope,
   view=new CapabilityView{id=id,provider=DesktopToolsProvider,name=name,description=description,
    approved=enabled&&!string.IsNullOrEmpty(grant),available=enabled&&!string.IsNullOrEmpty(grant)&&capabilityJournal.Available&&desktop.Available}
  };

  string ConfigureDesktopTool(ControlRequest request){
   var previous=DesktopOperations;
   var next=new DesktopOperationSettings{media=previous.media,app=previous.app,folder=previous.folder,appPath=previous.appPath,
    folderPath=previous.folderPath,mediaGrant=previous.mediaGrant,appGrant=previous.appGrant,folderGrant=previous.folderGrant,apps=previous.apps,appsMigrated=previous.appsMigrated};
   Predicate<CapabilityJob> affected;
   switch(request.id){
    case "music":
     if(next.media==request.flag)return "切歌权限已是所选状态。";
     next.media=request.flag;next.mediaGrant=NewGrant(request.flag);
     affected=job=>job.run.toolId is NextTrackTool or PreviousTrackTool;break;
    case "organize":
     if(request.text!=null)next.folderPath=DesktopFileOperations.Folder(request.text);
     if(request.flag)next.folderPath=DesktopFileOperations.Folder(next.folderPath);
     if(next.folder==request.flag&&next.folderPath==previous.folderPath)return "整理权限已是所选状态。";
     next.folder=request.flag;next.folderGrant=NewGrant(request.flag);
     affected=job=>job.run.toolId==OrganizeTool;break;
    default:throw new ArgumentException("未知的电脑操作权限。");
   }
   Settings.desktopOperations=next;
   try {memory.Save();}catch{Settings.desktopOperations=previous;throw;}
   CancelCapabilityJobs(affected,"电脑操作授权已更改。");
   return "电脑操作权限已保存。";
  }

  static string NewGrant(bool enabled)=>enabled?Guid.NewGuid().ToString("N"):null;

  string DesktopToolReply(CapabilityRun run){
   if(run.toolId==OrganizeTool)return run.detail;
   return IsAppTool(run.toolId)?"我去打开「"+run.scope+"」，等 Windows 返回结果。":"我去切歌，等播放器返回结果。";
  }

  void TickDesktopTool(CapabilityJob job){
   if(!IsCapabilityAuthorized(job.run,true)){FinishCapability(job,"cancelled","电脑操作授权已撤回。");return;}
   if(job.run.status=="queued"){
    UpdateCapability(job,"running","正在执行已授权的电脑操作。");
    if(job.run.toolId==OrganizeTool){
     CompleteDesktopTool(job,DesktopFileOperations.Apply(job.organization));return;
    }
    if(IsAppTool(job.run.toolId)){
     var app=DesktopApps.Find(item=>AppToolId(item)==job.run.toolId);
     CompleteDesktopTool(job,app==null?DesktopOperationResult.Fail("该应用已从授权列表移除。"):OpenAuthorizedApp(app));return;
    }
    job.cancellation=new CancellationTokenSource();
    var token=job.cancellation.Token;
    string shell=Path.Combine(Environment.SystemDirectory,"WindowsPowerShell/v1.0/powershell.exe");
    string source=ApplicationAsset("So1Mate-windows-media.ps1");
    string direction=job.run.toolId==NextTrackTool?"Next":"Previous";
    job.desktopTask=Task.Run(()=>{
     try {
      string script=Convert.ToBase64String(Encoding.Unicode.GetBytes("& {\n"+File.ReadAllText(source)+"\n} -Transport "+direction));
      var raw=WorkerCall.Run(shell,"-NoLogo -NoProfile -NonInteractive -EncodedCommand "+script,"",11000,token);
      return JsonUtility.FromJson<DesktopOperationResult>(raw)??DesktopOperationResult.Fail("播放器没有返回可用的结果。");
     }catch(Exception error)when(error is IOException or ArgumentException or InvalidOperationException or UnauthorizedAccessException or System.ComponentModel.Win32Exception){
      return DesktopOperationResult.Fail("没能连接当前的 Windows 媒体会话。");
     }
    },token);
   }else if(job.desktopTask?.IsCompleted==true){
    if(job.desktopTask.Status!=TaskStatus.RanToCompletion){
     _=job.desktopTask.Exception;CompleteDesktopTool(job,DesktopOperationResult.Fail("切歌没有完成。"));
    }else CompleteDesktopTool(job,job.desktopTask.Result);
   }
  }

  static DesktopOperationResult OpenAuthorizedApp(DesktopAppAuthorization app){
   try {
    var executable=DesktopFileOperations.Executable(app.path);
    using var process=Process.Start(new ProcessStartInfo(executable){UseShellExecute=false,WorkingDirectory=Path.GetDirectoryName(executable)});
    return process!=null?DesktopOperationResult.Ok("已启动「"+app.name+"」。"):DesktopOperationResult.Fail("Windows 没有返回启动结果。");
   }catch(Exception error)when(error is ArgumentException or IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception){
    return DesktopOperationResult.Fail("没能打开指定应用，文件可能已移动或 Windows 拒绝启动。");
   }
  }

  void CompleteDesktopTool(CapabilityJob job,DesktopOperationResult result){
   FinishCapability(job,result.success?"succeeded":result.partial?"partial":"failed",result.detail);
   ReportCapability(job.run,result.detail,result.success);
  }
 }

 [Serializable] internal sealed class DesktopOperationResult {
  public bool success,partial;
  public string detail;
  internal static DesktopOperationResult Ok(string text)=>new DesktopOperationResult{success=true,detail=text};
  internal static DesktopOperationResult Fail(string text)=>new DesktopOperationResult{detail=text};
 }
}
