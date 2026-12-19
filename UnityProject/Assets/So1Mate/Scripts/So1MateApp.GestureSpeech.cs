using System;
using System.Collections;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEngine;

namespace Mori {
 public sealed partial class So1MateApp {
  // Older or replacement cores may put stage directions into speech. Only recognize
  // the pet's own action clauses. Describing another character is ordinary dialogue.
  const string SpokenAction=@"(?<nod>点(?:了点|一点|一?下|着|点|个|一个)?头)|(?<shake>摇(?:了摇|一?下|着|摇)?头)|(?<wave>[挥招](?:了[挥招]|一?下|着|[挥招]|个|一[挥招])?手|挥手道别)|(?<bow>鞠(?:了)?(?:个|一)?躬|俯身行礼)|(?<shrug>耸(?:了耸|一?下|耸)?肩|摊(?:了摊|摊)?手)|(?<clap>鼓(?:了|起)?掌|拍(?:了拍|一?下|拍)?手)|(?<cold>缩(?:了缩|一下|缩)?(?:肩|脖子)|牙齿(?:轻轻|先)?打(?:了|个|了个)?颤|打(?:了|个|了个)?(?:寒颤|哆嗦))|(?<stretch>伸(?:了|个|了个)?懒腰|打(?:了|个|了个)?哈欠)|(?<laugh>笑(?:弯了腰|出声了)|捧腹(?:大笑|发笑))|(?<walk>走(?:到[^，,。！？?!；;：:\n—）)]{1,28}|了过去|了几步|过去)|挪(?:过去|了[^，,。！？?!；;：:\n—）)]{0,14}))";
  static readonly Regex SelfAction=new Regex(
   @"(?:^|(?<=[，,。！？?!；;：:\n—]))\s*(?:[（(]\s*(?:我)?|(?:然后|随后)\s*(?:我)?|(?:给你|跟你|朝你|向你|对你|现在我|这次我)|我(?:的反应是[：:]\s*)?|(?=一本正经(?:地)?|就[….]+|猛地|牙齿(?:先|轻轻)?打|打(?:个|了个)?哆嗦))"+
   @"\s*(?:(?:先|就|便|再|又|也|已经|刚才|刚刚|来|(?:在)?(?:这|第[一二三四五六七八九1-9])句(?:话)?|跟你|向你|朝你|给你|悄悄(?:地)?|轻轻(?:地)?|慢慢(?:地)?|不好意思(?:地)?|小幅(?:地)?|认真(?:地)?|一本正经(?:地)?|还|真(?:的)?|当场|原地|顺手|会|整个人|在这(?:儿|里)|站在?这(?:儿|里)|猛地|一)\s*[….]*)*"+
   "(?:"+SpokenAction+@")(?:了|啦|喽|哦|一下|一回|给你看)*(?:[）)]|(?=\s*(?:[，,。！？?!；;：:\n—、]|表示|示意|$)))",
   RegexOptions.CultureInvariant,TimeSpan.FromMilliseconds(50));
  static readonly Regex ActionRequest=new Regex(
   @"(?:^|[，,；;。\n])\s*(?:(?:第[一二两三四五六七八九1-9]句(?:话)?|最后一句|(?:这|下|新)(?:一)?(?:次|回|轮)|现在|接下来|换成?|改成?|继续|麻烦你?|(?:朝|向|对|跟|给)(?:我(?:们)?|大家)|请你?|接着|然后|再|就|你可以|你能(?:不能)?|你就|轻轻(?:地)?|认真(?:地)?)\s*)*"+
   "(?:"+SpokenAction+@")(?:一下|给我看看)?(?=\s*(?:[，,。！？?!；;：:\n]|表示|示意|吧|吗|$))",
   RegexOptions.CultureInvariant,TimeSpan.FromMilliseconds(50));
  static readonly string[] SpokenKinds={"nod","shake","wave","bow","shrug","clap","cold","stretch","laugh","walk"};

  // Catalog labels are generated after playback begins, never copied from model prose.
  static readonly Regex SeatedStageLabel=new Regex(@"[（(]\s*窗沿(?:挥手|轻挥手|摇头|摊手|歪头想一想)(?:[、，,；;][^\r\n）)]{0,48})?\s*[）)]");

  static string WithoutSelfAction(string text,out string kind) {
   kind=null;
   if(string.IsNullOrWhiteSpace(text))return "";
   text=SeatedStageLabel.Replace(text,"").Trim();
   try {
    var matches=SelfAction.Matches(text);
    if(matches.Count==0)return text;
    var kinds=SpokenKinds.Where(key=>matches.Any(match=>match.Groups[key].Success)).ToArray();
    if(kinds.Length==1)kind=kinds[0];
    return Regex.Replace(SelfAction.Replace(text,""),@"[，,、；;：:]\s*(?=[，,。！？!?；;：:\n—]|$)","")
     .Trim().TrimStart('，','。','！','？','—','：','；',',','.','!','?',':',';').TrimStart();
   } catch(RegexMatchTimeoutException){return "";}
  }

  static string RequestedSpokenAction(string text) {
   try {
    var matches=ActionRequest.Matches(text??"");
    var kinds=SpokenKinds.Where(key=>key!="walk"&&matches.Any(match=>match.Groups[key].Success)).ToArray();
    return kinds.Length==1?kinds[0]:null;
   } catch(RegexMatchTimeoutException){return null;}
  }

  // An optional model span may suppress a stage direction, never authorize a gesture.
  static string UncommittedLine(ConversationReply reply){
   string text=reply.text.Trim(), span=reply.claimQuote?.Trim();
   if(!string.IsNullOrEmpty(span)&&span.Length<=100&&text.Contains(span)&&
      text.IndexOf(span,StringComparison.Ordinal)==text.LastIndexOf(span,StringComparison.Ordinal)){
    var clean=text.Replace(span,"").Trim().TrimStart('，',',','、','—','；','。','！','!','？','?').TrimEnd('，',',','、','—','；');
    if(clean.Length>=2)return clean;
    if(span==text)return "";
   }
   return text;
  }

  string SpokenActionId(GesturePlan plan,string kind)=>ResolveCatalogMotion(plan,kind)?.id;

  // A confirmation is optional. The main reply is always usable by itself.
  void DeliverModelLine(string text,string source,string actionId,string expression,GesturePlan plan,string scene,
   bool describe, Action<string> show=null,PerformanceDraft draft=null,string legacyAnchor=null,int requestedSentence=0,string actionIntent=null,string prompt=null,bool syncCelebration=false) {
   var owner=currentResponse;
   if(scene=="greeting"&&string.IsNullOrEmpty(actionId)&&string.IsNullOrEmpty(expression)&&HasWelcomeRule()){
    Welcome(false);return;
   }
   if(owner!=null){
    AttachTurnPlan(owner,BuildTurnPlan(text,draft,legacyAnchor,requestedSentence,actionId,expression,plan?.still==true||holdDialoguePose));
    owner.plan.actionIntent=plan?.actions.Find(item=>item.id==actionId)?.variant?.intent??
     (string.IsNullOrWhiteSpace(actionIntent)?null:actionIntent);
    owner.action=actionId;owner.expression=expression;
    int split=0;
    foreach(var segment in owner.plan.segments){
     if(segment.id==owner.plan.actionSegmentId)break;
     split+=segment.text.Length;
    }
    var turn=new TurnPlayback(owner,plan,text,split,prompt);
    bool audioStart=!describe&&(show==null||syncCelebration)&&owner.delivery!="quiet"&&speechPlayer?.options.speechEnabled==true&&
     (speechPlayer.Error==null||speechPlayer.RetryDue)&&MaySpeak;
    if(actionId!=null&&owner.plan.actionSegmentId!=null&&(split>0||requestedSentence!=0||audioStart)){
     if(TryQueueTurnCue(turn)){Publish(null);return;}
     if(split>0||requestedSentence!=0)owner.plan.actionSegmentId=null;
     if(requestedSentence!=0)owner.bodyReason="requested_page_unavailable";
    }
    if(actionId!=null&&owner.plan.actionSegmentId==null){
     SetGestureReceipt(owner,"skipped",owner.bodyReason??"segment_unavailable");
     actionId=null;
    }
    if(actionId!=null||expression!=null)DispatchTurnCue(turn);
    if(owner.plan.actionSegmentId==null)actionId=null;
   }
   if(actionId==null&&expression==null&&CanStyleBody&&(plan==null||plan.avatarRevision==gestureAvatarRevision))
    PresentScene(scene,plan?.still==true);

   void Publish(string _) {
    session.UseDisplayedReply(text);
    if(show!=null)show(text);
    else ShowChatLine(text,source);
   }
   if(describe&&owner!=null&&!string.IsNullOrEmpty(actionId)){
    var action=plan?.actions.Find(item=>item.id==actionId);
    if(action!=null){StartCoroutine(PublishAfterGesture(owner,action,Publish));return;}
   }
   Publish(null);
  }

  IEnumerator PublishAfterGesture(ResponseRecord owner,GestureHint action,Action<string> publish) {
   int generation=dialogueGeneration;
   float deadline=Time.unscaledTime+2;
   // Give the pose one frame to be applied, including the local procedural nod.
   yield return null;
   while(currentResponse==owner&&dialogueGeneration==generation&&owner.actionResult=="loading"&&Time.unscaledTime<deadline)
    yield return null;
   if(currentResponse!=owner||dialogueGeneration!=generation)yield break;
   bool started=owner.action==action.id&&owner.actionResult is ("started" or "completed");
   string label=action.variant?.intent=="nod"?"点点头":action.label;
   publish(started?label:null);
  }
 }
}
