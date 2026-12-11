using System;
using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;
using Mori;

internal sealed partial class ManagerForm {
 int chatTab;
 string managementChatDraft="";
 RichTextBox chatFeed;
 Label chatMode,memoryCandidate,operationCandidate,modelDetail,modelUsage;
 Label modelTestFeedback;
 string shownModelTest;
 Button sendChat,stopChat,retryChat,acceptCandidate,ignoreCandidate,acceptOperation,ignoreOperation,checkConnection;
 int renderedChat=-1;

 void ClearChatControls() {
  composerLayout=refreshAttachments=null;chatFeed=null;chatMode=memoryCandidate=operationCandidate=modelDetail=modelUsage=null;
  modelTestFeedback=null;shownModelTest=null;
  sendChat=stopChat=retryChat=acceptCandidate=ignoreCandidate=acceptOperation=ignoreOperation=checkConnection=null;renderedChat=-1;
 }

 void ChatPage() {
  PageTabs(new[]{"对话记录","桌面气泡"},chatTab,index=>{chatTab=index;Render();});
  if(chatTab==1){AddBubblePreview(Card("桌面气泡预览",180));return;}
  var card=Card("和"+state.persona.name+"聊天",470);
  chatMode=Description(card,"",45,24);
  chatMode.Width-=166;
  var saveHistory=Toggle(card,"保存本地对话",state.settings.saveLocalConversation,card.Width-164,37,150);
  saveHistory.Anchor=AnchorStyles.Top|AnchorStyles.Right;
  bool settingHistory=false;
  saveHistory.CheckedChanged+=async (_,__)=>{
   if(settingHistory)return;
   settingHistory=true;
   try{
    bool enabled=saveHistory.Checked;
    if(!enabled&&MessageBox.Show(this,"关闭保存并删除这台电脑上已保存的对话记录？","本地对话",
       MessageBoxButtons.OKCancel,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.OK){
     saveHistory.Checked=true;return;
    }
    var result=await Exchange(new ControlRequest{action="chat_history_setting",flag=enabled},false);
    if(!saveHistory.IsDisposed&&(result==null||!result.ok))saveHistory.Checked=!enabled;
   }finally{settingHistory=false;}
  };
  var history=Place(card,new PaperCard(Paper,0){Padding=new Padding(12,10,12,10)},20,76,card.Width-40,164);
  history.Anchor=AnchorStyles.Top|AnchorStyles.Left|AnchorStyles.Right;
  chatFeed=Place(history,new RichTextBox {ReadOnly=true,DetectUrls=false,BackColor=Paper,ForeColor=Ink,
   BorderStyle=BorderStyle.None,Font=Face(10),ScrollBars=RichTextBoxScrollBars.Vertical,HideSelection=false},20,76,card.Width-40,214);
  chatFeed.Dock=DockStyle.Fill;
  var input=Place(card,new TextBox{Multiline=true,MaxLength=int.MaxValue,Font=Face(10),ScrollBars=ScrollBars.Vertical,
   Text=managementChatDraft,BorderStyle=BorderStyle.FixedSingle,BackColor=Paper,ForeColor=Ink,AccessibleName="聊天输入"},20,257,card.Width-40,120);
  input.Anchor=AnchorStyles.Top|AnchorStyles.Left|AnchorStyles.Right;
  DateTime attentionPing=DateTime.MinValue;
  input.TextChanged+=async (s,e)=>{
   managementChatDraft=input.Text;
   if(DateTime.UtcNow>=attentionPing&&input.Focused&&!string.IsNullOrWhiteSpace(input.Text)){
    attentionPing=DateTime.UtcNow.AddSeconds(3);
    await Exchange(new ControlRequest{action="chat_attention",flag=true},false);
   }
   if(state!=null)sendChat.Enabled=!readingFiles&&!sendingDraft&&(!state.connectionStatus.pending||DialogueInterruption.IsStop(input.Text));
  };
  string writingAnswer=null;
  Action send=async ()=>{
   var draft=input.Text;var text=draft.Trim();var files=draftFiles.ToArray();
   if(sendingDraft||readingFiles||(text.Length==0&&files.Length==0)||state.connectionStatus.pending&&!DialogueInterruption.IsStop(text))return;
   sendingDraft=true;
   try{
    string answerId=writingAnswer??(state.question==null?null:state.question.id);
    if(!string.IsNullOrEmpty(answerId)&&files.Length==0&&text.Length==0)return;
    var request=DialogueInterruption.IsStop(text)&&files.Length==0?new ControlRequest{action="chat",text=text}:!string.IsNullOrEmpty(answerId)&&files.Length==0?
     new ControlRequest{action="question_answer",id=answerId,extra="write",text=text}:
     new ControlRequest{action="chat",text=text,attachments=files};
    var response=await Exchange(request,false);
    if(response!=null)writingAnswer=null;
    if(response!=null&&response.ok){
     if(managementChatDraft==draft){managementChatDraft="";if(!input.IsDisposed)input.Clear();}
     foreach(var file in files)draftFiles.Remove(file);
    }
   }finally{sendingDraft=false;if(refreshAttachments!=null)refreshAttachments();}
  };
  sendChat=At(card,"发送",20,0,send,true,88);
  input.KeyDown+=(s,e)=>{if(e.KeyCode==Keys.Enter&&!e.Shift&&!e.Control&&!e.Alt){e.SuppressKeyPress=true;send();}};
  var attach=At(card,"＋ 添加文件",20,0,PickChatFiles,false,107);
  Button filesButton=null;
  filesButton=At(card,"附件",137,0,()=>ShowAttachments(filesButton),false,218);
  var hint=Description(card,"拖文件到这里，或直接输入消息",0,26);
  var keys=Description(card,"Enter 发送  ·  Shift + Enter 换行",0,26);
  var more=new ContextMenuStrip{ShowImageMargin=false,BackColor=Paper,ForeColor=Ink};
  more.Items.Add("试试对话选项",null,(s,e)=>Send("chat",text:"陪我聊聊"));
  more.Items.Add("你在做什么",null,(s,e)=>Send("chat",text:"你在做什么"));
  more.Items.Add("检查演示目录",null,(s,e)=>Send("chat",text:"检查演示目录，等我忙完再说"));
  more.Items.Add("清空对话",null,(s,e)=>{
   if(MessageBox.Show(this,"清空当前对话记录？","新对话",MessageBoxButtons.OKCancel)==DialogResult.OK)Send("chat_new");
  });
  Button moreButton=null;moreButton=At(card,"更多",20,0,()=>more.Show(moreButton,0,moreButton.Height),false,68);
  card.Disposed+=(s,e)=>more.Dispose();
  stopChat=At(card,"停止等待",20,0,()=>Send("chat_cancel"),false,91);
  retryChat=At(card,"重试上条",20,0,()=>Send("chat_retry"),false,91);
  memoryCandidate=Place(card,TextLabel("",9,false,Muted),20,373,card.Width-253,26);
  memoryCandidate.Anchor=AnchorStyles.Top|AnchorStyles.Left|AnchorStyles.Right;
  acceptCandidate=At(card,"记住",card.Width-218,367,()=>Send("chat_remember"),true,93);
  ignoreCandidate=At(card,"忽略",card.Width-113,367,()=>Send("chat_forget_suggestion"),false,93);
  acceptCandidate.Anchor=ignoreCandidate.Anchor=AnchorStyles.Top|AnchorStyles.Right;
  operationCandidate=Place(card,TextLabel("",9,false,Muted),20,410,card.Width-253,26);
  operationCandidate.Anchor=AnchorStyles.Top|AnchorStyles.Left|AnchorStyles.Right;
  acceptOperation=At(card,"执行一次",card.Width-218,404,ReviewOrRunOperation,true,93);
  ignoreOperation=At(card,"收起",card.Width-113,404,()=>Send("chat_decline_operation"),false,93);
  acceptOperation.Anchor=ignoreOperation.Anchor=AnchorStyles.Top|AnchorStyles.Right;
  var questionLine=Description(card,"",0,24);
  Button first=null,second=null;string firstDown=null,secondDown=null;
  first=At(card,"",20,0,()=>{var id=firstDown??first.Tag as string;firstDown=null;Send("question_answer",id:id,extra:"first");},false,145);
  second=At(card,"",170,0,()=>{var id=secondDown??second.Tag as string;secondDown=null;Send("question_answer",id:id,extra:"second");},false,145);
  first.MouseDown+=(s,e)=>firstDown=first.Tag as string;second.MouseDown+=(s,e)=>secondDown=second.Tag as string;
  var own=At(card,"自己说",320,0,()=>{writingAnswer=first.Tag as string;input.Focus();},false,88);
  composerLayout=()=>{
   if(card.IsDisposed)return;
   int w=card.Width;
   var q=state.question;
   bool asking=q!=null&&!string.IsNullOrEmpty(q.id)&&q.options!=null&&q.options.Length==2;
   questionLine.Visible=first.Visible=second.Visible=own.Visible=asking;
   if(asking){questionLine.Text=q.prompt;first.Text=q.options[0];second.Text=q.options[1];first.Tag=second.Tag=q.id;}
   int rows=(acceptCandidate.Visible?1:0)+(acceptOperation.Visible?1:0)+(asking?2:0);
   int h=Math.Max(397+rows*37,stack.ClientSize.Height-stack.Padding.Vertical-66);
   if(card.Height!=h)card.Height=h;
   int footer=h-55-rows*37;
   int editHeight=Math.Max(104,Math.Min(230,(h-rows*37)/4));
   int editorTop=footer-editHeight-6;
   int fileTop=editorTop-36;
   history.SetBounds(20,69,w-40,fileTop-79);
   SetFieldBounds(input,20,editorTop,w-40,editHeight);
   attach.Location=new Point(20,fileTop);filesButton.Location=new Point(137,fileTop);
   hint.SetBounds(139,fileTop+2,w-165,28);
   keys.SetBounds(22,footer+3,w-320,26);
   sendChat.Location=new Point(w-110,footer);moreButton.Location=new Point(w-185,footer);
   stopChat.Location=retryChat.Location=new Point(w-281,footer);
   int row=footer+38;
   if(asking){
    questionLine.SetBounds(20,row,w-40,25);row+=27;
    first.Top=second.Top=own.Top=row;row+=42;
   }
   memoryCandidate.Top=row;acceptCandidate.Top=ignoreCandidate.Top=row;
   if(acceptCandidate.Visible)row+=37;
   operationCandidate.Top=row;acceptOperation.Top=ignoreOperation.Top=row;
  };
  refreshAttachments=()=>{
   if(card.IsDisposed)return;
   attach.Enabled=!readingFiles&&!sendingDraft;
   filesButton.Visible=draftFiles.Count>0;
   if(filesButton.Visible){
    filesButton.Text=draftFiles.Count==1?draftFiles[0].name:"已附 "+draftFiles.Count+" 个文件";
    var last=draftFiles[draftFiles.Count-1];
    if(draftFiles.Count==1)filesButton.Text+=" · "+(string.IsNullOrEmpty(last.excerpt)?"仅信息":last.truncated?"节选":"正文");
   }
   filesButton.Enabled=!sendingDraft&&!readingFiles;
   hint.Visible=!filesButton.Visible;hint.Text=readingFiles?"正在读取文件…":"拖文件到这里，或直接输入消息";
  };
  card.SizeChanged+=(s,e)=>{if(composerLayout!=null)composerLayout();};
  EnableFileDrop(card);refreshAttachments();composerLayout();
 }

 void AIPage() {
  PageTabs(new[]{"连接设置","算力用量"},aiTab,index=>{aiTab=index;Render();});
  if(aiTab==1){ModelUsagePage();return;}
  var profile=state.settings.connection??new ModelProfile();
  var card=Card("连接对话模型",394);
  var codes=new[]{"deepseek","fangzhou","ollama","compatible"};
  var names=new[]{"DeepSeek 官方","智算方舟","Ollama 本机","自定义兼容服务"};
  int chosen=Math.Max(0,Array.IndexOf(codes,profile.provider));
  var serviceButtons=new PaperButton[codes.Length];
  var drafts=new ModelProfile[codes.Length];
  var typedKeys=new string[codes.Length];
  for(int i=0;i<codes.Length;i++)drafts[i]=new ModelProfile{provider=codes[i],model=i==0?"deepseek-flash":i==1?ModelEndpoint.FangzhouDefaultModel:"",
   baseUrl=i==0?ModelEndpoint.DeepSeek:i==1?ModelEndpoint.Fangzhou:i==2?ModelEndpoint.Ollama:"",enabled=profile.enabled,desktopBubble=profile.desktopBubble,includeMemory=profile.includeMemory};
  drafts[chosen]=profile;
  var model=Place(card,new PaperChoice{DropDownStyle=ComboBoxStyle.DropDown,Font=Face(10),MaxLength=120,AccessibleName="模型 ID"},20,123,197,28);
  AddThemeChoices(model);
  FieldLabel(card,"模型 ID",20,101);
  var key=Input(card,"API 密钥",null,234,101,260,true);
  key.AccessibleName="API 密钥";
  var keyHint=Place(card,TextLabel("",9,false,Muted),key.Left+1,key.Top,key.Width-2,key.Height);
  keyHint.BringToFront();
  keyHint.BackColor=key.BackColor;
  keyHint.Cursor=Cursors.IBeam;
  keyHint.Click+=(_,__)=>key.Focus();
  var keyNote=Description(card,"",158,22);
  keyNote.Left=234;
  var deepSeekKey=Link(card,"申请 API 密钥",20,155,ModelEndpoint.KeyPage,113);
  var docs=Link(card,"DeepSeek 文档",133,155,ModelEndpoint.Guide,112);
  var ollamaDocs=Link(card,"查看 Ollama 兼容说明",20,155,ModelEndpoint.OllamaGuide,183);
  var fangzhouConsole=Link(card,"获取方舟密钥",20,155,ModelEndpoint.FangzhouConsole,107);
  var fangzhouDocs=Link(card,"方舟调用文档",133,155,ModelEndpoint.FangzhouGuide,105);
  var address=Input(card,"API Base URL",profile.baseUrl,20,188,card.Width-40);address.MaxLength=350;
  address.AccessibleName="API Base URL";
  address.Anchor=AnchorStyles.Top|AnchorStyles.Left|AnchorStyles.Right;
  var on=Toggle(card,"启用模型对话",profile.enabled,20,250,155);
  var recall=Toggle(card,"使用相关记忆",profile.includeMemory,185,250,155);
  var bubble=Toggle(card,"桌面显示回复",profile.desktopBubble,350,250,155);
  var message=Description(card,"",331,26);
  modelTestFeedback=message;
  shownModelTest=(state.connectionStatus==null?null:state.connectionStatus.phase);
  ai=Strong(card,"",360);

  Func<ModelProfile> read=()=>new ModelProfile{provider=codes[chosen],baseUrl=address.Text,model=model.Text,enabled=on.Checked,
   includeMemory=recall.Checked,desktopBubble=bubble.Checked};
  var knownKeys=new System.Collections.Generic.Dictionary<string,bool>(StringComparer.Ordinal);
  var keyLookup=new Timer{Interval=350};
  card.Disposed+=(_,__)=>keyLookup.Dispose();
  Func<string> keyEndpoint=()=>{
   try{return ModelEndpoint.NormalizeBase(address.Text);}
   catch(ArgumentException){return null;}
  };
  Action credential=()=>{
   var endpoint=keyEndpoint();
   bool cached=false;
   bool known=endpoint!=null&&(state.settings.connection.baseUrl==endpoint||knownKeys.TryGetValue(endpoint,out cached));
   bool has=known&&(state.settings.connection.baseUrl==endpoint?state.hasKey:cached);
   bool hasDraft=key.TextLength>0;
   keyHint.Visible=!key.Focused&&!hasDraft;
   keyHint.Text=has?"●●●●  已保存":endpoint!=null&&!known?"正在检查密钥…":chosen==2?"本机服务可留空":"未填写 API 密钥";
   keyHint.ForeColor=has?FieldFocus:Muted;
   keyNote.Text=hasDraft?"新密钥尚未保存":has?"已保存 · 输入新密钥可替换":chosen==2?"需要鉴权时再填写":
    chosen==1?"请填写 Token Plan 密钥":"填写后点击「保存设置」";
   keyNote.ForeColor=hasDraft?Alert:has?FieldFocus:Muted;
   key.AccessibleDescription=keyNote.Text;
   keyLookup.Stop();
   if(endpoint!=null&&!known)keyLookup.Start();
  };
  keyLookup.Tick+=async (_,__)=>{
   keyLookup.Stop();
   string endpoint=keyEndpoint();
   if(endpoint==null)return;
   var presence=await ExtensionRequest<ModelKeyPresence>(new ControlRequest{action="model_key_status",text=endpoint});
   if(card.IsDisposed)return;
   if(presence!=null){knownKeys[endpoint]=presence.stored;credential();}
   else if(endpoint==keyEndpoint()&&key.TextLength==0)keyHint.Text="暂时无法检查密钥";
  };
  keyNote.Width=260;keyNote.Anchor=AnchorStyles.Left|AnchorStyles.Top;
  key.Enter+=(_,__)=>credential();
  key.Leave+=(_,__)=>credential();
  key.TextChanged+=(_,__)=>credential();
  Action fill=()=>{
   var edit=drafts[chosen];
   foreach(var button in serviceButtons)button.Selected=ReferenceEquals(button,serviceButtons[chosen]);
   model.Items.Clear();
   if(chosen==0)model.Items.AddRange(new object[]{"deepseek-flash","deepseek-v4-pro"});
   if(chosen==1)model.Items.AddRange(ModelEndpoint.FangzhouModels);
   model.Text=edit.model;key.Text=typedKeys[chosen]??"";
   address.ReadOnly=chosen==0||chosen==1;address.Text=edit.baseUrl;
   on.Checked=edit.enabled;recall.Checked=edit.includeMemory;bubble.Checked=edit.desktopBubble;
   deepSeekKey.Visible=docs.Visible=chosen==0;ollamaDocs.Visible=chosen==2;fangzhouConsole.Visible=fangzhouDocs.Visible=chosen==1;
   credential();message.Text="";
  };
  for(int i=0;i<codes.Length;i++){
   int index=i;
   var button=ButtonFor(names[i],()=>{
    if(chosen==index)return;
    drafts[chosen]=read();typedKeys[chosen]=key.Text;chosen=index;fill();
   });
   serviceButtons[i]=Place(card,button,20+i*143,50,135,35);
  }
  address.TextChanged+=(s,e)=>credential();
  Button save=null;
  save=At(card,"保存设置",20,290,async ()=>{
   var config=read();var sentKey=key.Text;int sentProvider=chosen;
   try{ModelEndpoint.Normalize(config);}
   catch(ArgumentException error){
    message.Text=error.Message;message.ForeColor=Alert;
    if(error.Message.Contains("模型 ID"))model.Focus();else address.Focus();
    return;
   }
   if(await SaveFrom(save,message,new ControlRequest{action="model_save",connection=config,extra=sentKey})&&!save.IsDisposed){
    if(chosen==sentProvider&&key.Text==sentKey)key.Clear();
    if(typedKeys[sentProvider]==sentKey)typedKeys[sentProvider]=null;
    if(!string.IsNullOrWhiteSpace(sentKey))knownKeys[config.baseUrl]=true;
    credential();
   }
  },true,105);
  checkConnection=At(card,"测试已保存设置",135,290,async ()=>{
   var answer=await Exchange(new ControlRequest{action="model_test"},false);
   if(!message.IsDisposed&&answer!=null){message.Text=answer.notice;message.ForeColor=answer.ok?Muted:Alert;}
  },false,125);
  At(card,"停止等待",270,290,()=>Send("chat_cancel"),false,95);
  var result=Card("诊断与数据范围",228);
  modelDetail=Description(result,"",48,49);
  modelUsage=Description(result,"",109,25);
  Description(result,"密钥按接口地址保存在 Windows 凭据管理器。",143,25);
  var remove=At(result,"移除已保存密钥",20,178,()=>{
   if(MessageBox.Show(this,"移除已保存地址对应的密钥？",Text,MessageBoxButtons.OKCancel)==DialogResult.OK)Send("model_key_remove");
  },false,142);
  remove.Enabled=state.hasKey;
  Link(result,"DeepSeek 错误码",178,184,ModelEndpoint.ErrorsPage,130);
  Link(result,"模型与定价",316,184,ModelEndpoint.ModelsPage,104);
  result.Visible=false;
  Button details=null;
  details=At(card,"连接详情",375,290,()=>{
   result.Visible=!result.Visible;details.Text=result.Visible?"收起详情":"连接详情";
   if(result.Visible)stack.ScrollControlIntoView(result);
  },false,109);
  var recommendation=Card("算力推荐",100);
  var tag=Description(recommendation,"智算方舟 · 支持 DeepSeek、GLM 等模型",43,21);
  tag.Width=recommendation.Width-176;
  var detail=Description(recommendation,"国企运营，价格便宜，大肥鱼用着不烧心。",66,22);
  detail.Width=recommendation.Width-176;
  var offer=(PaperButton)At(recommendation,"查看套餐 ›",recommendation.Width-140,31,ShowFeedFromSettings,false,119);
  offer.MintAction=true;
  offer.Anchor=AnchorStyles.Top|AnchorStyles.Right;
  fill();
 }

 static LinkLabel Link(Panel card,string title,int x,int y,string url,int width) {
  var link=Place(card,new LinkLabel{Text=title,LinkColor=LinkInk,ActiveLinkColor=Ink,Font=Face(9),LinkBehavior=LinkBehavior.AlwaysUnderline},x,y,width,26);
  link.LinkClicked+=(s,e)=>{
   try {Process.Start(new ProcessStartInfo(url){UseShellExecute=true});}
   catch(System.ComponentModel.Win32Exception){MessageBox.Show(url,"官方入口");}
  };
  return link;
 }

 void UpdateChatUI() {
  var status=state.connectionStatus??new ModelStatus();
  var profile=state.settings.connection??new ModelProfile();
  if(ai!=null){ai.Text=status.phase+(state.hasKey?"  ·  已保存当前地址的密钥":"  ·  当前地址未保存密钥");
   modelDetail.Text=string.IsNullOrEmpty(status.detail)?status.endpoint:status.detail;
   var timing=status.milliseconds>0?status.milliseconds+" ms":"";
   modelUsage.Text=status.inputTokens+status.outputTokens>0?
    timing+(timing.Length>0?"    ·    ":"")+"上次输入 "+status.inputTokens+" / 输出 "+status.outputTokens+" Token":timing;
   if(shownModelTest!=status.phase){
    shownModelTest=status.phase;
    if(status.phase=="连接失败"||status.phase=="连接正常"){
     modelTestFeedback.Text=string.IsNullOrEmpty(status.detail)?status.phase:status.detail;
     modelTestFeedback.ForeColor=status.phase=="连接失败"?Alert:Muted;
    }
   }
  }
  if(checkConnection!=null)checkConnection.Enabled=!status.pending;
  if(chatFeed==null)return;
  bool canUse=profile.enabled&&(profile.provider!="deepseek"||state.hasKey);
  chatMode.Text=state.desktopLayoutPending?"正在查看桌面…":status.pending?status.phase+"…":canUse?profile.model+"  ·  "+status.phase:"本地模式  ·  可查任务进度、切换专注和保存偏好";
  sendChat.Enabled=(!status.pending||DialogueInterruption.IsStop(managementChatDraft))&&!readingFiles&&!sendingDraft;stopChat.Visible=stopChat.Enabled=status.pending||state.desktopLayoutPending;
  retryChat.Visible=state.canRetryChat;retryChat.Enabled=!status.pending;
  bool suggested=state.suggestion!=null&&!string.IsNullOrEmpty(state.suggestion.label);
  memoryCandidate.Text=suggested?"要记住「"+state.suggestion.label+"："+state.suggestion.content+"」吗？":"";
  memoryCandidate.Visible=acceptCandidate.Visible=ignoreCandidate.Visible=suggested;
  bool offered=state.operation!=null&&!string.IsNullOrEmpty(state.operation.id);
  operationCandidate.Text=offered?"建议操作 · "+state.operation.label:"";
  operationCandidate.Visible=acceptOperation.Visible=ignoreOperation.Visible=offered;
  acceptOperation.Text=state.operation!=null&&state.operation.plan!=null?"查看计划":"执行一次";
  if(composerLayout!=null)composerLayout();
  if(renderedChat==state.chatRevision)return;
  renderedChat=state.chatRevision;
  chatFeed.SuspendLayout();chatFeed.Clear();
  if(state.conversation==null||state.conversation.Count==0) {
   chatFeed.SelectionColor=Muted;
   chatFeed.AppendText("\n  想聊点什么？也可以附上文件，让我帮你看看。\n");
  } else foreach(var line in state.conversation) {
   chatFeed.SelectionColor=line.role=="user"?LinkInk:Muted;
   chatFeed.AppendText("  "+(line.role=="user"?"你":line.role=="notice"?"状态":state.settings.name)+"   "+line.time+
    (line.role=="user"?"":"   "+line.source)+"\n");
   chatFeed.SelectionColor=Ink;
   chatFeed.AppendText("  "+line.text.Replace("\n","\n  ")+"\n\n");
  }
  chatFeed.SelectionStart=chatFeed.TextLength;chatFeed.ScrollToCaret();chatFeed.ResumeLayout();
 }
}

