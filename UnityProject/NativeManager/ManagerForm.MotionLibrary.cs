using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Forms;
using Mori;

internal sealed partial class ManagerForm {
 readonly Dictionary<string,ControlRequest> actionDrafts=new Dictionary<string,ControlRequest>();
 int actionTab,actionFilter;
 string actionQuery="",lastSavedAction;
 Label motionLive;

 static bool IsImported(ActionProfile profile){Guid id;return Guid.TryParseExact(profile.id,"N",out id);}

 void ActionLibrary(){
  var card=Card("动作库",492);
  var import=At(card,"导入 VRMA",card.Width-148,11,()=>PickFile("VRM 动画 (*.vrma)|*.vrma","motion_import"),false,124);
  MarkGuide(import,"vrma");
  import.Anchor=AnchorStyles.Top|AnchorStyles.Right;
  var query=Input(card,"查找动作",actionQuery,20,51,197);
  query.AccessibleName="搜索动作";
  var filter=Choice(card,"分类",20,115,197,new[]{"全部","内置动作","导入动作","自主行为","对话自动筛选","按语境选择","扩展调用","随包 · 原创","随包 · CC0","随包 · 日常","随包 · 场景","移动步态"},null);
  filter.SelectedIndex=actionFilter;filter.AccessibleName="动作分类";
  var entries=LibraryList(card,"动作列表",20,181,197,257,33);
  var count=Place(card,TextLabel("",8.5f,false,Muted),21,449,196,20);
  var detail=Place(card,new Panel{BackColor=Paper},236,49,card.Width-259,427);
  detail.Anchor=AnchorStyles.Top|AnchorStyles.Left|AnchorStyles.Right;
  ActionProfile[] visible=new ActionProfile[0];
  bool reloading=false;
  Action show=()=>{
   if(reloading)return;
   while(detail.Controls.Count>0)detail.Controls[0].Dispose();
   motionLive=null;
   var index=entries.SelectedIndex;
   if(index<0){
    Strong(detail,"没有符合条件的动作",12);
    Description(detail,"可以清空搜索，或改选分类。",47);
    return;
   }
   var selected=visible[index];actionId=selected.id;
   ActionDetails(detail,selected);
  };
  Action reload=()=>{
   actionFilter=filter.SelectedIndex;actionQuery=query.Text;
   var term=actionQuery.Trim();
   visible=state.actions.Where(item=>(actionFilter==0||actionFilter==1&&(!IsImported(item)||!string.IsNullOrEmpty(item.packKey))||actionFilter==2&&IsImported(item)&&string.IsNullOrEmpty(item.packKey)||
    actionFilter==3&&item.localMotion||actionFilter==4&&item.chatMode==GestureChatMode.Auto||
    actionFilter==5&&item.chatMode==GestureChatMode.Context||actionFilter==6&&item.autonomous||
    actionFilter==7&&item.packKind=="original"||actionFilter==8&&item.packKind=="cc0"||
    actionFilter==9&&item.packSection=="daily"||actionFilter==10&&item.packSection=="scene"||actionFilter==11&&TravelStyles.Token(item)!=null)&&(Matches(item.label,term)||Matches(item.description,term))).ToArray();
   reloading=true;entries.BeginUpdate();
   entries.Items.Clear();entries.Items.AddRange(visible.Select(item=>(object)item.label).ToArray());
   var index=Array.FindIndex(visible,item=>item.id==actionId);
   entries.SelectedIndex=visible.Length==0?-1:Math.Max(0,index);
   entries.EndUpdate();reloading=false;
   count.Text="显示 "+visible.Length+" / "+state.actions.Count+" 个动作";
   show();
  };
  entries.SelectedIndexChanged+=(s,e)=>show();
  entries.DoubleClick+=(s,e)=>{if(entries.SelectedIndex>=0)Send("motion_play",id:visible[entries.SelectedIndex].id);};
  query.TextChanged+=(s,e)=>reload();filter.SelectedIndexChanged+=(s,e)=>reload();
  reload();
 }

 void ActionDetails(Panel panel,ActionProfile selected){
  var title=Place(panel,TextLabel(selected.label,15,true),3,2,panel.Width-3,35);
  title.Anchor=AnchorStyles.Top|AnchorStyles.Left|AnchorStyles.Right;
  Place(panel,TextLabel(selected.packKind=="original"?"随包 · 守一原创":selected.packKind=="cc0"?
   (selected.packSection=="scene"?"随包 · CC0 · 场景":"随包 · CC0 · 日常"):IsImported(selected)?"导入的 VRMA 动作":"内置动作",8.5f,false,Muted),3,38,225,20);
  At(panel,selected.restSequence?"播放一次":"循环试播",3,64,()=>Send("motion_play",id:selected.id),true,93);
  At(panel,"停止",105,64,()=>Send("stop_motion"),false,67);
  motionLive=Place(panel,TextLabel("",8.5f,false,Muted),3,101,panel.Width-3,22);
  motionLive.Anchor=AnchorStyles.Top|AnchorStyles.Left|AnchorStyles.Right;
  ControlRequest draft;
  if(!actionDrafts.TryGetValue(selected.id,out draft))draft=new ControlRequest{text=selected.label,value=selected.speed,second=selected.repetitions,
   skipTravel=selected.skipTravel,flag=selected.autonomous,localMotion=selected.localMotion,enabled=selected.danceTail,description=selected.description,chatMode=selected.chatMode,catalogIntent=selected.catalogIntent};
  var gait=TravelStyles.Token(selected)==null?null:Toggle(panel,"参与移动",!draft.skipTravel,185,66,134);
  var name=Input(panel,"显示名称",draft.text,3,131,145);
  name.AccessibleName="动作名称";name.MaxLength=16;
  var speed=Number(panel,"速度",(decimal)draft.value,.40m,2m,158,131,72,2);
  var loops=Number(panel,"自主循环次数",(decimal)draft.second,1,12,238,131,101);
  var local=Toggle(panel,"自主行为",draft.localMotion,3,193,109);
  var free=Toggle(panel,"扩展调用",draft.flag,118,193,109);
  var tail=IsImported(selected)?Toggle(panel,"舞步摆尾",draft.enabled,231,193,108):null;
  var description=SkillDescription(panel,draft.description,3,228,panel.Width-7);
  var chatUse=SkillChatChoice(panel,draft.chatMode,3,314,169);
  var motionIntent=Choice(panel,"动作意图",182,314,157,MotionIntents.Labels,null);
  motionIntent.SelectedIndex=Math.Max(0,Array.IndexOf(MotionIntents.Ids,draft.catalogIntent));
  var message=Place(panel,TextLabel(lastSavedAction==selected.id?"动作已保存。":actionDrafts.ContainsKey(selected.id)?"有未保存的修改":"",9,false,Muted),129,381,panel.Width-133,34);
  message.Anchor=AnchorStyles.Top|AnchorStyles.Left|AnchorStyles.Right;
  Func<ControlRequest> read=()=>new ControlRequest{action="motion_save",id=selected.id,text=name.Text,value=(float)speed.Value,
   second=(float)loops.Value,hasTravelStyle=gait!=null,skipTravel=gait!=null&&!gait.Checked,hasLocalMotion=true,localMotion=local.Checked,flag=free.Checked,enabled=tail!=null&&tail.Checked,description=description.Text,chatMode=SkillMode(chatUse),catalogIntent=MotionIntents.Ids[motionIntent.SelectedIndex]};
  EventHandler changed=(s,e)=>{
   actionDrafts[selected.id]=read();lastSavedAction=null;message.Text="有未保存的修改";message.ForeColor=LinkInk;
  };
  if(gait!=null)gait.CheckedChanged+=changed;
  name.TextChanged+=changed;speed.ValueChanged+=changed;loops.ValueChanged+=changed;free.CheckedChanged+=changed;local.CheckedChanged+=changed;
  description.TextChanged+=changed;chatUse.SelectedIndexChanged+=changed;motionIntent.SelectedIndexChanged+=changed;if(tail!=null)tail.CheckedChanged+=changed;
  Button save=null;
  save=At(panel,"保存动作",3,381,async ()=>{
   var edit=read();
   if(string.IsNullOrWhiteSpace(edit.text)||string.IsNullOrWhiteSpace(edit.description)){
    message.Text=string.IsNullOrWhiteSpace(edit.text)?"请填写动作名称。":"请填写技能描述。";message.ForeColor=Alert;
    (string.IsNullOrWhiteSpace(edit.text)?name:description).Focus();return;
   }
   ControlRequest submitted;actionDrafts.TryGetValue(selected.id,out submitted);
   if(await SaveFrom(save,message,edit)){
    if(ClearSubmittedDraft(actionDrafts,selected.id,submitted)){
     lastSavedAction=selected.id;if(!save.IsDisposed)Render();
    }else if(!save.IsDisposed)message.Text="新修改尚未保存。";
   }
  },true,114);
  UpdateMotionUI();
 }

 void UpdateMotionUI(){
  if(motionLive==null||motionLive.IsDisposed)return;
  var playing=state.actions.Find(item=>item.id==state.previewMotionId);
  motionLive.Text=playing==null&&state.actions.Any(a=>a.id==actionId&&TravelStyles.Token(a)!=null)?"参与移动只影响走跑姿势，不增加走动次数。":playing==null?"聊天看「对话用法」，自主行为与扩展分别授权。":(playing.restSequence?"桌面正在播放 · ":"桌面正在循环 · ")+playing.label;
  motionLive.ForeColor=playing==null?Muted:LinkInk;
 }
}
