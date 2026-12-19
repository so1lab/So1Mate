using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace Mori {
 public sealed partial class So1MateApp {
  const int MaxDesktopApps=32;
  const string AppToolPrefix="mori.windows.app.open.";
  static readonly Regex OpenAppCommand=new Regex(@"^(?:请\s*)?(?:(?:帮我|给我|替我)\s*)?(?:打开|启动)\s*(?:一下\s*)?\s*(?<name>[^，,。！？?;；\r\n]+?)\s*(?:一下|吧|啦|谢谢)?$");
  static bool IsAppTool(string id)=>id?.StartsWith(AppToolPrefix,StringComparison.Ordinal)==true;
  static string AppToolId(DesktopAppAuthorization item)=>AppToolPrefix+item.id;
  static string AppName(string path)=>Path.GetFileNameWithoutExtension(path);
  static bool SameAppName(string left,string right)=>string.Equals(left,right,StringComparison.OrdinalIgnoreCase);

  List<DesktopAppAuthorization> DesktopApps {
   get {
    var config=DesktopOperations;
    config.apps??=new List<DesktopAppAuthorization>();
    if(config.appsMigrated)return config.apps;
    if(config.apps.Count==0&&!string.IsNullOrEmpty(config.appPath)){
     config.apps.Add(new DesktopAppAuthorization{
      id="legacy",path=config.appPath,name=AppName(config.appPath),enabled=config.app,
      grant=config.app?(config.appGrant??NewGrant(true)):null
     });
    }
    config.appsMigrated=true;
    return config.apps;
   }
  }

  static string ApplicationLabel(string value){
   var name=Required(value,48,"应用名称");
   if(name.Any(char.IsControl))throw new ArgumentException("应用名称不能包含换行或控制字符。");
   return name;
  }

  string ConfigureDesktopApp(ControlRequest request){
   var config=DesktopOperations;
   var previous=DesktopApps;
   var list=new List<DesktopAppAuthorization>(previous);
   int index=list.FindIndex(item=>item.id==request.id);
   var current=index<0?null:list[index];
   if(request.action!="desktop_app_add"&&current==null)throw new ArgumentException("应用已从授权列表移除。");
   var changed=current;
   string detail;
   switch(request.action){
    case "desktop_app_add":
     string path=DesktopFileOperations.Executable(request.text);
     if(list.Any(item=>SameAppName(item.path,path)))throw new ArgumentException("这个应用已添加，可以在列表里开启或关闭。");
     if(list.Count>=MaxDesktopApps)throw new InvalidOperationException("应用授权列表已满。");
     string name=ApplicationLabel(string.IsNullOrWhiteSpace(request.description)?AppName(path):request.description);
     if(list.Any(item=>SameAppName(item.name,name)))throw new ArgumentException("这个名字已被使用，请给应用起一个不同的名字。");
     changed=new DesktopAppAuthorization{id=Guid.NewGuid().ToString("N"),name=name,path=path,enabled=request.flag,grant=NewGrant(request.flag)};
     list.Add(changed);detail="已添加「"+name+"」。";break;
    case "desktop_app_name":
     string renamed=ApplicationLabel(request.text);
     if(list.Any(item=>item.id!=current.id&&SameAppName(item.name,renamed)))throw new ArgumentException("这个名字已被使用。");
     changed=CopyApp(current,renamed,current.enabled);list[index]=changed;detail="应用名称已更新。";break;
    case "desktop_app_game":
     if(current.gameContext==request.flag)return "游戏标记没有变化。";
     changed=CopyApp(current,current.name,current.enabled);changed.grant=current.grant;
     changed.gameContext=request.flag;list[index]=changed;
     detail=request.flag?"开启窗口感知后，将在本机识别这个游戏。":"已移除游戏标记。";break;
    case "desktop_app_toggle":
     if(current.enabled==request.flag)return "应用权限已是所选状态。";
     if(request.flag)DesktopFileOperations.Executable(current.path);
     changed=CopyApp(current,current.name,request.flag);list[index]=changed;
     detail=request.flag?"已允许打开「"+current.name+"」。":"已关闭「"+current.name+"」的启动权限。";break;
    case "desktop_app_remove":
     list.RemoveAt(index);detail="已从授权列表移除「"+current.name+"」。";break;
    default:throw new ArgumentException("未知的应用授权操作。");
   }
   config.apps=list;
   try{memory.Save();}catch{config.apps=previous;throw;}
   if(current!=null&&request.action!="desktop_app_game")CancelCapabilityJobs(job=>job.run.toolId==AppToolId(current),"该应用的授权已更改。");
   return detail;
  }

  static DesktopAppAuthorization CopyApp(DesktopAppAuthorization item,string name,bool enabled)=>new DesktopAppAuthorization{
   id=item.id,name=name,path=item.path,gameContext=item.gameContext,enabled=enabled,grant=NewGrant(enabled)
  };

  static IEnumerable<string> AppLabels(DesktopAppAuthorization item){
   yield return item.name;
   yield return AppName(item.path);
   yield return Path.GetFileName(item.path);
  }

  DesktopAppAuthorization[] FindDesktopApp(string name){
   var matches=DesktopApps.Where(item=>SameAppName(item.name,name)).ToArray();
   return matches.Length>0?matches:DesktopApps.Where(item=>AppLabels(item).Any(label=>SameAppName(label,name))).ToArray();
  }

  string RequestedAppTool(string prompt){
   if(string.IsNullOrEmpty(prompt)||Regex.IsMatch(prompt,@"(?:别|不用|不要|禁止)\s*(?:打开|启动)|(?:如何|怎样|怎么)\s*(?:打开|启动)"))return null;
   var matches=new List<(DesktopAppAuthorization app,int index,int length)>();
   foreach(var app in DesktopApps){
    foreach(var label in AppLabels(app).Where(value=>!string.IsNullOrWhiteSpace(value)).Distinct(StringComparer.OrdinalIgnoreCase)){
     string pattern=Regex.Escape(label);
     if(label[0]<=127)pattern=@"(?<![A-Za-z0-9_])"+pattern;
     if(label[label.Length-1]<=127)pattern+=@"(?![A-Za-z0-9_])";
     foreach(Match match in Regex.Matches(prompt,pattern,RegexOptions.IgnoreCase|RegexOptions.CultureInvariant))
      matches.Add((app,match.Index,match.Length));
    }
   }
   var candidates=matches.Where(found=>!matches.Any(other=>other.length>found.length&&other.index<=found.index&&
       other.index+other.length>=found.index+found.length)).Select(found=>found.app.id).Distinct().ToArray();
   return candidates.Length==1?AppToolPrefix+candidates[0]:null;
  }

  bool TryOpenAppChat(string prompt){
   string command=prompt.TrimEnd('。','！','!').Trim();
   if(GoalLaunch(prompt,out string launch))command=launch;
   if(RecoveryEnabled&&!ForbidRecovery(command)){
    int comma=command.IndexOfAny(new[]{'，',',','；',';'});
    if(comma>0){
     string tail=command.Substring(comma+1).Trim();
     var pref=FlexibleApp.Match(tail);
     if(pref.Success&&pref.Index+pref.Length==tail.Length&&Regex.IsMatch(tail.Substring(0,pref.Index),@"^(?:如果|要是|若)?(?:打不开|不行|启动失败|失败|无法启动)?[，, ]*$"))
      command=command.Substring(0,comma);
    }
   }
   var match=OpenAppCommand.Match(command);
   if(!match.Success)return false;
   string name=match.Groups["name"].Value.Trim(' ','「','」','《','》','“','”','"');
   var found=FindDesktopApp(name);
   if(found.Length==0&&(name.EndsWith("应用",StringComparison.Ordinal)||name.EndsWith("软件",StringComparison.Ordinal)))
    found=FindDesktopApp(name.Substring(0,name.Length-2).TrimEnd());
   if(found.Length==0)return false;
   if(found.Length>1){
    PresentChat("有多个应用使用这个文件名。请用「能力与扩展」里设定的应用名称。","本机 · 应用权限");
    return true;
   }
   var app=found[0];
   if(!app.enabled){
    PresentChat("「"+app.name+"」的启动权限已关闭，可以在「能力与扩展」里开启。","本机 · 应用权限");
    return true;
   }
   try{
    var run=StartCapability(AppToolId(app),"chat",false);
    ObserveSingle(run,prompt);
    PresentChat(DesktopToolReply(run),"本机 · 电脑操作");
   }catch(Exception error)when(error is ArgumentException or InvalidOperationException or IOException){
    PresentChat("当前没能打开「"+app.name+"」。"+error.Message,"本机 · 电脑操作");
   }
   return true;
  }
 }
}
