using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

namespace Mori {
 internal static partial class FolderCapability {
  public const string Id="mori.folder.inspect";
  public const int MaxItems=4096;

  [Serializable] internal sealed class Result {
   public string[] baseline;
   public int total,added;
   public bool first;
   public string error;
  }

  // Shared by the isolated worker and the read-only recovery provider.
  static string Hash(string value){using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(value))).Replace("-","");}
  static DirectoryInfo CheckedFolder(string input){
   var folder=new DirectoryInfo(LocalPath(input));
   for(var directory=folder;directory!=null;directory=directory.Parent)
    if(!directory.Exists||(directory.Attributes&FileAttributes.ReparsePoint)!=0)
     throw new IOException("文件夹不可用、已移动，或经过链接。");
   return folder;
  }

  public static Result Scan(CapabilityFolder grant,CancellationToken cancellation) {
   try{
    var folder=CheckedFolder(grant.path);
    var hashes=new List<string>();
    var previous=new HashSet<string>(grant.baseline??new string[0],StringComparer.Ordinal);
    int added=0,visited=0;
    foreach(var file in folder.EnumerateFiles("*",SearchOption.TopDirectoryOnly)){
     cancellation.ThrowIfCancellationRequested();
     if(++visited>MaxItems)return new Result{error="文件夹顶层项目过多，请选择更小的范围。"};
     if((file.Attributes&FileAttributes.ReparsePoint)!=0)continue;
     string hash=Hash(grant.grantId+"|"+file.Name.ToUpperInvariant());
     if(!previous.Contains(hash))added++;
     hashes.Add(hash);
    }
    CheckedFolder(grant.path);
    return new Result{baseline=hashes.ToArray(),total=hashes.Count,added=grant.baseline==null?0:added,first=grant.baseline==null};
   }catch(Exception error){
    if(!(error is IOException||error is UnauthorizedAccessException||error is ArgumentException))throw;
    return new Result{error="无法检查授权文件夹。请确认目录仍可访问，且路径没有经过链接。"};
   }
  }
  public static string LocalPath(string input) {
   if(string.IsNullOrWhiteSpace(input)||input.Length>240||input.Length<3||
     !char.IsLetter(input[0])||input[1]!=':'||(input[2]!='\\'&&input[2]!='/')||
     input.IndexOf(':',2)>=0)throw new ArgumentException("请选择本机磁盘上的文件夹。");
   var full=Path.GetFullPath(input);
   var root=Path.GetPathRoot(full);
   if(new DriveInfo(root).DriveType!=DriveType.Fixed)throw new ArgumentException("请选择本机固定磁盘上的文件夹。");
   if(string.Equals(root,full,StringComparison.OrdinalIgnoreCase))throw new ArgumentException("请授权具体文件夹。");
   return full.TrimEnd(Path.DirectorySeparatorChar,Path.AltDirectorySeparatorChar);
  }

 }
}
