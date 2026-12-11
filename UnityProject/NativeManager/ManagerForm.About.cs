using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Threading.Tasks;
using System.Windows.Forms;

internal sealed partial class ManagerForm {
 const string AboutPageTitle="关于守一桌伴";
 bool checkingUpdate,updateCheckFailed,updateUsedMirror;
 DateTime? updateCheckedAt;
 So1MateRelease officialRelease;

 void AboutPage() {
  var current=So1MateRelease.StableVersion(state.appVersion);
  bool newer=officialRelease!=null&&current!=null&&officialRelease.Number>current;
  var summary=Card("版本与更新",175,true);
  Place(summary,TextLabel(current==null?"当前版本 · 未知":"当前版本 · "+current,12,true),20,48,385,29);
  var check=Place(summary,ButtonFor(checkingUpdate?"正在检查…":"检查更新",CheckForUpdate,true),20,125,112,32);
  check.Enabled=!checkingUpdate&&current!=null;
  string status=checkingUpdate?"正在读取 GitHub 发布信息…":
   current==null?"当前宿主未提供可识别的版本号。":
   !updateCheckedAt.HasValue?"检查 GitHub 上的正式 Windows 运行包。":
   updateCheckFailed?"暂时无法检查，请稍后重试。":
   officialRelease==null?"暂时没有可下载的正式 Windows 版本。":
   newer?"发现新版 "+officialRelease.Number+"。":"当前版本已是最新。";
  Place(summary,TextLabel(status,9,false,updateCheckFailed?Alert:Muted),20,80,550,21);
  if(updateCheckedAt.HasValue)
   Place(summary,TextLabel("上次检查 · "+updateCheckedAt.Value.ToString("yyyy-MM-dd HH:mm")+
    (updateUsedMirror?" · 官网备用源":""),8.5f,false,Muted),20,102,430,21);

  if(!newer||updateCheckFailed)return;
  var details=Card("新版 "+officialRelease.Number,302);
  var notes=new RichTextBox{ReadOnly=true,DetectUrls=false,BackColor=Paper,ForeColor=Ink,BorderStyle=BorderStyle.FixedSingle,
   Font=Face(10),WordWrap=true,AccessibleName="更新说明",Text=officialRelease.Notes};
  Place(details,notes,20,52,details.Width-42,175);
  notes.Anchor=AnchorStyles.Top|AnchorStyles.Left|AnchorStyles.Right;
  Place(details,TextLabel("GitHub 提供完整 Windows 运行包。",8.5f,false,Muted),20,233,505,20);
  var release=officialRelease;
  Place(details,ButtonFor("前往下载",()=>OpenUpdatePage(release),true),20,258,112,31);
 }

 async void CheckForUpdate() {
  if(checkingUpdate)return;
  checkingUpdate=true;
  updateUsedMirror=false;
  Render();
  try {
   bool usedMirror=false;
   officialRelease=await Task.Run(()=>So1MateRelease.Check(out usedMirror));
   updateUsedMirror=usedMirror;
   updateCheckFailed=false;
  } catch(Exception error) {
   if(!(error is WebException||error is IOException||error is InvalidDataException||
        error is ArgumentException||error is InvalidOperationException))throw;
   updateCheckFailed=true;
  } finally {
   checkingUpdate=false;
   updateCheckedAt=DateTime.Now;
   if(!IsDisposed&&page==AboutPageTitle)Render();
  }
 }

 void OpenUpdatePage(So1MateRelease release) {
  try {Process.Start(new ProcessStartInfo(release.DownloadPage){UseShellExecute=true});}
  catch(Win32Exception){SetFeedback("无法打开 GitHub 发布页。",true);}
 }
}
