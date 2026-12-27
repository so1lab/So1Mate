using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Mori;

internal sealed partial class ManagerForm {
 int extensionTab;
 string extensionId,extensionLogStamp;
 Label extensionStatus,extensionHealth,extensionApi,extensionLogDetail;
 Button harnessPolicy;
 ListBox extensionRecords;
 ExtensionActivity[] extensionRecordItems=new ExtensionActivity[0];

 ExtensionView[] InstalledExtensions {get{return state.extensions??new ExtensionView[0];}}
 ExtensionView SelectedExtension {get{return InstalledExtensions.FirstOrDefault(item=>item.manifest.id==extensionId);}}

 void ClearExtensionControls(){
  harnessPolicy=null;
  extensionStatus=extensionHealth=extensionApi=extensionLogDetail=null;
  extensionRecords=null;extensionLogStamp=null;
  ClearCapabilityControls();
 }

 void ExtensionsPage(){
  var actions=Card("",extensionTab==0?104:58);
  if(extensionTab!=0)At(actions,"返回已安装",20,11,()=>OpenExtensionTab(0),false,110);
  else{
   At(actions,"浏览扩展",20,11,()=>OpenExtensionTab(1),false,105);
   At(actions,"导入扩展",135,11,PickExtension,true,105);
   At(actions,"开发者设置",250,11,()=>OpenExtensionTab(2),false,110);
   At(actions,"执行记录",370,11,()=>OpenExtensionTab(3),false,105);
   At(actions,"制作扩展",485,11,()=>OpenChatBesidePet("请 DSH 帮我做一个行为扩展，"),false,105);
   At(actions,"开发新技能",20,56,()=>OpenChatBesidePet("请 DSH 帮我开发一个新技能，"),true,120);
   At(actions,"我的技能",153,56,()=>OpenChatBesidePet("我的技能"),false,110);
   At(actions,"制作小组件",276,56,()=>OpenChatBesidePet("帮我开发一个桌面小组件，"),false,120);
  }
  if(!string.IsNullOrEmpty(state.extensionNotice))
   Description(Card("扩展档案",81),state.extensionNotice,44,25,Alert);
  if(extensionTab==1){ExtensionSamples();return;}
  if(extensionTab==2){ExtensionDeveloper();return;}
  if(extensionTab==3){CapabilityPage(null);return;}
  var installed=InstalledExtensions;
  if(SelectedExtension==null)extensionId=installed.Length==0?null:installed[0].manifest.id;
  var selected=SelectedExtension;
  bool generated=selected!=null&&selected.manifest.kind=="behavior"&&selected.manifest.id.StartsWith("local.d",StringComparison.Ordinal)&&selected.manifest.rules!=null&&selected.manifest.rules.Length==1;
  var library=Card("已安装扩展",selected==null?178:selected.manifest.kind=="bridge"||generated?348:300,true);
  if(selected==null){
   Description(library,"导入 ZIP 或从随附示例开始。",55);
   At(library,"安装邮箱扩展",20,101,()=>StartConnectorBinding("mail"),true,122);
   At(library,"安装 QQ 扩展",152,101,()=>StartConnectorBinding("qq"),false,122);
   return;
  }
  var list=LibraryList(library,"已安装的扩展",20,57,180,213,34);
  list.Items.AddRange(installed.Select(item=>(object)item.manifest.name).ToArray());
  list.SelectedIndex=Array.IndexOf(installed,selected);
  list.SelectedIndexChanged+=(_,__)=>{
   if(list.SelectedIndex<0)return;
   extensionId=installed[list.SelectedIndex].manifest.id;Render();
  };
  const int left=219;
  var manifest=selected.manifest;
  ExtensionLabel(library,manifest.name,left,57,30,13,true);
  ExtensionLabel(library,(manifest.kind=="bridge"?"本机连接":"行为包")+"  ·  v"+manifest.version+"  ·  "+manifest.author,left,89,22,8.5f);
  ExtensionLabel(library,manifest.description,left,114,48,9);
  var enabled=Toggle(library,"已启用",selected.enabled,left,168,92);
  var automatic=Toggle(library,manifest.id=="so1lab.mines"?"空闲开局":"自动回应",selected.automatic,left+95,168,100);
  var shortcut=Toggle(library,"桌面快捷入口",selected.pinned,left+200,168,139);
  shortcut.Enabled=HasShortcut(selected);
  var apply=At(library,"保存设置",left,206,()=>{},true,96);
  apply.Click+=async (_,__)=>{
   apply.Enabled=false;
   await Exchange(new ControlRequest{action="extension_options",id=manifest.id,flag=enabled.Checked,enabled=automatic.Checked,value=shortcut.Checked?1:0},true);
   if(!apply.IsDisposed)apply.Enabled=true;
  };
  var trial=At(library,manifest.id=="so1lab.mines"?"开/关局":"试用",left+105,206,()=>Send("extension_test",manifest.id),false,77);
  trial.Enabled=selected.enabled&&(manifest.rules??new ExtensionRule[0]).Length>0;
  At(library,"卸载",left+190,206,()=>RemoveExtension(manifest),false,77);
  At(library,"执行记录",left+276,206,()=>{if(extensionRecords!=null)stack.ScrollControlIntoView(extensionRecords.Parent);},false,82);
  if(generated)At(library,"查看台词与导出",left,299,()=>ExportLocalBehavior(manifest),false,150);
  extensionHealth=ExtensionLabel(library,"",left,244,22,9,true);
  extensionStatus=ExtensionLabel(library,"",left,266,23,9);
  if(manifest.kind=="bridge"){
   if(manifest.id=="so1lab.dsh"){
    At(library,selected.paired?"重新配对 DSH":"配对 DSH",left,299,PairHarness,true,124).Enabled=selected.enabled&&selected.automatic;
    At(library,"撤销配对",left+134,299,()=>Send("extension_revoke",manifest.id),false,102).Enabled=selected.paired;
    if(manifest.permissions.Contains("agent.delegate")){
     harnessPolicy=At(library,"自动委派…",left+246,299,ChangeHarnessPolicy,false,112);
     harnessPolicy.Enabled=false;
    }
   }else if(selected.managedBinding)
    At(library,selected.accountBound?"管理账号绑定":"绑定账号",left,299,()=>OpenConnectorBinding(manifest.id),false,124);
   else {
    var pair=At(library,"连接外部程序",left,299,()=>{extensionTab=2;Render();},false,124);
    pair.Enabled=selected.enabled;
   }
  }
  if(CapabilitiesListed.Any(item=>item.provider==manifest.id))CapabilityPage(manifest.id);
  ExtensionPermissions(selected);
  ExtensionHistory(selected.manifest.id);
 }

 void ChangeHarnessPolicy(){
  var item=SelectedExtension;
  if(item==null||item.manifest.id!="so1lab.dsh"||string.IsNullOrEmpty(item.delegateLease))return;
  bool enable=!item.delegateAuto;
  if(enable&&MessageBox.Show(this,"仅限当前角色和本次 DSH 连接。\n\n桌伴判断为独立的公共主题写作、对比或规划请求时，会把你本条消息原文交给关联的 DSH 会话。识别可能有误，请勿输入隐私。整理附带材料和修改旧稿仍会单独询问。改稿会一并发送原要求、已采用的修改意见和选定的正文。\n\n建议使用专用空白会话。不会授予操作权限，断开或换角色后恢复逐次确认。","允许本次连接自动委派？",MessageBoxButtons.OKCancel,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.OK)return;
  Send("extension_delegate",item.manifest.id,extra:item.delegateLease,flag:enable);
 }

 static bool HasShortcut(ExtensionView entry){
  return (entry.manifest.rules??new ExtensionRule[0]).Any(rule=>rule.on=="command.invoked");
 }

 Label ExtensionLabel(Panel card,string text,int x,int y,int height,float size,bool bold=false){
  var label=Place(card,TextLabel(text,size,bold,bold?Ink:Muted),x,y,card.Width-x-21,height);
  label.Anchor=AnchorStyles.Top|AnchorStyles.Right|AnchorStyles.Left;return label;
 }

 void ExportLocalBehavior(ExtensionManifest manifest){
  var rule=manifest.rules[0];
  if(MessageBox.Show(this,manifest.description+"\n\n「"+rule.bubble+"」\n\n仅导出行为清单和台词。要另存为 ZIP 吗？",
    manifest.name,MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
  using(var dialog=new SaveFileDialog{Filter="行为扩展包 (*.zip)|*.zip",OverwritePrompt=false,FileName=manifest.id+".zip",DefaultExt="zip",RestoreDirectory=true}){
   if(dialog.ShowDialog(this)!=DialogResult.OK)return;
   try{
    using(var buffer=new MemoryStream()){
     using(var zip=new System.IO.Compression.ZipArchive(buffer,System.IO.Compression.ZipArchiveMode.Create,true))
     using(var stream=zip.CreateEntry("manifest.json").Open()){
      var data=Encoding.UTF8.GetBytes(new JavaScriptSerializer().Serialize(manifest));
      stream.Write(data,0,data.Length);
     }
     using(var file=new FileStream(dialog.FileName,FileMode.CreateNew,FileAccess.Write))buffer.WriteTo(file);
    }
    SetFeedback("已保存扩展包。",false);
   }catch(Exception){SetFeedback("无法创建扩展包，请换一个未使用的文件名。",true);}
  }
 }
 void ExtensionPermissions(ExtensionView entry){
  var m=entry.manifest;
  var card=Card("权限与事件",237);
  Description(card,"授权在安装预览中确认，更新时会重新显示变更。",45);
  ExtensionLabel(card,Permissions(m.permissions),20,78,33,9,true);
  ExtensionLabel(card,"行为触发　"+Values((m.rules??new ExtensionRule[0]).Select(rule=>rule.on).Distinct().ToArray()),20,118,27,9);
  ExtensionLabel(card,"API 订阅　"+Values(m.subscriptions),20,149,29,9);
  ExtensionLabel(card,"API 发布　"+Values(m.publishes),20,182,29,9);
 }

 void ExtensionSamples(){
  var mines=Card("桌伴扫雷",146,true);
  Description(mines,"桌伴自己读盘、选格，踩雷后会弹飞。每次一局，可随时按 Esc 收起。",48);
  At(mines,"查看并安装",20,87,()=>InspectAndInstall(new ControlRequest{action="extension_inspect",id="mines"}),true,122);
  var dsh=Card("DeepSeek Harness",151,true);
  Description(dsh,"连接 dsh-so1mate 插件，接收任务提醒、回复普通选项。操作授权仍在 DSH 完成。",49);
  At(dsh,"查看并安装",20,88,()=>InspectAndInstall(new ControlRequest{action="extension_inspect",id="dsh"}),true,121);
  var qq=Card("QQ 机器人",151,true);
  Description(qq,"接收官方机器人通知，可开启桌面提醒，也可以先用本机模拟通知试用。",49);
  At(qq,"查看并安装",20,88,()=>InspectAndInstall(new ControlRequest{action="extension_inspect",id="qq"}),true,121);
  At(qq,"绑定账号",150,88,()=>StartConnectorBinding("qq"),false,100);
  var mail=Card("邮箱未读查询",151);
  Description(mail,"让桌宠在获得授权后检查 IMAP 收件箱的未读数，支持离线试用。",49);
  At(mail,"查看并安装",20,88,()=>InspectAndInstall(new ControlRequest{action="extension_inspect",id="mail"}),true,121);
  At(mail,"绑定账号",150,88,()=>StartConnectorBinding("mail"),false,100);
  var focus=Card("专注结束",141);
  Description(focus,"结束专注时，大肥鱼会抬头并给你一条休息提醒。",49);
  At(focus,"查看并安装",20,88,()=>InspectAndInstall(new ControlRequest{action="extension_inspect",id="focus"}),true,121);
  var timer=Card("外部番茄钟",151);
  Description(timer,"外部计时器到点后，通过本机接口发送事件，大肥鱼会做出回应。",49);
  At(timer,"查看并安装",20,88,()=>InspectAndInstall(new ControlRequest{action="extension_inspect",id="timer"}),true,121);
  At(timer,"打开示例目录",150,88,OpenExtensionExamples,false,130);
  var tool=Card("本机能力示例",151);
  Description(tool,"让桌宠主动请求独立程序读取本机时间，验证授权和调用回执。",49);
  At(tool,"查看并安装",20,88,()=>InspectAndInstall(new ControlRequest{action="extension_inspect",id="tool"}),true,121);
  var agent=Card("智能体桌宠接口",151);
  Description(agent,"通过 MCP 让本机智能体读取角色状态、请求动作与表情，并查询回执。",49);
  At(agent,"查看并安装",20,88,()=>InspectAndInstall(new ControlRequest{action="extension_inspect",id="agent"}),true,121);
  At(agent,"打开示例目录",150,88,OpenExtensionExamples,false,130);
 }

 void ExtensionDeveloper(){
  var card=Card("Windows 本机 API",135,true);
  extensionApi=Description(card,state.extensionApiStatus,47);
  At(card,"打开示例目录",20,83,OpenExtensionExamples,false,126);
  var bridge=InstalledExtensions.Where(item=>item.manifest.kind=="bridge").ToArray();
  var selected=bridge.FirstOrDefault(item=>item.manifest.id==extensionId)??bridge.FirstOrDefault();
  var connection=Card("连接扩展",selected==null?128:198);
  if(selected==null){
   Description(connection,"安装并启用本机连接包后，可在这里导出配对文件。");
   At(connection,"浏览示例",20,79,()=>{extensionTab=1;Render();});
  }else{
   extensionId=selected.manifest.id;
   var choice=Choice(connection,"本机连接包",20,48,224,bridge.Select(item=>item.manifest.name),null);
   choice.SelectedIndex=Array.IndexOf(bridge,selected);
   choice.SelectionChangeCommitted+=(_,__)=>{extensionId=bridge[choice.SelectedIndex].manifest.id;Render();};
   if(selected.accountBound){
    At(connection,"管理账号绑定",20,112,()=>OpenConnectorBinding(selected.manifest.id),true,124).Enabled=selected.managedBinding;
    extensionStatus=Description(connection,"账号绑定由桌宠管理。",156);
   }else{
    At(connection,"导出配对文件",20,112,()=>ExportExtensionPairing(selected.manifest),true,124).Enabled=selected.enabled;
    At(connection,"撤销配对",153,112,()=>Send("extension_revoke",selected.manifest.id),false,101).Enabled=selected.paired;
    extensionStatus=Description(connection,selected.paired?"已配对，重新导出会替换原配对。":"启用后可导出配对文件，交给外部程序。",156);
   }
  }
  ExtensionHistory(selected==null?null:selected.manifest.id);
 }

 void ExtensionHistory(string id){
  var card=Card("扩展执行记录",220);
  extensionRecords=LibraryList(card,"扩展执行记录",20,53,card.Width-41,108,26);
  extensionRecords.Anchor=AnchorStyles.Top|AnchorStyles.Left|AnchorStyles.Right;
  extensionRecords.Tag=id;
  extensionLogDetail=Description(card,"",169,31);
  extensionRecords.SelectedIndexChanged+=(_,__)=>{
   int row=extensionRecords.SelectedIndex;
   extensionLogDetail.Text=row>=0&&row<extensionRecordItems.Length?extensionRecordItems[row].detail:"暂无执行记录。";
  };
 }

 void UpdateExtensionUI(){
  UpdateCapabilityUI();
  if(extensionApi!=null)extensionApi.Text=state.extensionApiStatus;
  if(extensionStatus!=null&&extensionTab==0&&SelectedExtension!=null){
   var item=SelectedExtension;
   extensionHealth.Text=!item.enabled?"已停用":item.manifest.id=="so1lab.mines"?(item.automatic?"空闲时可开局 · 至少间隔 20 分钟":"仅手动开局 · 选格和点评由桌伴完成"):item.manifest.id=="so1lab.dsh"?
    (!item.automatic?"请开启自动回应再连接":!item.manifest.permissions.Contains("agent.delegate")?"旧版连接包 · 请从浏览扩展更新":!item.paired?"待配对 · 先点下方配对 DSH":!item.agentOnline?"已配对 · 请在 DSH 关联当前会话":
     string.IsNullOrEmpty(item.delegateLease)?"已连接 · 等待委派通道":
     (item.agentRevision?"可读稿和改稿":"仅新任务")+(item.delegateAuto?" · 新任务可自动委派":" · 逐次确认")):
    item.managedBinding?(item.accountBound?"已绑定账号":"等待绑定账号"):
    item.manifest.kind=="bridge"?(item.paired?"已配对":"等待配对"):"已启用";
   extensionStatus.Text=string.IsNullOrWhiteSpace(item.lastStatus)?"暂无行为记录":item.lastStatus+"  ·  "+item.lastDetail;
   if(harnessPolicy!=null&&!harnessPolicy.IsDisposed){
    harnessPolicy.Enabled=!string.IsNullOrEmpty(item.delegateLease);
    harnessPolicy.Text=item.delegateAuto?"恢复逐次确认":"自动委派…";
   }
  }
  if(extensionRecords==null)return;
  var records=(state.extensionActivity??new ExtensionActivity[0]).Where(item=>extensionRecords.Tag==null||
    item.pluginId==Convert.ToString(extensionRecords.Tag)).Take(32).ToArray();
  string stamp=string.Join("\n",records.Select(record=>record.id+"|"+record.status));
  if(stamp==extensionLogStamp)return;
  int old=extensionRecords.SelectedIndex;
  string oldId=old>=0&&old<extensionRecordItems.Length?extensionRecordItems[old].id:null;
  extensionRecordItems=records;extensionLogStamp=stamp;
  extensionRecords.BeginUpdate();
  extensionRecords.Items.Clear();
  extensionRecords.Items.AddRange(records.Select(item=>(object)(item.time+"    "+item.status+"    "+item.topic)).ToArray());
  if(records.Length>0)extensionRecords.SelectedIndex=Math.Max(0,Array.FindIndex(records,item=>item.id==oldId));
  else extensionLogDetail.Text="暂无执行记录。";
  extensionRecords.EndUpdate();
 }

 async Task<T> ExtensionRequest<T>(ControlRequest request) where T:class {
  await transport.WaitAsync();
  try {return await Task.Run(()=>NativePipe.Request<T>(pipe,request));}
  catch(IOException){SetFeedback("扩展连接暂时中断。",true);}
  catch(TimeoutException){SetFeedback("扩展服务正在初始化。",true);}
  catch(InvalidOperationException){SetFeedback("无法读取扩展数据。",true);}
  finally{transport.Release();}
  return null;
 }

 void PickExtension(){
  using(var picker=new OpenFileDialog{Filter="桌宠扩展 ZIP (*.zip)|*.zip",CheckFileExists=true,Multiselect=false}){
   if(picker.ShowDialog(this)==DialogResult.OK)
    InspectAndInstall(new ControlRequest{action="extension_inspect",text=picker.FileName});
  }
 }

 async void InspectAndInstall(ControlRequest request,bool bind=false){
  var preview=await ExtensionRequest<ExtensionInspection>(request);
  if(preview==null||IsDisposed)return;
  if(preview.manifest==null){SetFeedback(preview.error??"无法读取扩展包。",true);return;}
  var m=preview.manifest;
  bool update=!string.IsNullOrEmpty(preview.previousVersion);
  var text=m.name+"  ·  v"+m.version+"\n"+m.id+"  ·  "+m.author+"  ·  "+m.license+"\n\n"+m.description+
   "\n\n"+Permissions(m.permissions)+"\n订阅　"+Values(m.subscriptions)+"\n发布　"+Values(m.publishes);
  if(m.tools!=null&&m.tools.Length>0)text+="\n能力　"+Values(m.tools.Select(tool=>tool.name).ToArray())+"\n安装后可以逐项授权。";
  if(update)text+="\n\n更新自 v"+preview.previousVersion+"，现有配对会撤销。\n新增权限　"+Values(preview.addedPermissions)+
   "\n新增订阅　"+Values(preview.addedSubscriptions)+"\n新增发布　"+Values(preview.addedPublishes);
  else text+=request.id=="mines"?"\n\n安装并启用后点「扫雷」开局，也可以固定到右键扩展。已开启 AI 时会发送可见棋局和角色风格用于选格和短评。":request.id=="dsh"?"\n\n安装并启用后，点击「配对 DSH」授权连接。":"\n\n安装后可在「已安装」页启用。";
  if(MessageBox.Show(this,text,update?"确认扩展更新":"确认安装扩展",MessageBoxButtons.OKCancel,MessageBoxIcon.Information,
      MessageBoxDefaultButton.Button2)!=DialogResult.OK)return;
  bool keepEnabled=update&&InstalledExtensions.Any(item=>item.manifest.id==m.id&&item.enabled);
  var answer=await Exchange(new ControlRequest{action="extension_install",id=preview.ticket,flag=keepEnabled||bind||request.id=="dsh"||request.id=="mines"},false);
  if(answer!=null&&answer.ok&&!IsDisposed){
   extensionId=m.id;OpenExtensionTab(0);
   if(bind)OpenConnectorBinding(m.id);
  }
 }

 async void RemoveExtension(ExtensionManifest manifest){
  if(MessageBox.Show(this,"卸载「"+manifest.name+"」并撤销它的本机配对？","卸载扩展",
      MessageBoxButtons.OKCancel,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.OK)return;
  await Exchange(new ControlRequest{action="extension_remove",id=manifest.id},true);
 }

 async void PairHarness(){
  if(MessageBox.Show(this,"允许本机 dsh-so1mate 提醒任务、展示简短回信和接收选项？\n配对文件仅保存在当前 Windows 用户目录。重新配对会撤销旧连接。\n\n下一步在 DSH 说「将本次会话连接到守一桌伴」。",
   "连接 DeepSeek Harness",MessageBoxButtons.OKCancel,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.OK)return;
  const string id="so1lab.dsh";
  var p=await ExtensionRequest<ExtensionPairing>(new ControlRequest{action="extension_pair",id=id});
  if(p==null||string.IsNullOrEmpty(p.token)){if(!IsDisposed)SetFeedback(p==null?"连接中断。":p.error,true);return;}
  string dir=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"So1Mate","Bridges");
  string file=Path.Combine(dir,"dsh.json"),tmp=Path.Combine(dir,Guid.NewGuid().ToString("N")+".tmp");
  bool saved=false;
  try{
   Directory.CreateDirectory(dir);
   var data=new JavaScriptSerializer().Serialize(new{p.pipe,p.pluginId,p.token,p.apiVersion});
   File.WriteAllText(tmp,data,new UTF8Encoding(false));
   if(File.Exists(file))File.Replace(tmp,file,null);else File.Move(tmp,file);
   saved=true;
  }catch(Exception error){
   if(!(error is IOException||error is UnauthorizedAccessException))throw;
   try{File.Delete(tmp);}catch(IOException){}catch(UnauthorizedAccessException){}
  }
  if(!saved){
   await Exchange(new ControlRequest{action="extension_revoke",id=id},true);
   if(!IsDisposed)SetFeedback("无法保存 DSH 配对，已撤销本次连接。",true);
   return;
  }
  if(!IsDisposed){await Exchange(new ControlRequest{action="snapshot"},true);SetFeedback("配对已保存，请在 DSH 说「将本次会话连接到守一桌伴」。");}
 }

 async void ExportExtensionPairing(ExtensionManifest manifest){
  using(var picker=new SaveFileDialog{Filter="本机配对文件 (*.json)|*.json",FileName=manifest.id+".pairing.json",OverwritePrompt=true}){
   if(picker.ShowDialog(this)!=DialogResult.OK)return;
   var pairing=await ExtensionRequest<ExtensionPairing>(new ControlRequest{action="extension_pair",id=manifest.id});
   if(pairing==null)return;
   if(string.IsNullOrEmpty(pairing.token)){if(!IsDisposed)SetFeedback(pairing.error??"配对暂未完成。",true);return;}
   bool saved;
   try{
    var serializer=new JavaScriptSerializer();
    File.WriteAllText(picker.FileName,serializer.Serialize(new{pairing.pipe,pairing.pluginId,pairing.token,pairing.apiVersion}),new UTF8Encoding(false));
    saved=true;
   }catch(Exception error){
    if(!(error is IOException||error is UnauthorizedAccessException))throw;
    saved=false;
   }
   if(saved){
    if(!IsDisposed){await Exchange(new ControlRequest{action="snapshot"},true);SetFeedback("配对文件已保存。");}
   }else{
    await Exchange(new ControlRequest{action="extension_revoke",id=manifest.id},true);
    if(!IsDisposed)SetFeedback("无法保存配对文件，这次配对已经撤销。",true);
   }
  }
 }

 void OpenExtensionExamples(){
  string path=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"So1Mate_Data","StreamingAssets","MoriExtensions");
  try {Process.Start(new ProcessStartInfo(path){UseShellExecute=true});}
  catch(System.ComponentModel.Win32Exception){SetFeedback("未找到随程序安装的扩展示例。",true);}
 }

 static string Values(string[] values){return values==null||values.Length==0?"无":string.Join("、",values);}
 static string Permissions(string[] permissions){
  return permissions==null||permissions.Length==0?"无需公共 API 权限":"允许　"+string.Join("、",permissions.Select(PermissionName));
 }
 static string PermissionName(string permission){
  switch(permission){
   case "perception.read":return "读取桌面环境摘要";
   case "pet.read":return "读取桌宠状态";
   case "events.read":return "订阅声明的事件";
   case "events.publish":return "发布自己的事件";
   case "pet.present":return "请求桌宠表现";
   case "tools.provide":return "提供桌宠可调用的能力";
   case "agent.notify":return "发送任务状态提醒";
   case "agent.choice":return "接收普通选项的点击结果";
   case "agent.report":return "显示简短回信";
   case "agent.delegate":return "接收委托的单条消息并回传文字结果";
   default:return permission;
  }
 }
}
