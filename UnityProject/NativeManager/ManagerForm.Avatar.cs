using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Forms;
using Mori;

internal sealed partial class ManagerForm {
 readonly Dictionary<string,AvatarLook> avatarDrafts=new Dictionary<string,AvatarLook>();
 readonly Dictionary<string,AvatarNotes> avatarNoteDrafts=new Dictionary<string,AvatarNotes>();
 string selectedAvatarId,selectedLookId,lookNameDraft="";
 int roleTab;
 void RoleWorkspace(){
  var current=state.avatars.Find(a=>a.id==selectedAvatarId)??state.avatars.First(a=>a.id==state.settings.avatarId);
  selectedAvatarId=current.id;
  bool active=current.id==state.settings.avatarId;
  var profiles=state.avatars.ToArray();
  var ownerCard=Card("角色工作台",141,true);
  var library=Choice(ownerCard,"正在管理的模型",20,46,232,profiles.Select(profile=>profile.name),current.name);
  library.AccessibleName="角色模型";
  library.SelectedIndex=Array.IndexOf(profiles,current);
  library.SelectedIndexChanged+=(sender,e)=>{
   if(library.SelectedIndex<0)return;
   selectedAvatarId=profiles[library.SelectedIndex].id;Render();
  };
  var activeState=Place(ownerCard,TextLabel(active?"桌面正在使用":current.staged?"待兼容检查":"在工作台中管理",9,true,Muted),262,66,ownerCard.Width-510,30);
  activeState.Anchor=AnchorStyles.Top|AnchorStyles.Left|AnchorStyles.Right;
  var import=At(ownerCard,"导入 VRM",ownerCard.Width-132,65,ImportToWorkspace,false,108);
  MarkGuide(library,"model");MarkGuide(import,"vrm");
  import.Anchor=AnchorStyles.Top|AnchorStyles.Right;
  Guid importedId;
  if(Guid.TryParseExact(current.id,"N",out importedId)){
   var delete=At(ownerCard,"删除模型",ownerCard.Width-238,65,()=>{
    var prompt="删除「"+current.name+"」及其保存的外观方案？"+
      (active?"\n桌宠会先切回内置角色。":"");
    if(MessageBox.Show(this,prompt,"删除模型",MessageBoxButtons.YesNo,MessageBoxIcon.Warning,
       MessageBoxDefaultButton.Button2)==DialogResult.Yes)Send("models_delete",current.id);
   },false,95);
   delete.Anchor=AnchorStyles.Top|AnchorStyles.Right;
  }
  modelState=Place(ownerCard,TextLabel("",8.5f,false,Muted),20,109,ownerCard.Width-42,19);
  modelState.Anchor=AnchorStyles.Top|AnchorStyles.Left|AnchorStyles.Right;
  if(!current.staged)PageTabs(new[]{"外观","表情","档案","表现搭配","兼容检查"},roleTab,index=>{roleTab=index;stack.AutoScrollPosition=new System.Drawing.Point(0,0);Render();});
  if(current.staged){ModelAudit(current);return;}
  if(roleTab==1)Expressions(current,active);
  else if(roleTab==2)RoleNotes(current);
  else if(roleTab==3)PersonaScenes(current,active);
  else if(roleTab==4)ModelAudit(current);
  else Avatar(current,active);
 }

 void RoleNotes(AvatarProfile current){
  AvatarNotes draft;
  avatarNoteDrafts.TryGetValue(current.id,out draft);
  var notes=draft??current.notes;
  var card=Card("角色档案",446);
  var role=NoteField(card,"角色设定","描述角色的身份、性格和说话方式。",notes==null?null:notes.role,AvatarNotes.RoleLimit);
  var appearance=NoteField(card,"当前模型外观","只描述这套模型的发色、衣着和造型。",notes==null?null:notes.appearance,AvatarNotes.MaxLength,0);
  var design=NoteField(card,"模型来源","记录制作者、发布出处和授权信息。",notes==null?null:notes.design,AvatarNotes.MaxLength,1);
  var message=Place(card,TextLabel(draft==null?"档案可留空。":"有未保存的修改。",9,false,Muted),151,395,card.Width-172,33);
  message.Anchor=AnchorStyles.Top|AnchorStyles.Left|AnchorStyles.Right;
  Button save=null;
  bool saving=false;
  Action refresh=()=>{
   var over=ProfileText.Normalize(role.Text).Length>AvatarNotes.RoleLimit?role:
    ProfileText.Normalize(appearance.Text).Length>AvatarNotes.MaxLength?appearance:
    ProfileText.Normalize(design.Text).Length>AvatarNotes.MaxLength?design:null;
   save.Enabled=!saving&&over==null;
   message.Text=over==null?"有未保存的修改。":over.AccessibleName+"超过字数上限，请缩短后保存。";
   message.ForeColor=over==null?LinkInk:Alert;
  };
  save=At(card,"保存档案",20,395,async ()=>{
   if(saving)return;
   AvatarNotes submitted;
   avatarNoteDrafts.TryGetValue(current.id,out submitted);
   if(submitted==null)return;
   saving=true;
   bool saved;
   try{saved=await SaveFrom(save,message,new ControlRequest{action="avatar_notes_save",id=current.id,avatarNotes=submitted});}
   finally{saving=false;}
   bool cleared=saved&&ClearSubmittedDraft(avatarNoteDrafts,current.id,submitted);
   if(save.IsDisposed)return;
   if(cleared)save.Enabled=false;
   else if(avatarNoteDrafts.ContainsKey(current.id)&&!ReferenceEquals(avatarNoteDrafts[current.id],submitted))refresh();
  },true,111);
  save.Enabled=draft!=null;
  EventHandler changed=(_,__)=>{
   avatarNoteDrafts[current.id]=new AvatarNotes{role=role.Text,design=design.Text,appearance=appearance.Text};
   refresh();
  };
  if(draft!=null)refresh();
  role.TextChanged+=changed;
  design.TextChanged+=changed;appearance.TextChanged+=changed;
 }

 TextBox NoteField(Panel card,string title,string hint,string value,int limit,int column=-1){
  var label=Place(card,TextLabel(title,10,true),20,53,1,22);
  var description=Place(card,TextLabel(hint,9,false,Muted),20,77,1,23);
  var input=Place(card,new TextBox{
   Text=EditProfileText(value),
   Multiline=true,AcceptsReturn=true,WordWrap=true,ScrollBars=ScrollBars.Vertical,
   Font=Face(10),BackColor=Paper,ForeColor=Ink,BorderStyle=BorderStyle.FixedSingle,
   AccessibleName=title,AccessibleDescription=hint,MaxLength=int.MaxValue
  },20,102,1,84);
  var count=ProfileCounter(card,input,limit);
  Action layout=()=>{
   int width=column<0?card.ClientSize.Width-40:(card.ClientSize.Width-60)/2;
   int x=column==1?40+width:20;
   int offset=column<0?0:193;
   label.SetBounds(x,53+offset,width-count.Width-4,22);
   count.Location=new System.Drawing.Point(x+width-count.Width,53+offset);
   description.SetBounds(x,77+offset,width,23);
   SetFieldBounds(input,x,102+offset,width,column<0?122:84);
  };
  card.SizeChanged+=(_,__)=>layout();
  layout();
  return input;
 }

 void Avatar(AvatarProfile current,bool active){
  var card=Card("外观",307);
  var stageTitle=Place(card,TextLabel("独立 3D 预览",9,true),card.Width-219,36,190,21);
  stageTitle.Anchor=AnchorStyles.Top|AnchorStyles.Right;
  AvatarLook draft;
  if(!avatarDrafts.TryGetValue(current.id,out draft))draft=new AvatarLook{avatarId=current.id,size=current.size,light=current.light,facing=current.facing};
  var size=Number(card,"尺寸 (%)",(decimal)(draft.size*100),33,78,20,64,146);
  size.AccessibleName="预览尺寸";
  var light=Number(card,"主光亮度 (%)",(decimal)(draft.light*100),30,92,190,64,146);
  var facing=Number(card,"朝向（度）",(decimal)draft.facing,-45,45,20,123,146);
  ExpressionProfile[] expressions=active?CurrentExpressions.ToArray():null;
  var face=Choice(card,"预览表情",190,123,164,new[]{"默认表情"}.Concat((expressions??new ExpressionProfile[0]).Select(entry=>entry.label)),null);
  Func<AvatarLook> read=()=>new AvatarLook{avatarId=current.id,size=(float)size.Value/100,light=(float)light.Value/100,facing=(float)facing.Value};
  var message=Place(card,TextLabel("",9,false,Muted),20,253,350,23);
  Button apply=null;
  apply=At(card,"应用到桌面",20,194,async ()=>{
   var look=read();
   var request=current.id==state.settings.avatarId?
    new ControlRequest{action="appearance",id=current.id,value=look.size,second=look.light,third=look.facing}:
    new ControlRequest{action="models_use",id=current.id,look=look};
   AvatarLook submitted;avatarDrafts.TryGetValue(current.id,out submitted);
   if(await SaveFrom(apply,message,request)&&request.action=="appearance"&&
    !ClearSubmittedDraft(avatarDrafts,current.id,submitted)&&!apply.IsDisposed)message.Text="新修改尚未应用。";
  },true,113);
  At(card,"恢复已应用",142,194,()=>{
   var saved=state.avatars.Find(a=>a.id==current.id)??current;
   size.Value=(decimal)(saved.size*100);light.Value=(decimal)(saved.light*100);facing.Value=(decimal)saved.facing;face.SelectedIndex=0;
   avatarDrafts.Remove(current.id);message.Text="已恢复保存的外观。";message.ForeColor=Muted;
  },false,110);
  At(card,"回到底部",261,194,()=>Send("bottom"),false,95);
  EventHandler changed=(s,e)=>{
   var edit=read();avatarDrafts[current.id]=edit;
   message.Text="试调中的外观，应用后才会同步。";message.ForeColor=LinkInk;
  };
  size.ValueChanged+=changed;light.ValueChanged+=changed;facing.ValueChanged+=changed;
  if(avatarDrafts.ContainsKey(current.id))message.Text="试调中的外观，应用后才会同步。";
  var fitCard=Card("体型适配",154);
  var fitMode=Place(fitCard,TextLabel("正在测量…",9,true,LinkInk),122,15,fitCard.Width-400,25);
  fitMode.Anchor=AnchorStyles.Top|AnchorStyles.Left|AnchorStyles.Right;
  var measures=Description(fitCard,"正在读取骨架和衣袖轮廓…",48,24);
  var fitNotice=Place(fitCard,TextLabel("只调整当前模型的动作，随时可以还原。",9,false,Muted),224,85,fitCard.Width-248,47);
  fitNotice.Anchor=AnchorStyles.Top|AnchorStyles.Left|AnchorStyles.Right;
  var samples=state.actions.Where(a=>a.id=="Walk_Loop"||a.id=="KayKit_Waving"||
   a.label=="抱臂别过脸"||a.label=="双手掩嘴"||a.label=="叉腰得意"||a.label=="歪头托腮"||a.label=="耸肩摊手").ToArray();
  var sample=Choice(fitCard,"工作台试播",20,78,182,new[]{"默认站姿"}.Concat(samples.Select(a=>a.label)),null);
  sample.AccessibleName="体型适配试播";
  Button autoFit=null,resetFit=null;
  bool savingFit=false;
  Action<bool> setFit=async enabled=>{
   if(savingFit)return;
   savingFit=true;autoFit.Enabled=resetFit.Enabled=false;
   var answer=await Exchange(new ControlRequest{action="body_fit",id=current.id,enabled=enabled},false);
   savingFit=false;
   if(fitCard.IsDisposed)return;
   autoFit.Enabled=resetFit.Enabled=true;
   fitNotice.ForeColor=answer!=null&&answer.ok?Muted:Alert;
   fitNotice.Text=answer==null?"连接中断，请重试。":answer.notice;
  };
  autoFit=At(fitCard,"自动适配",fitCard.Width-238,11,()=>setFit(true),true,105);
  resetFit=At(fitCard,"还原设置",fitCard.Width-126,11,()=>setFit(false),false,102);
  autoFit.Anchor=resetFit.Anchor=AnchorStyles.Top|AnchorStyles.Right;
  autoFit.AccessibleName="自动适配";resetFit.AccessibleName="还原设置";
  AddAvatarPreview(card,()=>{
   var look=read();
   return new ControlRequest{action="avatar_preview",id=look.avatarId,value=look.size,second=look.light,third=look.facing,
    extra=sample.SelectedIndex>0?samples[sample.SelectedIndex-1].id:null,flag=expressions==null,expression=face.SelectedIndex>0?expressions[face.SelectedIndex-1].id:null};
  },catalog=>{
   expressions=catalog;
   face.Items.AddRange(catalog.Select(item=>(object)item.label).ToArray());
  },onFrame:frame=>{
   var fit=frame.bodyFit;
   if(fit==null||fitCard.IsDisposed)return;
   fitMode.Text=fit.builtin?"内置角色校准":fit.original?"已还原 · 原始动作":fit.weight<=0?"自动 · 保持原姿态":"自动 · 已适配";
   measures.Text=String.Format("臂长 / 肩宽  {0:0.00}     ·     腿长占比  {1:0%}     ·     站姿外展  {2:0}°     ·     步幅  {3:0%}",
    fit.armRatio,fit.legRatio,fit.armDegrees,fit.stride);
   if(!savingFit&&!String.IsNullOrEmpty(frame.notice))fitNotice.Text=frame.notice;
  });
  AppearancePresets(read);
 }

 void AppearancePresets(Func<AvatarLook> read){
  var saved=(state.settings.looks??new List<AvatarLook>()).ToArray();
  var card=Card("收藏的外观",208);
  var choices=Choice(card,"已保存的方案",20,47,233,new[]{saved.Length==0?"暂无方案":"请选择外观"}.Concat(saved.Select(item=>item.name)),null);
  choices.SelectedIndex=Array.FindIndex(saved,item=>item.id==selectedLookId)+1;
  var load=At(card,"载入预览",265,66,()=>{
   var look=saved[choices.SelectedIndex-1];selectedAvatarId=look.avatarId;avatarDrafts[look.avatarId]=look;Render();
  },false,100);
  Button remove=null;
  var message=Description(card,"",174,24);
  remove=At(card,"移除方案",375,66,async ()=>{
   var item=saved[choices.SelectedIndex-1];
   if(await SaveFrom(remove,message,new ControlRequest{action="look_delete",id=item.id})&&!remove.IsDisposed){selectedLookId=null;Render();}
  },false,102);
  EventHandler select=(s,e)=>{load.Enabled=remove.Enabled=choices.SelectedIndex>0;
   selectedLookId=load.Enabled?saved[choices.SelectedIndex-1].id:null;};
  choices.SelectedIndexChanged+=select;select(null,EventArgs.Empty);
  var name=Input(card,"方案名称",lookNameDraft,20,112,233);
  name.MaxLength=26;name.TextChanged+=(s,e)=>lookNameDraft=name.Text;
  Button save=null;
  save=At(card,"收藏当前外观",265,132,async ()=>{
   var look=read();look.name=name.Text.Trim();
   if(look.name.Length==0){message.Text="请输入方案名称。";message.ForeColor=Alert;name.Focus();return;}
   var existing=saved.FirstOrDefault(item=>item.avatarId==look.avatarId&&string.Equals(item.name,look.name,StringComparison.CurrentCultureIgnoreCase));
   if(existing!=null&&MessageBox.Show(this,"将现在的外观保存到「"+existing.name+"」？",Text,MessageBoxButtons.OKCancel)!=DialogResult.OK)return;
   if(await SaveFrom(save,message,new ControlRequest{action="look_save",look=look})&&!save.IsDisposed){
    var item=state.settings.looks.FirstOrDefault(entry=>entry.avatarId==look.avatarId&&string.Equals(entry.name,look.name,StringComparison.CurrentCultureIgnoreCase));
    selectedLookId=item==null?null:item.id;lookNameDraft="";Render();
   }
  },true,142);
 }
}
