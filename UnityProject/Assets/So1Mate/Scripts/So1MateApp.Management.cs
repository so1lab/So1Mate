using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using UniGLTF;
using UniVRM10;
using UnityEngine;
using Process=System.Diagnostics.Process;
using ProcessStartInfo=System.Diagnostics.ProcessStartInfo;

namespace Mori {
 public sealed partial class So1MateApp {
  PetMemory memory;
  PetSettings Settings=>memory.Value.settings;
  ManagementPipe management;
  Process managementProcess;
  Light portraitLight;
  string managerNotice,modelStatus="已载入"+StockAvatar.Name;
  string previewMotionId;
  bool avatarLoading,iconScanning;
  float nextQuietCheck,pointAtUntil;
  float watchReportUntil,watchNodUntil;
  bool wasNear;
  Vector2 iconPoint;
  readonly List<DesktopIcon> desktopIcons=new List<DesktopIcon>();
  string startupScope,profileDirectory;
  DesktopProfileScope profileScope;
  string ManagerPath=>Path.GetFullPath(Path.Combine(Application.dataPath,"../So1MateManager.exe"));
  bool CanPerform=>!TaskBusy&&!dragging&&!perched&&mind.State!="Fall"&&Time.time>=landingUntil&&!avatarLoading;

  // Resolve once, before ClaimDesktopInstance, so the mutex and disk scope cannot diverge.
  bool SelectProfileScope(string[] args){
   try{
    bool test=args.Any(a=>a.StartsWith("--qa-",StringComparison.Ordinal));
    bool testRoot=args.Contains("--qa-profile-root");
    string isolated=test?Environment.GetEnvironmentVariable("MORI_TEST_PROFILE"):null;
    if(testRoot&&(!args.Contains("--qa-gesture-speech")||string.IsNullOrWhiteSpace(isolated)||!Path.IsPathFullyQualified(isolated)))
     throw new InvalidDataException("Profile root verification requires an isolated test directory.");
    bool directTest=test&&!testRoot&&!string.IsNullOrEmpty(isolated);
    string root=testRoot||directTest?Path.GetFullPath(isolated):Application.persistentDataPath;
    profileScope=new DesktopProfileScope(Path.GetFullPath(Path.Combine(Application.dataPath,"..")),
     Application.streamingAssetsPath,false,root,test,directTest);
    startupScope=profileScope.DirectoryPath;
    if(profileScope.Channel=="agent-preview"){
     var temp=Directory.CreateDirectory(Path.Combine(startupScope,"Temp")).FullName;
     Environment.SetEnvironmentVariable("TEMP",temp);
     Environment.SetEnvironmentVariable("TMP",temp);
     Environment.SetEnvironmentVariable("SO1MATE_DISABLE_METRICS","1");
    }
    if(testRoot)Debug.Log($"PROFILE channel={profileScope.Channel} instance={profileScope.InstanceName} scope={startupScope}");
    return true;
   }catch(Exception error)when(error is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException or NotSupportedException){
    Debug.LogError("无法确定桌伴档案目录，请重新完整解压发行包。 "+error.GetType().Name);
    enabled=false;Application.Quit(2);return false;
   }
  }

  // Preview builds have separate archives. Only these switches follow the local
  // builder across versions. Never copy credentials, server commands or memory.
  [Serializable] internal sealed class PreviewSwitches {
   public int version,installed,active;
   public bool chat,recall,bubble,web,files,compute,export;
   internal static PreviewSwitches Capture(ModelProfile p)=>new PreviewSwitches {
    version=1,chat=p.enabled,recall=p.includeMemory,bubble=p.desktopBubble,web=!p.disableWeb,
    files=p.agentWorkspace,compute=p.agentCompute,export=p.agentExport,
    installed=p.agentMcpInstalled,active=p.agentMcpEnabled
   };
   internal static ModelProfile FirstConnection(string path) {
    if(path!=null&&File.Exists(path)){
     try{
      var v=JsonUtility.FromJson<PreviewSwitches>(File.ReadAllText(path));
      if(v?.version==1)return ModelEndpoint.Normalize(new ModelProfile{
       agentRuntime="dsh",enabled=v.chat,includeMemory=v.recall,desktopBubble=v.bubble,
       disableWeb=!v.web,agentWorkspace=v.files,agentCompute=v.compute,agentExport=v.export,
       agentMcpInstalled=v.installed,agentMcpEnabled=v.active
      });
     }catch(Exception e)when(e is IOException or UnauthorizedAccessException or ArgumentException){}
     Debug.LogWarning("无法读取预览版开关，已暂停模型和工具。");
     return new ModelProfile{agentRuntime="dsh",disableWeb=true};
    }
    return ModelEndpoint.Normalize(new ModelProfile{
     agentRuntime="dsh",enabled=true,includeMemory=true,desktopBubble=true,disableWeb=false,
     agentWorkspace=true,agentCompute=true,agentExport=true,
     agentMcpInstalled=ModelEndpoint.McpBrowser|ModelEndpoint.McpFiles|ModelEndpoint.McpSlides,
     agentMcpEnabled=ModelEndpoint.McpBrowser|ModelEndpoint.McpFiles|ModelEndpoint.McpSlides
    });
   }
   internal static void Store(string path,ModelProfile profile){
    if(path==null||profile.provider!="deepseek"||profile.agentRuntime!="dsh")return;
    string temp=path+".tmp";
    File.WriteAllText(temp,JsonUtility.ToJson(Capture(profile),true));
    if(File.Exists(path))File.Replace(temp,path,null);
    else File.Move(temp,path);
   }
  }

  void SavePreviewSwitches(){
   try{PreviewSwitches.Store(profileScope.PreviewSwitchPath,Settings.connection);}
   catch(Exception e)when(e is IOException or UnauthorizedAccessException){
    Debug.LogWarning("连接设置已在本版保存，未能同步至下个预览版。");
   }
  }

  void InitializeManagement(string[] args) {
   if(profileScope.RestoreOldAffinity)RestoreLegacyAffinity(Path.GetFileName(startupScope));
   profileDirectory=Path.Combine(startupScope,"CompanionProfile-v3");
   try {MigratePreviousProfile();}
   catch(IOException){managerNotice="旧版档案暂时不可读取，当前使用默认设置。";}
   catch(UnauthorizedAccessException){managerNotice="当前无法读取旧版档案，当前使用默认设置。";}
   bool newAgentProfile=profileScope.Channel=="agent-preview"&&!File.Exists(Path.Combine(profileDirectory,"pet-profile.json"));
   memory=new PetMemory(profileDirectory);
   if(newAgentProfile){
    Settings.connection=PreviewSwitches.FirstConnection(profileScope.PreviewSwitchPath);
    memory.Save();
   }
   InitializeChat();
   // A legacy distribution can keep its profile, but never auto-install a second avatar.
   try{
    memory.InstallMotionPack(Application.streamingAssetsPath);
    if(memory.ScenePackRejected)managerNotice="场景选装包不完整或版本不匹配，已加载默认动作。请重新解压配套的选装包。";
   }
   catch(Exception error)when(error is IOException or UnauthorizedAccessException or InvalidDataException or Newtonsoft.Json.JsonException){
    Debug.LogWarning("Bundled motions: "+error.Message);
    managerNotice="随包动作未完整加载，请检查安装目录后重启。";
   }
   memory.RestoreCheck();
   memory.LoadSkills("builtin",pet.Expressions);
   if(Settings.avatarId=="builtin")PrepareFaces("builtin",pet.Expressions.Profiles);
   managerNotice=memory.LoadNotice??managerNotice;
   RestoreConversation();
   ApplyPersonality();
   ApplyAvatar(memory.Avatar("builtin"));
   if(Settings.avatarId!="builtin")SwitchAvatar(memory.Avatar(Settings.avatarId),startup:true);
   PrepareChatPipe();
  }

  [System.Runtime.InteropServices.DllImport("advapi32.dll",CharSet=System.Runtime.InteropServices.CharSet.Unicode)]
  static extern int RegGetValueW(IntPtr root,string subKey,string value,uint flags,IntPtr type,out long data,ref uint size);
  void RestoreLegacyAffinity(string oldProduct){
   if(Application.platform!=RuntimePlatform.WindowsPlayer||PlayerPrefs.HasKey("mori.affinity"))return;
   uint size=8;
   if(RegGetValueW(new IntPtr(unchecked((int)0x80000001)),@"Software\MoriLab\"+oldProduct,"mori.affinity_h15412912",0x58,IntPtr.Zero,out long bits,ref size)!=0||size!=8)return;
   double score=BitConverter.Int64BitsToDouble(bits);
   if(score>=0&&score<=1){mind.Affinity=(float)score;PlayerPrefs.SetFloat("mori.affinity",mind.Affinity);PlayerPrefs.Save();}
  }

  void MigratePreviousProfile() {
   var older=Path.Combine(startupScope,"CompanionProfile");
   var previous=Path.Combine(older,"pet-profile.json");
   var target=Path.Combine(profileDirectory,"pet-profile.json");
   if(File.Exists(target)||!File.Exists(previous))return;
   Directory.CreateDirectory(profileDirectory);
   foreach(string file in Directory.EnumerateFiles(older)) {
    var extension=Path.GetExtension(file);
    if((extension==".vrm"||extension==".vrma")&&Guid.TryParseExact(Path.GetFileNameWithoutExtension(file),"N",out _))
     File.Copy(file,Path.Combine(profileDirectory,Path.GetFileName(file)),true);
   }
   File.Copy(previous,target);
  }

  void ApplyPersonality() {
   mind.Autonomous=Settings.autonomous;
   mind.Initiative=Mathf.Clamp01(memory.CurrentPersona.initiative);
   UpdateQuiet();
  }

  void UpdateQuiet() {
   bool quiet=Settings.focus;
   if(Settings.quietHours&&TryClock(Settings.quietFrom,out var from)&&TryClock(Settings.quietTo,out var to)) {
    var now=DateTime.Now.TimeOfDay;
    quiet|=from<to?now>=from&&now<to:from>to&&(now>=from||now<to);
   }
   mind.Quiet=quiet;
  }

  static bool TryClock(string value,out TimeSpan clock)=>TimeSpan.TryParseExact(value,@"hh\:mm",CultureInfo.InvariantCulture,out clock)&&clock<TimeSpan.FromDays(1);

  Process manualProcess;
  void OpenManual(){
   if(manualProcess!=null&&!manualProcess.HasExited){desktop.FocusWindow(manualProcess.MainWindowHandle);return;}
   manualProcess?.Dispose();manualProcess=null;
   if(!File.Exists(ManagerPath)){Say("找不到使用说明组件，请从完整运行包启动。");return;}
   try{
    manualProcess=Process.Start(new ProcessStartInfo(ManagerPath,"--manual"){UseShellExecute=false});
    if(manualProcess!=null)desktop.AllowInputFocus(manualProcess.Id);
   }catch(System.ComponentModel.Win32Exception){Say("暂时打不开使用说明。");}
  }
  Process feedProcess;
  void OpenFeed(){
   if(feedProcess!=null&&!feedProcess.HasExited){desktop.FocusWindow(feedProcess.MainWindowHandle);return;}
   feedProcess?.Dispose();feedProcess=null;
   if(!File.Exists(ManagerPath)){Say("找不到投喂窗口组件。");return;}
   try{
    feedProcess=Process.Start(new ProcessStartInfo(ManagerPath,"--feed"){UseShellExecute=false});
    if(feedProcess!=null)desktop.AllowInputFocus(feedProcess.Id);
   }catch(System.ComponentModel.Win32Exception){Say("投喂窗口暂时打不开。");}
  }
  int actionLibraryRequest,handPageRequest;
  void OpenManagement(bool showActions=false,bool showHand=false) {
   if(!desktop.Available||!File.Exists(ManagerPath)){Say("管理程序不可用，请从完整 Windows 构建启动。",6);return;}
   controlsVisible=false;ringPage=RingPage.Main;speechUntil=0;
   SuspendDesktopEditor();
   if(showActions){actionLibraryRequest++;handPageRequest=0;}
   else if(showHand){handPageRequest++;actionLibraryRequest=0;}
   else if(managementProcess==null||managementProcess.HasExited){handPageRequest=actionLibraryRequest=0;}
   if(managementProcess!=null&&!managementProcess.HasExited){desktop.FocusWindow(managementProcess.MainWindowHandle);return;}
   managementProcess?.Dispose();
   management??=new ManagementPipe();
   string args=management.Name+" "+Process.GetCurrentProcess().Id;
   string proof=Environment.GetEnvironmentVariable("MORI_MANAGER_QA");
   if(Environment.GetCommandLineArgs().Contains("--qa-manager")&&!string.IsNullOrEmpty(proof))args+=" \""+Path.GetFullPath(proof)+"\"";
   var launch=new ProcessStartInfo(ManagerPath,args){UseShellExecute=false};
   launch.EnvironmentVariables["SO1MATE_MIGRATION_HOME"]=profileDirectory;
   managementProcess=Process.Start(launch);
   desktop.ExcludedProcess=managementProcess?.Id??0;
   if(managementProcess!=null)desktop.AllowInputFocus(managementProcess.Id);
  }

  void ReadManagementRequests() {
   if(management==null)return;
   while(management.Deliveries.TryDequeue(out var delivered))delivered();
   while(management.Requests.TryDequeue(out var message)) {
    bool ok=true,omitConversation=false;
    string notice=managerNotice;
    try {
     if(DateTime.UtcNow>message.Deadline)throw new InvalidOperationException("本次操作已超时，请重试。");
     var request=JsonUtility.FromJson<ControlRequest>(message.Request)??throw new ArgumentException("请求无法读取。");
     if(request.action?.StartsWith("desktop_editor_",StringComparison.Ordinal)==true){
      message.Response=JsonUtility.ToJson(DesktopEditorRequest(request));message.Ready.Set();continue;
     }
     if(request.action=="companion_list"||request.action=="companion_forget"||request.action=="companion_clear"||
        request.action=="companion_correct"||request.action=="companion_confirm"){
      MemorySnapshot records;
      try{
       bool change=request.action!="companion_list";
       if(request.text!=memory.CurrentPersonaId)throw new InvalidOperationException("角色已切换，请重新打开档案。");
       if(change&&session.WaitingForReply)throw new InvalidOperationException("请等本轮对话结束再整理档案。");
       if(change)InvalidateModelContext();
       records=memory.CompanionRecords(request.action,request.id,request.extra,request.description);
      }catch(InvalidOperationException e){records=new MemorySnapshot{error=e.Message};}
       catch(Exception){records=new MemorySnapshot{error="角色档案暂时不可用，请稍后重试。"};}
      message.Response=JsonUtility.ToJson(records);message.Ready.Set();continue;
     }
     if(request.action=="motion_catalog"){
      message.Response=JsonUtility.ToJson(ReadMotionDirectory(request));message.Ready.Set();continue;
     }
     if(request.action=="model_key_status"){
      var path=ModelEndpoint.NormalizeBase(request.text);
      message.Response=JsonUtility.ToJson(new ModelKeyPresence{stored=desktop.Available&&ModelCredentials.HasKey(new ModelProfile{baseUrl=path})});
      message.Ready.Set();continue;
     }
     if(request.action=="model_usage"){
      message.Response=JsonUtility.ToJson(ReadModelUsage());message.Ready.Set();continue;
     }
     if(request.action=="avatar_preview"){
      message.Response=JsonUtility.ToJson(PreviewAvatar(request));message.Ready.Set();continue;
     }
     if(request.action=="extension_inspect"||request.action=="extension_pair"){
      message.Response=request.action=="extension_inspect"?JsonUtility.ToJson(InspectExtension(request)):JsonUtility.ToJson(PairExtension(request.id));
      message.Ready.Set();continue;
     }
     if(request.action?.StartsWith("connector_",StringComparison.Ordinal)==true){
      message.Response=JsonUtility.ToJson(ConnectorRequest(request));message.Ready.Set();continue;
     }
     ReadGuide(request.guideWindow);
     omitConversation=request.action=="snapshot"&&request.flag&&request.sinceChatRevision==chatRevision;
     if(request.action!="snapshot") {
      notice=HandleControl(request);
      if(request.action=="hand_imitate"){
       if(imitating!=request.flag){
        handLocalWarning=notice;handLocalUntil=Time.unscaledTime+3;
       }else handLocalUntil=0;
       notice="";
      }
      managerNotice=notice;
     }
    } catch(ArgumentException e){ok=false;notice=e.Message;}
      catch(InvalidOperationException e){ok=false;notice=e.Message;}
      catch(Exception e){Debug.LogWarning("Management request: "+e.GetType().Name);ok=false;notice="这项操作没有完成，请检查文件或重新打开管理。";}
    message.Response=JsonUtility.ToJson(Snapshot(ok,notice,omitConversation));
    // A manager-only conversation has no desktop bubble. Wait for the full
    // snapshot to leave the pipe, then commit on the Unity thread.
    if(ok&&!omitConversation&&currentResponse?.commitLesson!=null&&stage==null){
     var sent=conversation.LastOrDefault(l=>l.role=="assistant"&&l.response==currentResponse);
     if(sent!=null)message.Delivered=()=>ConfirmStudyDelivery(sent);
    }
    message.Ready.Set();
   }
  }

  ControlSnapshot Snapshot(bool ok,string notice,bool omitConversation=false)=>new ControlSnapshot {
   speechPhase=SpeechPhase,speechDetail=SpeechDetail(),speechSeconds=speechPlayer?.Elapsed??0,
   guideHighlight=guidance?.step,diary=Diary,ideaStatus=IdeaStatus(),lifeShareStatus=ShareStatus(),lifeView=CurrentLifeView,appVersion=Application.version,knowledge=KnowledgeIndex(),personaTrial=personaTrial,desktopObservation=desktopObservation,desktopMonitors=desktopMonitors,folderWatchStatus=folderWatchStatus,folderWatchChanges=folderWatchChanges,folderWatchChangedAt=folderWatchChangedAt,importTicket=memory.ImportTicket,actionLibraryRequest=actionLibraryRequest,handPageRequest=handPageRequest,organizeReviewRequest=organizeReviewRequest,desktopX=feet.x,desktopY=feet.y,dialogueAttention=DialogueAttentionPhase,question=pendingQuestion,persona=memory.CurrentPersona,relationship=Relation(),desktopTask=LatestMailTask(),ok=ok,notice=notice,status=BehaviorMind.Label(mind.State),reason=mind.Reason,
   lastResult=lastAction,settings=Settings,avatars=memory.Value.avatars,actions=memory.Value.actions,memories=memory.Value.memories,
   expressions=pet.Expressions.Profiles,previewExpression=expressionPlayback.Manual?expressionPlayback.ActiveId:null,
   previewMotionId=motions.ManualBusy&&motions.Playback!=null?previewMotionId:null,
   history=memory.Value.history,task=memory.Value.task,events=events,chat=chatReply,modelStatus=modelStatus,hasKey=hasApiKey,
   desktopLayoutPending=desktopLayoutOwner!=null,busy=TaskBusy||avatarLoading||modelStatusLive.pending||iconScanning||desktopLayoutOwner!=null,conversation=omitConversation?null:conversation,conversationUnchanged=omitConversation,connectionStatus=modelStatusLive,canRetryChat=CanRetryChat,
   suggestion=memorySuggestion,operation=operationSuggestion,desktopIcons=desktopIcons,chatRevision=chatRevision,
   extensions=ExtensionList(),extensionActivity=extensionLog.ToArray(),extensionNotice=extensions?.Notice,extensionApiStatus=ExtensionApiStatus,
   broadcast=LiveLayout,broadcasting=LiveActive,roomState=RoomState(),roomLinked=roomPort!=null,roomText=roomPort?.talking==true,roomFans=roomPort?.remember==true,roomPause=roomPaused,roomMute=roomMute,roomSeconds=voteDuration,arcadePlaying=arcade!=null,displayRuntime=CurrentDisplay(),capabilityNotice=capabilityJournal?.Notice,
   handStatus=Time.unscaledTime<handLocalUntil?handLocalWarning:previewFault?"预览启动失败，可重试。"+handStatus:handStatus,handDevices=handDevices,
   handBackend=handBackend,handPreview=previewActive,handPreviewReady=handPipe?.ready==true,handImitation=imitating,
   handLearning=lessonKind,handLesson=LessonText,
   handTest=desktop.IsolatedContact&&pet!=null?HandTest():null,
   capabilityFolder=capabilityJournal==null?null:new CapabilityFolder{path=capabilityJournal.Folder.path,afterFocus=capabilityJournal.Folder.afterFocus},
   capabilityTools=CapabilityCatalog().Select(item=>item.view).ToArray(),
   capabilityRuns=capabilityJournal?.Runs.Take(60).ToArray()};

  string HandleControl(ControlRequest request) {
   if(encore!=null&&request.action is ("chat_retry" or "appearance" or "models_use" or "expression" or "bottom" or "watch" or "focus" or "desktop_toggle_focus" or "desktop_task_open" or "motion_play" or "models_import" or "perch" or "extension_test"))CancelEncore();
   if(room!=null&&request.action is ("desktop_open_chat" or "chat" or "chat_retry" or "appearance" or "models_use" or "expression" or "bottom" or "watch" or "focus" or "desktop_toggle_focus" or "desktop_task_open" or "motion_play" or "models_import" or "perch" or "extension_test"))LeaveRoom();
   switch(request.action) {
    case "speech_reload":ReloadSpeech(false);return null;
    case "speech_preview":ReloadSpeech(true,request.id);return null;
    case "speech_stop":StopSpeech(true);return null;
    case "desktop_fullscreen_quiet":
     Settings.allowFullscreenActivity=!request.flag;memory.Save();return null;
    case "desktop_media":
     if(request.id=="music"){
      Settings.senseMusic=request.flag;
      if(!request.flag)CancelCapabilityJobs(j=>j.run.toolId==PlayTool||j.checkingMusic,"音乐播放感知已关闭，停止后续操作。");
     }
     else if(request.id=="audio")Settings.senseAudio=request.flag;
     else throw new ArgumentException("未知的桌面设备来源。");
     memory.Save();StopMediaProbe();nextDesktopObservation=0;return null;
    case "desktop_operation_settings":return ConfigureDesktopTool(request);
    case "hand_imitate":return SetImitation(request.flag);
    case "hand_calibrate":return imitating?"请先结束镜像模仿":ConfigureLesson(request);
    case "hand_devices":case "hand_control":case "hand_backend":case "hand_guard":case "hand_finger_touch":case "hand_preview":return ConfigureHands(request);
    case "desktop_app_game":case "desktop_app_add":case "desktop_app_toggle":case "desktop_app_name":case "desktop_app_remove":return ConfigureDesktopApp(request);
    case "desktop_folder_watch":
     ConfigureFolderWatch(request.flag);return null;
    case "desktop_session_event":
     if(request.text is not ("locked" or "unlocked" or "suspended" or "resumed"))throw new ArgumentException("未知的会话事件。");
     desktopSession=request.text;nextDesktopObservation=0;return null;
    case "desktop_recall":RecallDesktop();if(!overlay)throw new InvalidOperationException("当前未能恢复桌宠窗口。");return "大肥鱼已回到桌面。";
    case "desktop_open_chat":
     if(string.IsNullOrWhiteSpace(desktopDraft)&&!desktopEditing&&!string.IsNullOrWhiteSpace(request.text))desktopDraft=Limit(request.text,120);
     OpenDesktopEditor();
     if(!desktopEditing)throw new InvalidOperationException("等桌宠站稳后再打开输入框。");
     return "已打开桌面输入框。";
    case "desktop_autonomy":
     Settings.autonomous=request.flag;memory.Save();ApplyPersonality();
     if(!request.flag&&mind.State=="Walk"){motions.StopAutomatic();mind.Set("Idle","安静陪伴。",5);}
     return request.flag?"已开启自主活动。":"已关闭自主活动。";
    case "desktop_open_management":OpenManagement();return "已打开管理。";
    case "desktop_toggle_focus":SetFocus(!Settings.focus);return Settings.focus?"已进入专注。":"已结束专注。";
    case "desktop_quit":Application.Quit();return "桌宠正在退出。";
    case "capability_folder":case "capability_approve":case "capability_run":case "capability_cancel":
     return CapabilityControl(request);
    case "room_forget":case "room_fans":case "room_stop":case "room_pause":case "room_mute":case "room_link":case "room_time":case "room_pair":case "room_text":return RoomManage(request.action);
    case "broadcast_open":return OpenBroadcast(request.flag?request.broadcast:null);
    case "broadcast_save":SaveBroadcast(request.broadcast);return "直播布局已保存。";
    case "broadcast_close":CloseBroadcast();return "已关闭直播窗口。";
    case "broadcast_mines":return LiveMines();
    case "display":SaveDisplaySettings(request.display);return "显示设置已应用。";
    case "extension_delegate":return ConfigureDelegation(request);
    case "extension_install":case "extension_options":case "extension_remove":case "extension_revoke":case "extension_test":
     var result=ExtensionControl(request);RefreshExtensionShortcuts();return result;
    case "focus": SetFocus(request.flag);return request.flag?"已进入专注。":"已结束专注。";
    case "cancel":
     if(TaskBusy)Cancel();
     if(memory.CancelCheck()){lastAction="检查已取消。";Say("好，这件事先放下。");}
     return "已停止待办。";
    case "stop_motion":motions.Stop("管理页停止");return "已停止播放。";
    case "bottom":ReturnGround();return "回到底部。";
    case "watch":BeginWatch(request.text,request.flag);return "已接下检查。";
    case "report":
     if(!ReportWatch(force:true))return "目前没有待汇报的结果。";
     return "已汇报检查结果。";
    case "appearance":
     if(request.id!=null&&request.id!=Settings.avatarId)throw new InvalidOperationException("桌面角色已切换，请重新试调外观。");
     var appearance=memory.Avatar(Settings.avatarId);
     var previousLook=CopyLook(appearance);
     SetLook(appearance,new AvatarLook{size=request.value,light=request.second,facing=request.third});
     try{memory.Save();}catch{SetLook(appearance,previousLook);throw;}
     ApplyAvatar(appearance);return "已应用到桌面。";
    case "look_save":
     var look=request.look??throw new ArgumentException("外观方案没有内容。");
     if(memory.Avatar(look.avatarId)==null)throw new ArgumentException("这个方案的模型已不可用。");
     look.name=Required(look.name,26,"方案名称");look.id=Guid.NewGuid().ToString("N");
     var same=Settings.looks.FindIndex(item=>item.avatarId==look.avatarId&&string.Equals(item.name,look.name,StringComparison.OrdinalIgnoreCase));
     if(same>=0){var previous=Settings.looks[same];look.id=previous.id;Settings.looks[same]=look;try{memory.Save();}catch{Settings.looks[same]=previous;throw;}}
     else {Settings.looks.Add(look);try{memory.Save();}catch{Settings.looks.Remove(look);throw;}}
     return "外观方案已保存。";
    case "look_delete":
     var position=Settings.looks.FindIndex(item=>item.id==request.id);
     if(position<0)throw new ArgumentException("找不到这套外观方案。");
     var removed=Settings.looks[position];Settings.looks.RemoveAt(position);
     try{memory.Save();}catch{Settings.looks.Insert(position,removed);throw;}
     return "已移除外观方案。";
    case "models_import":
     if(!CanPerform)throw new InvalidOperationException("等肥鱼站稳或结束任务后再导入模型。");
     CheckAssetFile(request.text,".vrm",120);ImportAvatar(request.text,request.flag);return "正在验证 VRM…";
    case "models_delete":
     if(!CanPerform||avatarLoading)throw new InvalidOperationException("请等当前操作完成再删除模型。");
     var deleting=memory.Avatar(request.id);
     if(deleting==null||!Guid.TryParseExact(deleting.id,"N",out _))
      throw new InvalidOperationException("请选择一个已导入的模型。");
     DeleteAvatar(deleting);return "正在删除模型…";
    case "model_trial_approve": ApproveModelTrial(request);return "已确认这段动作适合当前外观。";
    case "models_discard": DiscardStagedModel(request.id);return "已取消待应用的导入。";
    case "desktop_task_open": OpenDesktopTask(request.id);return "已在桌宠旁打开任务。";
    case "models_use":
     if(!CanPerform)throw new InvalidOperationException("等肥鱼站稳或结束任务后再切换模型。");
     var avatar=memory.Avatar(request.id)??throw new ArgumentException("找不到这个模型。");
     SwitchAvatar(avatar,look:request.look,personaId:request.extra);return "正在切换模型…";
    case "avatar_notes_save":
     if(memory.SaveAvatarNotes(request.id,request.avatarNotes)&&(request.id==Settings.avatarId||request.id==memory.CurrentPersonaId))InvalidateModelContext();
     return "已保存角色档案。";
    case "motion_import":CheckAssetFile(request.text,".vrma",24);ImportMotion(request.text,request.restSequence);return "正在验证 VRMA…";
    case "motion_play":
     if(!PlayLibraryMotion(request.id))throw new InvalidOperationException("请等桌宠站稳，或先回到桌面底部并留出空间。");
     return memory.Action(request.id).restSequence?"正在桌面播放一次完整动作。":"正在桌面循环试播，点「停止」结束。";
    case "expression":
     if(request.extra!=null&&request.extra!=Settings.avatarId)throw new InvalidOperationException("桌面角色已切换，请重新选择表情。");
     if(!CanPerform)throw new InvalidOperationException("请在大肥鱼站稳后试播表情。");
     var face=pet.Expressions.Find(request.id??request.text)??throw new ArgumentException("当前模型没有这个表情。");
     expressionPlayback.Show(face.id,face.binary||request.id==null?1:Bound(request.value,.01f,1),
      request.flag?float.PositiveInfinity:3,true);
     return "正在试播"+face.label+"。";
    case "expression_reset":
     if(request.extra!=null&&request.extra!=Settings.avatarId)throw new InvalidOperationException("桌面角色已切换，请重新选择表情。");
     expressionPlayback.Clear();return "已恢复平时的表情。";
    case "body_fit":
     var targetBody=memory.Avatar(request.id);
     if(targetBody==null||avatarLoading)throw new InvalidOperationException("请等待角色加载完成。");
     bool beforeFit=targetBody.originalMotion;
     targetBody.originalMotion=!request.enabled&&targetBody.id!="builtin";
     try{memory.Save();}catch{targetBody.originalMotion=beforeFit;throw;}
     if(Settings.avatarId==targetBody.id)pet.Fit.Original=targetBody.originalMotion;
     if(portraitId==targetBody.id&&portraitBody!=null)portraitBody.Fit.Original=targetBody.originalMotion;
     return targetBody.id=="builtin"?"使用内置角色校准。":targetBody.originalMotion?"已还原此角色的原始动作设置。":"已按此角色的骨架与衣袖自动适配。";
    case "expression_reanalyze":
     return ReanalyzeFaces(request.id);
    case "expression_save":
     var visibleFace=portraitId==request.extra?portraitBody?.Expressions.Profiles.Find(p=>p.id==request.id):null;
     var editableFace=request.extra==Settings.avatarId?pet.Expressions.Profiles.Find(p=>p.id==request.id):visibleFace;
     if(editableFace==null||memory.Avatar(request.extra)==null)throw new ArgumentException("该模型的表情尚未就绪，请重新选择。");
     if(!GestureMemory.Valid(request.chatMode))throw new ArgumentException("请为表情选择对话用法。");
     memory.SaveExpression(request.extra,editableFace,Required(request.description,220,"技能描述"),request.chatMode);
     if(visibleFace!=null&&visibleFace!=editableFace){visibleFace.faceEdited=true;visibleFace.description=editableFace.description;visibleFace.chatMode=editableFace.chatMode;}
     return "已保存表情的技能记忆。";
    case "motion_preference":SaveMotionPreference(request);return request.flag?"已设为该角色在此姿态的优先版本。":"已恢复自动挑选。";
    case "motion_save":
     var motion=memory.Action(request.id)??throw new ArgumentException("动作已不存在。");
     var description=request.description==null?motion.description:Required(request.description,220,"技能描述");
     if(request.chatMode!=null&&!GestureMemory.Valid(request.chatMode))throw new ArgumentException("请为动作选择对话用法。");
     string label=Required(request.text,16,"动作名称");
     if(request.catalogIntent!=null&&!MotionIntents.Ids.Contains(request.catalogIntent))throw new ArgumentException("未知的动作意图。");
     if(request.catalogIntent!=null)motion.catalogIntent=request.catalogIntent;
     if(request.hasTravelStyle&&TravelStyles.Token(motion)!=null)motion.skipTravel=request.skipTravel;
     motion.label=label;motion.speed=Bound(request.value,.4f,2);motion.repetitions=Mathf.Clamp(Mathf.RoundToInt(request.second),1,12);
     motion.autonomous=request.flag;motion.danceTail=Guid.TryParseExact(motion.id,"N",out _)&&request.enabled;
     motion.description=description;motion.chatMode=request.chatMode??motion.chatMode;
     if(request.chatMode!=null)motion.chatModeCustomized=true;
     if(request.hasLocalMotion){
      motion.localMotion=request.localMotion;
      motion.localMotionConfigured=true;
     }else if(request.flag&&!motion.localMotionConfigured)motion.localMotion=true;
     memory.Save();return "动作配置已保存。";
    case "reaction":
     SaveReaction(request.reaction??new ReactionProfile{id=Settings.reactions.FirstOrDefault()?.id,motionId=request.id,
      name=request.text,line=request.extra,trigger=request.tone,expression=request.expression,enabled=request.flag,cooldown=request.value});return "自主行为已保存。";
    case "reaction_preview":PreviewReaction(request.id);return "正在桌面预览行为。";
    case "reaction_delete":Settings.reactions.RemoveAll(r=>r.id==request.id);memory.Save();return "已删除自主行为。";
    case "persona_link": LinkPersona(request.id,request.extra);return "已保存外观归属。";
    case "scene_save": SaveScene(request);return "表现搭配已保存。";
    case "relation_preview":
    case "relation_forget":
    case "relation_learning":
    case "relation_resume":
     var current=Relation();
     if(request.id!=current.personaId||request.value!=current.revision)throw new InvalidOperationException("约定已更新，请重新选择。");
     if(request.action=="relation_preview")return Welcome(true);
     if(request.action=="relation_learning"){current.pauseLearning=request.flag;SaveRelation(current);return request.flag?"已暂停这个角色的记忆建议。":"已恢复这个角色的记忆建议。";}
     if(request.action=="relation_resume")current.quietDay=null;
     else {current.mode=current.source=current.quietDay=current.lastReason=current.lastId=current.lastResult=current.lastTime=null;}
     SaveRelation(current);return "已更新相处约定。";
    case "scene_preview": PreviewScene(request);return "已发起桌面试播。";
    case "diary":return ManageDiary(request);
    case "life_reflection":return ManageReflection(request);
    case "life_inquiry":return ManageInquiry(request);
    case "life_attention":return ManageAttention(request);
    case "life_wish":return ManageWish(request);
    case "life_idea":return ManageIdea(request);
    case "life_bond":return EditBond(request);
    case "life_habit":return SendHabitChange(request);
    case "life_questions":
     if(request.id!=memory.CurrentPersonaId||CurrentLifeView?.supportsTopics!=true)throw new InvalidOperationException("请刷新当前角色的生活页。");
     CancelShare();ClearShareObservation();Settings.disableTopicQuestions=!request.flag;memory.Save();
     return request.flag?"允许从跨天兴趣中找话题。":"已关闭主动提问，日常分享不变。";
    case "life_sharing":
     if(request.id!=memory.CurrentPersonaId||!emotionCore.LifeSharing)throw new InvalidOperationException("请刷新当前角色的生活页。");
     CancelShare();Settings.shareLife=request.flag;memory.Save();
     return request.flag?"已允许偶尔主动分享。":"已关闭主动分享。";
    case "life_signal":return SendLifeSignal(request.id,request.text,request.extra);
    case "persona_profile":
     SaveSelfDescription(request);return "性格设定已保存，下一轮对话生效。";
    case "persona_trial":
     StartPersonaTrial(request);return null;
    case "knowledge_import":
     ImportKnowledge(request);return "资料已加入本机知识库。";
    case "lesson_access":return SetLessonAccess(request.id,request.text,request.flag);
    case "knowledge_remove":
     RemoveKnowledge(request.id);return "已移除资料。";
    case "personality":
     if(!TryClock(request.extra,out _)||!TryClock(request.expression,out _))throw new ArgumentException("请输入 HH:mm 格式的时间，例如 23:00。");
     SavePersona(request);
     Settings.autonomous=request.flag;Settings.quietHours=request.enabled;
     Settings.quietFrom=request.extra;Settings.quietTo=request.expression;memory.Save();ApplyPersonality();InvalidateModelContext();return "性格与安静时段已保存。";
    case "memory_export":return memory.ExportMemory(request.text);
    case "memory_import_preview":
     if(emotionCore?.MemoryImport!=true)throw new InvalidOperationException("当前核心尚未声明支持记忆导入。");
     return memory.PreviewMemory(request.text);
    case "memory_import_cancel":memory.CancelImport();return "已跳过迁移。";
    case "memory_import_commit":memory.CommitMemory(request.id);InvalidateModelContext();return "记忆迁移完成。";
    case "memory_save":
     StoreUserPreference(request.id,request.text,request.extra,request.flag?memory.CurrentPersonaId:null,request.enabled);return "已记住，可以在这里更正或删除。";
    case "memory_delete":
     memory.Forget(request.id);InvalidateModelContext();return "已删除这条偏好。";
    case "speech_preference":
     var preference=memory.Value.memories.Find(m=>m.label=="自主行为只做表情");
     if(request.flag)memory.Remember(preference?.id,"自主行为只做表情","启用");
     else {memory.Forget(null,"自主行为只做表情");}
     InvalidateModelContext();return request.flag?"记住了，自主打招呼时只做动作和表情。":"已恢复自主行为的台词。";
    case "history_delete":
     memory.Value.history.RemoveAll(m=>m.id==request.id);memory.Save();return "已删除这段经历。";
    case "history_setting":Settings.rememberHistory=request.flag;memory.Save();return "共同经历设置已保存。";
    case "capability":SetCapability(request.id,request.flag);return "能力设置已保存。";
    case "desktop_icons_list":ScanDesktopIcons(false);return "正在读取桌面图标…";
    case "desktop_icon":ScanDesktopIcons(true,request.text);return "正在读取桌面图标位置…";
    case "plan":MakePlan();return planOpen?"请查看桌面上的演示清单。":speech;
    case "undo":Undo();return taskLabel;
    case "perch":RequestPerch();return mind.State=="Perch"?"已停靠。":"请先选择一个合适的窗口。";
    case "model_save":SaveModelProfile(request.connection,request.extra);return "连接配置已保存。";
    case "model_key_remove":RemoveModelKey();return "已移除当前地址对应的密钥。";
    case "model_test":BeginModelRequest("用一句中文回答：连接正常。",true);return "正在测试模型对话接口…";
    case "question_answer":AnswerQuestion(request.id,request.extra,request.text);return "已回答。";
    case "qa_peer_left":case "qa_peer_right":case "qa_peer_absent":
    case "qa_interaction_state":
    case "qa_scene_frame":
    case "qa_body_lift":
    case "qa_body_release":
    case "qa_dialogue_seat":
    case "qa_dialogue_performance":return DialoguePerformanceTest(request.action);
    case "chat_attention":chatAttentionUntil=request.flag?Time.unscaledTime+6:0;return null;
    case "chat":if(request.attachments?.Length>0)BeginAttachmentChat(request.text,request.attachments);else BeginChat(request.text);return "已收到。";
    case "chat_cancel":StopSpeech();if(!CancelDesktopLayout(true))CancelModelRequest();return "已停止等待当前回复。";
    case "chat_retry":RetryModelChat();return "正在重试上一条消息。";
    case "chat_history_setting":SetLocalConversation(request.flag);return request.flag?"已开启本地对话记录。":"已关闭并清除保存的对话记录。";
    case "chat_archive_new":{
     if(session.WaitingForReply)throw new InvalidOperationException("等本轮说完再保存对话。");
     if(!Settings.saveLocalConversation||!Settings.connection.includeMemory||Settings.connection.agentRuntime!="dsh")
      throw new InvalidOperationException("需要启用独立 DSH、本地对话保存和使用相关记忆。");
     if(conversation.Count==0)throw new InvalidOperationException("还没有可以保存的对话。");
     if(conversation.Any(line=>!line.historyExcluded&&!string.IsNullOrEmpty(line.personaId)&&line.personaId!=memory.CurrentPersonaId))
      throw new InvalidOperationException("聊天列表里有其他角色的记录，为避免清空其他角色的对话，已取消操作。");
     chatHistoryDirty=true;FlushResidentHistory();
     if(chatHistoryDirty)throw new InvalidOperationException("当前记录未写完，请稍后再试。");
     var saved=memory.CompanionRecords("dialog_archive",null,null);
     if(!string.IsNullOrEmpty(saved.error))throw new InvalidOperationException(saved.error);
     ResetChat();
     return "已为当前角色存档 "+saved.revision+" 轮，已开始新对话。";
    }
    case "chat_archive_purge":{
     if(session.WaitingForReply)throw new InvalidOperationException("请等待本轮结束。");
     var erased=memory.CompanionRecords("dialog_purge",null,null);
     if(!string.IsNullOrEmpty(erased.error))throw new InvalidOperationException(erased.error);
     InvalidateModelContext();
     if(Settings.saveLocalConversation){chatHistoryDirty=true;FlushResidentHistory();}
     return "已清除当前角色的对话存档。";
    }
    case "chat_new":ResetChat();return "已开启新对话。";
    case "chat_remember":AcceptMemorySuggestion();return "已保存到关于你的记忆。";
    case "chat_forget_suggestion":memorySuggestion=null;chatRevision++;return "已忽略这条记忆建议。";
    case "chat_take_operation":RunSuggestedOperation(request.id,request.extra);return "已发起这次操作。";
    case "chat_decline_operation":DismissCapabilitySuggestion();chatRevision++;return "已收起操作建议。";
    default:throw new ArgumentException("无法识别这项操作。");
   }
  }

  static string Limit(string value,int count) {
   value=(value??"").Trim();return value.Length<=count?value:value.Substring(0,count);
  }
  static string Required(string value,int count,string label) {
   value=Limit(value,count);return value.Length>0?value:throw new ArgumentException("请填写"+label+"。");
  }
  static float Bound(float value,float min,float max)=>float.IsNaN(value)||float.IsInfinity(value)?min:Mathf.Clamp(value,min,max);
  void ApplyAvatar(AvatarProfile profile) {
   motions.SetFinish(Settings.display);
   if(pet.SetDesktopSize(Bound(profile.size,.33f,.78f)))motions.RefreshTailScale();
   portraitLight.intensity=DisplayLight(profile.light);pet.SetFacing(profile.facing);motions.SetFacing(profile.facing);
  }

  static AvatarLook CopyLook(AvatarProfile profile)=>new AvatarLook{size=profile.size,light=profile.light,facing=profile.facing};
  static void SetLook(AvatarProfile profile,AvatarLook look){
   profile.size=Bound(look.size,.33f,.78f);profile.light=Bound(look.light,.30f,.92f);profile.facing=Bound(look.facing,-45,45);
  }

  static void CheckAssetFile(string path,string suffix,int maxMb) {
   if(string.IsNullOrWhiteSpace(path)||!Path.GetExtension(path).Equals(suffix,StringComparison.OrdinalIgnoreCase)||!File.Exists(path))
    throw new ArgumentException("请从本机选择有效的 "+suffix+" 文件。");
   if(new FileInfo(path).Length>maxMb*1024L*1024L)throw new ArgumentException("资源超过 "+maxMb+" MB。");
   using(var reader=new BinaryReader(File.OpenRead(path)))
    if(reader.BaseStream.Length<12||reader.ReadUInt32()!=0x46546C67)throw new ArgumentException("这个文件缺少有效的 VRM / VRMA 文件头。");
  }

  async void ImportAvatar(string source,bool staged=false) {
   if(!CanPerform){managerNotice="手上还有事，稍后再导入角色。";return;}
   var profile=new AvatarProfile{id=Guid.NewGuid().ToString("N"),name=Limit(Path.GetFileNameWithoutExtension(source),38),notesInitialized=true};
   string path=memory.AssetPath(profile.id,".vrm");
   avatarLoading=true;
   try {
    profile.notes=await Task.Run(()=>{
     File.Copy(source,path);
     return new AvatarNotes{role="",design=AvatarAttribution.ReadDesign(path)};
    });
    if(staged){
     var loaded=await Vrm10.LoadPathAsync(path,canLoadVrm0X:true,awaitCaller:new RuntimeOnlyAwaitCaller());
     if(loaded==null)throw new InvalidOperationException("无效 VRM。");
     var body=new PetBody(new ExpressionPlayback(),loaded.gameObject);
     Destroy(body.Root.gameObject);
     profile.staged=true;
     memory.Value.avatars.Add(profile);
     try{memory.Save();}catch{memory.Value.avatars.Remove(profile);throw;}
     PrepareFaces(profile.id,body.Expressions.Profiles);
     modelStatus=managerNotice="模型已导入工作台，请先试播，再应用到桌面。";
    }else await LoadAvatar(profile,path,true);
   }
   catch(Exception e){Debug.LogWarning("Avatar import: "+e.GetType().Name);managerNotice=modelStatus="VRM 加载失败，当前角色已保留。";if(File.Exists(path))File.Delete(path);}
   finally { avatarLoading=false; }
  }

  async void SwitchAvatar(AvatarProfile profile,bool startup=false,AvatarLook look=null,string personaId=null) {
   if(!CanPerform){managerNotice="手上还有事，稍后再切换角色。";return;}
   avatarLoading=true;
   try { await LoadAvatar(profile,profile.id=="builtin"?null:memory.AssetPath(profile.id,".vrm"),false,look,personaId); }
   catch(Exception e) {
    Debug.LogWarning("Avatar switch: "+e.GetType().Name);managerNotice=modelStatus="VRM 不可用，当前角色已保留。";
    if(startup){Settings.avatarId="builtin";ApplyPersonality();memory.Save();}
   }
   finally { avatarLoading=false; }
  }

  async Task LoadAvatar(AvatarProfile profile,string path,bool add,AvatarLook look=null,string personaId=null) {
   modelStatus="正在加载角色…";
   Vrm10Instance loaded=null;
   PetBody replacement=null;
   try {
    if(path!=null) {
     loaded=await Vrm10.LoadPathAsync(path,canLoadVrm0X:true,awaitCaller:new RuntimeOnlyAwaitCaller());
     if(loaded==null)throw new InvalidOperationException("无效 VRM。");
    }
    replacement=new PetBody(expressionPlayback,loaded?.gameObject);
    replacement.Fit.Original=profile.originalMotion;
    var replacementMotions=new DesktopMotions(replacement.Root,replacement.Model,replacement.Tail,expressionPlayback,replacement.Fit,path);
    var previousId=Settings.avatarId;var oldPersonaName=memory.CurrentPersona.name;
    var previousLook=CopyLook(profile);
    var previousPersona=profile.personaId;
    bool wasStaged=profile.staged;
    if(wasStaged&&!string.IsNullOrEmpty(personaId)){
     var owner=memory.Avatar(personaId);
     if(owner==null||owner.staged||memory.PersonaId(owner)!=owner.id)
      throw new InvalidOperationException("请选择已应用过的角色作为外观归属。");
     profile.personaId=owner.id;
    }
    profile.staged=false;
    Settings.avatarId=profile.id;
    if(look!=null)SetLook(profile,look);
    if(add)memory.Value.avatars.Add(profile);
    try {memory.Save();}
    catch {Settings.avatarId=previousId;SetLook(profile,previousLook);profile.staged=wasStaged;profile.personaId=previousPersona;if(add)memory.Value.avatars.Remove(profile);throw;}
    replacement.Root.position=pet.Root.position;replacement.Root.rotation=pet.Root.rotation;
    expressionPlayback.Clear();motions.Stop("切换角色");Destroy(pet.Root.gameObject);pet=replacement;motions=replacementMotions;requestedWalk=requestedFocusJog=false;
    gestureAvatarRevision++;recentDialogueFaces.Clear();shownFamilies.Clear();
    memory.LoadSkills(profile.id,pet.Expressions);
    PrepareFaces(profile.id,pet.Expressions.Profiles);
    ApplyAvatar(profile);ApplyPersonality();modelStatus=managerNotice="已载入 "+profile.name;AddEvent(modelStatus);
    if(previousId!=profile.id){previousLookName=memory.Avatar(previousId)?.name;previousPersonaName=oldPersonaName;CancelDesktopLayout();InvalidateModelContext();EmitExtensionEvent("avatar.changed");}
   } catch {
    if(replacement!=null)Destroy(replacement.Root.gameObject);
    else if(loaded!=null)Destroy(loaded.gameObject);
    throw;
   }
  }

  async void ImportMotion(string source,bool restSequence=false) {
   string id=Guid.NewGuid().ToString("N"),path=memory.AssetPath(id,".vrma");
   try {
    var hash=await Task.Run(()=>PetMemory.MotionHash(source));
    var known=memory.KnownMotion(hash);
    if(known!=null){managerNotice="动作库已有「"+known.label+"」，已保留原设置。";return;}
    await Task.Run(()=>File.Copy(source,path));
    using var data=new AutoGltfFileParser(path).Parse();
    using var importer=new VrmAnimationImporter(data);
    var instance=await importer.LoadAsync(new RuntimeOnlyAwaitCaller());
    var clip=instance.gameObject.GetComponent<Animation>()?.clip;
    Destroy(instance.gameObject);
    if(clip==null||clip.length<=0)throw new InvalidOperationException("片段没有可播放的动画。");
    var action=new ActionProfile{id=id,label=Limit(Path.GetFileNameWithoutExtension(source),16),restSequence=restSequence,desktopRestRole=restSequence?PetMemory.DesktopRestRole(Path.GetFileNameWithoutExtension(source)):null};
    GestureMemory.Seed(action);memory.PrepareLocalMotion(action);memory.Value.actions.Add(action);memory.Save();
    managerNotice="动作已导入。自动用法会根据动作说明、片段和当前模型筛选。";
   } catch(Exception e) {Debug.LogWarning("Motion import: "+e.GetType().Name);memory.Value.actions.RemoveAll(a=>a.id==id);if(File.Exists(path))File.Delete(path);managerNotice="VRMA 无法导入。";}
  }

  enum ActionPlayback { Configured, Once, Loop }

  bool PlayLibraryMotion(string id){
   var action=memory.Action(id);
   if(action?.restSequence==true&&(action.desktopRestRole??PetMemory.DesktopRestRole(action.label))!=null){
    if(!PlayDesktopRest(action))return false;
    previewMotionId=id;
    return true;
   }
   bool once=action?.restSequence==true;
   if(!TryPlay(id,once?"正在播放一次完整动作。":"正在循环试播动作。",once?ActionPlayback.Once:ActionPlayback.Loop))return false;
   previewMotionId=id;
   if(once)RememberQuickAction(id);
   return true;
  }

  bool TryPlay(string id,string reason,ActionPlayback mode=ActionPlayback.Configured,Action<string> finished=null,Action started=null,bool ambient=false,bool dialogue=false) {
   var motion=memory.Action(id);
   if(!CanPerform||motion==null||motion.restSequence&&!RestFitsDesktop(motion.desktopRestRole??PetMemory.DesktopRestRole(motion.label)))return false;
   if(!ambient)mind.Set("Idle",reason,7);
   int index=DesktopMotions.BuiltInIndex(id);
   motions.Play(index,message=>{if(!ambient)Say(message);},customPath:index<0?memory.AssetPath(id,".vrma"):null,
    packKey:motion.packKey,speed:motion.speed,repetitionsOverride:mode==ActionPlayback.Once?1:motion.repetitions,danceTail:motion.danceTail,
    loopPreview:mode==ActionPlayback.Loop,onFinish:finished,restSequence:motion.restSequence,
    softSeat:motion.restSequence&&(motion.desktopRestRole??PetMemory.DesktopRestRole(motion.label))=="sit",onStarted:started,label:motion.label,intent:motion.catalogIntent,dialogue:dialogue);
   previewMotionId=mode==ActionPlayback.Loop?id:null;
   if(mode==ActionPlayback.Loop)RememberQuickAction(id);
   return true;
  }

  void Express(string expression) {
   var face=pet.Expressions.Find(expression);
   if(face!=null)expressionPlayback.Show(face.id,.75f,2.6f,false);
  }

  void SetFocus(bool focus) {
   bool hadFocus=Settings.focus;
   Settings.focus=focus;memory.Save();UpdateQuiet();
   if(hadFocus!=focus)SkillFocus(focus);
   if(focus&&ambientDesktopRest)InterruptDesktopRest("进入专注");
   if(focus&&!hadFocus){
    if(overlay)BeginFocusRetreat();
    else if(PresentationNow.BodyAvailable)mind.Set("Idle","你正在专注，我在旁边安静陪你。",5);
   }
   if(!focus&&hadFocus) {
    LeaveFocusEdge();
    if(!ReportWatch()&&PresentationNow.BodyAvailable)
     mind.Set("Idle",mind.Quiet?"仍在安静时段，我就在这里。":"你结束专注了，我继续在旁边活动。",4);
    QueueReaction("结束专注");
   }
  }

  void SetCapability(string id,bool enabled) {
   switch(id) {
    case "guide_external":Settings.guideExternal=enabled;if(!enabled)DisableExternal();break;
    case "windows":if(!enabled)DisableExternal();Settings.windows=enabled;if(!enabled){observedCompanions=null;lastActorScene=null;}if(!enabled&&perched)ReturnGround();break;
    case "screen_vision":
     Settings.disableScreenVision=!enabled;
     if(!enabled){
      pendingLocalFollow=null;
      if(guidance?.picture!=null)EndGuide("permission_changed");
      if(visionConsent!=null)ClearQuestion();
      if(visionTurn!=null&&!visionTurn.Cancellation.IsCancellationRequested)CancelModelRequest(false);
     }
     break;
    case "icons":if(!enabled)DisableExternal();Settings.icons=enabled;if(!enabled){CancelDesktopLayout(true);pointAtUntil=0;desktopIcons.Clear();}break;
    case "files":Settings.demoFiles=enabled;if(!enabled){if(TaskBusy)Cancel();memory.CancelCheck();}break;
    default:throw new ArgumentException("该能力尚不可用。");
   }
   memory.Save();
  }

  void BeginWatch(string target,bool defer) {
   if(!Settings.demoFiles||TaskBusy)throw new InvalidOperationException("文件能力未开启，或已有文件任务正在执行。");
   if(memory.Value.task?.phase is "checking" or "waiting")throw new InvalidOperationException("已有未汇报的事项，请先处理或取消它。");
   bool demo=string.IsNullOrWhiteSpace(target);
   if(demo)target=files.Checked("Inbox");
   else if(!Path.IsPathRooted(target)||!Directory.Exists(target))throw new ArgumentException("请选择实际存在的本机目录。");
   if(defer)Settings.focus=true;
   var task=memory.StartCheck(target,demo,defer);
   if(QuietCompany){task.reportOnRequest=true;memory.Save();}
   UpdateQuiet();
   AddEvent("接到任务 · 检查目录");
   if(!QuietCompany&&PresentationNow.BodyAvailable){watchNodUntil=Time.time+.48f;mind.Set("Plan","正在查看你指定的文件夹。",3);Express("自然");}
   StartCoroutine(WatchFolder(task));
  }

  IEnumerator WatchFolder(WatchTask check) {
   var scan=Task.Run(()=>{
    if(!Directory.Exists(check.target))throw new DirectoryNotFoundException();
    int count=0;
    foreach(var path in Directory.EnumerateFiles(check.target,"*",SearchOption.TopDirectoryOnly)) {
     if(check.isDemo&&!Path.GetExtension(path).Equals(".txt",StringComparison.OrdinalIgnoreCase))continue;
     if(++count>=500)break;
    }
    return (count>=500?"至少 500":count.ToString())+" 份"+(check.isDemo?"演示便签":"文件");
   });
   yield return new WaitForSeconds(.7f);
   while(!scan.IsCompleted)yield return null;
   if(memory.Value.task?.id!=check.id||check.phase!="checking"||!Settings.demoFiles)yield break;
   bool success=scan.Status==TaskStatus.RanToCompletion;
   string result=success?"我查看了"+(check.isDemo?"演示收件区":"你选的文件夹")+"，看到 "+scan.Result+"。":"目录不存在或暂时无法读取。";
   memory.FinishCheck(check.id,result,success);
   if(!success){lastAction=result;AddEvent("检查未完成");if(!mind.Quiet&&!check.reportOnRequest&&!QuietCompany)Say(result,6);yield break;}
   if(!ReportWatch()){
    AddEvent("检查完成 · 等待汇报");
    if(PresentationNow.BodyAvailable)mind.Set("Idle","结果已记下，等你有空再汇报。",6);
   }
  }

  bool WatchReportOffered=>!QuietCompany&&memory.Value.task?.reportOnRequest!=true&&memory.Value.task?.personaId==memory.CurrentPersonaId&&Settings.demoFiles&&!Settings.focus&&memory.Value.task is
   {phase:"waiting",waitForFocusExit:true,reportOfferDismissed:false};

  bool ReportWatch(bool force=false,bool transcript=true) {
   if(!Settings.demoFiles||memory.Value.task==null||memory.Value.task.personaId!=memory.CurrentPersonaId||(!force&&(QuietCompany||memory.Value.task.waitForFocusExit||memory.Value.task.reportOnRequest)))return false;
   string note=memory.ReportCheck(mind.Quiet,force);
   if(note==null)return false;
   lastAction=note;AddEvent("已汇报 · "+note);
   if(transcript)AddChat("assistant",note,"本机 · 文件回执");
   if(!QuietCompany)QueueReaction("任务完成");
   if(!QuietCompany&&PresentationNow.DialogueGesture) {
    watchReportUntil=Time.time+2.65f;mind.Set("Plan","已查看：现在可以把结果告诉你。",3);
    Express("开心");
   }
   if(transcript)Say(note,6);return true;
  }

  void TickManagement(Vector2 mouse) {
   if(Time.time>nextQuietCheck) {
    nextQuietCheck=Time.time+.6f;UpdateQuiet();memory.ExpirePendingCheck();
    if(!mind.Quiet&&memory.Value.task?.phase=="waiting")ReportWatch();
   }
   var glancePoint=new Vector2(feet.x,feet.y-125);
   bool near=contactCheckNear??((mouse-glancePoint).sqrMagnitude<140*140);
   bool entered=near&&!wasNear;
   wasNear=near;
   TickReactions(entered);
   TrackApproach(near);
  }

  void ScanDesktopIcons(bool look=true,string target=null) {
   if(!Settings.icons)throw new InvalidOperationException("先开启桌面图标能力。");
   if(iconScanning||!CanPerform)throw new InvalidOperationException("等肥鱼站稳或结束任务后再查看图标。");
   StartCoroutine(ReadDesktopIcons(look,target));
  }

  Task<DesktopIcons> desktopIconRead;
  Task<DesktopIcons> ReadDesktopIconInventory(){
   if(desktopIconRead!=null&&!desktopIconRead.IsCompleted)return desktopIconRead;
   return desktopIconRead=Task.Run(()=>{
    using var process=Process.Start(new ProcessStartInfo(ManagerPath,"--desktop-icons"){
     UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,StandardOutputEncoding=System.Text.Encoding.UTF8});
    var output=process.StandardOutput.ReadToEndAsync();
    if(!process.WaitForExit(3800)){process.Kill();throw new IOException("Desktop UI Automation timeout");}
    return JsonUtility.FromJson<DesktopIcons>(output.GetAwaiter().GetResult());
   });
  }

  void UpdateDesktopIconInventory(DesktopIcons result){
   desktopIcons.Clear();
   if(!Settings.icons||result?.items==null)return;
   desktopIcons.AddRange(result.items.Where(icon=>{
    if(icon==null||string.IsNullOrEmpty(icon.name))return false;
    var point=desktop.ToOverlay(icon.x,icon.y)/Scale;
    return point.x>=5&&point.x<W-5&&point.y>=0&&point.y<800;
   }));
  }

  IEnumerator ReadDesktopIcons(bool look,string target){
   iconScanning=true;
   var read=ReadDesktopIconInventory();
   while(!read.IsCompleted)yield return null;
   iconScanning=false;
   if(!Settings.icons||!CanPerform)yield break;
   if(read.Status!=TaskStatus.RanToCompletion){_=read.Exception;managerNotice="桌面图标暂时无法读取。";yield break;}
   UpdateDesktopIconInventory(read.Result);
   if(!look){managerNotice="已读取主屏的 "+desktopIcons.Count+" 个图标。";yield break;}
   var nearby=desktopIcons.Select(i=>new{Icon=i,At=desktop.ToOverlay(i.x,i.y)/Scale})
    .Where(i=>string.IsNullOrWhiteSpace(target)||i.Icon.name==target)
    .OrderBy(i=>(i.At-feet).sqrMagnitude).FirstOrDefault();
   if(nearby==null){managerNotice=string.IsNullOrEmpty(target)?"没有读取到主屏可用的桌面图标。":"该图标的位置已不可用，请刷新列表。";yield break;}
   iconPoint=nearby.At;pointAtUntil=Time.time+5;
   managerNotice="正在看向桌面图标「"+Limit(nearby.Icon.name,34)+"」。";
   mind.Set("Look",managerNotice,5);Say(managerNotice,4);
  }

  void DrawIconNudge() {
   if(guidance!=null){DrawGuide();return;}
   if(Time.time>=pointAtUntil||!CanPerform)return;
   float size=24+13*Mathf.Sin((pointAtUntil-Time.time)*3)*Mathf.Sin((pointAtUntil-Time.time)*3);
   var box=new Rect(iconPoint.x-size*.5f,iconPoint.y-size*.5f,size,size);
   GUI.DrawTexture(box,white,ScaleMode.StretchToFill,true,0,new Color(.99f,.76f,.48f,Mathf.Min(.90f,(pointAtUntil-Time.time)*.8f)),1.6f,7);
  }
 }
}
