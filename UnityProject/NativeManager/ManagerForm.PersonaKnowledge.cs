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
 bool personaDraftFits;

 // Keep a pasted draft intact, including its ending. Native MaxLength otherwise drops
 // excess text before the editor can tell the user how much needs shortening.
 static string EditProfileText(string value){return ProfileText.Normalize(value).Replace("\n",Environment.NewLine);}
 static Label ProfileCounter(Panel card,TextBox editor,int limit){
  var counter=Place(card,TextLabel("",9,false,Muted),20,20,132,22);
  counter.AccessibleName=editor.AccessibleName+"字数";
  counter.TextAlign=System.Drawing.ContentAlignment.MiddleRight;
  Action refresh=()=>{
   int count=ProfileText.Normalize(editor.Text).Length;
   counter.Text=count+" / "+limit+" 字";
   counter.ForeColor=count>limit?Alert:count==limit?LinkInk:Muted;
  };
  editor.TextChanged+=(_,__)=>refresh();
  refresh();
  return counter;
 }

 void SelfDescriptionPage(){
  var persona=state.persona;
  var card=Card("她的自述",378,true);
  var name=Input(card,"角色名字",persona.name,20,44,236);
  name.MaxLength=24;
  var intro=Strong(card,"我叫"+persona.name+"。",106);
  intro.Width-=144;
  name.TextChanged+=(_,__)=>intro.Text=string.IsNullOrWhiteSpace(name.Text)?"给她取个名字。":"我叫"+name.Text.Trim()+"。";
  var self=Place(card,new TextBox{Multiline=true,AcceptsReturn=true,ScrollBars=ScrollBars.Vertical,WordWrap=true,Font=Face(10),
   AccessibleName="角色自述",Text=EditProfileText(persona.SelfDescription()),MaxLength=int.MaxValue},20,144,card.Width-40,141);
  self.Anchor=AnchorStyles.Top|AnchorStyles.Left|AnchorStyles.Right;
  var count=ProfileCounter(card,self,PersonaProfile.SelfDescriptionLimit);
  count.Location=new System.Drawing.Point(card.Width-20-count.Width,108);
  count.Anchor=AnchorStyles.Top|AnchorStyles.Right;
  const string hint="保存后，名字和自述从下一轮对话生效。";
  var status=Description(card,hint,299,21);
  Button save=null,tuning=null;
  bool saving=false;
  Action refresh=()=>{
   int excess=ProfileText.Normalize(self.Text).Length-PersonaProfile.SelfDescriptionLimit;
   personaDraftFits=excess<=0;
   save.Enabled=tuning.Enabled=!saving&&personaDraftFits;
   status.Text=excess>0?"已超出 "+excess+" 字，缩短后即可保存和试聊。":hint;
   status.ForeColor=excess>0?Alert:Muted;
   UpdatePersonaTrial();
  };
  Func<Task<bool>> submit=async ()=>{
   if(saving||!personaDraftFits)return false;
   var draft=new ControlRequest{action="persona_profile",id=persona.id,text=name.Text,description=self.Text};
   saving=true;tuning.Enabled=false;
   bool saved;
   try{saved=await SaveFrom(save,status,draft);}
   finally{saving=false;}
   if(card.IsDisposed)return false;
   tuning.Enabled=personaDraftFits;
   if(self.Text!=draft.description||name.Text!=draft.text){refresh();return false;}
   return saved;
  };
  save=At(card,"保存性格",20,330,async ()=>await submit(),true,107);
  At(card,"恢复默认自述",140,330,()=>self.Text=PersonaProfile.DefaultSelfDescription,false,128);
  tuning=At(card,showPersonaTuning?"收起细调":"细调",280,330,async ()=>{
   bool changed=name.Text.Trim()!=state.persona.name||ProfileText.Normalize(self.Text).Trim()!=ProfileText.Normalize(state.persona.SelfDescription());
   if(changed&&!await submit())return;
   showPersonaTuning=!showPersonaTuning;Render();
  },false,87);
  self.TextChanged+=(_,__)=>refresh();
  name.TextChanged+=(_,__)=>refresh();

  var trial=Card("试一句",218);
  var line=Input(trial,"想对她说什么","再跳第三遍",20,43,trial.Width-175);
  line.AccessibleName="试镜台词";line.MaxLength=280;
  line.Anchor=AnchorStyles.Top|AnchorStyles.Left|AnchorStyles.Right;
  personaTrialButton=AtRight(trial,"试一句",128,64,async ()=>{
   var result=await Exchange(new ControlRequest{action="persona_trial",id=persona.id,text=name.Text,description=self.Text,extra=line.Text},false);
   if(result!=null&&!result.ok&&!trial.IsDisposed)personaTrialLabel.Text=result.notice;
  },true,108);
  personaTrialButton.Anchor=AnchorStyles.Top|AnchorStyles.Right;
  personaTrialLabel=Description(trial,"看看她会怎么回，以及适合的表情和动作。",105,96);
  refresh();
  if(showPersonaTuning)PersonalityEditor();
 }

 void UpdatePersonaTrial(){
  if(personaTrialLabel==null)return;
  var trial=state.personaTrial;
  if(trial==null||trial.personaId!=state.persona.id){personaTrialButton.Enabled=personaDraftFits;return;}
  personaTrialButton.Enabled=personaDraftFits&&!trial.pending;
  personaTrialLabel.Text=trial.pending?"她正在想……":string.IsNullOrEmpty(trial.text)?trial.detail:
   trial.text+Environment.NewLine+"表情 · "+trial.expression+"    动作 · "+trial.action+Environment.NewLine+trial.detail;
 }

 void KnowledgeMemoryPage(){
  var intro=Card("查找记忆和资料",179,true);
  var search=Input(intro,"搜索",knowledgeSearch,20,43,285);
  At(intro,"查找",320,65,()=>{knowledgeSearch=search.Text.Trim();memoryId=null;diaryPage=0;Render();},false,85);
  At(intro,"添加记忆",420,65,()=>{knowledgeSearch="";knowledgeFilter=0;memoryId=null;Render();},false,102);
  At(intro,"导入资料",20,130,ImportKnowledgeFile,true,107);
  At(intro,"记忆迁徙",348,130,ShowMigration,false,126);
  var filter=Choice(intro,"显示",148,109,179,new[]{"关于我","相处约定","知识库"},null);
  filter.SelectedIndex=knowledgeFilter;
  filter.SelectionChangeCommitted+=(_,__)=>{knowledgeFilter=filter.SelectedIndex;knowledgeSearch=search.Text.Trim();memoryId=null;diaryPage=0;Render();};

  if(knowledgeFilter==0)PreferenceEditor();
  else if(knowledgeFilter==1)AgreementMemory();

  else KnowledgeLibrary();
  MemoryTransferCard();
 }

 int diaryPage,diaryFilter;
 string diaryOwner,diarySearch="",diaryFocus;
 string[] diaryEvidence;
 static string DiaryKind(string category){
  switch(category){
   case "activity":return "自主活动";
   case "idea":return "小计划";
   case "dialogue":return "心情";
   case "interest":return "聊天话题";
   case "handling":return "提起与放下";
   case "peer":return "同伴";
   default:return "相处反馈";
  }
 }
 void DiaryPage(){
  var book=state.diary;
  if(book==null||book.status!="ok"||book.persona!=state.persona.id){
   Description(Card("成长与手记",100),book!=null&&book.status=="storage_error"?"本机手记暂时无法读写。":"正在读取，或当前核心未提供生活手记。",46);return;
  }
  var owner=book.persona;
  if(diaryOwner!=owner){diaryOwner=owner;diaryPage=diaryFilter=0;diarySearch="";diaryEvidence=null;}
  var all=book.entries??new DiaryEntry[0];
  var traits=book.traits??new DiaryTrait[0];
  var hints=book.insights??new DiaryInsight[0];
  Action<string,bool,string> edit=(mode,flag,id)=>Send(new ControlRequest{action="diary",id=owner,extra=mode,flag=flag,text=id});
  Action<string,string[]> inspect=(title,ids)=>{diaryFocus=title;diaryEvidence=ids;diaryPage=0;stack.AutoScrollPosition=System.Drawing.Point.Empty;Render();};
  Action<string> retire=topic=>{
   if(MessageBox.Show(this,"保留已有手记，撤回这项成长与反思，仅从新经历重新学习。原有自述和你明确设定的偏好不变。","重新认识这件事",MessageBoxButtons.OKCancel,MessageBoxIcon.Question)==DialogResult.OK)
    edit("dismiss",false,topic);
  };
  if(diaryEvidence==null){
   var summary=Card(state.persona.name+" 的生活手记",145,true);
   var allow=Toggle(summary,"记录和使用经历",!state.settings.disableDiary,20,45,158);
   var cloud=Toggle(summary,"允许模型回忆和反思",!state.settings.disableDiaryAI,194,45,193);
   cloud.Enabled=allow.Checked;
   allow.CheckedChanged+=(_,__)=>edit("enabled",allow.Checked,null);
   cloud.CheckedChanged+=(_,__)=>edit("cloud",cloud.Checked,null);
   Description(summary,"本机保存 "+all.Length+" / 160 条    ·    珍藏 "+all.Count(x=>x.pinned)+" / 12 条    ·    "+(allow.Checked?"正在记录":"已暂停，旧手记保留")+
    "\n开启「使用相关记忆」并允许模型回忆后，模型可收到候选摘要。",86,49);
   AtRight(summary,"清空手记",126,14,()=>{
    if(MessageBox.Show(this,"永久清空当前角色的手记、珍藏及成长依据？聊天记录与任务不受影响。","清空手记",MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)==DialogResult.Yes)edit("reset",false,null);
   },false,103);
   var topics=book.conversationTopics??new DiaryTrait[0];
   foreach(var t in topics.Take(5)){
    var card=Card("最近好奇    ·    "+t.title,139);
    Description(card,t.description,45,40);
    Description(card,"来自 "+t.days+" 天的经历",92,28).Width=card.Width-276;
    AtRight(card,"看依据",240,86,()=>inspect(t.title,t.evidence),true,94);
    AtRight(card,"重新学习",136,86,()=>retire(t.topic),false,112);
   }
   if(traits.Length==0&&hints.Length==0&&topics.Length==0)
    Description(Card("正在慢慢了解自己",103),"不同日子里反复让她感到满足的活动，会在这里留下变化。你写的性格设定始终保留。",46,49);
   foreach(var t in traits){
    var card=Card("慢慢养成    ·    "+t.title,146);
    Strong(card,t.description,48);
    Description(card,"有收获的日子   "+t.days+" / "+t.observed+" 天",98,30).Width=card.Width-276;
    AtRight(card,"看依据",240,91,()=>inspect(t.title,t.evidence),true,94);
    AtRight(card,"重新学习",136,91,()=>retire(t.topic),false,112);
   }
   foreach(var h in hints.Where(x=>!traits.Any(t=>t.topic==x.topic))){
    var card=Card(h.judgment=="support"?"最近的反思":h.judgment=="hold"?"暂时搁置":"最近的观察",128);
    Description(card,h.description,44,33);
    Description(card,h.evidence.Length+" 次独立经历",85).Width=card.Width-276;
    AtRight(card,"看依据",240,78,()=>inspect("反思",h.evidence),false,94);
    AtRight(card,"重新学习",136,78,()=>retire(h.topic),false,112);
   }
   var tools=Card("经历时间线",118);
   var search=Input(tools,"日期、名字或内容",diarySearch,20,44,232);
   var filter=Choice(tools,"分类",268,44,142,new[]{"全部","珍藏","自主活动","提起与放下","心情与同伴","相处反馈"},null);
   filter.SelectedIndex=diaryFilter;
   Action apply=()=>{diaryFilter=filter.SelectedIndex;diarySearch=search.Text.Trim();diaryPage=0;Render();};
   filter.SelectionChangeCommitted+=(_,__)=>apply();
   search.KeyDown+=(_,e)=>{if(e.KeyCode==Keys.Enter){e.SuppressKeyPress=true;apply();}};
   At(tools,"查找",428,65,apply,true,80);
   At(tools,"重置",520,65,()=>{diarySearch="";diaryFilter=diaryPage=0;Render();},false,80);
  }else{
   var back=Card("查看依据    ·    "+diaryFocus,94,true);
   Description(back,"这些经历曾参与判断。删除依据后会重新计算。",47,33).Width=back.Width-170;
   AtRight(back,"返回手记",128,26,()=>inspect(null,null),true,104);
  }
  var rows=all.Where(x=>diaryEvidence!=null?diaryEvidence.Contains(x.id):
    (x.date+x.actor+x.fact+x.emotion+x.appearance).IndexOf(diarySearch,StringComparison.OrdinalIgnoreCase)>=0&&
    (diaryFilter==0||diaryFilter==1&&x.pinned||diaryFilter==2&&(x.category=="activity"||x.category=="idea")||
     diaryFilter==3&&x.category=="handling"||diaryFilter==4&&(x.category=="peer"||x.category=="dialogue"||x.category=="interest")||
     diaryFilter==5&&x.category=="feedback")).ToArray();
  int last=Math.Max(0,(rows.Length-1)/8);
  diaryPage=Math.Min(diaryPage,last);
  if(rows.Length==0)Description(Card("暂无经历",88),"没有符合条件的手记。",43);
  if(last>0){
   var pages=Card("第 "+(diaryPage+1)+" / "+(last+1)+" 页   ·   "+rows.Length+" 条",60);
   if(diaryPage>0)AtRight(pages,"上一页",217,12,()=>{diaryPage--;Render();},false,91);
   if(diaryPage<last)AtRight(pages,"下一页",116,12,()=>{diaryPage++;Render();},false,91);
  }
  foreach(var group in rows.Skip(diaryPage*8).Take(8).GroupBy(x=>x.date.Substring(0,10))){
   string day=group.Key==DateTime.Today.ToString("yyyy-MM-dd")?"今天":group.Key==DateTime.Today.AddDays(-1).ToString("yyyy-MM-dd")?"昨天":group.Key;
   var card=Card(day,60);
   int y=49;
   foreach(var x in group){
    if(y>49){Place(card,new Panel{BackColor=Line},20,y-7,card.Width-40,1).Anchor=AnchorStyles.Top|AnchorStyles.Left|AnchorStyles.Right;y+=4;}
    string heading=x.date.Substring(11)+"    "+DiaryKind(x.category)+(x.count>1?"   × "+x.count:"")+(x.retired?"    已停止学习":"");
    var label=Strong(card,heading,y);label.Width=card.Width-248;
    AtRight(card,x.pinned?"取消珍藏":"珍藏",207,y-3,()=>edit(x.pinned?"unpin":"pin",false,x.id),x.pinned,97);
    AtRight(card,"忘记",100,y-3,()=>{
     if(MessageBox.Show(this,"忘记这条手记并重新计算相关倾向？","忘记经历",MessageBoxButtons.YesNo,MessageBoxIcon.Question)==DialogResult.Yes)edit("delete",false,x.id);
    },false,78);
    string body=string.Join("  ",new[]{x.actor,x.appearance,x.fact,x.category=="activity"?null:x.emotion}.Where(s=>!string.IsNullOrWhiteSpace(s)));
    // Measure at the narrowest card width so wrapping still fits after a resize.
    var entry=Description(card,body,y+36);
    entry.Height=Math.Max(32,TextRenderer.MeasureText(body,entry.Font,new System.Drawing.Size(571,int.MaxValue),
     TextFormatFlags.WordBreak|TextFormatFlags.NoPrefix).Height+6);
    y+=entry.Height+51;
   }
   card.Height=y+2;
  }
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
  var card=Card("知识库",423);
  Description(card,"资料按角色保存。选中学过的技巧，查看使用时机、练习情况和直播授权。",43,30);
  var list=LibraryList(card,"已导入资料",20,83,card.Width-42,100,26);
  list.Anchor=AnchorStyles.Top|AnchorStyles.Left|AnchorStyles.Right;
  var documents=(state.knowledge??new KnowledgeEntry[0]).Where(item=>MemoryMatches(item.name)).ToArray();
  list.Items.AddRange(documents.Select(item=>(object)((item.routine!=null&&item.routine.version==1?"【"+(item.routine.paused?"暂停":item.routine.stage=="ready"?"已掌握":"练习中")+"】"+item.routine.name:item.name)+"   ·   "+LocalTime(item.updated))).ToArray());
  var remove=At(card,"移除资料",145,205,()=>{
   int selected=list.SelectedIndex;
   if(selected>=0&&MessageBox.Show(this,"移除「"+documents[selected].name+"」？","移除知识库资料",MessageBoxButtons.OKCancel)==DialogResult.OK)
    Send("knowledge_remove",documents[selected].id);
  },false,105);
  remove.Enabled=false;
  var material=At(card,"查看材料",522,205,()=>{
   int i=list.SelectedIndex;
   if(i<0||i>=documents.Length||String.IsNullOrWhiteSpace(documents[i].material))return;
   var doc=documents[i];
   using(var form=new Form{Text=doc.name,StartPosition=FormStartPosition.CenterParent,BackColor=Page,
     ShowInTaskbar=false,ShowIcon=false,KeyPreview=true,Padding=new Padding(20),
     MinimumSize=new System.Drawing.Size(360,290),Size=new System.Drawing.Size(660,595)}){
    var reader=new TextBox{ReadOnly=true,Multiline=true,WordWrap=true,ScrollBars=ScrollBars.Vertical,
      Dock=DockStyle.Fill,Font=Face(10),BackColor=Page,ForeColor=Ink,BorderStyle=BorderStyle.None,
      AccessibleName="本次学习材料",Text=doc.material.Replace("\r","").Replace("\n",Environment.NewLine)};
    form.Controls.Add(reader);
    form.Shown+=(s,e)=>reader.Select(0,0);
    form.KeyDown+=(s,e)=>{if(e.KeyCode==Keys.Escape)form.Close();};
    form.ShowDialog(this);
   }
  },true,104);
  material.Enabled=false;
  var hint=Description(card,"可以在这里查看已整理的学习材料和练习情况。",251,155);
  var use=At(card,"暂停技能",262,205,()=>{
   int i=list.SelectedIndex;if(i>=0&&documents[i].routine!=null)Send("lesson_access",documents[i].id,"use",null,documents[i].routine.paused);
  },false,104);
  var air=At(card,"允许直播使用",378,205,()=>{
   int i=list.SelectedIndex;if(i<0)return;
   var r=documents[i].routine;if(r!=null)Send("lesson_access",documents[i].id,"live",null,!r.liveAllowed);
  },false,132);
  use.Enabled=air.Enabled=false;
  list.SelectedIndexChanged+=(_,__)=>{
   int i=list.SelectedIndex;remove.Enabled=i>=0&&i<documents.Length;
   material.Enabled=remove.Enabled&&!String.IsNullOrWhiteSpace(documents[i].material);
   var p=remove.Enabled?documents[i].routine:null;
   use.Enabled=p!=null&&p.version==1;use.Text=use.Enabled&&p.paused?"恢复技能":"暂停技能";
   air.Enabled=use.Enabled&&!p.paused&&p.stage=="ready"&&!string.IsNullOrEmpty(p.pattern);
   air.Text=air.Enabled&&p.liveAllowed?"停止直播使用":"允许直播使用";
   if(!use.Enabled){hint.Text="这是一份参考资料。可以在聊天中让她练习其中的互动方法。";return;}
   hint.Text="方法  "+p.how+"\n适用  "+p.when+"\n避开  "+p.avoid+"\n练习 "+p.trials+" 次    自主用过 "+p.applications+" 次    指导 "+p.corrections+" 次    直播 "+p.liveUses+" 次\n"+
    (air.Enabled?"直播只允许使用通用互动方式，不传私聊和原文。":"已核验并试演的指导可在私聊中尝试。直播使用须另行授权。");
  };
  At(card,"去聊天查资料",20,205,()=>OpenChatBesidePet("查资料："),false,114);
  if(documents.Length==0)list.Items.Add("暂无符合条件的资料");
  if(documents.Length==0)list.Enabled=false;else list.SelectedIndex=0;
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
