using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Mori {
 // Tags describe assets, never a phrase that the user must say. Unknown assets keep
 // their declared intent and can participate via the same catalog without an ID table.
 internal static class RoleVocabulary {
  internal const string Cues="tease|sour|proud|caught|shy|deadpan|blank|sleepy|laugh|comfort|hug|listen|hesitate|compare|idea|promise|self|celebrate|decline|hush|startle|expect|grateful|relief|explain";
  internal static bool Known(string s)=>!string.IsNullOrEmpty(s)&&s.Length<24&&Cues.Split('|').Contains(s);
  static readonly Dictionary<string,string> Faces=new(){
   ["傲娇撇嘴"]="sour proud",["斜眼打量"]="deadpan compare",["嘴硬忍笑"]="shy relief laugh",
   ["哼不理你"]="decline sour",["酸溜溜"]="sour",["幽怨盯"]="sour",["气鼓鼓"]="sour decline",
   ["吐舌略略略"]="tease",["一肚子坏水"]="tease",["恶作剧得逞"]="proud tease",
   ["死鱼眼"]="deadpan",["豆豆眼"]="blank startle",["无语黑线"]="deadpan",["灵魂出窍"]="blank sleepy",
   ["脸红躲闪"]="shy grateful",["心虚冒汗"]="caught",["被拆穿了"]="caught startle",
   ["水汪汪"]="hug",["满眼期待"]="expect celebrate idea",["可怜巴巴"]="hug shy",
   ["困困半睁眼"]="sleepy",["困到睁不开"]="sleepy",["哈欠连天"]="sleepy",
   ["吃醋撇嘴"]="sour",["调皮左眨眼"]="tease",["得意眨眼"]="proud",["撇嘴"]="decline",
   ["抿笑忍住"]="laugh",["眯眼笑"]="laugh",["尴尬一笑"]="caught",["垂眼含笑"]="grateful relief shy",
   ["抬眼琢磨"]="hesitate compare",["迟疑欲言"]="hesitate",["恍然大悟"]="idea",["思考"]="listen hesitate",
   ["自然"]="listen explain",["惊讶"]="startle",["放松"]="relief",["开心"]="celebrate",["爱心"]="grateful hug"
  };
  static readonly Dictionary<string,string> Actions=new(){
   ["手指自己"]="self startle blank",["单手婉拒"]="decline",["举指有主意"]="idea",["单手叉腰扬头"]="proud tease",
   ["拍胸保证"]="promise",["两手一摊"]="deadpan blank",["扶额无语"]="deadpan",["掩嘴偷笑"]="laugh tease sleepy",
   ["抱臂偷偷看"]="sour",["嘘小声点"]="hush tease",["指尖碰一碰"]="shy expect",["赌气跺脚"]="sour",
   ["捂脸偷瞄"]="caught shy",["隔空摸摸头"]="comfort",["想插话又收手"]="hesitate caught",
   ["左右比一比"]="compare",["双掌轻压"]="comfort",["举掌等击掌"]="celebrate",
   ["侧耳听你说"]="listen",["张开手求抱"]="hug"
  };
  static readonly Dictionary<string,string> Roles=new(){
   ["banter"]="tease",["hesitate"]="hesitate",["laugh"]="laugh",["decline"]="decline",["celebrate"]="celebrate",
   ["clap"]="celebrate",["thanks"]="grateful",["startle"]="startle",["social"]="explain",["shrug"]="deadpan"
  };
  static readonly Dictionary<string,string> Tones=new(){
   ["tease"]="shared_joke",["sour"]="playful_decline",["proud"]="shared_joke",["caught"]="embarrassment",
   ["shy"]="embarrassment",["deadpan"]="playful_decline",["blank"]="surprise",["laugh"]="contained_laughter",
   ["comfort"]="comfort",["listen"]="thinking",["hesitate"]="thinking",["compare"]="thinking",["idea"]="surprise",
   ["celebrate"]="shared_joke",["decline"]="playful_decline",["startle"]="surprise",["grateful"]="gratitude",["relief"]="gratitude"
  };
  internal static string Tone(string cue)=>cue!=null&&Tones.TryGetValue(cue,out var tone)?tone:null;
  // Optional extension point in editable asset descriptions, e.g. [cue:shy,grateful].
  static string[] Tags(string label,string description,Dictionary<string,string> map,string fallback=null){
   var text=description??"";
   int begin=text.IndexOf("[cue:",StringComparison.Ordinal);
   if(begin>=0){
    int end=text.IndexOf(']',begin);
    if(end>begin&&end-begin<100){
     var tags=text.Substring(begin+5,end-begin-5).Split(',').Select(t=>t.Trim()).Where(Known).Distinct().Take(4).ToArray();
     if(tags.Length>0)return tags;
    }
   }
   if(label!=null&&map.TryGetValue(label,out var words))return words.Split(' ');
   return fallback!=null&&Roles.TryGetValue(fallback,out var role)?new[]{role}:Array.Empty<string>();
  }
  internal static string[] Face(ExpressionProfile face)=>Tags(face.label,face.description,Faces);
  internal static bool Authored(MotionCapabilityView h)=>Actions.ContainsKey(h.label??"")||h.description?.Contains("[cue:")==true;
  internal static string[] Move(MotionCapabilityView h)=>Tags(h.label,h.description,Actions,h.intent);
  internal static string[] CustomTones(ExpressionProfile face){
   var tags=Face(face);
   return tags.Length==0?null:tags.Concat(tags.Select(Tone)).Where(t=>t!=null).Distinct().ToArray();
  }
 }
 public sealed partial class So1MateApp {
  static bool HasCue(GestureHint h,string cue)=>cue!=null&&h?.cues?.Contains(cue)==true;
  static GestureHint Lookup(List<GestureHint> options,string key){
   if(EmptyCue(key)||key.Length>120)return null;
   var byId=options.Find(o=>o.id==key);
   if(byId!=null)return byId;
   var matches=options.Where(o=>o.label==key).Take(2).ToArray();
   return matches.Length==1?matches[0]:null;
  }
  static string CueOf(GestureHint h)=>h?.cues?.FirstOrDefault();
  static string IntentCue(string intent)=>intent switch{
   "banter"=>"tease","hesitate"=>"hesitate","laugh"=>"laugh","celebrate"=>"celebrate","comfort"=>"comfort",
   "decline"=>"decline","startle"=>"startle","social"=>"explain",_=>null
  };
  static string ToneCue(string tone)=>tone switch{
   "playful_decline"=>"decline","gratitude"=>"grateful","contained_laughter"=>"laugh","shared_joke"=>"tease",
   "thinking"=>"hesitate","surprise"=>"startle","embarrassment"=>"caught","comfort"=>"comfort",_=>null
  };
  static bool Calm(GesturePlan p)=>p.style=="subdued";
  static bool SoftCue(string cue)=>cue is "comfort" or "listen" or "relief" or "grateful" or "sleepy" or "hug";
  string PickFace(GesturePlan plan,string cue,string palette,string preferred=null,string avoid=null){
   if(!CanStyleFace||memory.CurrentPersona.expressionStrength<=0)return null;
   var chosen=Lookup(plan.expressions,preferred);
   var options=plan.expressions.Where(h=>!h.requested&&h.state=="ready"&&pet.Expressions.Find(h.id)!=null);
   bool Eligible(GestureHint h)=>!Calm(plan)||h.cues==null||h.cues.Length==0||h.cues.Any(SoftCue)||h.id is "preset:neutral" or "preset:sad";
   var legacy=GestureMemory.ExpressionsForTone(palette)??Array.Empty<string>();
   var used=RecentShows().SelectMany(PlayedChannels).ToArray();
   int Score(GestureHint h){
    bool exact=HasCue(h,cue);
    bool similar=palette!=null&&(legacy.Contains(h.id)||h.tones?.Contains(palette)==true);
    bool wanted=h==chosen&&(cue==null||exact||similar||h.cues==null||h.cues.Length==0);
    if(!Eligible(h)||(!exact&&!similar&&!wanted))return -1000;
    int score=(exact?80:0)+(similar?12:0)+(wanted?105:0)+(CueOf(h)==cue&&cue!=null?6:0);
    if(exact&&h.id.StartsWith("custom:",StringComparison.Ordinal))score+=14;
    if(h.id==avoid)score-=70;
    if(recentDialogueFaces.TryGetValue(h.id,out float last)&&Time.time-last<24)score-=125;
    return score-28*used.Count(s=>s=="expression="+h.id);
   }
   return options.Select(h=>(h,score:Score(h))).Where(t=>t.score> -500).OrderByDescending(t=>t.score).Select(t=>t.h.id).FirstOrDefault();
  }
  GestureHint PickMove(GesturePlan plan,string cue,string preferred=null,string face=null,string intent=null,string avoid=null,bool clipsOnly=false){
   if(plan==null||plan.still||plan.epoch!=bodyEpoch||plan.avatarRevision!=gestureAvatarRevision||holdDialoguePose)return null;
   var avatar=memory.Avatar(Settings.avatarId);
   var specific=Lookup(plan.actions,preferred);
   var faceHint=Lookup(plan.expressions,face);
   var used=RecentShows().SelectMany(PlayedChannels).ToArray();
   int Score(GestureHint h){
    bool paired=faceHint?.description?.Contains("搭配「"+h.label+"」")==true;
    bool exact=HasCue(h,cue);
    bool wanted=h==specific;
    if(!exact&&!wanted&&!paired&&intent==null)return -1000;
    if(intent!=null&&h.variant.intent!=intent&&h.role!=intent)return -1000;
    if(Calm(plan)&&!(exact&&SoftCue(cue)))return -1000;
    int score=(wanted?135:0)+(h.variant.preferred?150:0)+(exact?65:0)+(paired?29:0)+(CueOf(h)==cue&&cue!=null?12:0);
    if(h.id==avoid)score-=90;
    if(exact&&h.cues.Length>1)score+=3;
    if(exact&&RoleVocabulary.Authored(h.variant))score+=9;
    return score-48*used.Count(s=>s=="action="+h.id||s=="action="+h.variant.intent);
   }
   return plan.actions.Where(h=>!h.requested&&h.state=="ready"&&h.variant!=null&&(!clipsOnly||h.variant.adapter=="vrma"))
    .Select(h=>(h,score:Score(h))).Where(t=>t.score> -500).OrderByDescending(t=>t.score)
    .Select(t=>t.h).FirstOrDefault(h=>CatalogState(h.variant,false,avatar)=="ready"&&
     (!clipsOnly||memory.Action(h.id) is {restSequence:false}));
  }
 }
}
