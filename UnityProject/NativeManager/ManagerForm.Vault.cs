using System;
using System.IO;
using System.Linq;
using System.Diagnostics;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Web.Script.Serialization;

internal sealed partial class ManagerForm {
 sealed class ArchiveItem {public string id,title,kind,path;}
 sealed class ArchiveResult {public string folder,error,notice,pending;public int lines,memories,skills,events,reflections;public ArchiveItem[] items;}
 ArchiveResult inventory;
 bool archiving;
 string archiveNote;
 static string VaultVar(string suffix){return Environment.GetEnvironmentVariable("SO1MATE_VAULT_"+suffix);}
 static ArchiveResult QueryArchive(string op,string path,string id){
  var enc=new UTF8Encoding(false);
  string app=AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\');
  var json=new JavaScriptSerializer{MaxJsonLength=16000000};
  string req=json.Serialize(new {op=op,path=path,id=id,home=VaultVar("HOME"),channel=VaultVar("CHANNEL"),legacy=VaultVar("LEGACY"),token=VaultVar("FOLDER"),app=app});
  var start=new ProcessStartInfo(Path.Combine(app,"So1MateCore.exe"),"--profiles-v1"){
   UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,RedirectStandardOutput=true,StandardOutputEncoding=enc};
  using(var proc=Process.Start(start)){
   byte[] bytes=enc.GetBytes(req+"\n");proc.StandardInput.BaseStream.Write(bytes,0,bytes.Length);proc.StandardInput.Close();
   var read=proc.StandardOutput.ReadToEndAsync();
   if(!proc.WaitForExit(240000)){proc.Kill();throw new TimeoutException();}
   return json.Deserialize<ArchiveResult>(read.Result);
  }
 }
 async void VaultAction(string op,string path=null,string id=null){
  if(archiving)return;
  archiving=true;
  archiveNote=op=="status"?"正在核对档案…":"正在处理，请先不要退出桌伴…";
  if(op!="status"&&page=="档案与数据")Render();
  try{
   var result=await Task.Run(()=>QueryArchive(op,path,id));
   if(result==null)throw new InvalidDataException();
   archiveNote=result.error??result.notice;
   if(op=="status")inventory=result;
   else if(result.error==null)inventory=await Task.Run(()=>QueryArchive("status",null,null));
  }catch(Exception){inventory=new ArchiveResult();archiveNote="未能读取档案，请检查配套的守一桌伴核心。";}
  finally{archiving=false;if(!IsDisposed&&page=="档案与数据")Render();}
 }
 bool VaultConfirm(string text){
  return MessageBox.Show(this,text,"档案与数据",MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)==DialogResult.Yes;
 }
 void VaultPage(){
  string current=VaultVar("FOLDER");
  if(string.IsNullOrEmpty(current)){Description(Card("个人档案",104),"此实例使用隔离运行目录，未接入日常档案。");return;}
  if(inventory==null&&!archiving)VaultAction("status");
  var x=inventory??new ArchiveResult();
  bool waiting=!String.IsNullOrEmpty(x.pending);
  var info=Card("当前档案",222,true);
  Description(info,inventory==null?"正在读取…":x.lines+" 条对话   ·   "+(x.events<0?"经历读取中":x.events+" 条经历")+"   ·   "+(x.reflections<0?"反思读取中":x.reflections+" 条反思")+"   ·   "+x.memories+" 条明确记忆   ·   "+x.skills+" 个动作",44,24);
  var path=Description(info,current,71,43);feedbackTip.SetToolTip(path,current);
  Description(info,archiveNote??(waiting?"下次启动将切换档案。":"更新会沿用这份档案。更换版本前自动备份，旧版原件保留。"),116,40);
  At(info,"立即备份",20,166,()=>VaultAction("backup"),true,105);
  At(info,"打开目录",137,166,()=>Process.Start("explorer.exe","\""+current+"\""),false,103);
  At(info,"更改位置",251,166,()=>{using(var pick=new FolderBrowserDialog{Description="选择新的数据存放目录，原目录保留"}){
    if(pick.ShowDialog(this)==DialogResult.OK&&VaultConfirm("重启后复制并使用新位置的档案，保留原件。确认继续？"))VaultAction("move",pick.SelectedPath);
  }},false,104).Enabled=!waiting;
  At(info,"刷新",368,166,()=>VaultAction("status"),false,77);
  if(waiting)At(info,"取消变更",457,166,()=>VaultAction("cancel"),false,100);
  info.Enabled=!archiving;
  var arr=x.items??new ArchiveItem[0];
  var history=Card("备份与历史档案",272);
  Description(history,"每次只使用一份，切换前自动备份。历史预览可能含有测试内容，请先核对来源。",42,39);
  int y=81;
  foreach(var k in new[]{"backup","old"}){
   var options=arr.Where(a=>a.kind==k).ToArray();
   var labels=options.Length>0?options.Select(a=>a.title).ToArray():new[]{"暂无可用档案"};
   var combo=Choice(history,k=="backup"?"本机备份":"找回历史档案",20,y,410,labels,labels[0]);
   combo.Enabled=options.Length>0;
   At(history,k=="backup"?"恢复备份":"使用这份",441,y+21,()=>{
    if(combo.SelectedIndex<0||combo.SelectedIndex>=options.Length)return;
    var sel=options[combo.SelectedIndex];
    if(VaultConfirm("确认使用下面这份本机档案？它会沿用该档案的扩展和权限。请先退出旧版。\n\n"+sel.path+"\n\n下次启动生效，保留当前备份，不合并聊天。"))VaultAction("restore",null,sel.id);
   },false,116).Enabled=options.Length>0&&!waiting;
   y+=83;
  }
  history.Enabled=!archiving;
  var share=Card("换电脑",183);
  Description(share,"携带聊天、记忆、角色和动作。设备权限、密钥、工作区和扩展不随包迁移。档案含个人内容，请仅用于自己的设备。",45,63);
  At(share,"导出档案",20,121,()=>{using(var save=new SaveFileDialog{Filter="守一档案|*.so1profile",FileName="守一桌伴-"+DateTime.Now.ToString("yyyyMMdd-HHmmss")+".so1profile"}){
    if(save.ShowDialog(this)==DialogResult.OK&&VaultConfirm("导出内容未加密，可能包含私人对话和模型文件。确认仅保存到自己信任的位置？"))VaultAction("export",save.FileName);
  }},false,120);
  At(share,"导入档案",151,121,()=>{using(var open=new OpenFileDialog{Filter="守一档案|*.so1profile"}){
   if(open.ShowDialog(this)==DialogResult.OK&&VaultConfirm("只导入你自己的档案。下次启动前自动备份，联网和设备权限需要重新设置。"))VaultAction("import",open.FileName);
  }},false,120).Enabled=!waiting;
  share.Enabled=!archiving;
 }
}
