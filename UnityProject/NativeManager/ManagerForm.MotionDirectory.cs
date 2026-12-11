using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using Mori;

internal sealed partial class ManagerForm {
 int motionDirectoryPose, motionDirectoryIntent;
 string motionDirectoryAvatar;

 void RoleMotionDirectory(){
  var card=Card("角色能力目录",444);
  var avatars=state.avatars.Where(a=>!a.staged).ToArray();
  if(avatars.Length==0)return;
  int model=Array.FindIndex(avatars,a=>a.id==(motionDirectoryAvatar??state.settings.avatarId));
  if(model<0)model=0;
  var modelChoice=Choice(card,"角色",20,56,196,avatars.Select(a=>a.name).ToArray(),null);
  modelChoice.SelectedIndex=model;
  var pose=Choice(card,"适用姿态",225,56,128,new[]{"站姿","窗沿坐姿"},null);
  pose.SelectedIndex=motionDirectoryPose;
  var categories=new[]{"全部意图"}.Concat(MotionIntents.Labels.Skip(1)).Concat(new[]{"待归类"}).ToArray();
  var intent=Choice(card,"动作意图",362,56,142,categories,null);
  intent.SelectedIndex=motionDirectoryIntent;
  var note=Description(card,"",110,35);
  var versions=LibraryList(card,"动作版本",20,148,card.Width-40,172,31);
  versions.Anchor=AnchorStyles.Top|AnchorStyles.Left|AnchorStyles.Right;
  var details=Description(card,"",330,40);
  var message=Description(card,"",416,23);
  MotionDirectoryView data=null;
  MotionCapabilityView[] shown=new MotionCapabilityView[0];
  int loadVersion=0;
  string selectedId=null;
  Button prefer=null,reset=null;
  Action update=()=>{
   int n=versions.SelectedIndex;
   var item=n>=0&&n<shown.Length?shown[n]:null;
   bool canSet=item!=null&&item.intent!=""&&item.intent!=null&&(item.fit=="shared"||item.fit=="verified"||item.fit=="estimated"||item.fit=="built_in")&&
    item.mode!="off"&&item.mode!="request";
   prefer.Enabled=canSet&&!item.preferred;
   reset.Enabled=item!=null&&item.preferred;
   if(item!=null)selectedId=item.id;
   details.Text=item==null?"":MotionIntents.Label(item.intent)+" · "+
    (item.bodyParts=="head"?"头部":item.bodyParts=="left_arm"?"左臂":item.bodyParts=="arms"?"双臂":"全身")+
    (item.strength=="gentle"?" · 轻柔":item.strength=="normal"?" · 常规":"")+
    (string.IsNullOrWhiteSpace(item.description)?"":"   "+item.description);
  };
  Action filter=()=>{
   if(data==null||card.IsDisposed)return;
   motionDirectoryIntent=intent.SelectedIndex;
   string selected=intent.SelectedIndex==categories.Length-1?"":intent.SelectedIndex>0?MotionIntents.Ids[intent.SelectedIndex]:null;
   shown=(data.entries??new MotionCapabilityView[0]).Where(e=>selected==null||(e.intent??"")==selected)
    .OrderByDescending(e=>e.preferred).ThenByDescending(e=>e.state=="ready").ThenBy(e=>MotionIntents.Label(e.intent)).ThenBy(e=>e.label).ToArray();
   versions.BeginUpdate();versions.Items.Clear();
   versions.Items.AddRange(shown.Select(e=>(object)(e.label+"  ·  "+MotionIntents.Label(e.intent)+"  ·  "+(e.preferred?"优先  ·  ":"")+DirectoryState(e))).ToArray());
   int n=Array.FindIndex(shown,e=>e.id==selectedId);
   versions.SelectedIndex=shown.Length==0?-1:Math.Max(0,n);
   versions.EndUpdate();update();
   note.Text=data.modelName+"  ·  "+(data.posture=="ledge"?"窗沿坐姿":"站姿")+"  ·  "+shown.Length+" 个版本";
  };
  Func<Task> refresh=async ()=>{
   int version=++loadVersion;
   motionDirectoryAvatar=avatars[modelChoice.SelectedIndex].id;
   motionDirectoryPose=pose.SelectedIndex;
   var read=await ExtensionRequest<MotionDirectoryView>(new ControlRequest{action="motion_catalog",id=motionDirectoryAvatar,extra=motionDirectoryPose==0?"standing":"ledge"});
   if(card.IsDisposed||version!=loadVersion)return;
   if(read==null||!read.ok){message.Text="暂时无法读取目录，可以点刷新。";return;}
   data=read;filter();
  };
  Func<bool,Task> save=async enabled=>{
   int n=versions.SelectedIndex;
   if(data==null||n<0||n>=shown.Length)return;
   var row=shown[n];
   prefer.Enabled=reset.Enabled=false;
   var response=await Exchange(new ControlRequest{action="motion_preference",id=data.modelId,extra=data.posture,text=row.id,flag=enabled},false);
   if(card.IsDisposed)return;
   message.Text=response==null?"暂时无法保存。":response.notice;
   await refresh();
  };
  prefer=At(card,"设为优先版本",20,382,async ()=>await save(true),true,129);
  reset=At(card,"恢复自动",160,382,async ()=>await save(false),false,98);
  At(card,"刷新目录",270,382,async ()=>await refresh(),false,92);
  prefer.Enabled=reset.Enabled=false;
  versions.SelectedIndexChanged+=(s,e)=>update();
  intent.SelectedIndexChanged+=(s,e)=>filter();
  modelChoice.SelectedIndexChanged+=async (s,e)=>await refresh();
  pose.SelectedIndexChanged+=async (s,e)=>await refresh();
  card.HandleCreated+=async (s,e)=>await refresh();
  if(card.IsHandleCreated)BeginInvoke(new Action(async ()=>await refresh()));
 }

 static string DirectoryState(MotionCapabilityView entry){
  switch(entry.state){
   case "ready":return entry.fit=="estimated"?"可选 · 自动评估":"可选";
   case "only_on_request":
   case "by_request":return string.IsNullOrEmpty(entry.intent)?"待归类":"按名使用";
   case "manual_only":return "仅手动";
   case "needs_preview":
   case "avatar_unverified":return "待角色试播";
   case "missing":return "文件缺失";
   case "cooldown":return "暂歇";
   case "quiet_company":return "安静陪伴中";
   case "posture_or_busy":return "当前暂不可播";
   default:return "可预览";
  }
 }
}
