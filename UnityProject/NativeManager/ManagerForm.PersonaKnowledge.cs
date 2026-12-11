using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;
using Mori;

internal sealed partial class ManagerForm {
 bool showPersonaTuning;
 int knowledgeFilter;
 string knowledgeSearch="";
 Label personaTrialLabel;
 Button personaTrialButton;

 void SelfDescriptionPage(){
  var persona=state.persona;
  var card=Card("她的自述",333,true);
  var name=Input(card,"角色名字",persona.name,20,44,236);
  name.MaxLength=24;
  var intro=Strong(card,"我叫"+persona.name+"。",106);
  name.TextChanged+=(_,__)=>intro.Text=string.IsNullOrWhiteSpace(name.Text)?"给她取个名字。":"我叫"+name.Text.Trim()+"。";
  var self=Place(card,new TextBox{Multiline=true,ScrollBars=ScrollBars.Vertical,WordWrap=true,Font=Face(10),
   AccessibleName="角色自述",Text=persona.SelfDescription(),MaxLength=PersonaProfile.SelfDescriptionLimit},20,144,card.Width-40,104);
  self.Anchor=AnchorStyles.Top|AnchorStyles.Left|AnchorStyles.Right;
  var status=Description(card,"保存后，名字和自述从下一轮对话生效。",263);
  Button save=null;
  save=At(card,"保存性格",20,288,async ()=>{
   await SaveFrom(save,status,new ControlRequest{action="persona_profile",id=persona.id,text=name.Text,description=self.Text});
  },true,107);
  At(card,"恢复默认自述",140,288,()=>self.Text=PersonaProfile.DefaultSelfDescription,false,128);
  At(card,showPersonaTuning?"收起细调":"细调",280,288,async ()=>{
   bool changed=name.Text.Trim()!=state.persona.name||self.Text.Trim()!=state.persona.SelfDescription();
   if(changed&&!await SaveFrom(save,status,new ControlRequest{action="persona_profile",id=persona.id,text=name.Text,description=self.Text}))return;
   showPersonaTuning=!showPersonaTuning;Render();
  },false,87);

  var trial=Card("试一句",218);
  var line=Input(trial,"想对她说什么","再跳第三遍",20,43,trial.Width-175);
  line.AccessibleName="试镜台词";line.MaxLength=280;
  line.Anchor=AnchorStyles.Top|AnchorStyles.Left|AnchorStyles.Right;
  personaTrialButton=At(trial,"试一句",trial.Width-128,64,async ()=>{
   var result=await Exchange(new ControlRequest{action="persona_trial",id=persona.id,text=name.Text,description=self.Text,extra=line.Text},false);
   if(result!=null&&!result.ok&&!trial.IsDisposed)personaTrialLabel.Text=result.notice;
  },true,108);
  personaTrialButton.Anchor=AnchorStyles.Top|AnchorStyles.Right;
  personaTrialLabel=Description(trial,"看看她会怎么回，以及适合的表情和动作。",105,96);
  if(showPersonaTuning)PersonalityEditor();
 }

 void UpdatePersonaTrial(){
  if(personaTrialLabel==null)return;
  var trial=state.personaTrial;
  if(trial==null||trial.personaId!=state.persona.id){personaTrialButton.Enabled=true;return;}
  personaTrialButton.Enabled=!trial.pending;
  personaTrialLabel.Text=trial.pending?"她正在想……":string.IsNullOrEmpty(trial.text)?trial.detail:
   trial.text+Environment.NewLine+"表情 · "+trial.expression+"    动作 · "+trial.action+Environment.NewLine+trial.detail;
 }

 void KnowledgeMemoryPage(){
  var intro=Card("查找记忆和资料",164,true);
  var search=Input(intro,"搜索",knowledgeSearch,20,43,285);
  At(intro,"查找",320,65,()=>{knowledgeSearch=search.Text.Trim();memoryId=null;Render();},false,85);
  At(intro,"添加记忆",420,65,()=>{knowledgeSearch="";knowledgeFilter=0;memoryId=null;Render();},false,102);
  At(intro,"导入资料",20,108,ImportKnowledgeFile,true,107);
  var filter=Choice(intro,"显示",148,95,179,new[]{"关于我","相处约定","知识库"},null);
  filter.SelectedIndex=knowledgeFilter;
  filter.SelectionChangeCommitted+=(_,__)=>{knowledgeFilter=filter.SelectedIndex;knowledgeSearch=search.Text.Trim();memoryId=null;Render();};

  if(knowledgeFilter==0)PreferenceEditor();
  else if(knowledgeFilter==1)AgreementMemory();
  else KnowledgeLibrary();
  MemoryTransferCard();
 }

 bool MemoryMatches(string value){
  return string.IsNullOrWhiteSpace(knowledgeSearch)||(value??"").IndexOf(knowledgeSearch,StringComparison.OrdinalIgnoreCase)>=0;
 }

 void AgreementMemory(){
  var r=state.relationship??new RelationshipView();
  var card=Card("相处约定",170);
  bool exists=!string.IsNullOrEmpty(r.mode)||!string.IsNullOrEmpty(r.quietDay);
  var text=exists?(r.source??"今天暂停主动欢迎。"):"还没有欢迎约定。";
  Description(card,MemoryMatches(text)?text:"没有符合搜索的约定。",48,34);
  At(card,"说一句新约定",20,98,()=>OpenChatBesidePet("以后我回来时，"),true,128);
  if(exists&&MemoryMatches(text)){
   At(card,"忘掉约定",160,98,()=>Send(new ControlRequest{action="relation_forget",id=r.personaId,value=r.revision}),false,108);
   if(!string.IsNullOrEmpty(r.quietDay))
    At(card,"恢复欢迎",280,98,()=>Send(new ControlRequest{action="relation_resume",id=r.personaId,value=r.revision}),false,108);
  }
 }

 void KnowledgeLibrary(){
  var card=Card("知识库",251);
  Description(card,"仅供当前角色在本机查阅。可以问「查资料：怎么恢复窗沿停靠？」",43,30);
  var list=LibraryList(card,"已导入资料",20,83,card.Width-42,100,26);
  list.Anchor=AnchorStyles.Top|AnchorStyles.Left|AnchorStyles.Right;
  var documents=(state.knowledge??new KnowledgeEntry[0]).Where(item=>MemoryMatches(item.name)).ToArray();
  list.Items.AddRange(documents.Select(item=>(object)(item.name+"   ·   已可查阅   ·   "+LocalTime(item.updated))).ToArray());
  var remove=At(card,"移除资料",145,205,()=>{
   int selected=list.SelectedIndex;
   if(selected>=0&&MessageBox.Show(this,"移除「"+documents[selected].name+"」？","移除知识库资料",MessageBoxButtons.OKCancel)==DialogResult.OK)
    Send("knowledge_remove",documents[selected].id);
  },false,105);
  remove.Enabled=false;list.SelectedIndexChanged+=(_,__)=>remove.Enabled=list.SelectedIndex>=0;
  At(card,"去聊天查资料",20,205,()=>OpenChatBesidePet("查资料："),false,114);
  if(documents.Length==0)list.Items.Add("暂无符合条件的资料");
  if(documents.Length==0)list.Enabled=false;
 }

 async void ImportKnowledgeFile(){
  using(var picker=new OpenFileDialog{Title="导入大肥鱼的学习资料",Filter="学习资料 (*.txt;*.md;*.docx)|*.txt;*.md;*.docx",Multiselect=false}){
   if(picker.ShowDialog(this)==DialogResult.OK)await ImportKnowledgePath(picker.FileName);
  }
 }
 async Task ImportKnowledgePath(string path){
   try{
    var file=await Task.Run(()=>{
     if(Path.GetExtension(path).Equals(".docx",StringComparison.OrdinalIgnoreCase))return ReadAttachment(path);
     var info=new FileInfo(path);
     using(var stream=info.OpenRead())
     using(var reader=new StreamReader(stream,new UTF8Encoding(false,true),true)){
      var buffer=new char[32001];int length=reader.ReadBlock(buffer,0,buffer.Length);
      if(Array.IndexOf(buffer,'\0',0,length)>=0)throw new IOException("请选择文本资料。");
      return new ChatAttachment{name=info.Name,size=info.Length,excerpt=new string(buffer,0,length),truncated=length>32000};
     }
    });
    if(IsDisposed)return;
    if(file.truncated){SetFeedback("文件超过当前导入上限，请拆成几份再导入。",true);return;}
    if(string.IsNullOrWhiteSpace(file.excerpt)){SetFeedback("没有从这份文件提取到正文。",true);return;}
    var reply=await Exchange(new ControlRequest{action="knowledge_import",attachments=new[]{file}},false);
    if(reply!=null&&reply.ok&&!IsDisposed){knowledgeFilter=2;knowledgeSearch="";Render();}
   }catch(Exception error){
    if(!(error is IOException||error is UnauthorizedAccessException||error is ArgumentException||error is System.Xml.XmlException||error is System.IO.InvalidDataException))throw;
    if(!IsDisposed)SetFeedback("无法读取这份资料，请检查文件格式与编码。",true);
   }
 }
}
