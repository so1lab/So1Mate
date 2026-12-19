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
  const string PlayTool="mori.windows.music.play";
  static bool MediaTool(string id)=>id is NextTrackTool or PreviousTrackTool or PlayTool;
  const string NextTrackTool="mori.windows.music.next", PreviousTrackTool="mori.windows.music.previous";
  const string OrganizeTool="mori.windows.folder.organize";

  DesktopOperationSettings DesktopOperations=>Settings.desktopOperations??=new DesktopOperationSettings();
  static bool IsDesktopTool(string id)=>MediaTool(id)||id==OrganizeTool||IsAppTool(id);

  IEnumerable<CapabilityDefinition> DesktopToolCatalog(){
   var config=DesktopOperations;
   yield return DesktopTool(PlayTool,"播放音乐","仅在明确要求播放或恢复音乐时使用。播放当前媒体会话，并检查播放状态。","Windows 媒体会话",config.playbackGrant,config.playback&&Settings.senseMusic);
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
   var next=new DesktopOperationSettings{media=previous.media,playback=previous.playback,playbackGrant=previous.playbackGrant,app=previous.app,folder=previous.folder,appPath=previous.appPath,
    folderPath=previous.folderPath,mediaGrant=previous.mediaGrant,appGrant=previous.appGrant,folderGrant=previous.folderGrant,apps=previous.apps,appsMigrated=previous.appsMigrated};
   Predicate<CapabilityJob> affected;
   switch(request.id){
    case "playback":
     if(next.playback==request.flag)return "播放权限已是所选状态。";
     next.playback=request.flag;next.playbackGrant=NewGrant(request.flag);
     affected=job=>job.run.toolId==PlayTool;break;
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
   if(run.toolId==PlayTool)return "我去检查播放器，确认有没有开始播放。";
   return IsAppTool(run.toolId)?"我去打开「"+run.scope+"」，等 Windows 返回结果。":"我去切歌，等播放器返回结果。";
  }

  void TickDesktopTool(CapabilityJob job){
   if(!IsCapabilityAuthorized(job.run,true)){FinishCapability(job,"cancelled","电脑操作授权已撤回。");return;}
   if(job.evidence!=null){PollVerification(job);return;}
   if(job.run.status=="queued"){
    if(job.run.toolId==OrganizeTool){SubmitOrganization(job);return;}
    UpdateCapability(job,"running","正在执行已授权的电脑操作。");
    if(IsAppTool(job.run.toolId)){
     var app=DesktopApps.Find(item=>AppToolId(item)==job.run.toolId);
     if(app!=null){
      try{File.GetAttributes(app.path);}
      catch(Exception e)when(e is FileNotFoundException or DirectoryNotFoundException){
       job.run.observation="app_missing";
       CompleteDesktopTool(job,DesktopOperationResult.Fail("程序文件不存在，未启动。"));return;
      }catch(Exception e)when(e is IOException or UnauthorizedAccessException or ArgumentException){
       CompleteDesktopTool(job,DesktopOperationResult.Fail("无法核实程序文件，未启动。"));return;
      }
     }
     if(app==null){CompleteDesktopTool(job,DesktopOperationResult.Fail("该应用已从授权列表移除。"));return;}
     StartWindowCheck(job,app);return;
    }
    StartMediaCheck(job,null);
   }else if(job.desktopTask?.IsCompleted==true){
    var work=job.desktopTask;job.desktopTask=null;
    _=work.Exception;
    VerifyEvidence(job,work.Status==TaskStatus.RanToCompletion?work.Result:null);
   }
  }

  void CompleteDesktopTool(CapabilityJob job,DesktopOperationResult result){
   FinishCapability(job,result.success?"succeeded":result.partial?"partial":"failed",result.detail);
   ReportCapability(job.run,result.detail,result.success);
  }
 }

 [Serializable] internal sealed class DesktopOperationResult {
  public bool success,partial;
  public string detail,observation,binding;
  internal static DesktopOperationResult Ok(string text)=>new DesktopOperationResult{success=true,detail=text};
  internal static DesktopOperationResult Fail(string text)=>new DesktopOperationResult{detail=text};
 }
}
