using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using UnityEngine;

namespace Mori {
 public sealed partial class So1MateApp {
  PersonaTrialView personaTrial;

  PersonaProfile SelfDescriptionDraft(ControlRequest request){
   var current=memory.CurrentPersona;
   if(request.id!=current.id)throw new InvalidOperationException("角色已切换，请重新编辑。");
   string description=ProfileText.Checked(request.description,"自述",PersonaProfile.SelfDescriptionLimit);
   return new PersonaProfile{id=current.id,name=Required(request.text,24,"角色名字"),selfDescription=description,
    tone=current.tone,initiative=current.initiative,expressionStrength=current.expressionStrength};
  }

  void SaveSelfDescription(ControlRequest request){
   var draft=SelfDescriptionDraft(request);
   var list=memory.Value.personas;
   int index=list.FindIndex(item=>item.id==draft.id);
   var previous=index<0?null:list[index];
   if(index<0)list.Add(draft);else list[index]=draft;
   try{memory.Save();}
   catch{if(index<0)list.Remove(draft);else list[index]=previous;throw;}
   personaTrial=null;InvalidateModelContext();
  }

  void StartPersonaTrial(ControlRequest request){
   if(personaTrial?.pending==true)throw new InvalidOperationException("上一句还在试镜。");
   var draft=SelfDescriptionDraft(request);
   string prompt=Required(request.extra,280,"试镜台词");
   var trial=new PersonaTrialView{personaId=draft.id,pending=true};
   personaTrial=trial;
   if(!ChatBackendAvailable){
    var description=draft.SelfDescription();
    bool rest=prompt.Contains("累")||prompt.Contains("难过")||prompt.Contains("安静");
    bool performance=prompt.Contains("跳")||prompt.Contains("表演");
    trial.text=rest?"我在，歇一会儿吧。":
     performance&&description.Contains("拒绝")?"再来一遍？我申请休息一下。":
     description.Contains("抽象")?"嗯……刚才我的脑袋加载了一下。":description.Contains("俏皮")||description.Contains("调皮")?"在呢。偷偷叫我有什么事？":"我听着呢。";
    trial.expression=rest?"放松":performance?"撇嘴":"眨眼";trial.action=rest?"保持当前姿态":"看过来";
    trial.detail="本地示例。连接模型后可以按自述试答更多场景。";
    trial.pending=false;return;
   }
   var plan=PlanGestures(prompt);
   var config=Settings.connection;
   if(SelfManagedChat)config=new ModelProfile{provider="core",baseUrl="",model="本地核心",enabled=true};
   else config=new ModelProfile{provider=config.provider,baseUrl=config.baseUrl,model=config.model,enabled=config.enabled,includeMemory=false};
   var context=ModelContext(prompt,plan,Array.Empty<CapabilityDefinition>(),draft);
   // This independent turn has no conversation history and never applies the model's decisions.
   var turn=new ConversationTurn(context,prompt,false,Array.Empty<ConversationMessage>(),CancellationToken.None,false);
   var backend=new ModelConnection(()=>profileDirectory,()=>draft.id);
   StartCoroutine(backend.Ask(config,turn,result=>{
    if(personaTrial!=trial)return;
    trial.pending=false;
    trial.detail=result.Error??"仅预览台词和动作建议。";
    trial.text=result.Reply?.text;
    string actionId=SelectDialogueAction(plan,result.Reply);
    trial.action=plan.actions.Find(a=>a.id==actionId)?.label??"保持当前动作";
    string expression=SelectDialogueExpression(plan,result.Reply);
    trial.expression=plan.expressions.Find(a=>a.id==expression)?.label??"保持当前表情";
   }));
  }

  [Serializable] sealed class KnowledgeDocument {
   public string id,name,updated,personaId,body,material;
   public ResearchReceipt research;
  }
  [Serializable] sealed class KnowledgeFile { public List<KnowledgeDocument> documents; }
  List<KnowledgeDocument> knowledgeDocuments;
  string KnowledgePath=>Path.Combine(profileDirectory,"knowledge-v1.json");
  List<KnowledgeDocument> KnowledgeDocuments=>knowledgeDocuments??=ReadResidentHistory<KnowledgeFile>(KnowledgePath)?.documents??new List<KnowledgeDocument>();
  IEnumerable<KnowledgeDocument> CurrentKnowledge()=>KnowledgeDocuments.Where(x=>x!=null&&x.personaId==memory.CurrentPersonaId);
  KnowledgeEntry[] KnowledgeIndex()=>CurrentKnowledge().Select(x=>new KnowledgeEntry{id=x.id,name=x.name,updated=x.updated,routine=x.research?.routine,material=x.material}).ToArray();
  ResearchReceipt OpenStudyForCurrentPersona(){
   // A newer delegation, including a cancellation, supersedes a stale retry.
   var last=conversation.AsEnumerable().Reverse().FirstOrDefault(x=>x.personaId==memory.CurrentPersonaId&&
     !x.historyExcluded&&x.response?.goal=="dsh_research"&&x.response.personaId==memory.CurrentPersonaId);
   var r=last?.response?.unfinishedStudy;
   return r?.state=="interrupted"&&r.owner==memory.CurrentPersonaId&&r.taskId==last.response.relatedOperationId&&
     (r.brief==null||ValidLocalBrief(r.brief,r.owner))?r:null;
  }
  static bool ValidLocalBrief(CoachingReceipt b,string persona)=>b?.version==1&&b.kind=="brief"&&b.owner==persona&&
    Guid.TryParseExact(b.id,"N",out _)&&new[]{b.aim,b.scene,b.advice,b.deliverable,b.publicFocus}
     .All(s=>s==null||s.Length<=180&&!s.Any(char.IsControl));

  ResearchReceipt[] ResearchContext(){
   var saved=CurrentKnowledge().Select(d=>d.research).Where(x=>x?.version==1&&x.saved&&x.owner==memory.CurrentPersonaId);
   var recent=conversation.AsEnumerable().Reverse().Where(x=>x.role=="assistant"&&x.personaId==memory.CurrentPersonaId)
    .Select(x=>x.response?.research).Where(x=>x?.version==1&&!x.saved&&x.owner==memory.CurrentPersonaId);
   // A deleted library entry must not be recreated from a transcript.
   var known=saved.Select(r=>r.id).ToHashSet();
   var menu=saved.Concat(recent.Where(r=>!known.Contains(r.id)&&r.state!="awaiting_delivery"&&r.state!="aim"&&r.state!="references"&&string.IsNullOrEmpty(r.lessonEvent)))
    .OrderByDescending(x=>x.utc,StringComparer.Ordinal).GroupBy(x=>x.id).Select(g=>g.First()).ToArray();
   return menu.Take(8).Concat(menu.Skip(8).Where(x=>x.routine?.version==1)).Take(40)
    .Select(r=>Newtonsoft.Json.Linq.JObject.FromObject(r).ToObject<ResearchReceipt>()).ToArray();
  }
  // Keep informal coaching separate from verified research and from grants
  // to rehearse in a live room. A response can have both kinds of evidence.
  static bool ValidCoaching(CoachingReceipt r,string persona,string line)=>
   r?.version==1&&r.owner==persona&&Guid.TryParseExact(r.id,"N",out _)&&
   (r.kind is ("aim" or "scene" or "coach")||ValidLocalBrief(r,persona))&&r.line==line&&!string.IsNullOrWhiteSpace(line)&&line.Length<=300&&
   new[]{r.aim,r.scene,r.advice}.All(s=>s==null||s.Length<=180&&!s.Any(char.IsControl));
  CoachingReceipt[] DeliveredCoaching()=>conversation.Where(x=>x.role=="assistant"&&!x.historyExcluded&&
    x.personaId==memory.CurrentPersonaId&&x.response?.personaId==memory.CurrentPersonaId&&
    x.response.coaching?.delivered==true&&ValidCoaching(x.response.coaching,x.personaId,x.text))
   .Select(x=>x.response.coaching).GroupBy(x=>x.id).Select(g=>g.Last()).TakeLast(12).ToArray();
  void AwaitCoachingDelivery(ResponseRecord owner,CoachingReceipt receipt,SubjectFrame frame,string expected){
   if(!frame.learn||!frame.store||!LessonsOn||receipt.delivered||!ValidCoaching(receipt,owner.personaId,expected))return;
   owner.commitLesson+=()=>{
    var line=conversation.LastOrDefault(l=>l.response==owner&&l.role=="assistant");
    if(line==null||line.historyExcluded||owner.historyExcluded||!LessonsOn||owner!=currentResponse||
       owner.personaId!=memory.CurrentPersonaId||owner.performanceAvatarRevision!=gestureAvatarRevision||
       owner.interruptedLine||!string.IsNullOrEmpty(owner.interruptSource)||
       owner.status is "superseded" or "interrupted" or "cancelled"||line.text!=expected||
       owner.coaching!=null||!ValidCoaching(receipt,line.personaId,line.text))return;
    receipt.delivered=true;receipt.utc=DateTime.UtcNow.ToString("o",CultureInfo.InvariantCulture);
    owner.coaching=receipt;
    chatHistoryDirty=true;chatRevision++;
   };
  }
  // Core proposes the change. The host owns the delivery clock and merges
  // against the latest stored counters, including any concurrent room replies.
  static LessonEvent[] AppendDelivered(LessonEvent[] prior,LessonEvent[] added)=>
   (prior??Array.Empty<LessonEvent>()).Where(e=>e!=null).Concat(added).TakeLast(32).ToArray();
  static bool MergeLesson(LearnedRoutine p,LearnedRoutine prior,bool privatePractice=false){
   var old=prior?.events??Array.Empty<LessonEvent>();
   var added=(p.events??Array.Empty<LessonEvent>()).Where(e=>e!=null&&e.stamp==p.stamp&&
    !old.Any(x=>x?.id==e.id)).ToArray();
   if(added.Length>2||added.Length==2&&(added[0].kind is not ("correction" or "approval")||added[1].kind!="trial")||
      added.Length!=0&&!Guid.TryParseExact(p.stamp,"N",out _))return false;
   int trials=prior?.trials??0,used=prior?.applications??0;
   int corrections=prior?.corrections??0,approvals=prior?.approvals??0;
   string now=DateTime.UtcNow.ToString("o",CultureInfo.InvariantCulture);
   p.lastApplied=prior?.lastApplied;
   foreach(var e in added){
    if(!Guid.TryParseExact(e.id,"N",out _)||added.Count(x=>x.id==e.id)!=1)return false;
    switch(e.kind){
     case "trial":trials++;break;
     case "chat":
      if(prior==null||prior.paused||(!privatePractice&&(prior.stage!="ready"||prior.approvals<=0))||
         prior.trials<=Math.Max(0,prior.revisedAfterTrial))return false;
      used++;p.lastApplied=now;break;
     case "approval":
      if(prior==null||prior.paused||prior.stage=="ready"||trials<=Math.Max(0,prior.revisedAfterTrial))return false;
      approvals++;break;
     case "correction":corrections++;break;
     default:return false;
    }
    e.utc=now;
   }
   if(p.trials!=trials||p.applications!=used||p.corrections!=corrections||p.approvals!=approvals)return false;
   p.events=AppendDelivered(old,added);
   p.liveUses=prior?.liveUses??0;p.lastLiveApplied=prior?.lastLiveApplied;
   p.simulationUses=prior?.simulationUses??0;p.lastSimulationApplied=prior?.lastSimulationApplied;
   return true;
  }
  void AwaitStudyDelivery(ResponseRecord owner,ResearchReceipt candidate,SubjectFrame context,string expected,StudyReport material=null){
   owner.commitLesson+=()=>{
    var line=conversation.LastOrDefault(l=>l.response==owner&&l.role=="assistant");
    if(line==null||line.historyExcluded||line.text!=expected||string.IsNullOrWhiteSpace(expected)||
       owner!=currentResponse||owner.personaId!=memory.CurrentPersonaId||owner.performanceAvatarRevision!=gestureAvatarRevision||
       owner.interruptedLine||!string.IsNullOrEmpty(owner.interruptSource)||owner.status is "superseded" or "interrupted" or "cancelled"||
       owner.actionResult is "skipped" or "failed" or "cancelled" or "interrupted"||owner.speech?.state=="interrupted"||
       line.source?.StartsWith("本机 · 动作回执")==true)return;
    ArchiveStudy(candidate,context);
    if(candidate.saved){
     owner.research=candidate;
     if(material!=null)PublishStudyMaterial(candidate,material);
    }
    else if(owner.research!=null)owner.research.reason=candidate.reason;
    chatHistoryDirty=Settings.saveLocalConversation;chatRevision++;
   };
  }
  void ConfirmStudyDelivery(ChatLine line){
   var owner=line?.response;
   if(line?.role!="assistant"||owner?.commitLesson==null||owner!=currentResponse||stage?.owner==owner||
      owner.actionResult=="loading")return;
   var commit=owner.commitLesson;owner.commitLesson=null;
   commit();
  }
  // Material is displayed as plain text. It is never a path, an instruction,
  // or permission to write a file. Do not attach unshown examples.
  void PublishStudyMaterial(ResearchReceipt r,StudyReport material){
   if(material?.version!=1||material.save||r?.saved!=true||r.owner!=memory.CurrentPersonaId||
      material.owner!=r.owner||material.studyId!=r.id||!LessonsOn||!CheckedStudyText(material.markdown,r))return;
   var current=CurrentKnowledge().FirstOrDefault(d=>d.research?.id==r.id);
   if(current==null||current.research.routine?.stamp!=r.routine?.stamp||current.research.utc!=r.utc)return;
   string old=current.material;current.material=material.markdown;
   try{WriteResidentHistory(KnowledgePath,new KnowledgeFile{documents=KnowledgeDocuments});}
   catch(Exception e)when(e is IOException or UnauthorizedAccessException){current.material=old;return;}
   TraceDelegate("material saved, characters="+current.material.Length);
   if(currentResponse?.research?.id==r.id)
    AddChat("notice","学习材料已整理好，可在「性格与记忆 → 记忆 → 知识库」里查看。","学习材料",currentResponse,true);
  }
  void ArchiveStudy(ResearchReceipt r,SubjectFrame frame){
   r.saved=false;
   if(r.owner!=memory.CurrentPersonaId||!frame.learn||!frame.store||!Settings.connection.includeMemory||!Settings.saveLocalConversation||
      !DiaryAI||Relation().pauseLearning||r.state!="done"||r.sources==null||r.sources.Length==0||
      string.IsNullOrWhiteSpace(r.note)||string.IsNullOrWhiteSpace(r.topic)){
    r.reason="未写入知识库，请检查记忆和本地保存设置";return;
   }
   var next=KnowledgeDocuments.ToList();
   var prior=CurrentKnowledge().FirstOrDefault(d=>d.research?.id==r.id);
   bool revising=frame.studies?.Any(s=>s.id==r.id&&s.saved)==true;
   if(prior==null&&revising){r.reason="资料已移除，未恢复";return;}
   if(prior!=null){
    var expected=frame.studies?.FirstOrDefault(s=>s.id==r.id&&s.saved);
    var before=prior.research.routine;
    if(expected==null||expected.routine?.stamp!=before?.stamp||expected.utc!=prior.research.utc){
     r.reason="学习设置已变化，本轮不覆盖";return;
    }
    if(before!=null&&r.routine?.version!=1){r.reason="学习版本不一致，保留原记录";return;}
    if(r.routine?.version==1){
     // A model cannot grant the live room access. Only carry forward an existing matching grant.
     r.routine.liveAllowed=before?.liveAllowed==true&&before.pattern==r.routine.pattern&&
       before.publicPolicy==r.routine.publicPolicy&&before.how==r.routine.how&&before.when==r.routine.when&&
       before.avoid==r.routine.avoid&&before.corrections==r.routine.corrections&&GrantedLesson(r.routine);
    }
    next.Remove(prior);
   }else if(r.routine!=null)r.routine.liveAllowed=false;
   var prev=prior?.research;
   var routine=prev?.routine;
   bool practice=prev?.executor=="dsh"&&prev.owner==r.owner&&prev.saved&&prev.state=="done"&&
    ValidLocalBrief(prev.brief,r.owner)&&prev.sources?.Any(s=>s?.via=="dsh"&&!string.IsNullOrEmpty(s.quote))==true&&
    routine?.stage=="trial"&&routine.corrections==0&&!routine.paused&&routine.trials>0&&
    routine.events?.Any(e=>e?.kind=="trial"&&!string.IsNullOrEmpty(e.stamp)&&!string.IsNullOrWhiteSpace(e.line))==true&&
    r.routine?.stage=="trial"&&r.routine.how==routine.how&&r.routine.when==routine.when&&r.routine.avoid==routine.avoid;
   if(r.routine!=null&&(r.routine.version!=1||!MergeLesson(r.routine,prior?.research.routine,practice))){
    r.reason="学习回执与记录不一致，本轮未计入";return;
   }
   if(next.Count>=40){r.reason="知识库已满，未写入";return;}
   r.saved=true;
   var body=r.topic+" · "+r.query+"\n"+r.note+"\n"+r.method+
      (string.IsNullOrEmpty(r.aim)?"":"\n目标 · "+r.aim)+
      (string.IsNullOrEmpty(r.reflection)?"":"\n我的判断 · "+r.reflection)+
      (string.IsNullOrEmpty(r.experiment)?"":"\n下次试验 · "+r.experiment)+
      (string.IsNullOrEmpty(r.coaching)?"":"\n用户补充 · "+r.coaching);
   next.Insert(0,new KnowledgeDocument{id=prior?.id??Guid.NewGuid().ToString("N"),name=(r.executor=="dsh"?"DSH 学习 · ":"网页学习 · ")+Limit(r.topic,65),
     updated=DateTimeOffset.Now.ToString("o",CultureInfo.InvariantCulture),personaId=memory.CurrentPersonaId,body=body,material=prior?.material,
    research=Newtonsoft.Json.Linq.JObject.FromObject(r).ToObject<ResearchReceipt>()});
   try{WriteResidentHistory(KnowledgePath,new KnowledgeFile{documents=next});knowledgeDocuments=next;}
   catch(Exception e)when(e is IOException or UnauthorizedAccessException){r.saved=false;r.reason="知识库写入失败";}
  }

  bool LessonsOn=>Settings.connection.includeMemory&&DiaryAI&&!Relation().pauseLearning&&Settings.saveLocalConversation;
  // An export is not an instruction to a shell, a general file tool or DSH.
  // Neither the directory nor a single filename character comes from Core.
  sealed class StudyFileRequest {
   public ResponseRecord owner;
   public string avatar,profile,markdown,filename,stamp,studyId;
   public KnowledgeDocument source;
   public float until;
  }
  StudyFileRequest studyFileConsent;
  static readonly Regex UnsafeReportText=new Regex(
   @"[\x00-\x09\x0b-\x1f\x7f<>\x60\\\[\]\p{Cf}]|^ {4}|~~~|(?:https?|file|ftp|javascript|vbscript|data|mailto|shell)\s*:|(?:\w:)?//|(?:[a-z]:/)|\{\{|\}\}|(?:\w[\w.+-]*@[\w.-]+\.[a-z]+)|(?<!\d)(?:1[3-9]\d{9}|\d{15,19})(?!\d)|\bsk-[\w-]{8,}|\b(?:bearer|password|api[_ -]?key|authorization|secret|token)\b|(?:密码|密钥|口令|证件号|手机号|验证码)\s*[:：=是]",
   RegexOptions.IgnoreCase|RegexOptions.CultureInvariant,TimeSpan.FromMilliseconds(100));
  static bool CheckedStudyText(string report,ResearchReceipt proof){
   if(proof?.version!=1||!proof.saved||proof.state!="done"||string.IsNullOrWhiteSpace(proof.note)||
      proof.sources==null||report is not {Length:>20 and <=6000}||!report.StartsWith("# ",StringComparison.Ordinal))return false;
   bool cited=false;
   foreach(var row in report.Split('\n')){
    if(row.StartsWith("https://",StringComparison.Ordinal)){
     if(row.Length>1500||row.Any(c=>char.IsWhiteSpace(c)||char.IsControl(c)||"<>[]\\\x60".Contains(c))||
        !Uri.TryCreate(row,UriKind.Absolute,out var uri)||uri.Scheme!="https"||!uri.IsDefaultPort||
        uri.HostNameType!=UriHostNameType.Dns||uri.IsLoopback||!uri.Host.Contains('.')||uri.UserInfo.Length!=0||
        !proof.sources.Any(s=>s?.url==row&&!string.IsNullOrWhiteSpace(s.quote))||
        Regex.IsMatch(Uri.UnescapeDataString(row),@"(?i)[?&#](?:[\w.-]*(?:token|secret|password|signature)|key|api[_-]?key|auth|code|session|cookie|sid)="))return false;
     cited=true;
    }else if(UnsafeReportText.IsMatch(row))return false;
   }
   return cited;
  }
  void FileDecision(ResponseRecord owner,string state,string line,string path=null){
   owner.studyFile=path;owner.studyFileState=owner.status=state;
   RecordTurnEffect(owner,"file","study_markdown",state);
   chatHistoryDirty=Settings.saveLocalConversation;chatRevision++;
   if(currentResponse!=owner||memory.CurrentPersonaId!=owner.personaId||line==null)return;
   // Do not put the Windows account name into the conversation sent to the model.
   session.UseDisplayedReply(line);
   AddChat("notice",path==null?line:line+"\n"+path,"本机 · 学习笔记",owner);
  }
  void ProposeStudyFile(ResponseRecord owner,StudyReport draft,SubjectFrame input){
   var source=CurrentKnowledge().FirstOrDefault(d=>d.research?.id==draft.studyId);
   var proof=source?.research;
   string markdown=draft.markdown?.Replace("\r\n","\n");
   bool valid=draft.version==1&&draft.save&&draft.owner==owner.personaId&&draft.owner==memory.CurrentPersonaId&&
    !string.IsNullOrWhiteSpace(draft.studyId)&&draft.title is {Length:>0 and <=120}&&!draft.title.Any(char.IsControl)&&
    owner.studyFileState==null&&input.learn&&input.store&&LessonsOn&&pendingQuestion==null&&
    proof?.owner==draft.owner&&input.studies?.Any(s=>s?.id==draft.studyId&&s.saved&&s.owner==proof.owner&&s.utc==proof.utc&&
      s.routine?.stamp==proof.routine?.stamp&&s.note==proof.note)==true;
   try{valid=valid&&!UnsafeReportText.IsMatch(draft.title)&&CheckedStudyText(markdown,proof);}
   catch(RegexMatchTimeoutException){valid=false;}
   if(!valid){
    FileDecision(owner,"failed","没有保存。请确认当前角色的学习笔记仍可用，正文只有普通文字和已核验的公开来源。");return;
   }
   var request=new StudyFileRequest{owner=owner,avatar=Settings.avatarId,profile=profileDirectory,
    source=source,studyId=proof.id,stamp=proof.routine?.stamp,markdown=markdown,until=Time.realtimeSinceStartup+180,
    filename="守一桌伴-学习笔记-"+DateTime.Now.ToString("yyyyMMdd-HHmmss-fff",CultureInfo.InvariantCulture)+".md"};
   const string ask="在 Windows 桌面新建这份学习笔记吗？";
   string summary="《"+Limit(draft.title,38)+"》 · "+markdown.Length+" 字\n"+request.filename+"\n仅保存这一次，不覆盖已有文件。\n"+ask;
   AskQuestion(ask,new[]{"保存到桌面","取消"},fullReply:summary,permission:true,noticeSource:"学习笔记 · 等你确认");
   studyFileConsent=request;owner.goal="export_study";owner.studyFileState=owner.status="awaiting_confirmation";
   RecordTurnEffect(owner,"file","study_markdown",owner.studyFileState);
   session.UseDisplayedReply("学习笔记已整理好，等待确认保存，尚未写入桌面。");
  }
  void DismissStudyFile(){
   var request=studyFileConsent;if(request==null)return;
   studyFileConsent=null;
   if(editorQuestionId==pendingQuestion?.id)editorQuestionId=null;
   if(desktopReply==questionBody){desktopReply=null;desktopReplyUntil=0;}
   FileDecision(request.owner,"cancelled",null);
  }
  static string WriteStudyFile(StudyFileRequest request){
   string folder=Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
   if(string.IsNullOrEmpty(folder)||!Directory.Exists(folder)||!Path.IsPathRooted(folder)||
      folder.StartsWith(@"\\",StringComparison.Ordinal))throw new IOException();
   string path=Path.Combine(folder,request.filename);
   var utf8=new System.Text.UTF8Encoding(false,true);
   var bytes=utf8.GetBytes(request.markdown);
   using(var file=new FileStream(path,FileMode.CreateNew,FileAccess.ReadWrite,FileShare.None)){
    file.Write(bytes,0,bytes.Length);
    file.Flush(true);file.Position=0;
    using var reader=new StreamReader(file,utf8,false);
    if(reader.ReadToEnd()!=request.markdown)throw new IOException();
   }
   return path;
  }
  void AnswerStudyFile(string option,string answer){
   var request=studyFileConsent;studyFileConsent=null;
   ClearQuestion();editorQuestionId=null;desktopReplyUntil=0;
   var owner=request.owner;
   if(option!="first"||owner!=currentResponse||owner.studyFileState!="awaiting_confirmation"||
      Time.realtimeSinceStartup>=request.until||modelStatusLive.pending||memory.CurrentPersonaId!=owner.personaId||
      Settings.avatarId!=request.avatar||profileDirectory!=request.profile||!LessonsOn||
      !CurrentKnowledge().Contains(request.source)||request.source.research?.id!=request.studyId||
      request.source.research?.routine?.stamp!=request.stamp||request.source.research.owner!=owner.personaId||
      !request.source.research.saved||request.source.research.state!="done"){
    FileDecision(owner,"cancelled",option=="first"?"笔记、角色或权限已变化，或确认已过期。未写入桌面。":"已取消，未写入桌面。");
    if(option=="write")BeginChat(answer);
    return;
   }
   string path;
   try{path=WriteStudyFile(request);}
   catch(Exception e)when(e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException or System.Security.SecurityException){
    FileDecision(owner,"failed","桌面文件未能完成写入和校验。请检查访问权限或是否存在同名文件。");return;
   }
   FileDecision(owner,"completed","已保存到桌面并核对正文。",path);
  }
  string SetLessonAccess(string id,string kind,bool enabled){
   var d=CurrentKnowledge().FirstOrDefault(x=>x.id==id);
   var p=d?.research?.routine;
   if(p?.version!=1)throw new ArgumentException("这份资料没有形成可练习的技能。");
   if(kind=="live"&&enabled&&!GrantedLesson(p))
    throw new ArgumentException("先练习并认可这项适合直播的技巧。");
   if(kind=="live"&&enabled&&CurrentKnowledge().Any(x=>x!=d&&x.research?.routine?.liveAllowed==true&&x.research.routine.pattern==p.pattern))
    throw new ArgumentException("已有相同互动方式的直播技巧在用，请先关闭原技巧。");
   if(kind!="live"&&kind!="use")throw new ArgumentException("无效的技能设置。");
   var copy=Newtonsoft.Json.Linq.JObject.FromObject(p).ToObject<LearnedRoutine>();
   if(kind=="live")copy.liveAllowed=enabled;
   else {copy.paused=!enabled;if(!enabled)copy.liveAllowed=false;}
   copy.stamp=Guid.NewGuid().ToString("N");
   d.research.routine=copy;
   try{WriteResidentHistory(KnowledgePath,new KnowledgeFile{documents=KnowledgeDocuments});}
   catch{d.research.routine=p;throw;}
   return enabled?"技能设置已更新。":"已停止使用，原资料仍在。";
  }
  // The transport is a closed vocabulary, even for edited or imported profiles.
  // Never send notes, private feedback or persona-specific text to the room.
  static bool GrantedLesson(LearnedRoutine p)=>p?.version==1&&!p.paused&&p.stage=="ready"&&p.approvals>0&&
   p.trials>Math.Max(0,p.revisedAfterTrial)&&p.pattern is ("welcome" or "retort" or "invite" or "explain" or "encourage")&&
   (string.IsNullOrEmpty(p.publicPolicy)||p.publicPolicy.Length<=100&&p.publicPolicy.Split(',').Length<=6&&
    p.publicPolicy.Split(',').All(c=>c is "greet" or "echo" or "orient" or "offer" or "choice" or "selfJoke" or "answer" or "example" or "comfort" or "quiet" or "noAsk" or "noName" or "noMock"));
  LearnedRoutine[] LiveGrants()=>LessonsOn?CurrentKnowledge().Where(d=>d.research?.version==1&&d.research.saved&&
   d.research.state=="done"&&d.research.owner==memory.CurrentPersonaId).Select(d=>d.research.routine)
   .Where(p=>GrantedLesson(p)&&p.liveAllowed&&Guid.TryParseExact(p.stamp,"N",out _))
   .GroupBy(p=>p.pattern).Select(g=>g.First()).Take(5).ToArray():Array.Empty<LearnedRoutine>();
  string[] LiveLessons()=>LiveGrants().Select(p=>p.pattern).ToArray();
  bool MarkLiveLesson(string pattern,string stamp,string scene,string id,bool simulation){
   if(!Guid.TryParseExact(id,"N",out _))return false;
   var p=LiveGrants().FirstOrDefault(x=>x.pattern==pattern&&x.stamp==stamp);
   if(p==null||p.events?.Any(x=>x?.id==id)==true)return false;
   // id is the host's random LocalComment key. Never retain room identifiers,
   // aliases, viewer text or even the reply (which could echo someone).
   var label=(string.IsNullOrEmpty(scene)?pattern:scene) switch{
    "welcome"=>"迎接新观众","invite"=>"邀请参与","explain"=>"解答问题","retort"=>"回应玩笑","encourage"=>"鼓励观众",_=>null};
   if(label==null)return false;
   var item=new LessonEvent{id=id,stamp=stamp,kind=simulation?"simulation":"live",scene=label,
    utc=DateTime.UtcNow.ToString("o",CultureInfo.InvariantCulture)};
   var prior=p.events;
   string previous=simulation?p.lastSimulationApplied:p.lastLiveApplied;
   p.events=AppendDelivered(prior,new[]{item});
   if(simulation){p.simulationUses++;p.lastSimulationApplied=item.utc;}
   else{p.liveUses++;p.lastLiveApplied=item.utc;}
   try{WriteResidentHistory(KnowledgePath,new KnowledgeFile{documents=KnowledgeDocuments});return true;}
   catch(Exception e)when(e is IOException or UnauthorizedAccessException){
    p.events=prior;
    if(simulation){p.simulationUses--;p.lastSimulationApplied=previous;}
    else{p.liveUses--;p.lastLiveApplied=previous;}
    return false;
   }
  }

  void ImportKnowledge(ControlRequest request){
   var file=request.attachments?.Length==1?request.attachments[0]:null;
   string body=(file?.excerpt??"").Trim();
   if(string.IsNullOrWhiteSpace(body)||body.Length>32000)throw new ArgumentException("请提供含正文的资料，单份最多 32,000 字。");
   string name=Required(file.name,180,"资料名称");
   var next=KnowledgeDocuments.ToList();
   if(next.Count>=40)throw new InvalidOperationException("知识库已存 40 份资料，可以移除旧资料后继续导入。");
   next.Insert(0,new KnowledgeDocument{id=Guid.NewGuid().ToString("N"),name=name,body=body,
    updated=DateTimeOffset.Now.ToString("o",CultureInfo.InvariantCulture),personaId=memory.CurrentPersonaId});
   WriteResidentHistory(KnowledgePath,new KnowledgeFile{documents=next});knowledgeDocuments=next;
  }

  void RemoveKnowledge(string id){
   var document=CurrentKnowledge().FirstOrDefault(item=>item.id==id);
   if(document==null)throw new ArgumentException("找不到该资料。");
   var next=KnowledgeDocuments.Where(item=>item!=document).ToList();
   WriteResidentHistory(KnowledgePath,new KnowledgeFile{documents=next});knowledgeDocuments=next;
  }

  static string KnowledgeText(string value)=>Regex.Replace(value.ToLowerInvariant(),@"[^\p{L}\p{N}]","");
  bool TryKnowledgeAnswer(string question,out string reply){
   reply=null;
   var prefix=Regex.Match(question,@"^(?:查资料|查知识库|从知识库查|根据资料)[：:，,\s]*");
   var query=KnowledgeText(Regex.Replace(Limit(question.Substring(prefix.Length),120),
     @"请问|请帮我|帮我|告诉我|请告诉我|怎么|如何|是什么|吗$|呢$",""));
   if(query.Length<2){
    if(!prefix.Success)return false;
    reply="可以告诉我要在资料里查什么。";return true;
   }
   var grams=Enumerable.Range(0,query.Length-1).Select(i=>query.Substring(i,2)).Distinct().ToArray();
   int best=0;string passage=null;KnowledgeDocument source=null;
   foreach(var document in CurrentKnowledge()){
    if(document.research!=null&&!prefix.Success)continue;
    foreach(string raw in Regex.Split(document.body,@"[\r\n]+")){
     string line=raw.Trim();
     if(line.Length==0)continue;
     string normalized=KnowledgeText(line);
     int score=normalized.IndexOf(query,StringComparison.Ordinal)>=0?grams.Length+3:
      grams.Count(g=>normalized.IndexOf(g,StringComparison.Ordinal)>=0);
     if(score<=best)continue;
     best=score;passage=line;source=document;
    }
   }
   int required=prefix.Success?Math.Max(1,(grams.Length+1)/2):Math.Max(3,(grams.Length*2+2)/3);
   if(source==null||best<required){
    if(!prefix.Success||question.StartsWith("查资料")&&ChatBackendAvailable)return false;
    reply="没有在当前角色的资料里找到相关内容。";return true;
   }
   reply="我在《"+source.name+"》里找到这段：\n"+Limit(passage,850)+"\n\n来源 · "+source.name;
   return true;
  }
 }
}
