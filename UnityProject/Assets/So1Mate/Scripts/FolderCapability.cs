using System;
using System.Collections.Generic;
using System.IO;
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
