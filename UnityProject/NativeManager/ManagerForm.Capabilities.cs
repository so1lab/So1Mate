using System;
using System.Linq;
using System.Windows.Forms;
using Mori;

internal sealed partial class ManagerForm {
 string capabilitySelection,capabilityRowsStamp;
 Label capabilityConnection,capabilityRunDetail;
 Button capabilityAllow,capabilityInvoke,capabilityCancel;
 ListBox capabilityHistory;
 CapabilityRun[] capabilityRows=new CapabilityRun[0];

 CapabilityView[] CapabilitiesListed {get{return state.capabilityTools??new CapabilityView[0];}}

 void ClearCapabilityControls(){
  capabilityConnection=capabilityRunDetail=null;
  capabilityAllow=capabilityInvoke=capabilityCancel=null;
  capabilityHistory=null;capabilityRowsStamp=null;
 }

 string capabilityProvider;
 void CapabilityPage(string provider){
  capabilityProvider=provider;
  var available=CapabilitiesListed.Where(item=>provider!=null&&item.provider==provider).ToArray();
  if(available.Length>0){
   var tools=Card("可调用能力",242);
   var list=LibraryList(tools,"连接包能力",20,53,190,155,30);
   list.Items.AddRange(available.Select(item=>(object)item.name).ToArray());
   int index=Array.FindIndex(available,item=>item.id==capabilitySelection);
   list.SelectedIndex=Math.Max(0,index);
   capabilitySelection=available[list.SelectedIndex].id;
   list.SelectedIndexChanged+=(_,__)=>{
    if(list.SelectedIndex<0)return;
    capabilitySelection=available[list.SelectedIndex].id;
    Render();
   };
   var selected=available[list.SelectedIndex];
   ExtensionLabel(tools,selected.name,230,51,29,11,true);
   ExtensionLabel(tools,selected.description,230,82,48,9);
   capabilityConnection=ExtensionLabel(tools,"",230,130,24,9);
   capabilityAllow=At(tools,"授权",230,164,ChangeCapabilityApproval,false,115);
   capabilityInvoke=At(tools,"试查 / 调用",355,164,()=>InvokeCapability(capabilitySelection),false,108);
  }
  var history=Card("能力执行记录",270);
  capabilityHistory=LibraryList(history,"能力执行记录",20,54,history.Width-42,120,27);
  capabilityHistory.Anchor=AnchorStyles.Top|AnchorStyles.Left|AnchorStyles.Right;
  capabilityRunDetail=Description(history,"",181,35);
  capabilityCancel=At(history,"取消本次执行",20,220,()=>{
   int index=capabilityHistory.SelectedIndex;
   if(index>=0&&index<capabilityRows.Length)Send("capability_cancel",capabilityRows[index].id);
  },false,129);
  capabilityHistory.SelectedIndexChanged+=(_,__)=>SelectCapabilityRun();
 }

 void ChooseCapabilityFolder(bool afterFocus){
  using(var picker=new FolderBrowserDialog{Description="选择允许桌宠只读检查的本机文件夹",ShowNewFolderButton=false}){
   if(picker.ShowDialog(this)==DialogResult.OK)
    Send(new ControlRequest{action="capability_folder",text=picker.SelectedPath,flag=afterFocus});
  }
 }

 void InvokeCapability(string id){
  Send(new ControlRequest{action="capability_run",id=id,extra=Guid.NewGuid().ToString("N")});
 }

 void ChangeCapabilityApproval(){
  var tool=CapabilitiesListed.FirstOrDefault(item=>item.id==capabilitySelection);
  if(tool==null)return;
  string prefix="plugin."+tool.provider+".";
  if(!tool.id.StartsWith(prefix,StringComparison.Ordinal))return;
  if(!tool.approved&&MessageBox.Show(this,"允许桌宠请求这个连接包执行「"+tool.name+"」？\n\n"+tool.description,
   "授权能力",MessageBoxButtons.OKCancel,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.OK)return;
  Send(new ControlRequest{action="capability_approve",id=tool.provider,text=tool.id.Substring(prefix.Length),flag=!tool.approved});
 }

 void UpdateCapabilityUI(){
  if(capabilityConnection!=null){
   var tool=CapabilitiesListed.FirstOrDefault(item=>item.id==capabilitySelection);
   if(tool!=null){
    var provider=InstalledExtensions.FirstOrDefault(item=>item.manifest.id==tool.provider);
    capabilityConnection.Text=tool.available?"已授权 · 连接在线":tool.approved?"已授权 · 等待连接":"等待用户授权";
    capabilityAllow.Text=tool.approved?"撤回授权":"授权";
    capabilityAllow.Enabled=tool.approved||provider!=null&&provider.enabled&&provider.paired;
    capabilityInvoke.Enabled=tool.available;
   }
  }
  if(capabilityHistory==null)return;
  var rows=(state.capabilityRuns??new CapabilityRun[0]).Where(row=>capabilityProvider==null||row.provider==capabilityProvider).ToArray();
  var stamp=string.Join("\n",rows.Select(row=>row.id+"|"+row.updatedAt+"|"+row.status));
  if(stamp==capabilityRowsStamp)return;
  int old=capabilityHistory.SelectedIndex;
  var previous=old>=0&&old<capabilityRows.Length?capabilityRows[old].id:null;
  capabilityRows=rows;capabilityRowsStamp=stamp;
  capabilityHistory.BeginUpdate();capabilityHistory.Items.Clear();
  capabilityHistory.Items.AddRange(rows.Select(row=>(object)(LocalTime(row.updatedAt)+"    "+CapabilityStatus(row.status)+"    "+row.name)).ToArray());
  if(rows.Length>0)capabilityHistory.SelectedIndex=Math.Max(0,Array.FindIndex(rows,row=>row.id==previous));
  capabilityHistory.EndUpdate();
  SelectCapabilityRun();
 }

 void SelectCapabilityRun(){
  int index=capabilityHistory.SelectedIndex;
  if(index<0||index>=capabilityRows.Length){
   capabilityRunDetail.Text="暂无能力执行记录。";capabilityCancel.Enabled=false;return;
  }
  var row=capabilityRows[index];
  capabilityRunDetail.Text=CapabilitySource(row.source)+" · "+row.scope+" · "+row.detail;
  capabilityCancel.Enabled=row.status=="awaiting_confirmation"||row.status=="queued"||row.status=="running";
 }

 static string LocalTime(string time){
  DateTimeOffset value;
  return DateTimeOffset.TryParse(time,out value)?value.ToLocalTime().ToString("MM-dd HH:mm"):time;
 }
 static string CapabilitySource(string source){
  switch(source){case "focus":return "结束专注";case "chat":return "对话指令";case "model":return "桌宠提议";default:return "手动调用";}
 }
 static string CapabilityStatus(string status){
  switch(status){
   case "awaiting_confirmation":return "待确认";
   case "queued":return "排队中";
   case "running":return "执行中";
   case "succeeded":return "已完成";
   case "failed":return "未完成";
   case "unverified":return "未核实";
   case "cancelled":return "已取消";
   case "interrupted":return "已中断";
   case "timed_out":return "已超时";
   default:return status;
  }
 }
}
