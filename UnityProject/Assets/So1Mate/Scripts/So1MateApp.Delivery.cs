using System;
using System.Linq;
using System.Text.RegularExpressions;

namespace Mori {
 public sealed partial class So1MateApp {
  // Permissions are decided before style. A declined performance cannot authorize a tool.
  static readonly Regex RestrictDisplay=new Regex(
   @"(?:只|仅)(?:要|用|发|回|给|输出|保留|需要|返回|说|显示|给我|回复|提供)*(?:文字|文本|结果|答案|正文|原文|改好|一句话|句子|代码)|(?:别|不要|不用|禁止|不许)(?:再|做|加|用|带|有|显示)*(?:表演|表情|动作|动弹)|(?:只|就)听着",
   RegexOptions.CultureInvariant,TimeSpan.FromMilliseconds(45));
  static bool TextConstraint(string prompt){
   try{return RestrictDisplay.IsMatch(prompt??"");}
   catch(RegexMatchTimeoutException){return true;}
  }
  string AllowedFace(GesturePlan plan,params string[] ids){
   foreach(string id in ids){
    if(string.IsNullOrWhiteSpace(id))continue;
    var hint=plan.expressions.Find(h=>h.id==id&&!h.requested&&h.state=="ready");
    var face=hint==null?null:pet.Expressions.Find(id);
    if(face!=null&&ChatExpressionState(face,false,plan.cue)=="ready")return id;
   }
   return null;
  }

  void ResolveDelivery(ConversationReply r,GesturePlan plan,string prompt,string text,bool supportsV2,bool ordinary){
   if(plan==null||currentResponse==null)return;
   void Reason(string value)=>currentResponse.presentationReason=value;
   if(!ordinary){Reason("reserved");return;}
   if(plan.still||holdDialoguePose||r.textOnly||TextConstraint(prompt)){
    r.textOnly=true;r.participation="words";r.scene=null;r.visualEffect=null;r.performance=null;
    Reason("text_only");return;
   }
   if(!supportsV2||stageMode!="run"){Reason(QuietCompany?"quiet":"legacy");return;}
   if(r.company=="quiet"||r.delivery=="quiet"||QuietCompany||mind.Quiet||Settings.focus){
    r.performance=null;r.visualEffect=null;r.scene=null;
    if(!QuietCompany&&!mind.Quiet&&!Settings.focus&&r.company!="quiet"&&r.delivery=="quiet"&&
       (r.expressionTone is "contained_laughter" or "shared_joke" or "gratitude")&&CanStyleFace){
     var light=HasCue(Lookup(plan.expressions,r.expression),"sleepy")?AllowedFace(plan,r.expression):
      AllowedFace(plan,"blend:trying-not-to-laugh","blend:shy-smile","preset:happy");
     if(light!=null){
      r.participation="face";r.expression=light;plan.style="subdued";Reason("quiet_face");return;
     }
    }
    if(r.participation!="face")r.participation="words";
    Reason("quiet");return;
   }
   if(!RoleVocabulary.Known(r.performanceCue))r.performanceCue=null;
   // Popups own the timing, but a celebration can still use the chosen body and face.
   // Never replace a resolved clip with a different motion of the same broad intent.
   if(r.visualEffect==ExcitedEffect&&r.participation=="act"&&EmptyCue(r.actionId)&&r.actionIntent!="none"&&
      r.performance?.version==2&&BeatClock.Reconcile(r.performance,text)){
    var beat=r.performance.beats.FirstOrDefault(b=>b.gesture=="clip"&&!EmptyCue(b.actionId));
    var chosen=Lookup(plan.actions,beat?.actionId);
    if(chosen!=null&&chosen.state=="ready"&&!chosen.requested&&chosen.variant!=null){
     r.actionId=chosen.id;r.actionIntent=chosen.variant.intent;r.performanceCue=beat.cue??CueOf(chosen);
     if(EmptyCue(r.expression))r.expression=AllowedFace(plan,beat.expression);
    }
   }
   if(!EmptyCue(r.intent)||!EmptyCue(r.bodyRequest)||!EmptyCue(r.moveId)||!EmptyCue(r.visualEffect)||
      (!EmptyCue(r.actionId)&&r.performance?.version!=2)||r.options?.Length>1||r.describeAction||r.isCorrection){
    Reason("dedicated_path");return;
   }
   // A comparison belongs to the user, not to the model's guesses about a third party.
   bool compared=r.feelingEvent=="compare"&&!string.IsNullOrEmpty(r.feelingQuote)&&prompt.Contains(r.feelingQuote);
   bool repaired=r.feelingEvent=="repair"&&(Feeling?.mode is "jealous" or "irritated"||r.exchangeMode=="settled");
   var score=r.performance;
   if(score?.version==2&&score.beats?.Length>0&&r.participation is not ("words" or "face")&&r.actionIntent!="none"){
    if(BeatClock.Reconcile(score,text)){
     // A body beat can use the catalog even when the core supplied only a semantic cue.
     if(!score.beats.Any(b=>b.gesture=="clip")&&r.participation=="act"&&r.actionIntent!="none"&&r.expressionStyle!="subdued"){
      var accent=score.beats.LastOrDefault(b=>b.when!="before_show"&&b.cue!=null&&
       b.gesture is not ("nod" or "shake" or "blink")&&
       !SoftCue(b.cue)&&plan.actions.Any(h=>HasCue(h,b.cue)&&h.variant!=null&&RoleVocabulary.Authored(h.variant)));
      if(accent!=null)accent.gesture="clip";
     }
     if(compared||repaired){
      var main=score.beats.FirstOrDefault(b=>b.when=="on_show")??score.beats[0];
      main.tone=compared?"pout":"relieved";main.cue=compared?"sour":"relief";main.expression=null;
      main.actionId=null;
      foreach(var b in score.beats){
       if(b!=main&&(b.tone is "mischievous" or "pout"||b.cue is "sour" or "tease")){
        b.tone="neutral";b.cue=b.expression=b.actionId=null;if(b.gesture=="clip")b.gesture=null;
       }
       if(b.gesture=="small_laugh")b.gesture="tilt";
      }
     }
     r.participation="act";r.gestureBeat=null;
     Reason(StageFree?"eligible":"occupied");return;
    }
    Reason("invalid_draft");r.performance=null;
   }
   // Ordinary dialogue can use a semantic beat without a multi-line script.
   // Do not upgrade quiet turns, tools, or a user's explicit text-only request.
   var signal=compared?"sour":repaired?"relief":r.performanceCue;
   var preferred=Lookup(plan.expressions,r.expression);
   bool bodyAllowed=r.participation=="act"||EmptyCue(r.participation)&&r.expressionStyle=="playful";
   if(signal==null&&bodyAllowed)signal=CueOf(preferred)??ToneCue(r.expressionTone);
   if(signal!=null&&!plan.still&&r.actionIntent!="none"&&bodyAllowed&&
      r.expressionTone is not ("firm_decline" or "gentle_decline" or "comfort")&&r.expressionStyle!="subdued"){
    var pairedFace=PickFace(plan,signal,RoleVocabulary.Tone(signal),compared||repaired?null:r.expression);
    var pairedMotion=PickMove(plan,signal,face:pairedFace,clipsOnly:true);
    if(pairedMotion!=null){
     r.actionId=pairedMotion.id;r.actionIntent=pairedMotion.variant.intent;r.expression=pairedFace;r.participation="act";
     r.performanceCue=signal;r.gestureBeat=null;
     Reason("catalog_pair");return;
    }
   }
   string face=compared?PickFace(plan,"sour","playful_decline"):
    repaired?PickFace(plan,"relief","gratitude"):null;
   if(face==null&&signal!=null&&r.participation=="face")face=PickFace(plan,signal,RoleVocabulary.Tone(signal),r.expression);
   bool expressive=r.expressionTone is "shared_joke" or "playful_decline" or "gratitude" or "surprise" or "embarrassment" or "contained_laughter";
   if(face==null&&expressive&&r.expressionStyle!="subdued"&&!EmptyCue(r.expression))
   {
    face=AllowedFace(plan,r.expression);
    if(face!=null&&RotateDialogueFace(r.expressionTone)&&recentDialogueFaces.TryGetValue(face,out float last)&&UnityEngine.Time.time-last<24){
     var alternative=SelectDialogueExpression(plan,r);
     if(alternative!=null&&alternative!=face)face=AllowedFace(plan,alternative)??face;
    }
   }
   if(face!=null&&CanStyleFace){
    r.expression=face;r.participation="face";r.gestureBeat=null;
    Reason((currentResponse.presentationReason=="invalid_draft"?"invalid_draft/":"")+
     (compared?"comparison_face":repaired?"repair_face":"expressive_face"));
   }else if(string.IsNullOrEmpty(currentResponse.presentationReason))Reason(r.participation=="words"?"words":"legacy");
  }
 }
}
