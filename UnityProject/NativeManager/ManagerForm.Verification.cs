using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;

internal sealed partial class ManagerForm {
 [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern IntPtr FindWindow(string className,string title);
 [DllImport("user32.dll")] static extern bool PostMessage(IntPtr window,int message,IntPtr wParam,IntPtr lParam);
 async Task VerifyWindow(string path) {
  Directory.CreateDirectory(path);
  string report=Path.Combine(path,"ui-result.txt");
  try {
   await Until(()=>state!=null,"Initial state");
   if(Environment.GetEnvironmentVariable("MORI_RELATION_CARD_QA")=="1"){
    Size=MinimumSize;memoryTab=0;OpenPage(MemoryPage);
    await Task.Delay(350);VerifyPageFits();
    var name=RoleControls().OfType<TextBox>().Single(c=>c.AccessibleName=="角色名字");
    var self=RoleControls().OfType<TextBox>().Single(c=>c.AccessibleName=="角色自述");
    name.Text="小泡";self.Text="调皮又抽象，累了会拒绝继续表演。";
    ClickOnPage("保存性格");
    await Until(()=>state.persona.name=="小泡"&&state.persona.selfDescription==self.Text,"Saved editable self-description");
    ClickOnPage("试一句");
    await Until(()=>state.personaTrial!=null&&!state.personaTrial.pending&&!string.IsNullOrEmpty(state.personaTrial.text),"Trial result");
    CaptureManagerClient(path,"persona-settings.png");
    ClickOnPage("记忆与知识");
    var fixture=Path.Combine(path,"操作手册.md");File.WriteAllText(fixture,"恢复窗沿停靠：点右键菜单里的坐窗边。");
    await ImportKnowledgePath(fixture);
    await Until(()=>state.knowledge.Any(item=>item.name=="操作手册.md"),"Imported document appears in knowledge list");
    VerifyPageFits();
    CaptureManagerClient(path,"knowledge-library.png");
    await Exchange(new Mori.ControlRequest{action="chat",text="怎么恢复窗沿停靠？"},false);
    await Until(()=>state.chat.Contains("来源 · 操作手册.md"),"Grounded local answer");
    File.WriteAllText(report,"PASS: name, self-description, trial, Markdown import and sourced answer.");
    Close();return;
   }
   if(Environment.GetEnvironmentVariable("MORI_QUESTION_QA")=="1"){
    OpenPage("聊天");Size=MinimumSize;
    await Exchange(new Mori.ControlRequest{action="chat",text="陪我聊聊"},false);
    await Until(()=>state.question!=null&&!string.IsNullOrEmpty(state.question.id),"Question received");
    var id=state.question.id;VerifyPageFits();
    ClickOnPage("轻松聊聊");
    await Until(()=>chatFeed.Text.Contains("今天有什么想跟我分享")&&(state.question==null||string.IsNullOrEmpty(state.question.id)),"Answer synced");
    var stale=await Exchange(new Mori.ControlRequest{action="question_answer",id=id,extra="second"},false);
    if(stale==null||stale.ok)throw new InvalidOperationException("Duplicate accepted");
    File.WriteAllText(report,"PASS: visible management choice, shared transcript and stale answer rejection.");Close();return;
   }
   if(Environment.GetEnvironmentVariable("SO1PET_USAGE_CHART_QA")=="1"){
    Size=MinimumSize;OpenPage("AI 与连接");ClickOnPage("算力用量");
    await Until(()=>RoleControls().Any(c=>c.Text=="今天已确认 920 Token"),"Seeded usage summary");
    await Task.Delay(250);VerifyPageFits();
    CaptureManagerClient(path,"usage-chart.png");
    var controls=RoleControls();
    if(!controls.Any(c=>c is UsageTrend)||!controls.Any(c=>c.Text.Contains("1 次请求用量未知"))||
       controls.Any(c=>c is ListBox))
     throw new InvalidOperationException("Unexpected usage chart layout: "+string.Join(" | ",controls.Select(c=>c.GetType().Name+" "+c.Text)));
    File.WriteAllText(report,"PASS: seven-day chart, summary, unknown receipt and minimum size.");
    Close();return;
   }
   if(Environment.GetEnvironmentVariable("SO1PET_KEY_STATUS_QA")=="1"){
    OpenPage("AI 与连接");ClickOnPage("自定义兼容服务");
    var keyField=RoleControls().OfType<TextBox>().Single(c=>c.AccessibleName=="API 密钥");
    var address=RoleControls().OfType<TextBox>().Single(c=>c.AccessibleName=="API Base URL");
    var model=RoleControls().OfType<ComboBox>().Single(c=>c.AccessibleName=="模型 ID");
    address.Text="http://127.0.0.1:1/qa-"+Guid.NewGuid().ToString("N");
    model.Text="key-status-fixture";
    try{
     await Until(()=>keyField.Controls.OfType<Label>().Any(c=>c.Visible&&c.Text=="未填写 API 密钥"),"Empty key state");
     keyField.Text=Guid.NewGuid().ToString("N");
     if(!keyField.UseSystemPasswordChar||keyField.AccessibleDescription!="新密钥尚未保存")
      throw new InvalidOperationException("Credential draft state is missing.");
     ClickOnPage("保存设置");
     await Until(()=>state.hasKey&&keyField.TextLength==0&&keyField.Controls.OfType<Label>().Any(c=>c.Visible&&c.Text=="●●●●  已保存"),"Saved key indicator");
     CaptureManagerClient(path,"api-key-status.png");
     ClickOnPage("Ollama 本机");ClickOnPage("自定义兼容服务");
     await Until(()=>keyField.AccessibleDescription=="已保存 · 输入新密钥可替换","Key state after switching provider");
    }finally{
     if(state.settings.connection.baseUrl==address.Text&&state.hasKey)
      Request(new Mori.ControlRequest{action="model_key_remove"});
    }
    File.WriteAllText(report,"PASS: blank, masked draft, saved indicator and provider switching.");
    Close();return;
   }
   if(Environment.GetEnvironmentVariable("SO1PET_FANGZHOU_QA")=="1"){
    Size=MinimumSize;OpenPage("AI 与连接");
    await Task.Delay(250);VerifyPageFits();
    ClickOnPage("智算方舟");
    var address=RoleControls().OfType<TextBox>().Single(c=>c.AccessibleName=="API Base URL");
    var model=RoleControls().OfType<ComboBox>().Single(c=>c.AccessibleName=="模型 ID");
    if(address.Text!=Mori.ModelEndpoint.Fangzhou||!address.ReadOnly||model.Text!=Mori.ModelEndpoint.FangzhouDefaultModel)
     throw new InvalidOperationException("Fangzhou preset fields were not populated.");
    var expected=new[]{"DeepSeek-V4.1-Flash","DeepSeek-V4-Flash","DeepSeek-V4-Pro","GLM-5.3","GLM-5.3-Flash"};
    if(!model.Items.Cast<string>().SequenceEqual(expected))
     throw new InvalidOperationException("The Fangzhou catalog is incomplete.");
    model.SelectedItem="GLM-5.3-Flash";
    ClickOnPage("保存设置");
    await Until(()=>state.settings.connection.provider=="fangzhou"&&state.settings.connection.model=="GLM-5.3-Flash","Selected Fangzhou model saved");
    if(!state.hasKey){
     var noKey=await Exchange(new Mori.ControlRequest{action="model_test"},false);
     if(noKey==null||noKey.ok||!noKey.notice.Contains("Token Plan"))throw new InvalidOperationException("Missing key was not detected.");
    }
    CaptureManagerClient(path,"fangzhou-preset.png");
    File.WriteAllText(report,"PASS: Fangzhou fields and saved provider.");
    Close();return;
   }
   if(Environment.GetEnvironmentVariable("SO1PET_FEED_OWNER_QA")=="1"){
    OpenPage("AI 与连接");
    var model=RoleControls().OfType<ComboBox>().Single(c=>c.AccessibleName=="模型 ID");
    model.Text="draft-for-feed-test";
    var offer=RoleControls().OfType<Button>().Single(button=>button.Text=="查看套餐 ›");
    stack.ScrollControlIntoView(offer.Parent);
    await Task.Delay(200);
    CaptureManagerClient(path,"ai-recommendation.png");
    for(int i=0;i<2;i++){
     BeginInvoke(new Action(()=>ClickOnPage("查看套餐 ›")));
     await Until(()=>OwnedForms.Any(form=>form.Visible&&form.Text=="投喂大肥鱼"),"Feed popup has the settings window as owner");
     var popup=OwnedForms.Single(form=>form.Visible&&form.Text=="投喂大肥鱼");
     if(i==0)((Button)popup.CancelButton).PerformClick();else popup.Close();
     await Until(()=>Visible&&Enabled&&OwnedForms.All(form=>!form.Visible),"Settings stays open after closing the popup");
     if(page!="AI 与连接"||model.IsDisposed||model.Text!="draft-for-feed-test")
      throw new InvalidOperationException("Closing the popup changed the settings page or draft.");
    }
    File.WriteAllText(report,"PASS: both Close button and title-bar close preserve AI settings and unsaved input.");
    Close();return;
   }
   if(Environment.GetEnvironmentVariable("MORI_SOURCE_DROP_QA")=="1"){
    chatTab=0;OpenPage("聊天");Size=MinimumSize;
    await Task.Delay(350);VerifyPageFits();
    var target=stack.Controls.Cast<Control>().Single(control=>control.AccessibleName=="拖放文件到聊天草稿");
    var fixture=Path.Combine(path,"投递测试.txt");File.WriteAllText(fixture,"守一桌伴感知测试。");
    var data=new DataObject(DataFormats.FileDrop,new[]{fixture});
    var args=new DragEventArgs(data,0,0,0,DragDropEffects.Copy,DragDropEffects.Copy);
    CaptureManagerClient(path,"media-and-drop.png");
    typeof(Control).GetMethod("OnDragDrop",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).Invoke(target,new object[]{args});
    await Until(()=>draftFiles.Count==1,"Dropped file reaches chat draft");
    if(page!="聊天"||draftFiles[0].excerpt!="守一桌伴感知测试。")
     throw new InvalidOperationException("Drop was not staged correctly.");
    File.WriteAllText(report,"PASS: managed drop opens chat and stages the file without sending.");
    Close();return;
   }
   if(Environment.GetEnvironmentVariable("MORI_COMPOSER_QA")=="1"){
    OpenPage("聊天");Size=MinimumSize;await Task.Delay(200);VerifyPageFits();
    Func<TextBox> editor=()=>RoleControls().OfType<TextBox>().Single(c=>c.AccessibleName=="聊天输入");
    if(editor().Height<90)throw new InvalidOperationException("Composer too short");
    var fixture=Path.Combine(path,"提纲.md");
    File.WriteAllText(fixture,"周五要讨论尾巴动作。");
    var data=new DataObject(DataFormats.FileDrop,new[]{fixture});
    var args=new DragEventArgs(data,0,0,0,DragDropEffects.Copy,DragDropEffects.Copy);
    typeof(Control).GetMethod("OnDragDrop",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).Invoke(editor(),new object[]{args});
    await Until(()=>draftFiles.Count==1,"Dropped file loaded");
    ClickOnPage("桌面气泡");ClickOnPage("对话记录");
    if(draftFiles[0].excerpt!="周五要讨论尾巴动作。")throw new InvalidOperationException("Lost file content");
    var minimum=editor().Height;Size=new Size(1150,820);await Task.Delay(150);
    if(editor().Height<=minimum)throw new InvalidOperationException("Editor did not grow");
    editor().Text="这份提纲里提到了什么？";CaptureManagerClient(path,"chat-composer.png");
    sendChat.PerformClick();
    await Until(()=>chatFeed.Text.Contains("周五要讨论尾巴动作")&&draftFiles.Count==0,"Attachment was delivered to local reader");
    File.WriteAllText(report,"PASS: dropped Markdown content, retained attachment across tabs, responsive input, send and local preview.");Close();return;
   }
   string fields=Environment.GetEnvironmentVariable("MORI_FIELDS_QA");
   if(fields=="1"||fields=="offscreen"){
    int views=0;
    foreach(var size in new[]{Size,MinimumSize,new Size(1280,850)}){
     Size=size;
     foreach(var target in Pages){
      int count=target==RolePage?5:target==MemoryPage?4:target==AbilitiesPage?4:target=="动作与行为"?3:target=="聊天"||target=="AI 与连接"?2:1;
      for(int index=0;index<count;index++){
       if(target==RolePage)roleTab=index;
       if(target==MemoryPage)memoryTab=index;
       if(target=="聊天")chatTab=index;
       if(target=="动作与行为")actionTab=index;
       if(target==AbilitiesPage)capabilityTab=index;
       if(target=="AI 与连接")aiTab=index;
       int variants=target==AbilitiesPage&&index==1?4:target==AbilitiesPage&&index==0?10:1;
       for(int sub=0;sub<variants;sub++){
        hubDetail=target==AbilitiesPage&&index==0?sub-1:-1;
        if(hubDetail==7)continue; // Voice has its own tab.
        extensionTab=index==1?sub:0;
        page=target;stack.AutoScrollPosition=Point.Empty;Render();
        await Task.Delay(100);VerifyNavigationFits();VerifyPageFits();
        foreach(Control card in stack.Controls)VerifyCardLayout(card);
        string name=Width+"-"+target+"-"+index+(sub>0?"-"+sub:"");
        CaptureManagerClient(path,name+".png");views++;
        await VerifyPageBottom(path,name);
        if(target=="聊天"&&index==0)VerifyChatRefresh();
       }
      }
     }
    }
    Size=MinimumSize;OpenComputerAbilities();
    await Task.Delay(120);
    if(stack.VerticalScroll.Visible)throw new InvalidOperationException("Hub not visible in one screen");
    for(int i=0;i<8;i++){
     ClickOnPage(hubNames[i]);await Task.Delay(45);
     if(i==7){
      if(!InVoice)throw new InvalidOperationException("Voice tile");
      var volume=RoleControls().OfType<ComboBox>().Single(c=>c.AccessibleName=="音量");
      foreach(var option in volume.Items)
       if(TextRenderer.MeasureText(option.ToString(),volume.Font).Width+SystemInformation.VerticalScrollBarWidth+16>volume.Width)
        throw new InvalidOperationException("Volume text clipped");
      hubTabs[0].PerformClick();continue;
     }
     if(hubDetail!=i||!hubBack.Visible)throw new InvalidOperationException("Tile "+i);
     if(i==5){ClickOnPage("打开演示");hubBack.PerformClick();if(hubDetail!=5)throw new InvalidOperationException("Demo return");}
     stack.AutoScrollPosition=new Point(0,stack.DisplayRectangle.Height);
     hubBack.PerformClick();
     if(hubDetail!=-1||stack.AutoScrollPosition.Y!=0)throw new InvalidOperationException("Back "+i);
    }
    hubTabs[3].PerformClick();
    var manage=RoleControls().OfType<Button>().Single(c=>c.AccessibleName=="管理文件管理");
    manage.PerformClick();hubBack.PerformClick();
    if(capabilityTab!=3)throw new InvalidOperationException("Permission return");
    // Test synthetic data in the view only. Never persist it or start a device.
    var previousOperations=state.settings.desktopOperations;
    var previousFolder=state.capabilityFolder;
    var longPath="N:\\示例目录\\"+new string('长',112);
    try{
     state.settings.desktopOperations=new Mori.DesktopOperationSettings{
      folderPath=longPath,apps=new System.Collections.Generic.List<Mori.DesktopAppAuthorization>{
       new Mori.DesktopAppAuthorization{id="sample",name="我的示例应用",path=longPath},new Mori.DesktopAppAuthorization{id="sample2",name="第二个应用",path="sample.exe",enabled=true}}};
     state.capabilityFolder=new Mori.CapabilityFolder{path=longPath};
     foreach(int item in new[]{5,6}){
      ShowHub(0,item);VerifyPageFits();
      foreach(Control panel in stack.Controls)VerifyCardLayout(panel);
      if(!RoleControls().Any(c=>feedbackTip.GetToolTip(c)==longPath))throw new InvalidOperationException("Missing path tooltip");
      CaptureManagerClient(path,"long-path-"+item+".png");
      if(item==6){
       var appList=RoleControls().OfType<ListBox>().Single(c=>c.AccessibleName=="已添加的应用");
       appList.SelectedIndex=1;
       if(!RoleControls().Any(c=>feedbackTip.GetToolTip(c)=="sample.exe"))throw new InvalidOperationException("App selection");
      }
     }
    }finally{state.settings.desktopOperations=previousOperations;state.capabilityFolder=previousFolder;}
    hubTabs[0].PerformClick();ClickOnPage("屏幕视觉");
    string saved=managementChatDraft;
    managementChatDraft="保留草稿";ClickOnPage("看全屏");
    if(page!="聊天"||!managementChatDraft.StartsWith("保留草稿")||!managementChatDraft.Contains("看全屏"))throw new InvalidOperationException("Draft");
    managementChatDraft=saved;
    File.WriteAllText(report,"PASS: "+views+" layouts at three sizes, bottom clearance, hub tiles, returns, permissions, volume, long paths, application selection and draft.");Close();return;
   }
   if(Environment.GetEnvironmentVariable("MORI_MANAGER_PERSONA_QA")=="1"){
    Size=MinimumSize;
    OpenPage(MemoryPage);VerifyPageFits();
    using(var image=new Bitmap(Width,Height)){DrawToBitmap(image,new Rectangle(0,0,Width,Height));image.Save(Path.Combine(path,"relationship.png"),ImageFormat.Png);}
    ClickOnPage("细调");ClickOnPage("保存性格");
    await Until(()=>state.persona.tone=="温和","Personality preset saved");
    VerifyPageFits();
    ClickOnPage("关于你");VerifyPageFits();
    OpenPage(RolePage);ClickOnPage("表现搭配");VerifyPageFits();
    ClickOnPage("桌面试播");
    await Until(()=>feedback.Text.Contains("已发起"),"Scene preview on desktop");
    File.WriteAllText(report,"PASS: minimum width, personality preset, memory settings and scene preview.");
    Close();return;
   }
   if(Environment.GetEnvironmentVariable("MORI_MANAGER_DESIGN_QA")=="1"){
    await VerifyManagementDesign(path);
    File.WriteAllText(report,"PASS: navigation, account state, permissions shortcut, desktop chat handoff, default and minimum sizes.");
    Close();return;
   }
   if(Environment.GetEnvironmentVariable("MORI_MANAGER_AVATAR_NOTES_QA")=="1"){
    OpenPage(RolePage);
    ClickOnPage("档案");
    Size=MinimumSize;
    await Task.Delay(120);
    VerifyPageFits();
    using(var image=new Bitmap(Width,Height)){
     DrawToBitmap(image,new Rectangle(0,0,Width,Height));
     image.Save(Path.Combine(path,"avatar-notes.png"),ImageFormat.Png);
    }
    string active=state.settings.avatarId;
    var role=RoleControls().OfType<TextBox>().Single(item=>item.AccessibleName=="角色设定");
    var design=RoleControls().OfType<TextBox>().Single(item=>item.AccessibleName=="模型来源");
    role.Text="本地角色设定验证";
    design.Text="本地模型来源验证";
    ClickOnPage("外观");
    ClickOnPage("档案");
    if(RoleControls().OfType<TextBox>().Single(item=>item.AccessibleName=="角色设定").Text!="本地角色设定验证"||
       RoleControls().OfType<TextBox>().Single(item=>item.AccessibleName=="模型来源").Text!="本地模型来源验证")
     throw new InvalidOperationException("Changing role tabs lost the note draft.");
    ClickOnPage("保存档案");
    await Until(()=>{
     var saved=state.avatars.Find(item=>item.id==active).notes;
     return saved!=null&&saved.role=="本地角色设定验证"&&saved.design=="本地模型来源验证";
    },"Saving both avatar notes through the manager");
    File.WriteAllText(report,"PASS: avatar note layout at minimum size, draft preserved across tabs, and both fields saved.");
    Close();
    return;
   }
   if(Environment.GetEnvironmentVariable("MORI_MANAGER_CONNECTOR_QA")=="1"){
    Size=MinimumSize;
    OpenExtensionTab(0);
    ClickOnPage("浏览扩展");
    await Task.Delay(150);
    VerifyPageFits();
    foreach(string name in new[]{"QQ 机器人","邮箱未读查询"}){
     var card=stack.Controls.Cast<Control>().Single(c=>c.Controls.OfType<Label>().Any(l=>l.Text==name));
     if(!card.Controls.OfType<Button>().Any(button=>button.Text=="查看并安装"&&button.Enabled))
      throw new InvalidOperationException("Missing bundled connector installation control: "+name);
    }
    var mailPackage=await ExtensionRequest<Mori.ExtensionInspection>(new Mori.ControlRequest{action="extension_inspect",id="mail"});
    var installed=await Exchange(new Mori.ControlRequest{action="extension_install",id=mailPackage.ticket,flag=true},true);
    if(installed==null||!installed.ok)throw new InvalidOperationException("Could not install the mailbox test package.");
    extensionId="mori.mail";OpenExtensionTab(0);
    await Task.Delay(200);
    VerifyPageFits();
    foreach(var caption in new[]{"绑定账号","授权","试查 / 调用"})
     if(!RoleControls().OfType<Button>().Any(b=>b.Text==caption))
      throw new InvalidOperationException("Mailbox detail is missing "+caption);
    CaptureManagerClient(path,"mail-extension.png");
    foreach(string provider in new[]{"mori.qq","mori.mail"}){
     bool qq=provider=="mori.qq";
     using(var binding=ConnectorDialog(provider,new Mori.ConnectorStatus{ok=true,port=qq?18765:993,detail="请填写账号凭据。"})){
      var controls=binding.Controls[0].Controls.Cast<Control>().ToArray();
      if(!controls.OfType<TextBox>().Any(t=>t.UseSystemPasswordChar&&t.AccessibleName==(qq?"AppSecret":"应用授权码"))||
         !controls.OfType<Button>().Any(b=>b.Text=="验证并绑定"))
       throw new InvalidOperationException("Account binding form lacks its masked credential or verification action.");
      binding.Show(this);
      await Task.Delay(120);
      using(var image=new Bitmap(binding.Width,binding.Height)){
       binding.DrawToBitmap(image,new Rectangle(0,0,binding.Width,binding.Height));
       image.Save(Path.Combine(path,qq?"binding-qq.png":"binding-mail.png"),ImageFormat.Png);
      }
      binding.Close();
     }
    }
    using(var image=new Bitmap(Width,Height)){
     DrawToBitmap(image,new Rectangle(0,0,Width,Height));
     image.Save(Path.Combine(path,"manager-connectors.png"),ImageFormat.Png);
    }
    File.WriteAllText(report,"PASS: both connector examples and installation controls fit the minimum manager window.");
    Close();
    return;
   }
   if(Environment.GetEnvironmentVariable("MORI_MANAGER_CAPABILITY_QA")=="1"){
    await VerifyCapabilityPage(path);
    File.WriteAllText(report,"PASS: capability tab, folder grant, live run, durable receipt and revoke.");
    Close();
    return;
   }
   if(Environment.GetEnvironmentVariable("MORI_MANAGER_ROLE_QA")=="1"){
    ClickOnPage(RolePage);
    if(heading.Text!=RolePage||!nav.Any(button=>button.Text==RolePage))
     throw new InvalidOperationException("The role page name is missing from its title or sidebar.");
    await VerifyAvatarPreview();
    await VerifyRoleExpressions(path,true);
    File.WriteAllText(report,"PASS: role workspace, avatar appearance, linked expression catalog, model-specific editing and inactive preview.");
    Close();
    return;
   }
   if(Environment.GetEnvironmentVariable("MORI_MANAGER_DISPLAY_QA")=="1"){
    await VerifyDisplayPage(path);
    Size=MinimumSize;
    await Task.Delay(150);
    using(var image=new Bitmap(Width,Height)){
     DrawToBitmap(image,new Rectangle(0,0,Width,Height));
     image.Save(Path.Combine(path,"manager-display-minimum.png"),ImageFormat.Png);
    }
    VerifyNavigationFits();
    VerifyPageFits();
    await VerifyPageBottom(path,"render-minimum");
    File.WriteAllText(report,"PASS: display controls, live FPS, synchronization, reset and minimum window width.");
    Close();
    return;
   }
   await VerifyDesktopPainting(path);
   for(int i=0;i<Pages.Length;i++) {
    nav[i].Focus();
    nav[i].PerformClick();
    if(page!=Pages[i]||stack.Controls.Count==0)throw new InvalidOperationException("Navigation did not open "+Pages[i]);
    if(page==RolePage)await VerifyAvatarPreview();
    using(var image=new Bitmap(Width,Height)){DrawToBitmap(image,new Rectangle(0,0,Width,Height));image.Save(Path.Combine(path,"manager-"+i+".png"),ImageFormat.Png);}
   }
   var fullSize=Size;
   Size=MinimumSize;
   VerifyNavigationFits();
   for(int i=0;i<Pages.Length;i++) {
    nav[i].PerformClick();
    VerifyPageFits();
   }
   Size=fullSize;
   await VerifyDisplayPage(path);
   await VerifyExtensionPage(path);
   await VerifyActionLibrary();
   nav[0].PerformClick();
   focusButton.PerformClick();
   await Until(()=>state.settings.focus,"Focus on through the visible control");
   focusButton.PerformClick();
   await Until(()=>!state.settings.focus,"Focus off through the visible control");
   await VerifyRoleExpressions(path,false);
   nav[Array.IndexOf(Pages,"AI 与连接")].PerformClick();
   var connectionControls=stack.Controls.Cast<Control>().SelectMany(c=>c.Controls.Cast<Control>()).ToArray();
   if(!connectionControls.OfType<LinkLabel>().Any(l=>l.Text=="申请 API 密钥"))
    throw new InvalidOperationException("Official API links missing");
   if(connectionControls.OfType<NumericUpDown>().Any()||connectionControls.Any(c=>c.Text=="对话与用量"))
    throw new InvalidOperationException("The removed conversation and usage settings are still visible.");
   connectionControls.OfType<Button>().Single(c=>c.Text=="自定义兼容服务").PerformClick();
   var url=connectionControls.OfType<TextBox>().Single(c=>c.AccessibleName=="API Base URL");
   var key=connectionControls.OfType<TextBox>().Single(c=>c.AccessibleName=="API 密钥");
   url.Text="invalid address";key.Text="isolated-test-draft";
   connectionControls.OfType<Button>().Single(c=>c.Text=="保存设置").PerformClick();
   if(url.Text!="invalid address"||key.Text!="isolated-test-draft"||!connectionControls.OfType<Label>().Any(c=>c.Text.Contains("请输入 HTTPS")))
    throw new InvalidOperationException("Invalid connection retains its draft and displays a local error.");
   nav[Array.IndexOf(Pages,"聊天")].PerformClick();
   if(chatFeed==null||sendChat==null)throw new InvalidOperationException("Chat view did not create transcript or input controls");
   var input=stack.Controls.Cast<Control>().SelectMany(c=>c.Controls.OfType<TextBox>()).Single(c=>c.AccessibleName=="聊天输入");
   input.Text="切页草稿";
   ClickOnPage("桌面气泡");
   if(!stack.Controls.Cast<Control>().SelectMany(c=>c.Controls.Cast<Control>()).Any(c=>c.AccessibleName=="桌面气泡示例"))
    throw new InvalidOperationException("The chat page bubble preview did not open.");
   ClickOnPage("对话记录");
   input=stack.Controls.Cast<Control>().SelectMany(c=>c.Controls.OfType<TextBox>()).Single(c=>c.AccessibleName=="聊天输入");
   if(input.Text!="切页草稿")throw new InvalidOperationException("Chat draft did not survive the preview tab.");
   input.Clear();
   input.Text="你在做什么";sendChat.PerformClick();
   await Until(()=>state.conversation!=null&&state.conversation.Any(line=>line.role=="assistant")&&chatFeed.Text.Contains("你在做什么"),"Chat controls and visible transcript through the management window");
   nav[Array.IndexOf(Pages,"能力")].PerformClick();
   var check=stack.Controls.Cast<Control>().SelectMany(c=>c.Controls.OfType<Button>()).Single(b=>b.Text=="检查演示目录");
   check.PerformClick();
   await Until(()=>state.task!=null&&state.task.phase=="waiting","Folder action through the management window");
   nav[0].PerformClick();
   focusButton.PerformClick();
   await Until(()=>!state.settings.focus&&reportButton.Enabled&&state.task.phase=="waiting","Ending focus keeps the result available for confirmation");
   reportButton.PerformClick();
   await Until(()=>state.task.phase=="reported","Result via the management window");
   File.WriteAllText(report,"PASS: live sidebar, window order, normal/minimum widths, display controls and live FPS, extension tabs, install, settings and receipt, independent avatar preview and named looks, motion filter/draft/play/stop, expression search and memory, AI validation with retained inputs, bubble/chat draft and confirmed folder report.");
  } catch(Exception error) {File.WriteAllText(report,"FAIL: "+error.Message);}
  Close();
 }

 async Task VerifyManagementDesign(string path){
  var large=Size;
  foreach(var size in new[]{large,MinimumSize}){
   Size=size;
   foreach(var target in Pages){
    nav[Array.IndexOf(Pages,target)].PerformClick();
    await Task.Delay(90);
    VerifyNavigationFits();VerifyPageFits();
   }
  }
  Size=large;OpenPage("概览");
  await Task.Delay(140);
  CaptureManagerClient(path,"overview.png");
  ClickOnPage("管理授权");
  if(page!=AbilitiesPage||capabilityTab!=0)throw new InvalidOperationException("Wrong computer ability destination.");
  OpenPage("概览");ClickOnPage("账号连接");
  if(page!=AbilitiesPage||capabilityTab!=1||extensionTab!=0)throw new InvalidOperationException("Wrong extension destination.");
  CaptureManagerClient(path,"connections.png");
  OpenPage(RolePage);ClickOnPage("表情");VerifyPageFits();
  await Until(()=>RoleControls().SelectMany(c=>c.Controls.OfType<PictureBox>()).Any(box=>box.Image!=null),"Role portrait loaded");
  CaptureManagerClient(path,"role.png");
  OpenPage("概览");ClickOnPage("去桌面对话");
  await Until(()=>WindowState==FormWindowState.Minimized&&
    FindWindow(null,"大肥鱼 · 桌面输入")!=IntPtr.Zero,
    "Desktop input handoff");
 }

 void CaptureManagerClient(string path,string name){
  using(var bitmap=new Bitmap(Width,Height)){
   DrawToBitmap(bitmap,new Rectangle(0,0,Width,Height));
   var origin=PointToScreen(Point.Empty);
   using(var client=bitmap.Clone(new Rectangle(origin.X-Left,origin.Y-Top,ClientSize.Width,ClientSize.Height),bitmap.PixelFormat))
    client.Save(Path.Combine(path,name),ImageFormat.Png);
  }
 }

 async Task VerifyCapabilityPage(string path){
  OpenComputerAbilities();
  string folder=Path.Combine(path,"capability-fixture");
  Directory.CreateDirectory(folder);
  File.WriteAllText(Path.Combine(folder,"example.txt"),"sample");
  var grant=await Exchange(new Mori.ControlRequest{action="capability_folder",text=folder},true);
  if(grant==null||!grant.ok||state.capabilityFolder.path!=folder)throw new InvalidOperationException("Folder grant unavailable.");
  ClickOnPage("开始监听");
  await Until(()=>state.folderWatchStatus=="watching","Folder watch starts from the permission card");
  File.WriteAllText(Path.Combine(folder,"watch-proof.txt"),"sample");
  await Until(()=>state.folderWatchChanges>0,"Folder event appears on the permission card");
  ClickOnPage("立即检查");
  await Until(()=>state.capabilityRuns.Any(row=>row.status=="succeeded"&&row.toolId=="mori.folder.inspect"),"Folder run and live receipt");
  using(var image=new Bitmap(Width,Height)){
   DrawToBitmap(image,new Rectangle(0,0,Width,Height));
   image.Save(Path.Combine(path,"manager-capabilities.png"),ImageFormat.Png);
  }
  ClickOnPage("撤回授权");
  await Until(()=>string.IsNullOrEmpty(state.capabilityFolder.path)&&state.folderWatchStatus=="stopped"&&state.capabilityRuns.Any(row=>row.status=="succeeded"),
   "Revoke folder while retaining history");
 }

 Control[] RoleControls(){return stack.Controls.Cast<Control>().SelectMany(card=>card.Controls.Cast<Control>()).ToArray();}

 async Task VerifyRoleExpressions(string path,bool secondModel){
  OpenPage(RolePage);
  roleTab=1;Render();
  if(Pages.Contains("表情"))throw new InvalidOperationException("Expression management still has a separate main page.");
  var catalog=RoleControls().OfType<ListBox>().Single(c=>c.AccessibleName=="模型表情");
  if(catalog.Items.Count!=24)throw new InvalidOperationException("Expected all 24 built-in avatar expressions.");
  var search=RoleControls().OfType<TextBox>().Single(c=>c.AccessibleName=="搜索表情");
  search.Text="不存在的表情";
  if(catalog.Items.Count!=0)throw new InvalidOperationException("Expression search did not filter the catalog.");
  search.Clear();
  RoleControls().OfType<ComboBox>().Single(c=>c.AccessibleName=="表情分类").SelectedItem="自定义";
  if(catalog.Items.Count!=6)throw new InvalidOperationException("Custom category did not show all six built-in clips.");
  catalog.SelectedIndex=Enumerable.Range(0,catalog.Items.Count).First(i=>catalog.Items[i].ToString().StartsWith("爱心"));
  RoleControls().OfType<CheckBox>().Single().Checked=true;
  ClickOnPage("桌面试播");
  await Until(()=>state.previewExpression=="custom:❤️","Preview the selected model-specific expression");
  ClickOnPage("停止试播");
  await Until(()=>string.IsNullOrEmpty(state.previewExpression),"Reset the live expression");
  const string note="验收保存描述 · 表达喜欢和感谢";
  RoleControls().OfType<TextBox>().Single(c=>c.AccessibleName=="技能描述").Text=note;
  ClickOnPage("外观");ClickOnPage("表情");
  var description=RoleControls().OfType<TextBox>().Single(c=>c.AccessibleName=="技能描述");
  if(description.Text!=note)throw new InvalidOperationException("Changing role tabs lost an expression draft.");
  RoleControls().OfType<ComboBox>().Single(c=>c.AccessibleName=="对话用法").SelectedIndex=1;
  ClickOnPage("保存技能记忆");
  await Until(()=>CurrentExpressions.Any(e=>e.id=="custom:❤️"&&e.description==note&&e.chatMode==Mori.GestureChatMode.Request),
   "Save an expression's description in the role workspace");
  if(!secondModel){ClickOnPage("外观");return;}

  var fixture=Environment.GetEnvironmentVariable("MORI_MANAGER_ROLE_FIXTURE");
  if(!File.Exists(fixture))throw new InvalidOperationException("Set MORI_MANAGER_ROLE_FIXTURE to an external test VRM for import verification.");
  var import=await Exchange(new Mori.ControlRequest{action="models_import",text=fixture},false);
  if(import==null||!import.ok)throw new InvalidOperationException("Second test model was not accepted.");
  await Until(()=>state.settings.avatarId!="builtin"&&!state.busy,"Second test model imported");
  string desktopId=state.settings.avatarId;
  await Until(()=>RoleControls().OfType<ListBox>().Any(c=>c.AccessibleName=="模型表情"&&c.Items.Count>0),"Newly selected model's catalog");
  var copyFace=CurrentExpressions.FirstOrDefault(face=>face.id=="custom:❤️");
  if(copyFace!=null&&copyFace.description==note)throw new InvalidOperationException("A saved skill leaked into a different model with the same expression ID.");
  var selector=RoleControls().OfType<ComboBox>().Single(c=>c.AccessibleName=="角色模型");
  selector.SelectedIndex=state.avatars.FindIndex(model=>model.id=="builtin");
  catalog=RoleControls().OfType<ListBox>().Single(c=>c.AccessibleName=="模型表情");
  await Until(()=>catalog.Items.Count==6&&RoleControls().OfType<TextBox>().Single(c=>c.AccessibleName=="技能描述").Text==note,
   "Background model loads its own expressions, filter and saved description");
  if(state.settings.avatarId!=desktopId||RoleControls().OfType<Button>().Single(c=>c.Text=="桌面试播").Enabled)
   throw new InvalidOperationException("Browsing an inactive model changed the desktop or enabled desktop playback.");
  description=RoleControls().OfType<TextBox>().Single(c=>c.AccessibleName=="技能描述");
  const string offline="未上桌的模型也能单独保存说明";
  description.Text=offline;
  ClickOnPage("保存技能记忆");
  await Until(()=>state.ok&&state.notice=="已保存表情的技能记忆。","Save a skill on the model being previewed");
  selector=RoleControls().OfType<ComboBox>().Single(c=>c.AccessibleName=="角色模型");
  selector.SelectedIndex=state.avatars.FindIndex(model=>model.id==desktopId);
  if(CurrentExpressions.Any(face=>face.description==offline))throw new InvalidOperationException("An inactive model edit changed the active model's catalog.");
  stack.AutoScrollPosition=new Point(0,0);
  var picture=RoleControls().OfType<Panel>().SelectMany(panel=>panel.Controls.OfType<PictureBox>()).Single();
  await Until(()=>picture.Image!=null,"Selected model and expression render together");
  using(var image=new Bitmap(Width,Height)){
   DrawToBitmap(image,new Rectangle(0,0,Width,Height));
   image.Save(Path.Combine(path,"manager-role-expressions.png"),ImageFormat.Png);
  }
  var full=Size;
  Size=MinimumSize;
  await Task.Delay(180);
  if(RolesClipped())throw new InvalidOperationException("The role workspace controls are clipped at the minimum width.");
  Size=full;
 }

 bool RolesClipped(){
  return stack.Controls.Cast<Control>().Any(card=>card.Right>stack.ClientSize.Width||
   card.Controls.Cast<Control>().Any(control=>control.Right>card.ClientSize.Width-5));
 }

 void VerifyNavigationFits(){
  if(profileName.Parent.Visible&&nav.Last().Bottom>profileName.Parent.Top)throw new InvalidOperationException("The sidebar overlaps the avatar footer.");
 }

 // The visible frame is painted by the parent and extends past the Win32 child.
 // Check the frame as well as empty labels, which still paint their background.
 void VerifyCardLayout(Control parent){
  var controls=parent.Controls.Cast<Control>().Where(c=>c.Visible).ToArray();
  for(int i=0;i<controls.Length;i++){
   var c=controls[i];
   Rectangle box=IsField(c)?FieldBox(c):c.Bounds;
   if(!parent.ClientRectangle.Contains(box))
    throw new InvalidOperationException(page+" 越界 "+(c.AccessibleName??c.GetType().Name)+" "+box+" / "+parent.ClientSize);
   for(int j=0;j<i;j++){
    var other=controls[j];
    Rectangle b=IsField(other)?FieldBox(other):other.Bounds;
    if(!box.IntersectsWith(b))continue;
    throw new InvalidOperationException(page+" 重叠 "+(c.AccessibleName??c.GetType().Name)+" "+box+
     " / "+(other.AccessibleName??other.GetType().Name)+" "+b);
   }
   if(c is Panel)VerifyCardLayout(c);
  }
 }

 // Synthetic content only. Exercise the native transcript without sending
 // messages, changing the live snapshot, or writing conversation history.
 void VerifyChatRefresh(){
  var sample=new Mori.ControlSnapshot{settings=state.settings,chatRevision=-100,
   conversation=Enumerable.Range(0,300).Select(i=>new Mori.ChatLine{
    role=i%2==0?"user":"assistant",text="第 "+i+" 条记录\n测试 {文本} \\ 和换行",time="12:00",source="测试"
   }).ToList()};
  int changes=0;
  EventHandler count=(s,e)=>changes++;
  chatFeed.TextChanged+=count;
  try{
   chatFeed.Sync(sample);
   if(changes!=1||chatFeed.GetPositionFromCharIndex(chatFeed.TextLength-4).Y>=chatFeed.ClientSize.Height)
    throw new InvalidOperationException("Chat did not open at the latest message in one write.");
   changes=0;
   sample.chatRevision++;chatFeed.Sync(sample);
   if(changes!=0)throw new InvalidOperationException("Status-only updates rewrote the conversation.");
   const string marker="第 20 条记录";
   chatFeed.Select(chatFeed.Text.IndexOf(marker,StringComparison.Ordinal),marker.Length);
   chatFeed.ScrollToCaret();
   int y=chatFeed.GetPositionFromCharIndex(chatFeed.SelectionStart).Y;
   sample.conversation.RemoveAt(0);
   sample.conversation.Add(new Mori.ChatLine{role="assistant",text="最新回复"});
   sample.chatRevision++;chatFeed.Sync(sample);
   if(chatFeed.SelectedText!=marker||Math.Abs(chatFeed.GetPositionFromCharIndex(chatFeed.SelectionStart).Y-y)>1||
      !chatFeed.Text.Contains("最新回复")||chatFeed.Text.Contains("第 0 条记录"))
    throw new InvalidOperationException("Chat history rollover lost text or moved the reader.");
  }finally{
   chatFeed.TextChanged-=count;
   chatFeed.Sync(state);
  }
 }

 async Task VerifyPageBottom(string path,string name){
  // Child bounds alone cannot tell if the last card is reachable in the viewport.
  stack.AutoScrollPosition=new Point(0,stack.DisplayRectangle.Height);
  await Task.Delay(50);
  var last=stack.Controls.Cast<Control>().Last(c=>c.Visible);
  int bottom=stack.RectangleToScreen(stack.ClientRectangle).Bottom;
  int gap=bottom-last.RectangleToScreen(last.ClientRectangle).Bottom;
  if(stack.VerticalScroll.Visible||gap<PageBottomSpace)CaptureManagerClient(path,name+"-bottom.png");
  stack.AutoScrollPosition=Point.Empty;
  if(gap<PageBottomSpace)
   throw new InvalidOperationException(name+" 滚到底部后末卡片的下方空间不足，实际 "+gap+"，预期至少 "+PageBottomSpace);
 }

 void VerifyPageFits(){
  var cards=stack.Controls.Cast<Control>().ToArray();
  var overflow=cards.SelectMany(card=>card.Controls.Cast<Control>().Where(child=>child.Visible&&child.Right>card.ClientSize.Width-6)
   .Select(child=>child.Text+" "+child.Right+"/"+card.ClientSize.Width)).ToArray();
  // Verify the native scrollbar state after the resize has settled.
  const int windowStyleIndex=-16,horizontalScrollStyle=0x00100000;
  bool horizontal=(GetWindowLong(stack.Handle,windowStyleIndex)&horizontalScrollStyle)!=0;
  if(horizontal||cards.Any(card=>card.Right>stack.ClientSize.Width)||overflow.Length>0)
   throw new InvalidOperationException("Clipping at minimum width on "+page+" (client="+stack.ClientSize.Width+
    ", cards="+string.Join(",",cards.Select(card=>card.Right))+", horizontal="+horizontal+", overflow="+string.Join(",",overflow)+").");
 }

 async Task VerifyDisplayPage(string path){
  nav[Array.IndexOf(Pages,"显示与性能")].PerformClick();
  var controls=stack.Controls.Cast<Control>().SelectMany(card=>card.Controls.Cast<Control>()).ToArray();
  var fps=controls.OfType<ComboBox>().Single(c=>c.AccessibleName=="目标帧率");
  var sync=controls.OfType<ComboBox>().Single(c=>c.AccessibleName=="同步方式");
  var aa=controls.OfType<ComboBox>().Single(c=>c.AccessibleName=="抗锯齿");
  var light=controls.OfType<NumericUpDown>().Single(c=>c.AccessibleName=="全局主光倍率");
  var render=controls.OfType<ComboBox>().Single(c=>c.AccessibleName=="角色渲染");
  render.SelectedItem="原版";
  fps.SelectedItem="30 FPS";aa.SelectedItem="关闭";light.Value=85;
  ClickOnPage("应用显示设置");
  await Until(()=>state.settings.display.targetFps==30&&state.displayRuntime.targetFps==30&&
   state.displayRuntime.msaa==0&&state.displayRuntime.fps>0&&!state.settings.display.enhancedAvatar&&state.settings.display.lightPercent==85,"Lower target FPS, anti-aliasing and light settings");
  fps.SelectedItem="120 FPS";aa.SelectedItem="4× MSAA";
  ClickOnPage("应用显示设置");
  await Until(()=>state.settings.display.targetFps==120&&state.displayRuntime.targetFps==120&&
    state.displayRuntime.msaa==4&&state.displayRuntime.fps>0,"Higher target FPS and updated runtime stats");
  using(var image=new Bitmap(Width,Height)){
   DrawToBitmap(image,new Rectangle(0,0,Width,Height));
   image.Save(Path.Combine(path,"manager-display.png"),ImageFormat.Png);
  }
  sync.SelectedItem="垂直同步";
  if(fps.Enabled)throw new InvalidOperationException("A manual FPS field remains enabled in synchronized mode.");
  ClickOnPage("应用显示设置");
  await Until(()=>state.displayRuntime.synced,"Real vertical sync setting");
  ClickOnPage("恢复默认");ClickOnPage("应用显示设置");
  await Until(()=>!state.displayRuntime.synced&&state.displayRuntime.targetFps==60&&state.settings.display.enhancedAvatar&&state.settings.display.lightPercent==100,"Restore display defaults");
 }

 async Task VerifyExtensionPage(string path){
  nav[Array.IndexOf(Pages,"扩展")].PerformClick();
  var preview=await ExtensionRequest<Mori.ExtensionInspection>(new Mori.ControlRequest{action="extension_inspect",id="focus"});
  if(preview==null||preview.manifest==null||preview.manifest.id!="mori.focus")
   throw new InvalidOperationException("Bundled focus extension could not be inspected.");
  var installed=await Exchange(new Mori.ControlRequest{action="extension_install",id=preview.ticket},true);
  if(installed==null||!installed.ok||SelectedExtension==null||SelectedExtension.enabled)
   throw new InvalidOperationException("Focus extension did not start disabled.");
  var options=stack.Controls.Cast<Control>().SelectMany(card=>card.Controls.OfType<CheckBox>()).ToArray();
  options.Single(button=>button.Text=="已启用").Checked=true;
  options.Single(button=>button.Text=="自动回应").Checked=false;
  options.Single(button=>button.Text=="桌面快捷入口").Checked=true;
  ClickOnPage("保存设置");
  await Until(()=>SelectedExtension!=null&&SelectedExtension.enabled&&!SelectedExtension.automatic&&SelectedExtension.pinned,
   "Independent extension options");
  ClickOnPage("试用");
  await Until(()=>extensionRecords!=null&&extensionRecords.Items.Cast<object>().Any(item=>item.ToString().Contains("手动试用")),
   "Extension receipt in the installed page");
  using(var image=new Bitmap(Width,Height)){
   DrawToBitmap(image,new Rectangle(0,0,Width,Height));
   image.Save(Path.Combine(path,"manager-extensions.png"),ImageFormat.Png);
  }
  ClickOnPage("浏览示例");
  ClickOnPage("开发者");
  if(extensionApi==null)throw new InvalidOperationException("Developer API status was unavailable.");
  await Exchange(new Mori.ControlRequest{action="extension_remove",id=preview.manifest.id},true);
 }

 async Task VerifyAvatarPreview() {
  var cards=stack.Controls.Cast<Control>().ToArray();
  var panel=cards[2];
  var picture=panel.Controls.Cast<Control>().SelectMany(c=>c.Controls.OfType<PictureBox>()).Single();
  await Until(()=>picture.Image!=null,"Independent Unity portrait rendered in management");
  var original=PortraitHeight((Bitmap)picture.Image);
  var size=panel.Controls.OfType<NumericUpDown>().First();
  var saved=state.avatars.First(a=>a.id==state.settings.avatarId).size;
  size.Value=72;
  await Until(()=>PortraitHeight((Bitmap)picture.Image)>original+22,"Increasing size produced a visibly larger 3D preview");
  if(state.avatars.First(a=>a.id==state.settings.avatarId).size!=saved||!string.IsNullOrEmpty(state.previewExpression))
   throw new InvalidOperationException("Preview changed the desktop avatar.");
  var name=cards[3].Controls.OfType<TextBox>().Single(c=>c.AccessibleName=="方案名称");
  name.Text="舞台外观";
  ClickOnPage("收藏当前外观");
  await Until(()=>state.settings.looks.Any(item=>item.name=="舞台外观"&&Math.Abs(item.size-.72f)<.001f),"Named look saved without applying to desktop");
  ClickOnPage("恢复已应用");
  ClickOnPage("载入预览");
  panel=stack.Controls[2];
  size=panel.Controls.OfType<NumericUpDown>().First();
  if(size.Value!=72||state.avatars.First(a=>a.id==state.settings.avatarId).size!=saved)
   throw new InvalidOperationException("An appearance preset did not restore its values to the preview only.");
  picture=panel.Controls.Cast<Control>().SelectMany(c=>c.Controls.OfType<PictureBox>()).Single();
  await Until(()=>picture.Image!=null&&PortraitHeight((Bitmap)picture.Image)>original+22,"The restored preset draws at the larger size");
  int presetHeight=PortraitHeight((Bitmap)picture.Image);
  ClickOnPage("恢复已应用");
  if(Math.Abs((float)size.Value/100-saved)>.001f)throw new InvalidOperationException("The saved size was not restored.");
  await Until(()=>{
   int height=picture.Image==null?0:PortraitHeight((Bitmap)picture.Image);
   return height>0&&height<presetHeight-18;
  },"Default 3D portrait restored after loading a preset");
 }

 async Task VerifyActionLibrary(){
  nav[Array.IndexOf(Pages,"动作与行为")].PerformClick();
  var library=stack.Controls.Cast<Control>().SelectMany(c=>c.Controls.Cast<Control>()).ToArray();
  var query=library.OfType<TextBox>().Single(c=>c.AccessibleName=="搜索动作");
  var entries=library.OfType<ListBox>().Single();
  query.Text="___invalid___";
  if(entries.Items.Count!=0)throw new InvalidOperationException("Motion search did not return an empty result.");
  query.Text="普通走";entries.SelectedItem="普通走";
  var detail=library.OfType<Panel>().Single();
  var name=detail.Controls.OfType<TextBox>().Single(c=>c.AccessibleName=="动作名称");
  name.Text="普通走草稿";
  ClickOnPage("自主行为");ClickOnPage("动作库");
  detail=stack.Controls.Cast<Control>().SelectMany(c=>c.Controls.Cast<Control>()).OfType<Panel>().Single();
  name=detail.Controls.OfType<TextBox>().Single(c=>c.AccessibleName=="动作名称");
  if(name.Text!="普通走草稿")throw new InvalidOperationException("Motion draft did not survive changing tabs.");
  ClickOnPage("循环试播");
  await Until(()=>state.previewMotionId==actionId,"Action library shows active desktop playback");
  ClickOnPage("停止");
  await Until(()=>string.IsNullOrEmpty(state.previewMotionId),"Action library stops active playback");
  name.Text="普通走";
  ClickOnPage("保存动作");
  await Until(()=>lastSavedAction==actionId,"Action edit saves through the library");
 }

 void ClickOnPage(string caption){
  var button=stack.Controls.Cast<Control>().SelectMany(c=>c.Controls.Cast<Control>())
   .SelectMany(c=>new[]{c}.Concat(c.Controls.Cast<Control>())).OfType<Button>().Single(c=>c.Text==caption);
  button.PerformClick();
 }

 static int PortraitHeight(Bitmap image) {
  int top=image.Height,bottom=-1;
  for(int y=0;y<image.Height;y+=2)
   for(int x=12;x<image.Width-12;x+=3){
    Color pixel=image.GetPixel(x,y);
    if(pixel.R>175||pixel.B<pixel.R+24)continue;
    top=Math.Min(top,y);bottom=Math.Max(bottom,y);
   }
  return bottom<top?0:bottom-top;
 }

 async Task VerifyDesktopPainting(string path) {
  IntPtr overlay;
  using(var process=Process.GetProcessById(owner))overlay=process.MainWindowHandle;
  if(overlay==IntPtr.Zero)throw new InvalidOperationException("Desktop overlay handle unavailable.");
  Activate();
  await Until(()=>GetForegroundWindow()==Handle,"Management window is foreground");
  await Until(()=>WindowIsBelow(overlay,Handle),"The desktop pet stays below active management");
  int characterPage=Array.IndexOf(Pages,RolePage);
  nav[characterPage].Focus();
  nav[characterPage].PerformClick();
  await Task.Delay(150);
  var sidebar=rail.RectangleToScreen(new Rectangle(0,nav[0].Top,rail.Width,nav[nav.Count-1].Bottom-nav[0].Top));
  using(var initial=ReadScreen(sidebar)) {
   var sequence=new[]{1,7,2,3,5,4,6,0,7,1,2};
   foreach(int index in sequence) {
    nav[index].Focus();
    nav[index].PerformClick();
    await Task.Delay(60);
    if(GetForegroundWindow()!=Handle)throw new InvalidOperationException("Management lost focus during repaint.");
   }
   using(var actual=ReadScreen(sidebar)) {
    actual.Save(Path.Combine(path,"manager-live-sidebar.png"),ImageFormat.Png);
    for(int y=0;y<initial.Height;y++)
     for(int x=0;x<initial.Width;x++)
      if(initial.GetPixel(x,y)!=actual.GetPixel(x,y))throw new InvalidOperationException("Sidebar pixels changed after returning to the same page.");
   }
  }
  var content=RectangleToScreen(ClientRectangle);
  using(var floating=Process.Start(new ProcessStartInfo(Application.ExecutablePath,
   "--qa-layer-window "+(content.Left+440)+" "+(content.Top+150)){UseShellExecute=false})) {
   try {
    IntPtr popup=IntPtr.Zero;
    await Until(()=>{floating.Refresh();popup=floating.MainWindowHandle;return popup!=IntPtr.Zero&&GetForegroundWindow()==popup;},
     "Independent floating window took focus");
    await Until(()=>(GetWindowLong(Handle,ExtendedWindowStyle)&TopmostStyle)==0,
     "Management releases its topmost layer after switching focus");
    PostMessage(popup,LayerTestWindow.ReturnFocus,Handle,IntPtr.Zero);
    await Until(()=>GetForegroundWindow()==Handle,"Independent window returned focus to management");
    await Until(()=>WindowIsBelow(overlay,Handle)&&WindowIsBelow(popup,Handle),"Active management is above the overlapping topmost windows");
    await Task.Delay(150);
    using(var actual=ReadScreen(content))actual.Save(Path.Combine(path,"manager-live.png"),ImageFormat.Png);
    WindowState=FormWindowState.Minimized;
    await Until(()=>GetForegroundWindow()!=Handle&&(GetWindowLong(Handle,ExtendedWindowStyle)&TopmostStyle)==0&&
     (GetWindowLong(overlay,ExtendedWindowStyle)&TopmostStyle)!=0,
     "Minimizing management preserves the desktop pet's topmost style");
    WindowState=FormWindowState.Normal;
    PostMessage(popup,LayerTestWindow.ReturnFocus,Handle,IntPtr.Zero);
    await Until(()=>GetForegroundWindow()==Handle&&WindowIsBelow(overlay,Handle),"Management stays above the pet after restoring");
   } finally {
    if(!floating.HasExited&&(!floating.CloseMainWindow()||!floating.WaitForExit(1500)))floating.Kill();
   }
  }
 }

 static bool WindowIsBelow(IntPtr window,IntPtr upper) {
  for(IntPtr next=GetWindow(upper,2);next!=IntPtr.Zero;next=GetWindow(next,2))
   if(next==window)return true;
  return false;
 }

 static Bitmap ReadScreen(Rectangle rect) {
  var bitmap=new Bitmap(rect.Width,rect.Height);
  using(var graphics=Graphics.FromImage(bitmap))graphics.CopyFromScreen(rect.Location,Point.Empty,rect.Size);
  return bitmap;
 }

 static async Task Until(Func<bool> ready,string name) {
  for(int attempt=0;attempt<34;attempt++){if(ready())return;await Task.Delay(150);}
  throw new InvalidOperationException(name+" unavailable.");
 }
}

internal sealed class LayerTestWindow : Form {
 public const int ReturnFocus=0x8011;
 [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr window);
 public LayerTestWindow(int x,int y) {
  TopMost=true;Text="管理窗口层级测试";StartPosition=FormStartPosition.Manual;
  Bounds=new Rectangle(x,y,225,115);BackColor=Color.Magenta;
 }
 protected override void WndProc(ref Message message) {
  if(message.Msg==ReturnFocus){SetForegroundWindow(message.WParam);return;}
  base.WndProc(ref message);
 }
}
