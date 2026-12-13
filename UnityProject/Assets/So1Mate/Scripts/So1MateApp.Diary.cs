using System;
using System.Collections;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
namespace Mori {
 public sealed partial class So1MateApp {
  DiaryView diarySnapshot;
  DiaryView Diary=>emotionCore?.Ready==true&&emotionCore.Episodic&&diarySnapshot?.persona==memory.CurrentPersonaId?diarySnapshot:null;
  bool DiaryOn=>emotionCore?.Ready==true&&emotionCore.Episodic&&!Settings.disableDiary;
  bool DiaryAI=>DiaryOn&&!Settings.disableDiaryAI&&!SelfManagedChat&&Settings.connection is {enabled:true,includeMemory:true};
  string[] OwnHypotheses(){
   if(!DiaryAI||Diary?.status!="ok")return null;
   bool Eligible(string topic)=>CurrentLifeView?.interests?.Any(b=>b.kind==topic&&b.signal!=0)!=true;
   var longTerm=(Diary.traits??Array.Empty<DiaryTrait>()).Where(x=>Eligible(x.topic)).Take(3).ToArray();
   var recent=(Diary.insights??Array.Empty<DiaryInsight>()).Where(x=>x.judgment=="support"&&Eligible(x.topic)&&!longTerm.Any(t=>t.topic==x.topic));
   return longTerm.Select(x=>"我在"+x.days+"个不同的日子都从这件事得到过满足。"+x.description)
    .Concat(recent.Select(x=>"我暂时的猜想："+x.description)).ToArray();
  }
  string diaryOwner,lastClosedIdea;
  float nextDiaryTick,readDue,reviewDue;
  bool reviewing;
  int diaryGeneration;
  void DiaryCommand(string op,DiaryEntry item=null,string id=null,DiaryInsight review=null,string ticket=null){
   var e=Observe("diary",ticket);e.selection=op;e.text=id;e.diaryEvent=item;e.review=review;e.quiet=Settings.disableDiary;
   emotionCore.Send(e,r=>{
    if(e.persona!=memory.CurrentPersonaId)return;
    diarySnapshot=r?.diary?.persona==e.persona?r.diary:null;
    if(diarySnapshot?.status!="ok"){readDue=Time.unscaledTime+30;return;}
    readDue=Time.unscaledTime+3300;
   });
  }
  void RememberEvent(string category,string topic,string fact,string emotion=null,string actor=null,string look=null,string ticket=null){
   if(!DiaryOn)return;
   DiaryCommand("add",new DiaryEntry{category=category,topic=topic,fact=fact,emotion=emotion,actor=actor,appearance=look},ticket:ticket);
  }
  bool AllowTalkTopics=>TopicsEnabled&&Settings.saveLocalConversation;
  void LearnConversationInterest(ConversationTurn turn,ConversationReply reply){
   if(!AllowTalkTopics||turn.Test||turn.AfterChoice||turn.Prompt.StartsWith(AttachmentMarker,StringComparison.Ordinal)||
     !SupportedQuote(turn.Prompt,reply.interestQuote,3))return;
   var c=JsonUtility.FromJson<ChatContext>(turn.Context);
   if(c==null||!c.learnTopics||c.personaTrial||c.selfPersonaId!=memory.CurrentPersonaId)return;
   bool Supported(string word)=>!string.IsNullOrEmpty(word)&&word.Length<=6&&word.All(char.IsLetterOrDigit)&&reply.interestQuote.Contains(word);
   var retired=(reply.interestDrops??(reply.interestStatus=="drop"?new[]{reply.interestWord}:Array.Empty<string>()))
    .Where(Supported).Distinct().Take(6).ToArray();
   var admitted=(reply.interestAdds??(reply.interestStatus=="mention"&&!reply.isCorrection?new[]{reply.interestWord}:Array.Empty<string>()))
    .Where(Supported).Distinct().Except(retired).Take(6);
   foreach(var word in retired)DiaryCommand("dismiss",id:"talk."+word);
   foreach(var word in admitted)RememberEvent("interest","talk."+word,"聊天话题");
  }
  void DiaryPeer(string peerId){
   if(!DiaryOn||qaPeerTargets!=null||!Settings.windows)return;
   var peer=ReadSingleDshPeer();if(peer?.id!=peerId)return;
   var subject=PeerReferent;
   string alias=subject?.actorRef=="dsh:"+peer.id?subject.actorAlias:null;
   RememberEvent("peer","seen","在同一个桌面看到了 2D 同伴。",null,peer.name+(string.IsNullOrEmpty(alias)?"":"（"+alias+"）"),peer.appearance);
  }
  void DiarySocial(CoreEvent e,CoreDecision r,int revision,ConversationReply line,int generation){
   if(!Current(e)||generation!=diaryGeneration||!Settings.saveLocalConversation||r?.affect==null||r.affect.revision!=revision+1)return;
   string fact=e.selection switch{
    "repair"=>"用户安抚了我，我缓过来了。","compare"=>"聊天中我感到自己被比较了。",
    "praise"=>"聊天时我感受到了夸奖。",_=>"一起分享了一件开心的事。"};
   var peer=PeerReferent;
   string actor=peer!=null&&!string.IsNullOrEmpty(peer.actorRef)&&peer.actorRef==line.discussedActor?
     peer.actorName+(string.IsNullOrEmpty(peer.actorAlias)?"":"（"+peer.actorAlias+"）"):null;
   RememberEvent("dialogue",e.selection,fact,r.affect.feeling,actor);
  }
  void DiaryIdea(IdeaView v){
   if(v==null||v.phase!="closed"||v.id==lastClosedIdea||v.done<1)return;
   lastClosedIdea=v.id;
   RememberEvent("idea","sequence","自己的打算："+v.title+"。实际做完："+v.completedSteps+"。"+v.adjustment+" "+v.result);
  }
  void TickDiary(){
   float now=Time.unscaledTime;
   if(now<nextDiaryTick)return;
   nextDiaryTick=now+.35f;
   if(!emotionCore.Ready||!emotionCore.Episodic){diaryOwner=null;return;}
   if(diaryOwner!=memory.CurrentPersonaId||now>=readDue){
    diaryOwner=memory.CurrentPersonaId;readDue=now+30;DiaryCommand("read");
   }
   var list=RecentEpisodes();
   if(list!=null)foreach(var x in list){
    if(!x.sealedResult||x.filed)continue;
    x.filed=true;
    if(x.release==null)continue;
    bool interrupted=x.before is "坐在窗沿上" or "打盹" or "正在行走" or "地坐休息" or "躺着休息"||x.reason!=null;
    RememberEvent("handling",interrupted?"interrupted":"lift",x.before+"，被用户提起。"+x.release+"，"+x.landing+"。"+(x.recovery=="未自动恢复"?"":x.recovery+" "+x.reason),x.reaction);
   }
   if(reviewing||now<reviewDue||!DiaryAI||Settings.connection.provider!="deepseek"||!hasApiKey||
      dragging||Settings.focus||modelStatusLive.pending||Diary?.status!="ok")return;
   var hint=Diary.insights?.FirstOrDefault(x=>x.judgment=="pending");
   if(hint==null)return;
   reviewDue=now+60;
   StartCoroutine(ReviewDiary(hint,diaryGeneration,Diary.persona));
  }
  [Serializable] sealed class ReviewInput {
   public string proposal;
   public string[] observations;
  }
  IEnumerator ReviewDiary(DiaryInsight hint,int generation,string owner){
   reviewing=true;
   using var cancel=new CancellationTokenSource();
   bool Valid()=>DiaryAI&&owner==memory.CurrentPersonaId&&diaryGeneration==generation&&Settings.connection.provider=="deepseek"&&
    Diary?.insights?.Any(x=>x.judgment=="pending"&&x.evidence.SequenceEqual(hint.evidence))==true;
   try{
    var input=new ReviewInput{proposal=hint.description,observations=Diary.entries.Where(x=>hint.evidence.Contains(x.id))
     .Select(x=>x.date+" "+x.fact+" "+x.emotion).ToArray()};
    var payload=JsonUtility.ToJson(new ModelJob{profile=Settings.connection,directory=profileDirectory,persona=owner,
     reviewDiary=true,context=JsonUtility.ToJson(input)});
    string core=WorkerCall.CorePath;
    var task=Task.Run(()=>WorkerCall.Run(core,"--model",payload,12500,cancel.Token));
    while(!task.IsCompleted){if(!Valid())cancel.Cancel();yield return null;}
    if(task.IsFaulted)_=task.Exception;
    if(!Valid()||task.IsCanceled||task.IsFaulted)yield break;
    ModelWireResult result=null;
    try{result=JsonUtility.FromJson<ModelWireResult>(task.Result);}catch(ArgumentException){}
    if(result?.status is 401 or 402 or 429)reviewDue=Time.unscaledTime+3600;
    if(result?.status!=200||!string.IsNullOrEmpty(result.error)||result.reply?.text is not ("support" or "hold"))yield break;
    var review=new DiaryInsight{topic=hint.topic,sign=hint.sign,evidence=hint.evidence,judgment=result.reply.text};
    DiaryCommand("review",review:review);
    reviewDue=Time.unscaledTime+4;
   }finally{reviewing=false;}
  }
  string ManageDiary(ControlRequest request){
   if(request.id!=memory.CurrentPersonaId||Diary?.status!="ok")throw new InvalidOperationException("经历暂不可用，请刷新。");
   string op=request.extra;
   if(op=="enabled")Settings.disableDiary=!request.flag;
   else if(op=="cloud")Settings.disableDiaryAI=!request.flag;
   else if(op=="dismiss"){
    if(Diary.traits?.Any(x=>x.topic==request.text)!=true&&Diary.conversationTopics?.Any(x=>x.topic==request.text)!=true&&Diary.insights?.Any(x=>x.topic==request.text)!=true)
     throw new InvalidOperationException("这条倾向已变化，请刷新。");
   }else if(op!="reset"){
    if(op is not ("delete" or "pin" or "unpin")||!Diary.entries.Any(x=>x.id==request.text))throw new InvalidOperationException("经历已变化，请刷新。");
    if(op=="pin"&&Diary.entries.Count(x=>x.pinned)>=12)throw new InvalidOperationException("最多珍藏 12 条，请先取消一条珍藏。");
   }
   CancelShare();diaryGeneration++;
   InvalidateModelContext();
   if(op=="enabled"||op=="cloud"){memory.Save();op="read";}
   DiaryCommand(op,id:request.text);
   return op=="read"?"经历设置已保存。":"已提交，列表更新后生效。";
  }
 }
}
