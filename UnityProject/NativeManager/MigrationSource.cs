using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

// No extraction to disk, no executing attachments. Only explicit database
// selections are opened. Folder/ZIP discovery is deliberately conservative.
internal sealed class MigrationSource {
 internal sealed class Input {public string name,body;}
 internal readonly List<Input> files=new List<Input>();
 internal int skipped;
 const int Limit=4*1024*1024;
 int bytes,visited;
 static readonly Regex Private=new Regex(@"(^|[/\\])\.|auth|secret|cookie|keychain|credential|password|token|api[-_]?key|config|settings|session[_-]?key|cache|logs?\.|node_modules|密钥|密码|凭据|配置",RegexOptions.IgnoreCase);
 static readonly Regex History=new Regex(@"memor|chat|history|dialog|conversation|session|message|persona|diary|journal|profile|notes?|preferences|character|role|user.?info|聊天|对话|经历|记忆|记录|设定|日记|性格|偏好",RegexOptions.IgnoreCase);
 static readonly string[] Types={".txt",".md",".json",".jsonl",".ndjson",".yaml",".yml",".csv"};
 void Count(){if(++visited>3000)throw new InvalidDataException("文件过多，请直接选取记忆文件或更小的目录。");}
 void Add(string name,string text){
  if(files.Count>=120||text.Length>4000000)throw new InvalidDataException("一次最多选 120 份资料，请拆分后重试。");
  if(!String.IsNullOrWhiteSpace(text))files.Add(new Input{name=Path.GetFileName(name),body=text});
 }
 void Read(string name,Stream stream,long size){
  if(size<0||size>Limit-bytes)throw new InvalidDataException("所选文本超过 4 MB，请分批选择。");
  var data=new byte[(int)size];int pos=0;
  while(pos<data.Length){int n=stream.Read(data,pos,data.Length-pos);if(n<=0)throw new InvalidDataException("文件不完整。");pos+=n;}
  if(stream.ReadByte()!=-1)throw new InvalidDataException("文件大小已改变。");
  bytes+=pos;
  string text;
  try{
   using(var rd=new StreamReader(new MemoryStream(data),new UTF8Encoding(false,true),true))text=rd.ReadToEnd();
  }catch(DecoderFallbackException){text=Encoding.GetEncoding(936,EncoderFallback.ExceptionFallback,DecoderFallback.ExceptionFallback).GetString(data);}
  if(text.IndexOf('\0')>=0)throw new InvalidDataException("不支持二进制文本，请先导出为 UTF-8。");
  Add(name,text);
 }
 void Walk(string path,int depth){
  Count();
  var attr=File.GetAttributes(path);
  if((attr&FileAttributes.ReparsePoint)!=0||Private.IsMatch(Path.GetFileName(path))){skipped++;return;}
  if((attr&FileAttributes.Directory)!=0){
   if(depth>=5){skipped++;return;}
   foreach(string child in Directory.EnumerateFileSystemEntries(path))Walk(child,depth+1);
   return;
  }
  var ext=Path.GetExtension(path).ToLowerInvariant();
  if(depth>0&&!History.IsMatch(Path.GetFileName(path))){skipped++;return;}
  if(depth==0&&(ext==".sqlite"||ext==".sqlite3"||ext==".db")){
   var text=MigrationSql.Read(path);bytes+=Encoding.UTF8.GetByteCount(text);
   if(bytes>Limit)throw new InvalidDataException("数据库内容太多，请先分段导出。");
   Add(path+".json",text);return;
  }
  if(ext==".zip"&&depth==0){
   using(var f=File.OpenRead(path)){
    if(f.Length>32*1024*1024)throw new InvalidDataException("压缩包超过 32 MB，请单独选择记忆文件。");
    using(var zip=new ZipArchive(f,ZipArchiveMode.Read)){
     foreach(var e in zip.Entries){
      Count();
      if(Private.IsMatch(e.FullName)||e.FullName.Contains(":")||e.FullName.StartsWith("/")||
       !Types.Contains(Path.GetExtension(e.Name).ToLowerInvariant())||!History.IsMatch(e.Name)){skipped++;continue;}
      using(var stream=e.Open())Read(e.Name,stream,e.Length);
     }
    }
   }
  }else if(Types.Contains(ext)){
   using(var file=File.OpenRead(path))Read(path,file,file.Length);
  }else skipped++;
 }
 internal static MigrationSource Collect(string path,string pasted){
  var source=new MigrationSource();
  if(path!=null)source.Walk(path,0);
  else source.Add("粘贴记录.txt",pasted);
  if(source.files.Count==0)throw new InvalidDataException("未找到可读的记忆资料。可直接选择聊天文件，或粘贴纯文本。");
  return source;
 }
}

internal static class MigrationSql {
 const string Lib="winsqlite3.dll";
 [DllImport(Lib,CallingConvention=CallingConvention.Cdecl)]static extern int sqlite3_open_v2(byte[] file,out IntPtr db,int flags,IntPtr vfs);
 [DllImport(Lib,CallingConvention=CallingConvention.Cdecl)]static extern int sqlite3_close(IntPtr db);
 [DllImport(Lib,CallingConvention=CallingConvention.Cdecl)]static extern int sqlite3_prepare_v2(IntPtr db,byte[] sql,int length,out IntPtr stmt,IntPtr tail);
 [DllImport(Lib,CallingConvention=CallingConvention.Cdecl)]static extern int sqlite3_finalize(IntPtr stmt);
 [DllImport(Lib,CallingConvention=CallingConvention.Cdecl)]static extern int sqlite3_step(IntPtr stmt);
 [DllImport(Lib,CallingConvention=CallingConvention.Cdecl)]static extern IntPtr sqlite3_column_text16(IntPtr stmt,int col);
 [DllImport(Lib,CallingConvention=CallingConvention.Cdecl)]static extern int sqlite3_column_count(IntPtr stmt);
 [DllImport(Lib,CallingConvention=CallingConvention.Cdecl)]static extern int sqlite3_limit(IntPtr db,int id,int value);
 static byte[] Bytes(string s){return Encoding.UTF8.GetBytes(s+"\0");}
 static IEnumerable<string[]> Query(IntPtr db,string sql){
  IntPtr stmt;
  if(sqlite3_prepare_v2(db,Bytes(sql),-1,out stmt,IntPtr.Zero)!=0)throw new InvalidDataException("仅支持未加密、结构完整的 SQLite 聊天表。");
  try{
   int status;
   while((status=sqlite3_step(stmt))==100){
    string[] row=new string[sqlite3_column_count(stmt)];
    for(int i=0;i<row.Length;i++)row[i]=Marshal.PtrToStringUni(sqlite3_column_text16(stmt,i))??"";
    yield return row;
   }
   if(status!=101)throw new InvalidDataException("读取失败，请先从原应用导出对话。");
  }finally{sqlite3_finalize(stmt);}
 }
 static string Safe(string s){return "\""+s.Replace("\"","\"\"")+"\"";}
 internal static string Read(string file){
  if(new FileInfo(file).Length>64*1024*1024||File.Exists(file+"-wal")||File.Exists(file+"-journal"))
   throw new InvalidDataException("请选择已关闭、无待写日志且小于 64 MB 的数据库副本。");
  var lines=new List<object>();int size=0;
  IntPtr db;
  var uri=new Uri(Path.GetFullPath(file)).AbsoluteUri+"?immutable=1&mode=ro";
  int rc=sqlite3_open_v2(Bytes(uri),out db,65,IntPtr.Zero);
  try{
   if(rc!=0)throw new InvalidDataException("无法只读打开数据库。");
   sqlite3_limit(db,0,262144);
   Query(db,"PRAGMA trusted_schema=OFF").ToList();
   foreach(var t in Query(db,"SELECT name FROM sqlite_master WHERE type='table' AND upper(sql) LIKE 'CREATE TABLE%' LIMIT 128").ToList()){
    if(!Regex.IsMatch(t[0],@"^(?:messages?|chat(?:s|_?messages?|_?history)?|conversations?|memories|memory|history|diary|notes?)$",RegexOptions.IgnoreCase))continue;
    var cols=Query(db,"PRAGMA table_info("+Safe(t[0])+")").Select(a=>a[1]).ToArray();
    Func<string,string> col=pattern=>cols.FirstOrDefault(k=>Regex.IsMatch(k,"^("+pattern+")$",RegexOptions.IgnoreCase));
    var msg=col("content|text|body|message|msg|summary|memory|note");if(msg==null)continue;
    var who=col("role|sender|speaker|author");var when=col("time|date|ts|timestamp|created_at");
    string sql="SELECT "+(who==null?"''":Safe(who))+","+(when==null?"''":Safe(when))+","+Safe(msg)+" FROM "+Safe(t[0])+" WHERE typeof("+Safe(msg)+")='text' LIMIT 12001";
    foreach(var row in Query(db,sql)){
     size+=row.Sum(v=>v.Length);
     if(size>3000000||lines.Count>=12000)throw new InvalidDataException("聊天表过大，请先导出部分记录。");
     lines.Add(new{role=row[0],date=row[1],content=row[2]});
    }
   }
   if(lines.Count==0)throw new InvalidDataException("未找到支持的聊天表，请先导出为 JSON 或 TXT。");
   return new JavaScriptSerializer{MaxJsonLength=8388608}.Serialize(lines);
  }finally{if(db!=IntPtr.Zero)sqlite3_close(db);}
 }
}
