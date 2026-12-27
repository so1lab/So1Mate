using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEngine;

namespace Mori {
 internal sealed partial class PetMemory {
  [Serializable] internal sealed class FaceSkill {
   public string avatarId,expressionId,description,chatMode;
   public bool dailyDefaultChecked,catalogDefaultChecked,chatModeCustomized;
  }
  [Serializable] internal sealed class Data {
   public PetSettings settings=new PetSettings();
   public List<AvatarProfile> avatars=new List<AvatarProfile>();
   public List<RelationshipView> relationships=new List<RelationshipView>();
   public List<PersonaProfile> personas=new List<PersonaProfile>();
   public List<ActionProfile> actions=new List<ActionProfile>();
   public bool dailyActionDefaultsChecked,catalogActionDefaultsChecked;
   public string motionPackRevision;
   public List<ActionProfile> shelvedMotions=new List<ActionProfile>();
   public bool manualMotionDefaultsApplied;
   public long closeUpAfterUtcTicks;
   public List<FaceSkill> expressionSkills=new List<FaceSkill>();
   public List<MemoryItem> memories=new List<MemoryItem>();
   public List<MemoryItem> history=new List<MemoryItem>();
   public WatchTask task;
  }

  readonly string directory, path;
  public Data Value {get;private set;}
  public string LoadNotice {get;private set;}
  public PetMemory(string directory) {
   this.directory=directory;
   path=Path.Combine(directory,"pet-profile.json");
   Directory.CreateDirectory(directory);
   try {
    var json=File.Exists(path)?File.ReadAllText(path):null;
    Value=json==null?new Data():JsonUtility.FromJson<Data>(json);
    // Older Unity saves predate the render switch. Do not replace an explicit choice of original.
    if(Value?.settings?.display!=null&&!Value.settings.display.enhancedAvatar&&
       json!=null&&json.IndexOf("\"enhancedAvatar\"",StringComparison.Ordinal)<0)
     Value.settings.display.enhancedAvatar=true;
   }
   catch(Exception e) {
    Debug.LogWarning("Profile load: "+e.GetType().Name);
    File.Copy(path,Path.Combine(directory,"unreadable-"+Guid.NewGuid().ToString("N")+".json"));
    LoadNotice="配置无法读取，已备份原文件并载入默认设置。";
    Value=new Data();
   }
   Value??=new Data();
   Value.settings??=new PetSettings();
   Value.settings.reaction??=new ReactionProfile();
   var settings=Value.settings;
   if(settings.conversationHistorySchema<1){
    settings.saveLocalConversation=true;settings.conversationHistorySchema=1;
   }
   settings.display=DisplayProfile.Normalize(settings.display);
   settings.reactions??=new List<ReactionProfile>();
   settings.looks??=new List<AvatarLook>();
   if(settings.connectionSchema<1) {
    settings.connection=new ModelProfile {model=string.IsNullOrWhiteSpace(settings.deepSeekModel)?"deepseek-flash":settings.deepSeekModel,
     enabled=settings.deepSeek,includeMemory=settings.modelMemory};
    settings.connectionSchema=1;
    if(settings.reactions.Count==0)settings.reactions.Add(settings.reaction);
   }
   try {settings.connection=ModelEndpoint.Normalize(settings.connection);}
   catch(ArgumentException){settings.connection=new ModelProfile();}
   foreach(var rule in settings.reactions)if(string.IsNullOrEmpty(rule.id))rule.id=Guid.NewGuid().ToString("N");
   foreach(var rule in settings.reactions)
    if(rule.name=="探头打招呼"&&rule.trigger=="靠近"&&string.IsNullOrEmpty(rule.motionId)&&
       rule.line=="嘿，你来啦。"&&rule.expression=="开心"&&rule.cooldown==42)rule.line="";
   if(settings.reactions.Count>0)settings.reaction=settings.reactions[0];
   Value.avatars??=new List<AvatarProfile>();
   Value.relationships??=new List<RelationshipView>();
   Value.personas??=new List<PersonaProfile>();
   Value.actions??=new List<ActionProfile>();
   Value.expressionSkills??=new List<FaceSkill>();
   Value.memories??=new List<MemoryItem>();
   try{LoadCoreMemory();}
   catch(Exception e)when(e is IOException or InvalidOperationException){LoadNotice="长期记忆组件暂时不可用，已保留原档。";}
   Value.history??=new List<MemoryItem>();
   foreach(var relation in Value.relationships)
    if(relation.lastResult=="正在回应"){relation.lastResult="上次回应在退出时中断";relation.revision++;}
   if(Value.avatars.Find(a=>a.id=="builtin")==null)Value.avatars.Insert(0,new AvatarProfile());
   if(Avatar(Value.settings.avatarId)==null)Value.settings.avatarId="builtin";
   if(LoadNotice==null)RecoverAvatarDeletions();
   bool initializedNotes=AvatarAttribution.MigrateStockProfile(Avatar("builtin"),()=>{
    if(settings.name=="Vivi")settings.name=StockAvatar.Name;
    var existing=Value.personas.Find(persona=>persona.id=="builtin");
    if(existing?.name=="Vivi")existing.name=StockAvatar.Name;
   });
   foreach(var avatar in Value.avatars){
    if(avatar.notesInitialized)continue;
    avatar.notes=avatar.id=="builtin"?AvatarAttribution.BuiltIn():new AvatarNotes{
     role="",design=Guid.TryParseExact(avatar.id,"N",out _)?AvatarAttribution.ReadDesign(AssetPath(avatar.id,".vrm")):""
    };
    avatar.notesInitialized=true;
    initializedNotes=true;
   }
   for(int i=0;i<DesktopMotions.Labels.Length;i++) {
    string id=DesktopMotions.BuiltInId(i);
    if(Action(id)==null)Value.actions.Add(new ActionProfile{id=id,label=DesktopMotions.Labels[i],repetitions=i==1?3:i==18?6:1});
   }
   foreach(var action in Value.actions){
    if(!action.restSequence||!string.IsNullOrEmpty(action.desktopRestRole))continue;
    action.desktopRestRole=DesktopRestRole(action.label);
    initializedNotes|=action.desktopRestRole!=null;
   }
   if(initializedNotes&&LoadNotice==null&&File.Exists(path)){
    try{Save();}
    catch(Exception error)when(error is IOException or UnauthorizedAccessException){Debug.LogWarning("Avatar notes migration: "+error.GetType().Name);}
   }
  }

  public AvatarProfile Avatar(string id)=>Value.avatars.Find(a=>a.id==id);
  public ActionProfile Action(string id)=>Value.actions.Find(a=>a.id==id);
  internal static string DesktopRestRole(string label)=>label switch {
   "地坐·坐下再起身"=>"sit",
   "躺下·休息再起身"=>"lie",
   _=>null
  };

  internal string PersonaId(AvatarProfile avatar)=>string.IsNullOrEmpty(avatar?.personaId)?avatar?.id??"builtin":avatar.personaId;
  internal string CurrentPersonaId=>PersonaId(Avatar(Value.settings.avatarId));
  internal PersonaProfile CurrentPersona=>Value.personas.Find(item=>item.id==CurrentPersonaId)??DefaultPersona(CurrentPersonaId);
  internal PersonaProfile DefaultPersona(string id){
   var settings=Value.settings;
   return new PersonaProfile{id=id,name=id=="builtin"?settings.name:Avatar(id)?.name??settings.name,
    tone=settings.tone,initiative=settings.initiative};
  }
  internal string RoleNote=>Avatar(Value.settings.avatarId)?.notes?.role;
  internal bool Applies(MemoryItem item)=>string.IsNullOrEmpty(item.personaId)||item.personaId==CurrentPersonaId;

  internal bool SaveAvatarNotes(string id,AvatarNotes notes){
   var avatar=Avatar(id)??throw new ArgumentException("找不到这个角色。");
   if(notes==null)throw new ArgumentException("缺少角色档案内容。");
   var role=ProfileText.Checked(notes.role,"角色设定",AvatarNotes.RoleLimit);
   var design=ProfileText.Checked(notes.design,"模型来源",AvatarNotes.MaxLength);
   var appearance=ProfileText.Checked(notes.appearance,"外观描述",AvatarNotes.MaxLength);
   var previous=avatar.notes;
   bool roleChanged=(previous?.role??"")!=role;
   roleChanged|=(previous?.appearance??"")!=appearance;
   if(!roleChanged&&(previous?.design??"")==design)return false;
   avatar.notes=new AvatarNotes{role=role,design=design,appearance=appearance};
   try{Save();}
   catch{avatar.notes=previous;throw;}
   return roleChanged;
  }

  readonly GestureClipProbe dailyProbe=new();
  internal bool PrepareLocalMotion(ActionProfile action){
   if(action.localMotionConfigured)return false;
   bool changed=GestureMemory.BroadenMotionDefault(action);
   bool fits=GestureMemory.DailyCandidate(action)&&(DesktopMotions.BuiltInIndex(action.id)>=0||
    Guid.TryParseExact(action.id,"N",out _)&&dailyProbe.SupportsConversation(AssetPath(action.id,".vrma"),action.speed));
   bool local=action.autonomous||fits;
   changed|=local!=action.localMotion;
   action.localMotion=local;
   return changed;
  }
  internal void LoadSkills(string avatarId,CompanionExpressions expressions) {
   var faces=expressions.Profiles;
   bool changed=false;
   if(expressions.SimpleFish&&faces.Count==26){
    changed=Value.expressionSkills.RemoveAll(x=>x.avatarId==avatarId&&!faces.Exists(face=>face.id==x.expressionId))>0;
   }
   foreach(var action in Value.actions){
    if(!Value.dailyActionDefaultsChecked)changed|=GestureMemory.UpgradeActionDefault(action);
    changed|=GestureMemory.Seed(action);
    changed|=PrepareLocalMotion(action);
   }
   if(!Value.dailyActionDefaultsChecked){Value.dailyActionDefaultsChecked=true;changed=true;}
   if(!Value.catalogActionDefaultsChecked){Value.catalogActionDefaultsChecked=true;changed=true;}
   // SoftSmile was retired on the reviewed fish. Its absence must not
   // demote the remaining custom expressions to unnamed imported skills.
   bool commissioned=expressions.ReviewedFish||
    faces.Exists(f=>f.id=="custom:SoftSmile")&&faces.Exists(f=>f.id=="custom:ClosedSmile")&&faces.Exists(f=>f.id=="custom:傲娇撇嘴");
   foreach(var face in faces) {
    var record=Value.expressionSkills.Find(s=>s.avatarId==avatarId&&s.expressionId==face.id);
    GestureMemory.Seed(face,avatarId=="builtin"||commissioned);
    if(record==null){record=new FaceSkill{avatarId=avatarId,expressionId=face.id};Value.expressionSkills.Add(record);}
    if(commissioned&&!record.chatModeCustomized&&(face.id=="custom:SoftSmile"||face.id=="custom:ClosedSmile")&&
       record.description=="当前模型的自定义表情「"+face.name+"」。点名时可试播，具体神态与适用场景可在表情页补充。"){
     record.description=face.description;record.chatMode=face.chatMode;changed=true;
    }
    // Only migrate the previous stock description. Keep edited notes and chat permissions.
    if(avatarId=="builtin"&&!record.chatModeCustomized&&
       ((face.id=="custom:一肚子坏水"&&record.description=="侧眼歪嘴一笑，眼角闪光，像刚想到个鬼点子。")||
        (face.id=="custom:恶作剧得逞"&&record.description=="眯起一只眼笑出声，脸旁闪起星光，适合玩笑得逞时得意一下。")||
        (face.id=="custom:吐舌略略略"&&record.description=="单眼眨起，吐一小截舌头，适合友好的挑衅和逗趣。")||
        (face.id=="custom:恶作剧得逞"&&record.description=="双眼笑成月牙，脸颊泛红，露出一颗小虎牙。适合恶作剧得逞、逗到对方后忍不住笑出来。")||
        (face.id=="custom:得意哼哼"&&record.description=="抬眼斜睨，嘴角偏向一边，脸边一闪。适合猜中了、赢了一局或被夸后的自得。")||
        (face.id=="custom:得意哼哼"&&record.description=="一边眉毛挑起，眼皮半垂，嘴角歪向一边。适合猜对了、赢了一局或被夸后装作不在意。")||
        (face.id=="custom:绿豆嫌弃"&&record.description=="眯着眼往旁边瞥，小小的瞳孔配上省略号。适合接荒唐的梗、装作不买账。"))){
     record.description=face.description;changed=true;
    }
    if(commissioned&&face.id=="custom:唐笑"&&!record.chatModeCustomized&&
       (record.description=="双眼笑弯，脸颊微红，嘴角轻轻翘起，咧嘴露出一点上牙。适合熟人接梗、装傻或恶作剧得逞时傻乐。"||
        record.description=="双眼弯成两道月牙，脸颊微红，露出小小一排整齐的牙。适合熟人接梗、装傻或恶作剧得逞时傻乐。"||
        record.description=="笑弯双眼，脸颊泛红，咧嘴露出整排白牙。适合熟人互损、接住荒唐的梗或恶作剧得逞时夸张地笑，避免用于安慰和认真道歉。"||
        record.description=="一只眼睛眯得更深，脸颊泛红，嘴角歪着露出一点虎牙。适合熟人之间接梗、装傻或恶作剧后忍不住笑。")){
     record.description=face.description;changed=true;
    }
    if(!record.dailyDefaultChecked&&(face.id is "preset:blinkLeft" or "preset:blinkRight")){
     if(GestureMemory.IsOldFaceDefault(face.id,record.description,record.chatMode)){
      record.description=face.description;record.chatMode=face.chatMode;
     }
     record.dailyDefaultChecked=true;changed=true;
    }
    if(string.IsNullOrWhiteSpace(record.description)){record.description=face.description;changed=true;}
    if(!GestureMemory.Valid(record.chatMode)){record.chatMode=face.chatMode;changed=true;}
    if(!record.catalogDefaultChecked){
     if(GestureMemory.BroadenFaceDefault(face.id,record.chatMode,record.chatModeCustomized))record.chatMode=GestureChatMode.Auto;
     record.catalogDefaultChecked=true;changed=true;
    }
    face.faceEdited=record.chatModeCustomized||!string.Equals(record.description,face.description,StringComparison.Ordinal);face.description=record.description;face.chatMode=record.chatMode;
   }
   if(!changed)return;
   try {Save();}
   catch(Exception error)when(error is IOException or UnauthorizedAccessException){Debug.LogWarning("Gesture memory save: "+error.GetType().Name);}
  }

  internal void SaveExpression(string avatarId,ExpressionProfile face,string description,string chatMode) {
   var entry=Value.expressionSkills.Find(s=>s.avatarId==avatarId&&s.expressionId==face.id);
   if(entry==null)throw new InvalidOperationException("表情尚未加载，请稍后重试。");
   string previous=entry.description,previousMode=entry.chatMode;bool customized=entry.chatModeCustomized;
   entry.description=description;entry.chatMode=chatMode;entry.chatModeCustomized=true;
   try{Save();}
   catch{entry.description=previous;entry.chatMode=previousMode;entry.chatModeCustomized=customized;throw;}
   face.faceEdited=true;face.description=description;face.chatMode=chatMode;
  }

  public string AssetPath(string id,string extension) {
   if(!Guid.TryParseExact(id,"N",out _))throw new ArgumentException("无效资源 ID。");
   if(extension==".vrma"&&bundledClips.TryGetValue(id,out var bundled))return bundled;
   return Path.Combine(directory,id+extension);
  }

  internal bool DeleteAvatar(AvatarProfile avatar){
   var file=AssetPath(avatar.id,".vrm");
   var pending=file+".deleting";
   bool moved=File.Exists(file);
   if(moved)File.Move(file,pending);
   int index=Value.avatars.IndexOf(avatar);
   var oldLooks=Value.settings.looks;
   var oldSkills=Value.expressionSkills;
   Value.avatars.RemoveAt(index);
   Value.settings.looks=oldLooks.FindAll(look=>look.avatarId!=avatar.id);
   Value.expressionSkills=oldSkills.FindAll(skill=>skill.avatarId!=avatar.id);
   try{Save();}
   catch{
    Value.avatars.Insert(index,avatar);
    Value.settings.looks=oldLooks;
    Value.expressionSkills=oldSkills;
    if(moved)File.Move(pending,file);
    throw;
   }
   try{
    string cache=AssetPath(avatar.id,".faces");
    if(Directory.Exists(cache)&&(File.GetAttributes(cache)&FileAttributes.ReparsePoint)==0){
     foreach(var path in Directory.EnumerateFiles(cache)){
      var name=Path.GetFileName(path);
      if(name=="catalog.json"||name=="catalog.json.tmp"||name.Length==7&&name.EndsWith(".jpg")&&int.TryParse(name.Substring(0,3),out _))File.Delete(path);
     }
     if(!System.Linq.Enumerable.Any(Directory.EnumerateFileSystemEntries(cache)))Directory.Delete(cache);
    }
   }catch(Exception e)when(e is IOException or UnauthorizedAccessException){Debug.LogWarning("Could not remove expression previews.");}
   return CleanDeletedAsset(pending);
  }

  void RecoverAvatarDeletions(){
   foreach(var pending in Directory.EnumerateFiles(directory,"*.vrm.deleting")){
    var id=Path.GetFileName(pending).Split('.')[0];
    if(!Guid.TryParseExact(id,"N",out _)||Path.GetFileName(pending)!=id+".vrm.deleting")continue;
    var file=AssetPath(id,".vrm");
    try{
     if(Avatar(id)!=null&&!File.Exists(file))File.Move(pending,file);
     else CleanDeletedAsset(pending);
    }catch(Exception e)when(e is IOException or UnauthorizedAccessException){Debug.LogWarning("Could not recover the model file.");}
   }
  }

  static bool CleanDeletedAsset(string pending){
   try{File.Delete(pending);return true;}
   catch(Exception e)when(e is IOException or UnauthorizedAccessException){
    Debug.LogWarning("Could not clean up the removed model file.");
    return false;
   }
  }

  bool memoriesReady;
  int lifeRevision;
  string savedLife;
  LifeSnapshot Life()=>new LifeSnapshot{history=Value.history,relationships=Value.relationships,task=Value.task};
  void LoadCoreMemory()=>SyncMemories(new MemoryRequest{operation="load",seed=Value.memories,life=Life()});
  public MemorySnapshot CompanionRecords(string operation,string id,string stamp,string correction=null){
   var request=new MemoryRequest{directory=directory,operation=operation,archiveRole=CurrentPersonaId,id=id,archiveStamp=stamp};
   if(operation=="companion_correct"||operation=="companion_confirm"){
    if(string.IsNullOrWhiteSpace(id)||string.IsNullOrWhiteSpace(stamp))
     throw new InvalidOperationException("请重新打开档案，选择要修改的条目。");
    // Confirmation uses the candidate in Core under this exact stamp.
    // Only a correction may supply replacement text from the manager.
    if(operation=="companion_correct"){
     var value=(correction??"").Trim();
     if(value.Length==0||value.Length>120)throw new InvalidOperationException("更正内容需在 1 到 120 个字符之间。");
     request.item=new MemoryItem{content=value};
    }
   }
   var data=Newtonsoft.Json.JsonConvert.SerializeObject(request);
   var result=Newtonsoft.Json.JsonConvert.DeserializeObject<MemorySnapshot>(WorkerCall.Run(WorkerCall.CorePath,"--memory",data,4000));
   if(result==null||result.version!=1||!String.IsNullOrEmpty(result.error)||String.IsNullOrEmpty(result.archiveStamp)||result.memories==null)
    return new MemorySnapshot{error=result?.error??"当前核心未提供角色档案，请更新后重试。"};
   return result;
  }
  void SyncMemories(MemoryRequest request){
   request.directory=directory;
   string core=WorkerCall.CorePath;
   var result=Newtonsoft.Json.JsonConvert.DeserializeObject<MemorySnapshot>(WorkerCall.Run(core,"--memory",Newtonsoft.Json.JsonConvert.SerializeObject(request),4000));
   if(result==null||result.version!=1||result.memories==null)throw new InvalidOperationException(result?.error??"长期记忆暂时不可用。");
   Value.memories=result.memories;memoriesReady=true;
   if((request.operation=="load"||request.operation=="import")&&result.life!=null){
    Value.history=result.life.history??new List<MemoryItem>();
    Value.relationships=result.life.relationships??new List<RelationshipView>();
    Value.task=result.life.task;
    savedLife=Newtonsoft.Json.JsonConvert.SerializeObject(Life());
    lifeRevision=result.revision;
   }
   if(request.operation=="life")lifeRevision=result.revision;
  }
  void EditMemories(MemoryRequest request){
   if(!memoriesReady)LoadCoreMemory();
   SyncMemories(request);
  }
  public void Forget(string id,string label=null)=>EditMemories(new MemoryRequest{operation=label==null?"delete":"deleteLabel",id=id,label=label});

  public void Save() {
   string temp=path+".tmp";
   var snapshot=Value.memories;
   var life=Life();
   string state=Newtonsoft.Json.JsonConvert.SerializeObject(life);
   if(memoriesReady&&state!=savedLife){
    SyncMemories(new MemoryRequest{operation="life",life=life,revision=lifeRevision});
    savedLife=state;
   }
   try{
    if(memoriesReady){Value.memories=null;Value.history=null;Value.relationships=null;Value.task=null;}
    File.WriteAllText(temp,JsonUtility.ToJson(Value,true));
   }finally{Value.memories=snapshot;Value.history=life.history;Value.relationships=life.relationships;Value.task=life.task;}
   if(File.Exists(path))File.Replace(temp,path,null);
   else File.Move(temp,path);
  }

  public MemoryItem Remember(string id,string label,string content,string personaId=null,bool localOnly=false) {
   var item=new MemoryItem{id=string.IsNullOrEmpty(id)?Guid.NewGuid().ToString("N"):id,personaId=personaId,localOnly=localOnly,
    label=label,content=content,source="用户填写",updated=DateTime.Now.ToString("yyyy-MM-dd HH:mm")};
   EditMemories(new MemoryRequest{operation="upsert",item=item});return item;
  }

  public bool Preference(string label)=>Value.memories.Exists(m=>Applies(m)&&m.label==label&&m.content=="启用");

  public void Record(string label,string content) {
   if(!Value.settings.rememberHistory)return;
   AddHistory(label,content,CurrentPersonaId);
   Save();
  }

  void AddHistory(string label,string content,string personaId) {
   Value.history.Insert(0,new MemoryItem{id=Guid.NewGuid().ToString("N"),label=label,content=content,personaId=personaId,
    source="任务回执",updated=DateTime.Now.ToString("yyyy-MM-dd HH:mm")});
   if(Value.history.Count>30)Value.history.RemoveAt(Value.history.Count-1);
  }

  public WatchTask StartCheck(string target,bool demo,bool defer) {
   if(Value.task!=null&&(Value.task.phase=="checking"||Value.task.phase=="waiting"))
    throw new InvalidOperationException("已有未汇报的事项，请先处理或取消它。");
   var task=new WatchTask{id=Guid.NewGuid().ToString("N"),target=target,personaId=CurrentPersonaId,isDemo=demo,phase="checking",
    waitForFocusExit=defer,created=DateTime.UtcNow.ToString("o"),expires=DateTime.UtcNow.AddDays(1).ToString("o")};
   Value.task=task;Save();return task;
  }

  public void FinishCheck(string id,string result,bool success) {
   var task=Value.task;
   if(task==null||task.id!=id||task.phase!="checking")return;
   task.result=result;task.phase=success?"waiting":"failed";Save();
  }

  public string ReportCheck(bool focused,bool force=false) {
   var task=Value.task;
   if(task==null||task.phase!="waiting"||(!force&&focused))return null;
   if(ExpirePendingCheck())return null;
   var previous=Value.history;
   if(Value.settings.rememberHistory) {
    Value.history=new List<MemoryItem>(previous);
    AddHistory("检查文件夹",task.result,task.personaId);
   }
   task.phase="reported";
   try {Save();}
   catch {task.phase="waiting";Value.history=previous;throw;}
   return task.result;
  }

  public void RestoreCheck() {
   var task=Value.task;
   if(task==null)return;
   if(task.phase=="checking") { task.phase="interrupted";task.result="上次退出时还在检查，可以重新发起。";Save(); }
   else ExpirePendingCheck();
  }

  public bool ExpirePendingCheck() {
   var task=Value.task;
   if(task?.phase!="waiting"||!Expired(task))return false;
   task.phase="expired";Save();return true;
  }

  public bool DismissCheckOffer(string id) {
   var task=Value.task;
   if(task?.phase!="waiting"||task.id!=id||task.reportOfferDismissed||ExpirePendingCheck())return false;
   task.reportOfferDismissed=true;
   try {Save();}
   catch {task.reportOfferDismissed=false;throw;}
   return true;
  }

  static bool Expired(WatchTask task)=>!DateTime.TryParse(task.expires,CultureInfo.InvariantCulture,DateTimeStyles.RoundtripKind,out var expires)||expires<=DateTime.UtcNow;

  public bool CancelCheck() {
   if(Value.task==null||(Value.task.phase!="checking"&&Value.task.phase!="waiting"))return false;
   Value.task.phase="cancelled";Value.task.result="你已取消这件事。";Save();return true;
  }
 }
}
