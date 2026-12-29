using System;
using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;
using Mori;

internal sealed partial class ManagerForm {
 int chatTab;
 string managementChatDraft="";
 ChatTranscript chatFeed;
 Label chatMode,memoryCandidate,operationCandidate,modelDetail,modelUsage;
 Label modelTestFeedback;
 string shownModelTest;
 Button sendChat,stopChat,retryChat,acceptCandidate,ignoreCandidate,acceptOperation,ignoreOperation,checkConnection;

 void ClearChatControls() {
  composerLayout=refreshAttachments=null;chatFeed=null;chatMode=memoryCandidate=operationCandidate=modelDetail=modelUsage=null;
  modelTestFeedback=null;shownModelTest=null;
  sendChat=stopChat=retryChat=acceptCandidate=ignoreCandidate=acceptOperation=ignoreOperation=checkConnection=null;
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
    if(!enabled&&MessageBox.Show(this,"关闭保存并删除当前档案的本地对话记录？\n\n本次聊天仍可继续，重新开启后只保存新对话。长期记忆需在「性格与记忆」中另行管理。","本地对话",
       MessageBoxButtons.OKCancel,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.OK){
     saveHistory.Checked=true;return;
    }
    var result=await Exchange(new ControlRequest{action="chat_history_setting",flag=enabled},false);
    if(!saveHistory.IsDisposed&&(result==null||!result.ok))saveHistory.Checked=!enabled;
   }finally{settingHistory=false;}
  };
  var history=Place(card,new PaperCard(Paper,0){Padding=new Padding(12,10,12,10)},20,76,card.Width-40,164);
  history.Anchor=AnchorStyles.Top|AnchorStyles.Left|AnchorStyles.Right;
  chatFeed=Place(history,new ChatTranscript {ReadOnly=true,DetectUrls=false,BackColor=Paper,ForeColor=Ink,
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
   if(state!=null)sendChat.Enabled=!readingFiles&&!sendingDraft&&(!state.connectionStatus.pending||draftFiles.Count==0);
  };
  string writingAnswer=null;
  Action send=async ()=>{
   var draft=input.Text;var text=draft.Trim();var files=draftFiles.ToArray();
   if(sendingDraft||readingFiles||(text.Length==0&&files.Length==0)||state.connectionStatus.pending&&files.Length>0)return;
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
  more.Items.Add("存档并新建对话",null,(s,e)=>{
   if(MessageBox.Show(this,"将当前角色可共享的对话摘录保存在本机，日后可按需提供给所选模型。每条最多 480 字，最多保留最近 320 轮。敏感内容会尽量过滤。新建后当前聊天列表会清空。继续吗？","存档并新建对话",MessageBoxButtons.OKCancel)==DialogResult.OK)Send("chat_archive_new");
  });
  more.Items.Add("删除此角色对话存档",null,(s,e)=>{
   if(MessageBox.Show(this,"删除当前角色为跨会话检索保留的全部对话摘录？已提炼的长期记忆和当前聊天记录会保留。","删除对话存档",MessageBoxButtons.OKCancel)==DialogResult.OK)Send("chat_archive_purge");
  });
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
  Size laidOut=Size.Empty;
  int layoutFlags=-1;
  composerLayout=()=>{
   if(card.IsDisposed)return;
   int w=card.Width;
   var q=state.question;
   bool asking=q!=null&&!string.IsNullOrEmpty(q.id)&&q.options!=null&&q.options.Length==2;
   questionLine.Visible=first.Visible=second.Visible=own.Visible=asking;
   if(asking){questionLine.Text=q.prompt;first.Text=q.options[0];second.Text=q.options[1];first.Tag=second.Tag=q.id;}
   int rows=(acceptCandidate.Visible?1:0)+(acceptOperation.Visible?1:0)+(asking?2:0);
   var tabs=stack.Controls[0];
   int h=Math.Max(397+rows*37,stack.ClientSize.Height-PageTopSpace-tabs.Height-tabs.Margin.Bottom-PageBottomSpace-6);
   int flags=(asking?1:0)|(acceptCandidate.Visible?2:0)|(acceptOperation.Visible?4:0);
   if(laidOut.Width==w&&laidOut.Height==h&&layoutFlags==flags)return;
   laidOut=new Size(w,h);layoutFlags=flags;
   if(card.Height!=h)card.Height=h;
   int footer=h-55-rows*37;
   int editHeight=Math.Max(104,Math.Min(230,(h-rows*37)/4));
   int editorTop=footer-editHeight-6;
   int fileTop=editorTop-41;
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
  card.AccessibleName="拖放文件到聊天草稿";EnableFileDrop(card);refreshAttachments();composerLayout();
 }

 void AIPage() {
  PageTabs(new[]{"连接设置","算力用量"},aiTab,index=>{aiTab=index;Render();});
  if(aiTab==1){ModelUsagePage();return;}
  var profile=state.settings.connection??new ModelProfile();
  var card=Card("连接对话模型",470);
  var codes=new[]{"deepseek","fangzhou","ollama","compatible"};
  var names=new[]{"DeepSeek 官方","智算方舟","Ollama 本机","自定义兼容服务"};
  int chosen=Math.Max(0,Array.IndexOf(codes,profile.provider));
  var serviceButtons=new PaperButton[codes.Length];
  var drafts=new ModelProfile[codes.Length];
  var typedKeys=new string[codes.Length];
  for(int i=0;i<codes.Length;i++)drafts[i]=new ModelProfile{provider=codes[i],model=i==0?"deepseek-flash":i==1?ModelEndpoint.FangzhouDefaultModel:"",
   disableWeb=profile.disableWeb,baseUrl=i==0?ModelEndpoint.DeepSeek:i==1?ModelEndpoint.Fangzhou:i==2?ModelEndpoint.Ollama:"",enabled=profile.enabled,desktopBubble=profile.desktopBubble,includeMemory=profile.includeMemory};
  drafts[chosen]=profile;
  var model=Place(card,new PaperChoice{DropDownStyle=ComboBoxStyle.DropDown,Font=Face(10),MaxLength=120,AccessibleName="模型 ID"},20,123,197,28);
  AddThemeChoices(model);
  FieldLabel(card,"模型 ID",20,101);
  var key=Input(card,"API 密钥",null,234,101,260,true);
  key.AccessibleName="API 密钥";
  // Keep the placeholder inside its own field so it follows the native edit bounds.
  var keyHint=TextLabel("",9,false,Muted);
  keyHint.Dock=DockStyle.Fill;
  key.Controls.Add(keyHint);
  keyHint.BackColor=key.BackColor;
  keyHint.Cursor=Cursors.IBeam;
  keyHint.Click+=(_,__)=>key.Focus();
  var keyNote=Description(card,"",162,22);
  keyNote.Left=234;
  var deepSeekKey=Link(card,"申请 API 密钥",20,161,ModelEndpoint.KeyPage,92);
  var docs=Link(card,"DeepSeek 文档",120,161,ModelEndpoint.Guide,106);
  var ollamaDocs=Link(card,"查看 Ollama 兼容说明",20,161,ModelEndpoint.OllamaGuide,183);
  var fangzhouConsole=Link(card,"获取方舟密钥",20,161,ModelEndpoint.FangzhouConsole,92);
  var fangzhouDocs=Link(card,"方舟调用文档",120,161,ModelEndpoint.FangzhouGuide,105);
  var address=Input(card,"API Base URL",profile.baseUrl,20,188,card.Width-40);address.MaxLength=350;
  address.AccessibleName="API Base URL";
  address.Anchor=AnchorStyles.Top|AnchorStyles.Left|AnchorStyles.Right;
  var on=Toggle(card,"启用模型对话",profile.enabled,20,250,141);
  var recall=Toggle(card,"使用相关记忆",profile.includeMemory,166,250,141);
  var bubble=Toggle(card,"桌面显示回复",profile.desktopBubble,312,250,141);
  var web=Toggle(card,"联网查资料",!profile.disableWeb,458,250,135);
  var modes=new[]{"内置","DSH 独立（预览）"};
  var runtime=Choice(card,"主智能体",20,288,197,modes,modes[0]);
  var agentTools=Card("DSH 独立工作区",146);
  var work=Toggle(agentTools,"文件读写",profile.agentWorkspace,20,47,130);
  var compute=Toggle(agentTools,"代码计算",profile.agentCompute,178,47,130);
  var publish=Toggle(agentTools,"导出至桌面",profile.agentExport,336,47,155);
  work.CheckedChanged+=(_,__)=>{publish.Enabled=work.Checked;if(!work.Checked)publish.Checked=false;};
  Description(agentTools,"文件仅在角色工作区内读写。代码使用受限的 JavaScript 计算，无法运行系统命令。",82,24);
  Description(agentTools,"只有你在本轮明确要求时，才会在桌面新建文件。关闭基础权限会同时停用关联工具。",107,28);
  var services=Card("MCP 工具服务",390);
  var jump=At(card,"MCP 服务 ↓",493,360,()=>stack.ScrollControlIntoView(services),false,101);
  var mcp=new McpDraft();
  BuildMcpRows(services,mcp,web,work);
  var custom=Card("第三方 MCP",298);
  BuildThirdPartyMcp(custom,mcp);
  AtRight(services,"第三方服务 ↓",250,334,()=>stack.ScrollControlIntoView(custom),false,110);
  var mcpMessage=Place(services,TextLabel("更改后保存，下一轮对话生效。",9,false,Muted),169,339,services.Width-425,40);
  mcpMessage.Anchor=AnchorStyles.Top|AnchorStyles.Left|AnchorStyles.Right;
  var customMessage=Place(custom,TextLabel("与连接设置一并保存，下一轮对话生效。",9,false,Muted),169,249,custom.Width-190,40);
  customMessage.Anchor=AnchorStyles.Top|AnchorStyles.Left|AnchorStyles.Right;
  mcp.Notify=()=>{mcpMessage.Text=customMessage.Text="有待保存的更改，保存后将重建独立会话。";mcpMessage.ForeColor=customMessage.ForeColor=Muted;};
  var runtimeHint=Place(card,TextLabel("",9,false,Muted),234,290,card.Width-254,24);
  var runtimeDetail=Place(card,TextLabel("",9,false,Muted),234,316,card.Width-254,25);
  runtimeHint.Anchor=runtimeDetail.Anchor=AnchorStyles.Top|AnchorStyles.Left|AnchorStyles.Right;
  Action showRuntime=()=>{
   bool dsh=runtime.SelectedIndex==1;
   agentTools.Visible=services.Visible=custom.Visible=jump.Visible=dsh;
   runtimeHint.Text=dsh?"独立会话 · 沿用角色记忆和工具权限":"使用桌伴内置对话，保存后生效。";
   runtimeDetail.Text=dsh?(chosen==0?"在下方管理工作区权限和 MCP 工具。":"建议先测试工具调用。网页读取需授权浏览器 MCP。"):"可切换到 DSH 独立会话。";
   runtimeHint.ForeColor=dsh?FieldFocus:Muted;
   runtime.AccessibleDescription=runtimeHint.Text+runtimeDetail.Text;
  };
  runtime.SelectedIndexChanged+=(_,__)=>showRuntime();
  var message=Description(card,"",401,26);
  modelTestFeedback=message;
  shownModelTest=(state.connectionStatus==null?null:state.connectionStatus.phase);
  ai=Strong(card,"",430);

  Func<ModelProfile> read=()=>new ModelProfile{provider=codes[chosen],baseUrl=address.Text,model=model.Text,enabled=on.Checked,
   agentRuntime=runtime.SelectedIndex==1?"dsh":"builtin",
   agentWorkspace=work.Checked,agentCompute=compute.Checked,agentExport=work.Checked&&publish.Checked,
   agentMcpInstalled=mcp.Installed,agentMcpEnabled=mcp.Enabled,agentMcpServers=mcp.Servers.ToArray(),
   includeMemory=recall.Checked,desktopBubble=bubble.Checked,disableWeb=!web.Checked};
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
   mcp.Loading=true;
   work.Checked=edit.agentWorkspace;compute.Checked=edit.agentCompute;
   publish.Enabled=work.Checked;publish.Checked=work.Checked&&edit.agentExport;
   foreach(var button in serviceButtons)button.Selected=ReferenceEquals(button,serviceButtons[chosen]);
   model.Items.Clear();
   if(chosen==0)model.Items.AddRange(new object[]{"deepseek-flash","deepseek-v4-pro"});
   if(chosen==1)model.Items.AddRange(ModelEndpoint.FangzhouModels);
   model.Text=edit.model;key.Text=typedKeys[chosen]??"";
   address.ReadOnly=chosen==0||chosen==1;address.Text=edit.baseUrl;
   on.Checked=edit.enabled;recall.Checked=edit.includeMemory;bubble.Checked=edit.desktopBubble;web.Checked=!edit.disableWeb;web.Visible=true;
   mcp.Installed=edit.agentMcpInstalled;mcp.Enabled=edit.agentMcpEnabled;
   mcp.LoadServers(edit.agentMcpServers);
   mcp.Loading=false;mcp.Refresh();mcp.RefreshServers();
   runtime.Enabled=true;
   runtime.SelectedIndex=edit.agentRuntime=="dsh"?1:0;
   showRuntime();
   deepSeekKey.Visible=docs.Visible=chosen==0;ollamaDocs.Visible=chosen==2;fangzhouConsole.Visible=fangzhouDocs.Visible=chosen==1;
   credential();message.Text="";
  };
  for(int i=0;i<codes.Length;i++){
   int index=i;
   var button=ButtonFor(names[i],()=>{
    if(chosen==index)return;
    var current=drafts[chosen]=read();
    // Provider controls own only their endpoint, model and key. Carry the live grants
    // (including explicit revocations) rather than an old per-provider snapshot.
    var dest=drafts[index];
    dest.agentRuntime=current.agentRuntime;dest.enabled=current.enabled;
    dest.agentWorkspace=current.agentWorkspace;dest.agentCompute=current.agentCompute;dest.agentExport=current.agentExport;
    dest.disableWeb=current.disableWeb;dest.desktopBubble=current.desktopBubble;dest.includeMemory=current.includeMemory;
    dest.agentMcpInstalled=current.agentMcpInstalled;dest.agentMcpEnabled=current.agentMcpEnabled;dest.agentMcpServers=current.agentMcpServers;
    typedKeys[chosen]=key.Text;chosen=index;fill();
   });
   serviceButtons[i]=Place(card,button,20+i*143,50,135,35);
  }
  address.TextChanged+=(s,e)=>credential();
  Button save=null,saveTools=null,saveCustom=null;
  Action<Button> commit=async source=>{
   if(!save.Enabled||!saveTools.Enabled||!saveCustom.Enabled)return;
   var config=read();var sentKey=key.Text;int sentProvider=chosen;
   try{ModelEndpoint.Normalize(config);}
   catch(ArgumentException error){
    message.Text=error.Message;message.ForeColor=Alert;
    customMessage.Text=mcpMessage.Text=error.Message;customMessage.ForeColor=mcpMessage.ForeColor=Alert;
    if(error.Message.Contains("模型 ID"))model.Focus();else address.Focus();
    return;
   }
   var feedbackLabel=source==saveCustom?customMessage:source==saveTools?mcpMessage:message;
   var saves=new[]{save,saveTools,saveCustom};
   foreach(var button in saves)if(button!=source)button.Enabled=false;
   bool saved=await SaveFrom(source,feedbackLabel,new ControlRequest{action="model_save",connection=config,extra=sentKey});
   if(save.IsDisposed||saveTools.IsDisposed||saveCustom.IsDisposed)return;
   foreach(var button in saves)button.Enabled=true;
   foreach(var label in new[]{message,mcpMessage,customMessage}){label.Text=feedbackLabel.Text;label.ForeColor=feedbackLabel.ForeColor;}
   if(saved){
    if(chosen==sentProvider&&key.Text==sentKey)key.Clear();
    if(typedKeys[sentProvider]==sentKey)typedKeys[sentProvider]=null;
    if(!string.IsNullOrWhiteSpace(sentKey))knownKeys[config.baseUrl]=true;
    credential();
   }
  };
  save=At(card,"保存设置",20,360,()=>commit(save),true,105);
  saveTools=At(services,"保存全部连接设置",20,334,()=>commit(saveTools),true,137);
  saveCustom=At(custom,"保存连接与服务",20,243,()=>commit(saveCustom),true,137);
  checkConnection=At(card,"测试已保存设置",135,360,async ()=>{
   var answer=await Exchange(new ControlRequest{action="model_test"},false);
   if(!message.IsDisposed&&answer!=null){message.Text=answer.notice;message.ForeColor=answer.ok?Muted:Alert;}
  },false,125);
  At(card,"停止等待",270,360,()=>Send("chat_cancel"),false,95);
  var result=Card("最近一次模型请求",260);
  modelDetail=Description(result,"",48,89);
  modelUsage=Description(result,"",141,25);
  Description(result,"密钥按接口地址保存在 Windows 凭据管理器。",175,25);
  var remove=At(result,"移除已保存密钥",20,210,()=>{
   if(MessageBox.Show(this,"移除已保存地址对应的密钥？",Text,MessageBoxButtons.OKCancel)==DialogResult.OK)Send("model_key_remove");
  },false,142);
  remove.Enabled=state.hasKey;
  Link(result,"DeepSeek 错误码",178,216,ModelEndpoint.ErrorsPage,130);
  Link(result,"模型与定价",316,216,ModelEndpoint.ModelsPage,104);
  result.Visible=false;
  Button details=null;
  details=At(card,"连接详情",375,360,()=>{
   result.Visible=!result.Visible;details.Text=result.Visible?"收起详情":"连接详情";
   if(result.Visible)stack.ScrollControlIntoView(result);
  },false,109);
  AtRight(services,"运行状态",135,334,()=>{
   result.Visible=true;details.Text="收起详情";stack.ScrollControlIntoView(result);
  },false,114);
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

 sealed partial class McpDraft {
  internal int Installed,Enabled;
  internal bool Loading;
  internal Action Refresh,Notify;
 }
 void BuildMcpRows(Panel panel,McpDraft draft,CheckBox web,CheckBox work){
  var names=new[]{"Playwright 网页","Filesystem 文件","PowerPoint 文档"};
  var descriptions=new[]{
   "读取公开网页内容。使用隔离浏览器，不读取日常登录状态。",
   "在角色工作区内查看、创建和修改文件，不开放整台电脑。",
   "从工作区提纲生成和检查 PPTX。保存到桌面另需导出权限。"};
  var ids=new[]{ModelEndpoint.McpBrowser,ModelEndpoint.McpFiles,ModelEndpoint.McpSlides};
  var status=new Label[3];var use=new CheckBox[3];var install=new Button[3];
  var count=Place(panel,TextLabel("",9,true,FieldFocus),panel.Width-250,18,228,22);
  count.TextAlign=ContentAlignment.TopRight;count.Anchor=AnchorStyles.Top|AnchorStyles.Right;
  Description(panel,"随桌伴提供的服务按需加载，移除时保留工作文件。自行安装的服务在下方添加。",48,25);
  bool syncing=false;
  draft.Refresh=()=>{
   if(syncing||draft.Loading||panel.IsDisposed)return;
   syncing=true;
   int permits=ModelEndpoint.McpPermitted(web.Checked,work.Checked);
   draft.Installed&=ModelEndpoint.McpKnown;
   draft.Enabled&=draft.Installed&permits;
   int added=0,active=0;
   for(int i=0;i<ids.Length;i++){
    bool ready=(draft.Installed&ids[i])!=0,permitted=(permits&ids[i])!=0,running=(draft.Enabled&ids[i])!=0;
    if(ready)added++;if(running)active++;
    status[i].Text=!permitted?(i==0?"需开启联网查资料":"需开启文件读写"):!ready?"未安装":running?"按需调用":"已停用";
    status[i].ForeColor=!permitted?Alert:running?FieldFocus:Muted;
    use[i].Checked=running;use[i].Enabled=ready&&permitted;
    install[i].Text=ready?"移除":permitted?"安装并启用":"安装";
    install[i].AccessibleName=names[i]+" · "+install[i].Text;
   }
   count.Text="已安装 "+added+" / 3    ·    已启用 "+active;
   syncing=false;
  };
  Action changed=()=>{
   if(syncing||draft.Loading)return;
   draft.Refresh();if(draft.Notify!=null)draft.Notify();
  };
  for(int row=0;row<ids.Length;row++){
   int i=row,y=85+row*81;
   var rule=Place(panel,new Panel{BackColor=Line},20,y-7,panel.Width-40,1);
   rule.Anchor=AnchorStyles.Top|AnchorStyles.Left|AnchorStyles.Right;
   Place(panel,TextLabel(names[i],10.5f,true),21,y+7,187,25);
   status[i]=Place(panel,TextLabel("",9,false,Muted),210,y+9,148,22);
   use[i]=Toggle(panel,"启用",false,panel.Width-222,y+3,90);
   use[i].Anchor=AnchorStyles.Top|AnchorStyles.Right;
   use[i].AccessibleName=names[i]+" · 启用";
   use[i].CheckedChanged+=(_,__)=>{
    if(syncing||draft.Loading)return;
    if(use[i].Checked)draft.Enabled|=ids[i];else draft.Enabled&=~ids[i];
    changed();
   };
   install[i]=AtRight(panel,"安装",129,y,()=>{
    if((draft.Installed&ids[i])!=0){draft.Installed&=~ids[i];draft.Enabled&=~ids[i];}
    else {draft.Installed|=ids[i];if((ModelEndpoint.McpPermitted(web.Checked,work.Checked)&ids[i])!=0)draft.Enabled|=ids[i];}
    changed();
   },false,108);
   Description(panel,descriptions[i],y+40,25);
  }
  web.CheckedChanged+=(_,__)=>changed();
  work.CheckedChanged+=(_,__)=>changed();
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
  var runtimeLabel=profile.agentRuntime=="dsh"?"DSH 独立（预览）":"内置";
  if(ai!=null){ai.Text=runtimeLabel+"  ·  "+status.phase+(state.hasKey?"  ·  已保存当前地址的密钥":"  ·  当前地址未保存密钥");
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
  bool canUse=profile.enabled&&(!ModelEndpoint.RequiresKey(profile.provider)||state.hasKey);
  chatMode.Text=state.desktopLayoutPending?"正在查看桌面…":status.pending?status.phase+"…":canUse?runtimeLabel+"  ·  "+profile.model+"  ·  "+status.phase:"本地模式  ·  可查任务进度、切换专注和保存偏好";
  sendChat.Text=status.pending?"补充":"发送";sendChat.Enabled=(!status.pending||draftFiles.Count==0)&&!readingFiles&&!sendingDraft;stopChat.Visible=stopChat.Enabled=status.pending||state.desktopLayoutPending;
  retryChat.Visible=state.canRetryChat;retryChat.Enabled=!status.pending;
  bool suggested=state.suggestion!=null&&!string.IsNullOrEmpty(state.suggestion.label);
  memoryCandidate.Text=suggested?"要记住「"+state.suggestion.label+"："+state.suggestion.content+"」吗？":"";
  memoryCandidate.Visible=acceptCandidate.Visible=ignoreCandidate.Visible=suggested;
  bool offered=state.operation!=null&&!string.IsNullOrEmpty(state.operation.id);
  operationCandidate.Text=offered?"建议操作 · "+state.operation.label:"";
  operationCandidate.Visible=acceptOperation.Visible=ignoreOperation.Visible=offered;
  acceptOperation.Text=state.operation!=null&&state.operation.plan!=null?"查看计划":"执行一次";
  if(composerLayout!=null)composerLayout();
  chatFeed.Sync(state);
 }
}
