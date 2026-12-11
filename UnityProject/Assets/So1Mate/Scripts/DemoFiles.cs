using System;
using System.IO;
using System.Collections.Generic;
using System.Security.Cryptography;
using UnityEngine;

namespace Mori {
 public sealed class DemoFiles {
  [Serializable] public sealed class Move {public string source,destination,hash;}
  [Serializable] sealed class Journal {public List<Move> moves=new List<Move>();}
  public readonly string Root;
  readonly string journalPath;
  public List<Move> Completed=new List<Move>();
  public DemoFiles(string root){Root=Path.GetFullPath(root);Directory.CreateDirectory(Root);journalPath=Path.Combine(Root,"journal.json");if(File.Exists(journalPath)){var j=JsonUtility.FromJson<Journal>(File.ReadAllText(journalPath));if(j!=null&&j.moves!=null)Completed=j.moves;}}
  public static string Digest(string path){using(var sha=SHA256.Create())using(var f=File.OpenRead(path))return BitConverter.ToString(sha.ComputeHash(f));}
  public string Checked(string relative) {
   if(Path.IsPathRooted(relative))throw new InvalidOperationException("只允许 Demo 相对路径");
   string full=Path.GetFullPath(Path.Combine(Root,relative));
   if(!full.StartsWith(Root+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))throw new InvalidOperationException("目标超出 Demo 文件夹");
   string p=full;
   while(!string.IsNullOrEmpty(p)&&p.Length>=Root.Length){if((File.Exists(p)||Directory.Exists(p))&&(File.GetAttributes(p)&FileAttributes.ReparsePoint)!=0)throw new InvalidOperationException("不允许符号链接或目录联接");p=Path.GetDirectoryName(p);}
   return full;
  }
  public void Seed(){
   Directory.CreateDirectory(Checked("Inbox"));Directory.CreateDirectory(Checked("Organized"));
   string[] names={"灵感便签.txt","周末清单.txt","桌宠观察.txt"};
   for(int i=0;i<names.Length;i++){string a=Checked("Inbox/"+names[i]),b=Checked("Organized/"+names[i]);if(!File.Exists(a)&&!File.Exists(b))File.WriteAllText(a,"MORI Demo 示例文件\n这份文件由 Demo 创建，可以在演示目录内移动。\n编号："+(i+1));}
  }
  public List<Move> Plan(){
   var result=new List<Move>();string inbox=Checked("Inbox");if(!Directory.Exists(inbox))return result;
   foreach(var f in Directory.GetFiles(inbox,"*.txt")){string s="Inbox/"+Path.GetFileName(f),d="Organized/"+Path.GetFileName(f);Checked(s);if(!File.Exists(Checked(d)))result.Add(new Move{source=s,destination=d,hash=Digest(f)});}
   result.Sort((a,b)=>string.CompareOrdinal(a.source,b.source));return result;
  }
  public void Execute(Move m){
   string s=Checked(m.source),d=Checked(m.destination);
   if(!File.Exists(s)||Digest(s)!=m.hash)throw new IOException("文件已变化，请重新制定计划");
   if(File.Exists(d))throw new IOException("同名文件存在，已跳过");
   Directory.CreateDirectory(Path.GetDirectoryName(d));File.Move(s,d);
   if(!File.Exists(d)||File.Exists(s)||Digest(d)!=m.hash)throw new IOException("移动后验证失败");
   Completed.Add(m);Save();
  }
  public int Undo(){int count=0;
   for(int i=Completed.Count-1;i>=0;i--){var m=Completed[i];string s=Checked(m.source),d=Checked(m.destination);if(!File.Exists(d)||File.Exists(s)||Digest(d)!=m.hash)continue;Directory.CreateDirectory(Path.GetDirectoryName(s));File.Move(d,s);Completed.RemoveAt(i);count++;}
   Save();return count;
  }
  void Save(){File.WriteAllText(journalPath,JsonUtility.ToJson(new Journal{moves=Completed},true));}
 }
}
