using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Web.Script.Serialization;
using System.Runtime.InteropServices;
using System.Windows.Forms;

internal sealed class VoiceOptions {
 public bool enabled=true,hold,auto;
 public bool speechEnabled;
 public bool recognitionGpu;
 internal static string BackendFile {get{return Path.Combine(Home,"recognition-backend.txt");}}
 internal static string LastBackend(){
  try{
   switch(File.ReadAllText(BackendFile)){
    case "CUDA":return "上次听写使用 NVIDIA GPU";
    case "CPU":return "上次听写使用 CPU";
    case "FALLBACK":return "上次 GPU 不可用，已切回 CPU";
   }
  }catch(Exception){}
  return "尚无本地听写记录";
 }
 public string speechSpeaker="Spark";
 public int speechVolume=65;
 public string speechResidency="smart";
 public int delay=3;
 public string engine="auto",shortcut="Ctrl + Alt + Space",mic="";
 internal static string Home {
  get {var test=Environment.GetEnvironmentVariable("MORI_TEST_PROFILE");
   return string.IsNullOrEmpty(test)?Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"So1Mate"):test;}
 }
 // The preview owns its settings. Input models continue using the installed
 // data directory. QA callers supply an isolated home, never a user fallback.
 static readonly bool Preview=string.IsNullOrEmpty(Environment.GetEnvironmentVariable("MORI_TEST_PROFILE"))&&
  File.Exists(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"So1Mate.preview"));
 internal static string SettingsFile {get{
  string vault=Environment.GetEnvironmentVariable("SO1MATE_VAULT_FOLDER");
  if(!String.IsNullOrWhiteSpace(vault))return Path.Combine(vault,"voice-v1.json");
  return Preview?Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"..","AgentPreviewData","voice-v1.json")):
   Path.Combine(Home,"voice-v1.json");
 }}
 internal static string Models {
  get {
   var file=Path.Combine(Home,"voice-root.txt");
   if(File.Exists(file)){
    var path=File.ReadAllText(file).Trim();
    if(path.Length>=3&&path[1]==':'&&path[2]=='\\')return Path.GetFullPath(path);
   }
   return Path.Combine(Home,"VoiceModels");
  }
 }
 internal static VoiceOptions Load(){
  try{
   string current=SettingsFile;
   if(Preview&&String.IsNullOrEmpty(Environment.GetEnvironmentVariable("SO1MATE_VAULT_FOLDER"))&&!File.Exists(current))current=Path.Combine(Home,"voice-v1.json");
   if(File.Exists(current)){
    var o=new JavaScriptSerializer().Deserialize<VoiceOptions>(File.ReadAllText(current));
    o.delay=Math.Max(1,Math.Min(10,o.delay));return o;
   }
   var old=new VoiceOptions();
   if(Preview){old.speechEnabled=true;old.speechSpeaker="So1Fish";}
   var file=Path.Combine(Home,"voice-shortcut.txt");
   if(File.Exists(file)){
    string mode=File.ReadAllText(file).Trim();
    if(mode=="F8"||mode=="off")old.shortcut=mode;
   }
   file=Path.Combine(Home,"voice-auto-send.txt");
   old.auto=File.Exists(file)&&File.ReadAllText(file).Trim()=="on";
   return old;
  }catch(Exception){return new VoiceOptions{enabled=false};}
 }
 internal void Save(){
  Directory.CreateDirectory(Path.GetDirectoryName(SettingsFile));
  string tmp=SettingsFile+"."+Guid.NewGuid().ToString("N");
  try{
   File.WriteAllText(tmp,new JavaScriptSerializer().Serialize(this));
   if(File.Exists(SettingsFile))File.Replace(tmp,SettingsFile,null);else File.Move(tmp,SettingsFile);
  }finally{if(File.Exists(tmp))File.Delete(tmp);}
 }
 internal static Keys ParseKey(string value){
  if(value=="off")return Keys.None;
  try{
   var k=(Keys)new KeysConverter().ConvertFromInvariantString((value??"").Replace(" ",""));
   int code=(int)(k&Keys.KeyCode);
   if((code>=112&&code<=122)||(((k&(Keys.Control|Keys.Alt))!=0)&&
       (code==32||code>=48&&code<=57||code>=65&&code<=90)))return k;
  }catch(Exception){}
  return Keys.None;
 }
}
internal static class VoiceDevices {
 [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
 struct Caps {
  public ushort maker,product; public uint version;
  [MarshalAs(UnmanagedType.ByValTStr,SizeConst=32)]public string name;
  public uint formats;public ushort channels,reserved;
 }
 [DllImport("winmm.dll")]static extern int waveInGetNumDevs();
 [DllImport("winmm.dll",CharSet=CharSet.Unicode)]static extern int waveInGetDevCaps(IntPtr id,out Caps caps,int size);
 internal static string[] Names(){
  var devices=new List<string>();
  for(int i=0;i<waveInGetNumDevs();i++){
   Caps c;string name=waveInGetDevCaps(new IntPtr(i),out c,Marshal.SizeOf(typeof(Caps)))==0?c.name:"输入设备 "+(i+1);
   var label=name;int j=1;while(devices.Contains(label))label=name+" ("+(++j)+")";
   devices.Add(label);
  }
  return devices.ToArray();
 }
 internal static int Resolve(string name){return string.IsNullOrEmpty(name)?-1:Array.IndexOf(Names(),name);}
}

// Recognition programs are separate from data-only models. External modules require manual selection.
internal sealed class VoiceEngine {
 internal string Id,Title,Program;
 internal VoiceModel Model;
 internal static string Worker {get{return Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"Voice","So1MateVoice.exe");}}
 internal static List<VoiceEngine> List(){
  var result=new List<VoiceEngine>{new VoiceEngine{Id="windows",Title="Windows 中文听写"}};
  if(File.Exists(Worker))foreach(var m in VoiceModel.All)
   if(m.Installed)result.Add(new VoiceEngine{Id=m.Id,Title=m.Name,Model=m,Program=Worker});
  string dir=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"VoiceEngines");
  if(Directory.Exists(dir))foreach(var path in Directory.GetDirectories(dir)){
   var id=Path.GetFileName(path);string exe=Path.Combine(path,"VoiceWorker.exe");
   if(System.Text.RegularExpressions.Regex.IsMatch(id,"^[a-z0-9_-]{1,32}$")&&File.Exists(exe)&&File.Exists(Path.Combine(path,"so1mate-voice-v1.txt")))
    result.Add(new VoiceEngine{Id="external."+id,Title="外部 · "+id,Program=exe});
  }
  return result;
 }
 internal static VoiceEngine Resolve(string id){
  var items=List();
  if(id=="auto")return items.FirstOrDefault(e=>e.Model!=null)??items[0];
  return items.FirstOrDefault(e=>e.Id==id);
 }
}
