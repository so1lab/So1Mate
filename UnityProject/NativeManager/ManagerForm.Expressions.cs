using System;
using System.Collections.Generic;
using System.Linq;
using System.Drawing;
using System.Windows.Forms;
using Mori;

internal sealed partial class ManagerForm {
 Label expressionLive;
 string expressionPreviewAvatarId;
 sealed class ExpressionSelection {
  public string id,group="全部",query="";
 }
 readonly Dictionary<string,ExpressionSelection> expressionSelections=new Dictionary<string,ExpressionSelection>();
 readonly Dictionary<string,ControlRequest> expressionDrafts=new Dictionary<string,ControlRequest>();
 IEnumerable<ExpressionProfile> CurrentExpressions {
  get { return state.expressions??(IEnumerable<ExpressionProfile>)new ExpressionProfile[0]; }
 }

 void Expressions(AvatarProfile avatar,bool active) {
  string avatarId=avatar.id;
  expressionPreviewAvatarId=avatarId;
  ExpressionSelection view;
  if(!expressionSelections.TryGetValue(avatarId,out view)){
   view=new ExpressionSelection();
   expressionSelections.Add(avatarId,view);
  }
  ExpressionProfile[] faces=active?SortExpressions(CurrentExpressions):null;
  var card=Card("表情库",384);
  card.Controls[0].Width=82;
  var status=Place(card,TextLabel("正在读取表情…",9,false,Muted),103,14,card.Width-265,27);
  status.AccessibleName="表情分析状态";
  status.Anchor=AnchorStyles.Top|AnchorStyles.Left|AnchorStyles.Right;
  int revision=-1;
  bool starting=false;
  Button analyze=null;
  analyze=At(card,"重新分析表情",card.Width-150,10,async ()=>{
   if(starting||!analyze.Enabled)return;
   starting=true;analyze.Enabled=false;
   status.Text="正在提交分析…";status.ForeColor=Muted;
   var response=await Exchange(new ControlRequest{action="expression_reanalyze",id=avatarId},false);
   starting=false;
   if(card.IsDisposed)return;
   if(response==null||!response.ok){
    status.Text=response==null?"连接中断，请重试":response.notice;status.ForeColor=Alert;
    analyze.Enabled=true;return;
   }
   status.Text="正在准备本地分析…";
  },true,128);
  analyze.Anchor=AnchorStyles.Top|AnchorStyles.Right;analyze.Enabled=false;
  analyze.AccessibleName="重新分析表情";MarkGuide(analyze,"analyze");
  var meter=Place(card,new Panel{BackColor=Tint,AccessibleName="表情分析进度"},20,48,card.Width-42,4);
  meter.Anchor=AnchorStyles.Top|AnchorStyles.Left|AnchorStyles.Right;
  var fill=Place(meter,new Panel{BackColor=Coral},0,0,0,4);
  double progress=0;
  meter.Resize+=(_,__)=>fill.Width=(int)Math.Round(progress*meter.Width);
  var band=Place(card,new Panel{BackColor=MintPaper},20,59,card.Width-42,32);
  band.Anchor=AnchorStyles.Top|AnchorStyles.Left|AnchorStyles.Right;
  var credibility=Place(band,TextLabel("",9,true,Ink),9,3,98,26);
  credibility.AccessibleName="表情可信度";
  var evidence=Place(band,TextLabel("",9,false,Ink),107,3,band.Width-117,26);
  evidence.Anchor=AnchorStyles.Top|AnchorStyles.Left|AnchorStyles.Right;
  evidence.AccessibleName="表情分析依据";
  var heading=Place(card,TextLabel("",9,false,Muted),20,96,267,19);
  Action<FaceAnalysisView> summary=report=>{
   if(report==null||starting)return;
   bool busy=report.busy;
   analyze.Enabled=!busy&&report.total>0&&report.phase!="unsupported";
   analyze.Text=busy?"分析中…":"重新分析表情";
   status.ForeColor=report.phase=="failed"?Alert:Muted;
   progress=report.phase=="ready"?1:busy&&report.total>0?.9*report.done/report.total:0;
   switch(report.phase){
    case "queued": status.Text="等待上一位角色分析完成";break;
    case "loading": status.Text="正在加载模型…";break;
    case "sampling": status.Text="正在渲染表情  "+report.done+" / "+report.total+(report.revision>0?"  ·  下方为上次结果":"");break;
    case "matching": status.Text="正在比对表情…";progress=.94;break;
    case "saving": status.Text="正在保存分析结果…";progress=.98;break;
    case "ready": status.Text="分析完成  ·  已识别 "+report.recognized+"  ·  基础 "+report.basic+"  ·  待确认 "+report.review;break;
    default: status.Text=String.IsNullOrEmpty(report.notice)?"使用原有标签，可在本机分析":report.notice;break;
   }
   fill.BackColor=busy?Coral:Mint;
   fill.Width=(int)Math.Round(progress*meter.Width);
  };
  var groups=new[]{"全部","组合","自定义","情绪","基础","眨眼","视线","口型"};
  var query=Input(card,"查找表情",view.query,20,116,145);query.AccessibleName="搜索表情";
  var filters=Choice(card,"分类",176,116,112,groups,view.group);
  filters.AccessibleName="表情分类";
  var entries=Place(card,new ListBox{Font=Face(10),IntegralHeight=false,BorderStyle=BorderStyle.FixedSingle,BackColor=Paper,ForeColor=Ink},20,180,268,126);
  AddThemeList(entries,Math.Max(25,entries.Font.Height+7));
  entries.AccessibleName="模型表情";
  var weight=Number(card,"预览强度 (%)",100,1,100,20,318,97);
  var keep=Toggle(card,"持续试播",false,122,338,97);
  expressionLive=Place(card,TextLabel("",9,false,Muted),card.Width-215,334,195,36);
  expressionLive.Anchor=AnchorStyles.Top|AnchorStyles.Right;

  var editor=Card("描述与对话用法",216);
  var selectedName=Strong(editor,"",43);
  var description=SkillDescription(editor,null,20,78,editor.Width-259);
  var chatUse=SkillChatChoice(editor,null,editor.Width-210,78,189,true);
  var message=Place(editor,TextLabel("",9,false,Muted),159,161,editor.Width-180,30);
  message.Anchor=AnchorStyles.Top|AnchorStyles.Left|AnchorStyles.Right;
  ExpressionProfile selected=null;
  bool updating=false,reloading=false;
  Func<string> draftKey=()=>avatarId+"/"+selected.id;
  Func<ControlRequest> edit=()=>new ControlRequest{action="expression_save",id=selected.id,extra=avatarId,
   description=description.Text,chatMode=SkillMode(chatUse)};
  Action preview=()=>{
   if(active&&selected!=null)Send(new ControlRequest{action="expression",id=selected.id,extra=avatarId,value=(float)weight.Value/100,flag=keep.Checked});
  };
  Button save=null;
  save=At(editor,"保存技能记忆",20,159,async ()=>{
   if(selected==null)return;
   if(string.IsNullOrWhiteSpace(description.Text)){message.Text="请填写技能描述。";message.ForeColor=Alert;description.Focus();return;}
   var face=selected;
   var key=draftKey();
   ControlRequest submitted;expressionDrafts.TryGetValue(key,out submitted);
   var request=edit();
   if(!await SaveFrom(save,message,request))return;
   face.description=request.description.Trim();face.chatMode=request.chatMode;face.faceEdited=true;
   if(!save.IsDisposed)revision=-1;
   if(!ClearSubmittedDraft(expressionDrafts,key,submitted)&&!save.IsDisposed)message.Text="新修改尚未保存。";
  },true,125);
  var start=At(card,"桌面试播",223,337,preview,false,83);
  At(card,"停止试播",310,337,()=>Send(new ControlRequest{action="expression_reset",extra=avatarId}),false,83).Enabled=active;
  At(card,"编辑说明",300,276,()=>stack.ScrollControlIntoView(editor),false,88);
  AvatarLook appearance;
  avatarDrafts.TryGetValue(avatarId,out appearance);
  ExpressionProfile[] visible=new ExpressionProfile[0];

  Action selection=()=>{
   if(reloading)return;
   updating=true;
   selected=entries.SelectedIndex<0?null:visible[entries.SelectedIndex];
   if(selected!=null)view.id=selected.id;
   selectedName.Text=selected==null?"选择一项表情":selected.label+"  ·  "+selected.category+(String.IsNullOrEmpty(selected.faceNote)?"":"  ·  "+selected.faceNote);
   string level=selected==null?null:selected.faceConfidence;
   band.BackColor=level=="高"?MintPaper:level=="低"?Color.FromArgb(255,229,213):Tint;
   credibility.BackColor=evidence.BackColor=band.BackColor;
   credibility.Text=String.IsNullOrEmpty(level)?"暂无评分":level=="不评分"?"基础通道":"可信度  ·  "+level;
   evidence.Text=selected==null?"请选择表情":String.IsNullOrEmpty(level)?"分析后显示使用场景与判断依据":
    level=="不评分"?selected.faceScene+"  ·  不参与情绪评分":
    selected.faceScene+"  ·  "+selected.faceEvidence+(selected.faceEdited?"  ·  保留手动设置":"");
   ControlRequest draft=null;
   if(selected!=null)expressionDrafts.TryGetValue(draftKey(),out draft);
   description.Text=selected==null?"":draft==null?selected.description:draft.description;
   chatUse.SelectedIndex=SkillModeIndex(selected==null?null:draft==null?selected.chatMode:draft.chatMode);
   weight.Enabled=selected!=null&&!selected.binary;
   keep.Enabled=start.Enabled=active&&selected!=null;
   save.Enabled=description.Enabled=chatUse.Enabled=selected!=null;
   message.Text=draft==null?"":"有未保存的修改";message.ForeColor=Muted;updating=false;
  };
  Action reload=()=>{
   view.group=filters.Text;
   view.query=query.Text;var term=view.query.Trim();
   visible=(faces??new ExpressionProfile[0]).Where(e=>(view.group=="全部"||e.category==view.group)&&
    (Matches(e.label,term)||Matches(e.name,term)||Matches(e.description,term))).ToArray();
   heading.Text=faces==null?"正在读取这个模型的表情…":faces.Length==0?"这个模型没有 VRM 表情定义。":"已加载 "+faces.Length+" 项 · 当前显示 "+visible.Length+" 项";
   reloading=true;
   entries.BeginUpdate();entries.Items.Clear();
   foreach(var item in visible)entries.Items.Add(item.label+"  ·  "+item.category);
   int index=Array.FindIndex(visible,e=>e.id==view.id);
   entries.SelectedIndex=visible.Length==0?-1:Math.Max(0,index);
   entries.EndUpdate();reloading=false;selection();
  };
  entries.SelectedIndexChanged+=(s,e)=>selection();
  entries.DoubleClick+=(s,e)=>preview();
  filters.SelectedIndexChanged+=(s,e)=>reload();
  query.TextChanged+=(s,e)=>reload();
  EventHandler changed=(s,e)=>{
   if(updating||selected==null)return;
   expressionDrafts[draftKey()]=edit();message.Text="有未保存的修改";message.ForeColor=LinkInk;
  };
  description.TextChanged+=changed;chatUse.SelectedIndexChanged+=changed;
  AddAvatarPreview(card,()=>new ControlRequest{
   action="avatar_preview",id=avatarId,value=appearance==null?avatar.size:appearance.size,
   second=appearance==null?avatar.light:appearance.light,third=appearance==null?avatar.facing:appearance.facing,
   expression=selected==null?null:selected.id,expressionWeight=selected!=null&&selected.binary?1:(float)weight.Value/100,
   flag=faces==null,faceRevision=revision,faceAnalysis=true,closeUp=true
  },null,99,frame=>{
   summary(frame.analysis);
   if(frame.expressions==null||frame.analysis==null||revision==frame.analysis.revision&&faces!=null)return;
   revision=frame.analysis.revision;
   faces=SortExpressions(frame.expressions);
   reload();
  });
  reload();
 }

 static ExpressionProfile[] SortExpressions(IEnumerable<ExpressionProfile> faces){return faces.OrderBy(e=>e.category!="自定义").ToArray();}

 void UpdateExpressionUI() {
  if(expressionLive==null)return;
  if(expressionPreviewAvatarId!=state.settings.avatarId){expressionLive.Text="面部预览";return;}
  var item=CurrentExpressions.FirstOrDefault(p=>p.id==state.previewExpression);
  expressionLive.Text=item==null?"面部预览":"桌面试播 · "+item.label;
 }

 static readonly string[] SkillModes={GestureChatMode.Auto,GestureChatMode.Context,GestureChatMode.Request,GestureChatMode.Off};
 static readonly string[] SkillModeLabels={"自动筛选","按语境选择","点名时可用","对话中停用"};
 static int SkillModeIndex(string mode){return Math.Max(0,Array.IndexOf(SkillModes,mode??GestureChatMode.Request));}
 static string SkillMode(ComboBox control){return SkillModes[Math.Max(0,control.SelectedIndex)];}
 ComboBox SkillChatChoice(Panel card,string mode,int x,int y,int width,bool rightAligned=false) {
  var control=Choice(card,"对话用法",x,y,width,SkillModeLabels,SkillModeLabels[SkillModeIndex(mode)],rightAligned);
  control.AccessibleName="对话用法";return control;
 }
 TextBox SkillDescription(Panel card,string value,int x,int y,int width) {
  FieldLabel(card,"告诉大肥鱼这是什么、何时用",x,y,width);
  var text=Place(card,new TextBox{Text=value??"",Multiline=true,MaxLength=220,Font=Face(10),
   ScrollBars=ScrollBars.Vertical,BackColor=Paper,ForeColor=Ink,BorderStyle=BorderStyle.FixedSingle,AccessibleName="技能描述"},x,y+22,width,53);
  text.Anchor=AnchorStyles.Top|AnchorStyles.Left|AnchorStyles.Right;
  return text;
 }
}
