using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Mori {
 internal sealed class ExtensionCatalog {
  public const int ApiVersion=1;
  const int ManifestLimit=32*1024,PackageLimit=256*1024,ExtensionLimit=64;
  internal sealed class Entry {
   public ExtensionManifest manifest;
   public bool enabled,automatic=true,pinned;
   public string tokenHash;
   public string[] approvedTools=Array.Empty<string>();
   [JsonIgnore] public string Id=>manifest.id;
  }
  public static readonly string[] HostEvents={"focus.ended","task.completed","avatar.changed"};
  static readonly string[] Permissions={"pet.read","perception.read","events.read","events.publish","pet.present","tools.provide","agent.notify","agent.choice","agent.report","agent.delegate"};
  public static readonly string[] Intents={"attentive","wave","celebrate"};
  static readonly Regex PluginId=new Regex(@"\A[a-z][a-z0-9-]{0,22}\.[a-z][a-z0-9-]{0,28}\z",RegexOptions.CultureInvariant);
  static readonly Regex EventId=new Regex(@"\A[a-z][a-z0-9]*(?:[.-][a-z0-9]+){0,6}\z",RegexOptions.CultureInvariant);
  static readonly Regex VersionTag=new Regex(@"\A(0|[1-9][0-9]{0,7})\.(0|[1-9][0-9]{0,7})\.(0|[1-9][0-9]{0,7})\z",RegexOptions.CultureInvariant);
  static readonly Encoding Utf8=new UTF8Encoding(false,true);
  readonly string path;
  List<Entry> entries=new List<Entry>();
  string pendingTicket,pendingVersion;
  ExtensionManifest pending;
  DateTime pendingUntil;
  public string Notice {get;private set;}
  public IReadOnlyList<Entry> Entries=>entries;
  public Entry Find(string id)=>entries.Find(entry=>entry.Id==id);
  public static string Topic(string id,string name)=>"plugin."+id+"."+name;

  public ExtensionCatalog(string directory) {
   path=Path.Combine(directory,"extensions-v1.json");
   if(!File.Exists(path))return;
   try {
    var parsed=ReadJson(File.ReadAllText(path,Utf8)).ToObject<List<Entry>>()??throw new InvalidDataException();
    if(parsed.Count>ExtensionLimit)throw new InvalidDataException();
    var ids=new HashSet<string>(StringComparer.Ordinal);
    foreach(var entry in parsed) {
     if(entry==null)throw new InvalidDataException();
     Validate(entry.manifest);
     entry.approvedTools=(entry.approvedTools??Array.Empty<string>()).Where(id=>entry.manifest.tools.Any(tool=>tool.id==id)).Distinct().ToArray();
     if(!ids.Add(entry.Id)||entry.tokenHash!=null&&entry.tokenHash.Length!=64)throw new InvalidDataException();
    }
    entries=parsed;
   } catch(Exception error) when(error is IOException or InvalidDataException or UnauthorizedAccessException or JsonException or ArgumentException) {
    Notice="扩展档案无法读取，原文件已保留。";
   }
  }

  public ExtensionInspection Inspect(string file) {
   pending=null;
   if(Notice!=null)throw new InvalidOperationException(Notice);
   var manifest=ReadPackage(file);
   var old=Find(manifest.id)?.manifest;
   if(old==null&&entries.Count>=ExtensionLimit)throw new InvalidOperationException("当前最多可同时安装 64 个扩展。");
   if(old!=null&&Version.Parse(manifest.version)<=Version.Parse(old.version))
    throw new ArgumentException("本机安装的版本相同或更新，请选择更新版本。");
   pending=manifest;pendingVersion=old?.version;pendingTicket=Guid.NewGuid().ToString("N");pendingUntil=DateTime.UtcNow.AddMinutes(8);
   return new ExtensionInspection {ticket=pendingTicket,manifest=manifest,previousVersion=old?.version,
    addedPermissions=manifest.permissions.Except(old?.permissions??Array.Empty<string>()).ToArray(),
    addedSubscriptions=manifest.subscriptions.Except(old?.subscriptions??Array.Empty<string>()).ToArray(),
    addedPublishes=manifest.publishes.Except(old?.publishes??Array.Empty<string>()).ToArray()};
  }

  internal static ExtensionManifest ReadPackage(string file) {
   if(string.IsNullOrEmpty(file)||!Path.IsPathRooted(file)||!string.Equals(Path.GetExtension(file),".zip",StringComparison.OrdinalIgnoreCase))
    throw new ArgumentException("请选择本地 ZIP 扩展包。");
   using var input=File.OpenRead(file);
   return ReadBehaviorArchive(input);
  }
  static ExtensionManifest ReadBehaviorArchive(Stream input){
   if(input.Length>PackageLimit)throw new ArgumentException("首版配置扩展包须小于 256 KB。");
   using var zip=new ZipArchive(input,ZipArchiveMode.Read);
   if(zip.Entries.Count!=1||zip.Entries[0].FullName!="manifest.json")throw new ArgumentException("ZIP 根目录应包含一个 manifest.json。");
   var item=zip.Entries[0];
   if(item.Length<2||item.Length>ManifestLimit)throw new ArgumentException("扩展清单不能超过 32 KB。");
   using var stream=item.Open();
   byte[] buffer=new byte[ManifestLimit+1];
   int used=0,read;
   while(used<buffer.Length&&(read=stream.Read(buffer,used,buffer.Length-used))>0)used+=read;
   if(used>ManifestLimit)throw new ArgumentException("扩展清单不能超过 32 KB。");
   var manifest=ReadJson(Utf8.GetString(buffer,0,used).TrimStart('\uFEFF')).ToObject<ExtensionManifest>();
   Validate(manifest);
   return manifest;
  }

  // Generated packages never share the manager's pending install ticket.
  internal ExtensionManifest CheckDraft(byte[] bytes,string expectedId){
   using var input=new MemoryStream(bytes,false);
   var m=ReadBehaviorArchive(input);
   if(Notice!=null||m.id!=expectedId||!m.id.StartsWith("local.d",StringComparison.Ordinal)||
      m.version!="1.0.0"||m.kind!="behavior"||m.rules.Length!=1||m.permissions.Length!=0||
      m.publishes.Length!=0||m.subscriptions.Length!=0||m.tools.Length!=0||
      m.rules[0].cooldownSeconds<1||string.IsNullOrWhiteSpace(m.rules[0].bubble))
    throw new ArgumentException("生成结果必须是单规则、无权限的新行为包。");
   if(Find(m.id)!=null||entries.Count>=ExtensionLimit)throw new ArgumentException("无法添加新扩展，请检查扩展数量和标识。");
   return m;
  }
  internal void InstallDraft(byte[] bytes,string expectedId){
   var m=CheckDraft(bytes,expectedId);
   if(entries.Any(e=>e.manifest.kind=="behavior"&&e.manifest.rules.Any(r=>r.on==m.rules[0].on&&
      r.intent==m.rules[0].intent&&r.bubble==m.rules[0].bubble)))
    throw new ArgumentException("已安装相同行为，不会重复添加。");
   Replace(null,new Entry{manifest=m,enabled=true,automatic=true});
  }
  public string Install(string ticket,bool enabled) {
   if(pending==null||ticket!=pendingTicket||DateTime.UtcNow>pendingUntil)throw new ArgumentException("这次安装预览已过期，请重新选择扩展包。");
   var manifest=pending;
   var old=Find(manifest.id);
   if(old?.manifest.version!=pendingVersion)throw new ArgumentException("已安装的版本发生变化，请重新查看安装预览。");
   var entry=new Entry{manifest=manifest,enabled=enabled,automatic=old?.automatic??(manifest.id!="so1lab.mines"),
    pinned=old?.pinned==true&&manifest.rules.Any(rule=>rule.on=="command.invoked")};
   Replace(old,entry);
   pending=null;return manifest.id;
  }

  public void Configure(string id,bool enabled,bool automatic,bool pinned) {
   var old=Required(id);
   if(pinned&&!old.manifest.rules.Any(r=>r.on=="command.invoked"))throw new ArgumentException("这个扩展没有桌面快捷动作。");
   Replace(old,new Entry{manifest=old.manifest,enabled=enabled,automatic=automatic,pinned=pinned,
    tokenHash=enabled?old.tokenHash:null,approvedTools=enabled?old.approvedTools:Array.Empty<string>()});
  }

  public void ApproveTool(string id,string toolId,bool allowed) {
   var entry=Required(id);
   if(!entry.manifest.tools.Any(tool=>tool.id==toolId))throw new ArgumentException("这个连接包没有声明该能力。");
   if(allowed&&(!entry.enabled||entry.tokenHash==null))throw new InvalidOperationException("请先启用连接包并完成本机配对。");
   var approved=allowed?entry.approvedTools.Append(toolId).Distinct():entry.approvedTools.Where(value=>value!=toolId);
   Replace(entry,new Entry{manifest=entry.manifest,enabled=entry.enabled,automatic=entry.automatic,pinned=entry.pinned,
    tokenHash=entry.tokenHash,approvedTools=approved.ToArray()});
  }

  public void Remove(string id)=>Replace(Required(id),null);

  public string Pair(string id) {
   var old=Required(id);
   if(!old.enabled||old.manifest.kind!="bridge")throw new ArgumentException("请先启用一个本机连接扩展。");
   byte[] bytes=new byte[32];
   using(var random=RandomNumberGenerator.Create())random.GetBytes(bytes);
   var token=Convert.ToBase64String(bytes);
   SetToken(old,Hash(token));
   return token;
  }

  public void Revoke(string id)=>SetToken(Required(id),null);

  public Entry Authenticate(string id,string token) {
   var entry=Find(id);
   if(entry?.enabled!=true||entry.manifest.kind!="bridge"||entry.tokenHash==null||token?.Length!=44)return null;
   var actual=Hash(token);
   int difference=0;
   for(int i=0;i<actual.Length;i++)difference|=entry.tokenHash[i]^actual[i];
   return difference==0?entry:null;
  }

  internal static string Hash(string text) {
   using var sha=SHA256.Create();
   return BitConverter.ToString(sha.ComputeHash(Utf8.GetBytes(text))).Replace("-","");
  }

  Entry Required(string id)=>Find(id)??throw new ArgumentException("没有找到这个扩展。");
  void SetToken(Entry old,string hash)=>Replace(old,new Entry{manifest=old.manifest,enabled=old.enabled,automatic=old.automatic,pinned=old.pinned,tokenHash=hash});
  void Replace(Entry old,Entry next) {
   if(Notice!=null)throw new InvalidOperationException(Notice);
   var list=new List<Entry>(entries);
   int index=old==null?-1:list.IndexOf(old);
   if(index<0)list.Add(next);
   else if(next==null)list.RemoveAt(index);
   else list[index]=next;
   var temp=path+".tmp";
   File.WriteAllText(temp,JsonConvert.SerializeObject(list,Formatting.Indented),Utf8);
   if(File.Exists(path))File.Replace(temp,path,null);
   else File.Move(temp,path);
   entries=list;
  }

  public static JToken ReadJson(string text) {
   using var reader=new JsonTextReader(new StringReader(text)){MaxDepth=18,DateParseHandling=DateParseHandling.None};
   var result=JToken.ReadFrom(reader,new JsonLoadSettings{DuplicatePropertyNameHandling=DuplicatePropertyNameHandling.Error});
   if(reader.Read())throw new JsonReaderException("Unexpected text after JSON.");
   return result;
  }

  static void Validate(ExtensionManifest m) {
   if(m==null||m.manifestVersion!=1||m.apiVersion!=ApiVersion)throw new ArgumentException("扩展需要清单版本 1 和公共接口版本 1。");
   if(m.kind!="behavior"&&m.kind!="bridge")throw new ArgumentException("支持行为包和本机连接包。");
   if(m.id==null||!PluginId.IsMatch(m.id)||m.version==null||!VersionTag.IsMatch(m.version))throw new ArgumentException("请检查扩展 ID 与三段式版本号。");
   ValidateText(m.name,48,true);ValidateText(m.author,64,true);ValidateText(m.license,48,true);ValidateText(m.description,260,true);
   m.permissions??=Array.Empty<string>();m.subscriptions??=Array.Empty<string>();m.publishes??=Array.Empty<string>();m.rules??=Array.Empty<ExtensionRule>();
   if(m.permissions.Length>Permissions.Length||m.permissions.Any(p=>!Permissions.Contains(p))||m.kind=="behavior"&&m.permissions.Length!=0)
    throw new ArgumentException("扩展请求了未开放的权限。");
   m.tools??=Array.Empty<ExtensionTool>();
   if(m.tools.Length>8||m.tools.Length>0&&(m.kind!="bridge"||!m.permissions.Contains("tools.provide"))||
      m.tools.Any(tool=>tool==null||!ValidEventName(tool.id)||tool.id.Length>24)||
      m.tools.Select(tool=>tool.id).Distinct().Count()!=m.tools.Length)
    throw new ArgumentException("本机连接包最多声明八项独立只读能力，并需申请 tools.provide。");
   foreach(var tool in m.tools){ValidateText(tool.name,42,true);ValidateText(tool.description,140,true);}
   if(m.publishes.Length>12||m.publishes.Any(p=>!ValidEventName(p))||m.publishes.Length>0&&!m.permissions.Contains("events.publish"))
    throw new ArgumentException("请检查扩展声明的发布事件和权限。");
   var own=m.publishes.Select(p=>Topic(m.id,p)).ToArray();
   var allowed=HostEvents.Concat(own).ToArray();
   if(m.subscriptions.Length>16||m.subscriptions.Any(t=>!allowed.Contains(t))||m.subscriptions.Length>0&&!m.permissions.Contains("events.read"))
    throw new ArgumentException("请检查扩展声明的订阅事件和权限。");
   if(m.rules.Length>16)throw new ArgumentException("一个扩展可声明最多 16 条行为。");
   foreach(var entry in m.rules) {
    if(entry==null||entry.on!="command.invoked"&&!allowed.Contains(entry.on)||entry.cooldownSeconds<0||entry.cooldownSeconds>3600)
     throw new ArgumentException("请检查行为的触发事件和冷却时间。");
    if(!string.IsNullOrEmpty(entry.intent)&&!Intents.Contains(entry.intent))throw new ArgumentException("扩展使用了未知的动作意图。");
    ValidateText(entry.bubble,120,false);
    if(string.IsNullOrEmpty(entry.intent)&&string.IsNullOrWhiteSpace(entry.bubble))throw new ArgumentException("请为行为设置动作或气泡。");
   }
  }

  public static bool ValidEventName(string text)=>text!=null&&text.Length<=48&&EventId.IsMatch(text);
  public static void ValidateText(string text,int max,bool required) {
   if(required&&string.IsNullOrWhiteSpace(text)||text!=null&&(text.Length>max||text.Any(char.IsControl)))
    throw new ArgumentException("扩展文字缺失、过长或含控制字符。");
  }
 }
}
