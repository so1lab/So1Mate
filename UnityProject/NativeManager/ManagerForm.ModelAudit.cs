using System;
using System.Linq;
using System.Windows.Forms;
using Mori;

internal sealed partial class ManagerForm {
 void ImportToWorkspace(){
  using(var picker=new OpenFileDialog{Filter="VRM 角色 (*.vrm)|*.vrm",CheckFileExists=true,RestoreDirectory=true}){
   if(picker.ShowDialog(this)!=DialogResult.OK)return;
   Send(new ControlRequest{action="models_import",text=picker.FileName,flag=true});
  }
 }

 void ModelAudit(AvatarProfile avatar){
  var card=Card("角色预览",333,true);
  var rig=Description(card,"正在读取骨架、表情和尾骨…",48,52);
  rig.Width-=205;
  var motions=new[]{new ActionProfile{id="",label="待机姿势"}}.Concat(state.actions
   .OrderBy(a=>a.id=="Walk_Loop"?0:a.id=="KayKit_Waving"?1:a.id=="KayKit_Sit_Floor_Down"?2:3)).ToArray();
  var picker=Choice(card,"选择预览动作",20,114,242,motions.Select(item=>item.label),null);
  string trial=null;
  var status=Description(card,"待机可在右侧预览。",222,53);
  status.Width-=205;
  At(card,"工作台试播",20,177,()=>{
   trial=motions[picker.SelectedIndex].id;
   if(string.IsNullOrEmpty(trial))trial=null;
   status.Text=trial==null?"正在预览待机。":"正在启动试播…";
  },false,104);
  picker.SelectionChangeCommitted+=(_,__)=>{trial=null;status.Text="选择后点「工作台试播」。";};
  AddAvatarPreview(card,()=>new ControlRequest{action="avatar_preview",id=avatar.id,extra=trial,flag=true,enabled=false,
   value=avatar.size,second=avatar.light,third=avatar.facing},onFrame:frame=>{
    int count=frame.expressions==null?0:frame.expressions.Count(item=>item.id!="preset:neutral");
    rig.Text=(frame.humanoid?"人形骨架已识别":"等待人形骨架")+"\n"+
     (count==0?"只有自然表情":count+" 个可用表情")+"\n"+(frame.tail?"已识别尾骨":"无可驱动尾骨");
    if(trial!=null)status.Text=!string.IsNullOrEmpty(frame.notice)?frame.notice:
     frame.trial==trial?"正在预览动作。":"正在启动预览…";
    else status.Text=picker.SelectedIndex==0?"待机姿势正在预览。":"共享动作，点击即可预览。";
   });
  if(!avatar.staged)return;
  var apply=Card("应用这个外观",148);
  var owners=state.avatars.Where(item=>item.id!=avatar.id&&!item.staged&&string.IsNullOrEmpty(item.personaId)).ToArray();
  var owner=Choice(apply,"外观归属",20,46,242,new[]{"作为新角色"}.Concat(owners.Select(item=>"沿用 "+item.name+" 的性格与记忆")),null);
  At(apply,"应用到桌面",278,64,()=>Send(new ControlRequest{action="models_use",id=avatar.id,
   extra=owner.SelectedIndex>0?owners[owner.SelectedIndex-1].id:null}),true,114);
  At(apply,"取消导入",404,64,()=>{
   if(MessageBox.Show(this,"取消这次导入？",Text,MessageBoxButtons.OKCancel)==DialogResult.OK)
    Send("models_discard",avatar.id);
  },false,102);
 }
}
