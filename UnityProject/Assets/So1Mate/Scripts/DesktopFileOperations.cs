using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;

namespace Mori {
 internal static class DesktopFileOperations {
  const int BatchSize=10, MaxEntries=250;
  const string DestinationFolder="守一整理";
  const FileAttributes Excluded=FileAttributes.Hidden|FileAttributes.System|FileAttributes.ReparsePoint;

  internal sealed class Move {
   internal string name,category;
   internal long length,modified,created;
  }
  internal sealed class Plan {
   internal string root,inventory;
   internal long directoryStamp;
   internal Move[] moves;
   internal bool Matches(Plan other)=>other!=null&&root==other.root&&directoryStamp==other.directoryStamp&&
    inventory==other.inventory&&more==other.more&&moves.Select(m=>m.name).SequenceEqual(other.moves.Select(m=>m.name));
   internal bool more;
   internal string Display(){
    if(moves.Length==0)return more?"本批检查范围内没有可整理的文件。没有移动任何文件。":"这个目录顶层没有可整理的文件。没有移动任何文件。";
    return "整理计划 · "+Path.GetFileName(root)+"\n仅移动下面 "+moves.Length+" 项，确认后才开始。\n"+
     string.Join("\n",moves.Select(move=>"• "+move.name+" → "+DestinationFolder+"/"+move.category+"/"+move.name))+
     (more?"\n本次只整理这批。":"");
   }
  }

  internal static string Folder(string path){
   var folder=FolderCapability.LocalPath(path);
   CheckParents(folder);
   if(!Directory.Exists(folder))throw new ArgumentException("请选择一个现有的本机文件夹。");
   return folder;
  }

  internal static string Executable(string path){
   if(string.IsNullOrWhiteSpace(path)||path.IndexOf('\u0000')>=0||path.Length>250||path.Length<4||!char.IsLetter(path[0])||path[1]!=':'||(path[2]!='\\'&&path[2]!='/')||path.IndexOf(':',2)>=0||
      !string.Equals(Path.GetExtension(path),".exe",StringComparison.OrdinalIgnoreCase))
    throw new ArgumentException("请在管理页选择一个本机 .exe 应用。");
   var full=Path.GetFullPath(path);
   var parent=Path.GetDirectoryName(full);
   if(!File.Exists(full))throw new ArgumentException("找不到选定的应用。");
   if(new DriveInfo(Path.GetPathRoot(full)).DriveType!=DriveType.Fixed)throw new ArgumentException("应用须位于本机固定磁盘上。");
   CheckParents(parent);
   CheckEntry(full);
   return full;
  }

  static void CheckParents(string path){
   for(string current=path;!string.IsNullOrEmpty(current);current=Path.GetDirectoryName(current))
    if(Directory.Exists(current))CheckEntry(current);
  }

  static void CheckEntry(string path){
   if((File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)
    throw new IOException("目录或文件包含链接，整理已停止。");
  }

  static string Category(string name)=>Path.GetExtension(name).ToLowerInvariant() switch{
   ".png" or ".jpg" or ".jpeg" or ".gif" or ".webp" or ".bmp" or ".heic"=>"图片",
   ".pdf" or ".txt" or ".md" or ".docx" or ".xlsx" or ".pptx" or ".csv" or ".rtf"=>"文档",
   ".mp3" or ".wav" or ".flac" or ".m4a" or ".ogg"=>"音频",
   ".mp4" or ".mov" or ".mkv" or ".webm"=>"视频",
   ".zip" or ".7z" or ".rar"=>"压缩包",
   _=>null
  };

  static bool Occupied(string path){
   try{File.GetAttributes(path);return true;}
   catch(FileNotFoundException){return false;}
   catch(DirectoryNotFoundException){return false;}
  }

  static string Destination(string root,Move move)=>Path.Combine(root,DestinationFolder,move.category,move.name);

  internal static Plan Preview(string configured){
   var root=Folder(configured);
   CheckParents(Path.Combine(root,DestinationFolder));
   var list=new List<Move>();
   long stamp=Directory.GetLastWriteTimeUtc(root).Ticks;
   // In-memory comparison only. Do not persist names outside the displayed batch.
   var signatures=new List<string>();
   bool more=false;
   int scanned=0;
   foreach(string path in Directory.EnumerateFiles(root)){
    if(++scanned>MaxEntries){more=true;break;}
    var info=new FileInfo(path);
    if((info.Attributes&Excluded)!=0)continue;
    string category=Category(info.Name);
    if(category==null)continue;
    var move=new Move{name=info.Name,category=category,length=info.Length,modified=info.LastWriteTimeUtc.Ticks,created=info.CreationTimeUtc.Ticks};
    var destination=Destination(root,move);
    CheckParents(Path.GetDirectoryName(destination));
    bool occupied=Occupied(destination);
    signatures.Add(move.name+"|"+move.length+"|"+move.created+"|"+move.modified+"|"+occupied);
    if(!occupied)list.Add(move);
   }
   if(Directory.GetLastWriteTimeUtc(root).Ticks!=stamp)throw new IOException("目录正在变化，请稍后重新预览。");
   return new Plan{root=root,directoryStamp=stamp,inventory=string.Join("\n",signatures.OrderBy(x=>x,StringComparer.Ordinal)),
    moves=list.OrderBy(x=>x.name,StringComparer.OrdinalIgnoreCase).ThenBy(x=>x.name,StringComparer.Ordinal).Take(BatchSize).ToArray(),
    more=more||list.Count>BatchSize};
  }

  static void Validate(string root,Move move){
   var source=new FileInfo(Path.Combine(root,move.name));
   string destination=Destination(root,move);
   CheckParents(root);
   CheckParents(Path.GetDirectoryName(destination));
   if(!source.Exists||(source.Attributes&Excluded)!=0||source.CreationTimeUtc.Ticks!=move.created||source.Length!=move.length||
      source.LastWriteTimeUtc.Ticks!=move.modified||Occupied(destination))
    throw new IOException("路径、文件或目标已变化，请重新预览。");
  }

  internal sealed class Outcome {
   internal Plan replacement;
   internal DesktopOperationResult result;
   internal bool cancelled,verified;
  }
  internal static Outcome RecheckAndApply(Plan plan,CancellationToken token){
   var outcome=new Outcome();
   try{
    token.ThrowIfCancellationRequested();
    var live=Preview(plan.root);
    if(!plan.Matches(live)){outcome.replacement=live;return outcome;}
    outcome.result=Apply(plan,token);
    outcome.verified=outcome.result.success;
   }catch(OperationCanceledException){
    outcome.cancelled=true;outcome.result=DesktopOperationResult.Fail("已停止，未移动文件。");
   }catch(Exception ex)when(ex is IOException or ArgumentException or UnauthorizedAccessException){
    outcome.result=DesktopOperationResult.Fail("未移动文件。无法核对目录，请检查访问权限并重新预览。");
   }
   return outcome;
  }
  internal static DesktopOperationResult Apply(Plan plan,CancellationToken token=default){
   if(plan==null||plan.moves.Length==0)return DesktopOperationResult.Fail("没有可执行的整理计划。");
   int moved=0;
   try{
    string root=Folder(plan.root);
    if(!plan.Matches(Preview(root)))return DesktopOperationResult.Fail("目录再次变化，未移动文件，请重新预览。");
    foreach(var move in plan.moves)Validate(root,move);
    foreach(var move in plan.moves){
     token.ThrowIfCancellationRequested();
     Validate(root,move);
     string destination=Destination(root,move);
     Directory.CreateDirectory(Path.GetDirectoryName(destination));
     Validate(root,move);
     token.ThrowIfCancellationRequested();
     File.Move(Path.Combine(root,move.name),destination);
     moved++;
    }
    foreach(var move in plan.moves){
     string destination=Destination(root,move);
     CheckParents(Path.GetDirectoryName(destination));CheckEntry(destination);
     var file=new FileInfo(destination);
     if(!file.Exists||file.Length!=move.length||file.LastWriteTimeUtc.Ticks!=move.modified||Occupied(Path.Combine(root,move.name)))
      throw new IOException("无法核对移动结果。");
    }
    return DesktopOperationResult.Ok("已整理 "+moved+" 个文件，已核对「"+DestinationFolder+"」下的分类目录。");
   }catch(OperationCanceledException)when(moved>0){
    return new DesktopOperationResult{partial=true,detail="已移动 "+moved+" / "+plan.moves.Length+" 个文件后停止，请核对「"+DestinationFolder+"」。"};
   }catch(Exception error)when(error is IOException or UnauthorizedAccessException or ArgumentException){
    if(moved==plan.moves.Length)return new DesktopOperationResult{partial=true,detail="已提交 "+moved+" 次移动，未能核对全部结果，请查看「"+DestinationFolder+"」。"};
    return moved==0?DesktopOperationResult.Fail("没有移动文件。文件或目标已变化，或 Windows 拒绝访问，请重新预览。"):
     new DesktopOperationResult{partial=true,detail="已移动 "+moved+" / "+plan.moves.Length+" 个文件，随后因路径变化或 Windows 拒绝访问停止。可以核对「"+DestinationFolder+"」。"};
   }
  }
 }
}
