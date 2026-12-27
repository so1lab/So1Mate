using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Mori {
 // Tags describe assets, never a phrase that the user must say. Unknown assets keep
 // their declared intent and can participate via the same catalog without an ID table.
 internal static class RoleVocabulary {
  internal const string Cues="tease|sour|proud|caught|shy|deadpan|blank|sleepy|laugh|comfort|hug|listen|hesitate|compare|idea|promise|self|celebrate|decline|hush|startle|expect|grateful|relief|explain|welcome|farewell|hurt|cold|drink|tired|mimic|phone|call|tap|tinker";
  internal static bool Known(string s)=>!string.IsNullOrEmpty(s)&&s.Length<24&&Cues.Split('|').Contains(s);
  static readonly Dictionary<string,string> Faces=new(){
   ["弯眼微笑"]="grateful relief comfort",["半月露齿笑"]="laugh celebrate",["挤眼猫嘴"]="tease laugh",
   ["俏皮单眨眼"]="tease welcome",["平眼无语"]="deadpan blank",["泪汪大哭"]="hurt",
   ["弯眼偷乐"]="proud tease laugh",["半眼吐槽"]="deadpan compare decline",["晕晕圈圈"]="blank startle",["压眉生气"]="sour decline",
   ["猫猫偷笑"]="tease laugh",
   ["笑到睁不开"]="laugh",
   ["得意哼哼"]="proud",
   ["一脸问号"]="hesitate compare",
   ["绿豆嫌弃"]="deadpan decline",
   ["假装乖巧"]="caught shy",
   ["偷偷瞄你"]="shy",
   ["憋不住了"]="laugh",
   ["气到炸毛"]="sour decline",
   ["晕乎乎"]="blank",
   ["眼泪决堤"]="hurt",
   ["飞吻"]="hug",
   ["馋到流口水"]="expect",
   ["元气打气"]="celebrate welcome",
   ["浅浅一笑"]="listen comfort relief",["闭眼甜笑"]="grateful relief",["塔菲笑"]="tease laugh",["唐笑"]="laugh shy",["挤眼大笑"]="tease laugh",
   ["发呆"]="blank",["嫌弃"]="deadpan decline",["惊讶（自定义）"]="startle",
   ["傲娇撇嘴"]="sour proud",["斜眼打量"]="deadpan compare",["嘴硬忍笑"]="shy relief laugh",
   ["哼不理你"]="decline sour",["酸溜溜"]="sour",["幽怨盯"]="sour",["气鼓鼓"]="sour decline",
   ["吐舌略略略"]="tease",["一肚子坏水"]="tease",["恶作剧得逞"]="proud tease",
   ["死鱼眼"]="deadpan",["豆豆眼"]="blank startle",["无语黑线"]="deadpan",["灵魂出窍"]="blank sleepy",
   ["脸红躲闪"]="shy grateful",["心虚冒汗"]="caught",["被拆穿了"]="caught startle",
   ["可怜巴巴"]="hug shy",
   ["困到睁不开"]="sleepy",["哈欠连天"]="sleepy",
   ["吃醋撇嘴"]="sour",["调皮左眨眼"]="tease",["得意眨眼"]="proud",["撇嘴"]="decline",
   ["抿笑忍住"]="laugh",["眯眼笑"]="laugh",["尴尬一笑"]="caught",
   ["抬眼琢磨"]="hesitate compare",["迟疑欲言"]="hesitate",["恍然大悟"]="idea",["思考"]="listen hesitate",
   ["自然"]="listen explain tinker tap",["难过"]="hurt",["垂眼含笑"]="grateful relief shy comfort farewell",["水汪汪"]="hug hurt",["满眼期待"]="expect celebrate idea welcome",["困困半睁眼"]="sleepy tired",["惊讶"]="startle",["放松"]="relief",["开心"]="celebrate",["爱心"]="grateful hug"
  };
  static readonly Dictionary<string,string> Actions=new(){
   ["挥手"]="welcome farewell",["摆弄"]="tinker",["轻点"]="tap",
   ["真人节奏挥手"]="welcome farewell",["连续确认点头"]="listen",["拉长节奏点头"]="promise",
   ["举手挥别"]="farewell",["缩肩打寒颤"]="cold",["学小鸟扑翅"]="mimic",["举手喝水拟态"]="drink",
   ["手指自己"]="self startle blank",["单手婉拒"]="decline",["举指有主意"]="idea",["单手叉腰扬头"]="proud tease",
   ["拍胸保证"]="promise",["两手一摊"]="deadpan blank",["扶额无语"]="deadpan",["掩嘴偷笑"]="laugh tease sleepy",
   ["抱臂偷偷看"]="sour",["嘘小声点"]="hush tease",["指尖碰一碰"]="shy expect",["赌气跺脚"]="sour",
   ["捂脸偷瞄"]="caught shy",["隔空摸摸头"]="comfort",["想插话又收手"]="hesitate caught",
   ["左右比一比"]="compare",["双掌轻压"]="comfort",["举掌等击掌"]="celebrate",
   ["侧耳听你说"]="listen",["张开手求抱"]="hug",
   ["抱臂别过脸"]="sour decline",["抱臂站立"]="deadpan sour",["背手害羞"]="shy grateful",
   ["捧脸卖萌"]="expect tease",["胸前小爱心"]="grateful hug",["叉腰得意"]="proud tease",
   ["侧身寻人"]="expect compare",["侧身展示"]="explain proud",["指尖想一想"]="hesitate idea",
   ["歪头托腮"]="listen hesitate",["低头害羞"]="shy caught",["抬手张望"]="expect",
   ["双手掩嘴"]="startle caught",["低头掩面"]="caught shy",["握拳打气"]="promise celebrate",
   ["开心转圈"]="celebrate",["举拳庆祝"]="celebrate proud",["双臂欢呼"]="celebrate",
   ["张手鼓掌"]="celebrate grateful",["高举手招呼"]="expect",["双手挥一挥"]="tease expect",
   ["边说边比划"]="explain compare",["正面讲解"]="explain",["双手讲解"]="explain compare",
   ["左手讲解"]="compare explain",["右手讲解"]="explain compare",["举手插话"]="idea",
   ["伸手指一指"]="idea explain",["空中写字"]="explain",["站立说话循环"]="explain",
   ["侧头倾听"]="listen",["转头环视"]="compare hesitate",["轻摆换重心"]="listen relief",
   ["侧倾耸肩"]="deadpan hesitate",["耸肩摊手"]="deadpan decline",["迟疑再摇头"]="decline hesitate",
   ["短促摇头"]="decline",["笑弯了腰"]="laugh",["躲猫猫露面"]="tease caught",
   ["受惊回看"]="startle",["俏皮侧身亮相"]="tease proud",["惊喜举臂"]="celebrate startle",
   ["俯身致谢"]="grateful",["弯腰致意"]="grateful",["伸展打哈欠"]="sleepy relief",
   ["短促拍手"]="celebrate",["热烈拍手"]="celebrate",["连续拍手"]="celebrate",
   ["低头失落"]="shy",["斟酌点头"]="listen hesitate",["点头应声"]="listen",
   ["干脆地点头"]="promise",["慢半拍点头"]="listen",["站立稍回神"]="blank",
   ["展示臂力"]="proud",["做记录"]="listen",["小跳"]="celebrate",["受惊"]="startle",
   ["比划"]="explain",["换重心"]="relief listen",["短拍律动"]="tease",
   ["站姿摇头"]="decline",["站姿点头"]="listen",["举双手欢呼"]="celebrate"
  };
  static readonly Dictionary<string,string> Roles=new(){
   ["banter"]="tease",["hesitate"]="hesitate",["laugh"]="laugh",["decline"]="decline",["celebrate"]="celebrate",
   ["clap"]="celebrate",["thanks"]="grateful",["startle"]="startle",["social"]="explain",["shrug"]="deadpan"
  };
  static readonly Dictionary<string,string> Tones=new(){
   ["promise"]="gratitude",["expect"]="gratitude",["tease"]="shared_joke",["sour"]="playful_decline",["proud"]="shared_joke",["caught"]="embarrassment",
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
  internal static string[] Face(ExpressionProfile face){
   var tags=Tags(face.label,face.description,Faces);
   return tags.Length>0?tags:face.faceCues??Array.Empty<string>();
  }
  internal static string BaseLabel(string label)=>(label??"").Split('·')[0].Trim();
  internal static bool Authored(MotionCapabilityView h)=>Actions.ContainsKey(BaseLabel(h.label))||h.description?.Contains("[cue:")==true;
  internal static string[] Move(MotionCapabilityView h)=>Tags(BaseLabel(h.label),h.description,Actions,h.intent);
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
  string FaceFamily(string id){
   var face=pet.Expressions.Find(id);
   return face?.visualFamily??(face==null?id:RoleVocabulary.BaseLabel(face.label));
  }
  readonly List<string> shownFamilies=new();
  void NoteExpression(string id){
   recentDialogueFaces[id]=Time.time;
   var family=FaceFamily(id);
   shownFamilies.Insert(0,family);
   if(shownFamilies.Count>4)shownFamilies.RemoveAt(4);
  }
  float LastExpression(string id){
   string family=FaceFamily(id);
   float last=float.NegativeInfinity;
   foreach(var item in recentDialogueFaces)
    if(item.Key==id||FaceFamily(item.Key)==family)last=Mathf.Max(last,item.Value);
   return last;
  }
  static float FitExpression(ExpressionProfile face,float requested){
   // VRM binary poses switch at 0.5. Scale the timed envelope, not its peak,
   // so a soft spoken beat (0.44) can still show the selected expression.
   if(face?.binary==true&&requested>0)return 1f;
   if(face==null||face.faceNote==null||face.faceFlat)return requested;
   return Mathf.Min(1,requested*(face.faceContrast>13?.86f:face.faceContrast<5?1.13f:1f));
  }
  // Coarse tone labels overlap, e.g. delight about news and joking. Prefer
  // an authored cue or an adjacent one before falling back to legacy tone.
  static bool NeighborFace(GestureHint h,string cue){
   string adjacent=cue switch {
    "tease"=>"laugh proud deadpan","laugh"=>"tease proud","proud"=>"tease laugh",
    "sour"=>"decline deadpan","decline"=>"sour deadpan","deadpan"=>"blank decline",
    "celebrate"=>"expect laugh","expect"=>"idea startle","idea"=>"expect startle",
    "listen"=>"comfort relief","comfort"=>"listen relief","relief"=>"comfort grateful",
    "grateful"=>"shy relief","shy"=>"grateful caught","caught"=>"shy blank",
    "promise"=>"relief grateful listen","explain"=>"listen compare","hug"=>"comfort relief",
    "welcome"=>"expect celebrate","farewell"=>"relief grateful","hurt"=>"shy comfort","cold" or "tired"=>"sleepy blank",
    "drink" or "mimic" or "phone" or "call" or "tinker" or "tap"=>"tease explain",
    "hush"=>"listen comfort","self"=>"proud tease","sleepy"=>"relief listen",
    "compare"=>"hesitate listen","hesitate"=>"compare listen","startle"=>"blank caught",
    _=>null
   };
   return adjacent!=null&&adjacent.Split(' ').Any(t=>HasCue(h,t));
  }
  // These reactions carry more meaning than the general emotional tag.
  // Keep them in the model's catalog, but don't rotate them in as generic substitutes.
  static bool NeedsFaceChoice(string id)=>id is "custom:飞吻" or "custom:馋到流口水" or "custom:眼泪决堤" or "custom:气到炸毛";
  string PickFace(GesturePlan plan,string cue,string palette,string preferred=null,string avoid=null){
   if(!CanStyleFace||memory.CurrentPersona.expressionStrength<=0)return null;
   var chosen=Lookup(plan.expressions,preferred);
   var options=plan.expressions.Where(h=>!h.requested&&h.state=="ready"&&pet.Expressions.Find(h.id)!=null);
   bool Eligible(GestureHint h)=>!Calm(plan)||h.cues==null||h.cues.Length==0||h.cues.Any(SoftCue)||h.id is "preset:neutral" or "preset:sad";
   var legacy=GestureMemory.ExpressionsForTone(palette)??Array.Empty<string>();
   int Score(GestureHint h){
    if(NeedsFaceChoice(h.id)&&h!=chosen)return -1000;
    bool exact=HasCue(h,cue);
    bool similar=palette!=null&&(legacy.Contains(h.id)||h.tones?.Contains(palette)==true);
    var face=pet.Expressions.Find(h.id);
    bool annotated=face.faceNote!=null&&h.cues?.Length>0;
    // Built-in expressions can carry curated semantic tags without a generated
    // faceNote. Only the live ready, non-manual options above are eligible.
    bool near=!exact&&h.cues?.Length>0&&NeighborFace(h,cue);
    bool wanted=h==chosen&&(cue==null||exact||near||similar||h.cues==null||h.cues.Length==0);
    if(!Eligible(h)||(!exact&&!near&&!similar&&!wanted))return -1000;
    int score=(exact?100:near?46:0)+(similar?12:0)+(wanted?(exact||!annotated?105:24):0)+(CueOf(h)==cue&&cue!=null?6:0);
    if(annotated&&!exact&&!near&&cue!=null)score-=75;
    if(exact&&h.id.StartsWith("custom:",StringComparison.Ordinal))score+=14;
    var family=FaceFamily(h.id);
    if(avoid!=null&&family==FaceFamily(avoid))score-=90;
    int gap=shownFamilies.IndexOf(family);
    if(Time.time-LastExpression(h.id)<24||gap==0)score-=128;
    else if(gap>0)score-=Math.Max(12,88-gap*20);
    if(exact&&h.cues.Length==1)score+=5;
    if(face.faceFlat)score-=55;
    if(face.faceContrast>13&&SoftCue(cue))score-=12;
    if(!h.named&&!h.requested&&plan.faceRanks!=null){
     int bias=plan.faceRanks.FirstOrDefault(x=>x!=null&&x.id==h.id)?.bias??0;
     if(bias<=-40)return -1000;
     if(exact&&(bias<0||!wanted&&!Calm(plan)))score+=Mathf.Clamp(bias,-40,24);
    }
    return score-24*shownFamilies.Count(x=>x==family);
   }
   return options.Select(h=>(h,score:Score(h))).Where(t=>t.score> -500).OrderByDescending(t=>t.score).Select(t=>t.h.id).FirstOrDefault();
  }
  // Count a performance only after the animation has actually started. Selection alone does not spend it.
  readonly List<string> playedDailyClips=new();
  void NoteDailyClip(string id){
   playedDailyClips.Remove(id);playedDailyClips.Insert(0,id);
   if(playedDailyClips.Count>18)playedDailyClips.RemoveAt(18);
  }
  int DailyPenalty(string id){
   int rank=playedDailyClips.IndexOf(id);
   return rank<0?0:Math.Max(8,60-rank*3);
  }
  static string MotionFamily(string label){
   string key=RoleVocabulary.BaseLabel(label);
   foreach(string word in new[]{"点头","摇头","讲解","拍手","鼓掌","比划","挥手","摊手","挥别","欢呼","换重心","抱臂","举臂","打哈欠"})
    if(key.Contains(word))return word=="鼓掌"?"拍手":word=="比划"?"讲解":word;
   return key;
  }
  // Look up recent clips in the full library. A cooling-down clip is absent
  // from the ready set, but its silhouette should still inform the next pick.
  string PlayedFamily(string id){
   if(id=="daily.28")return "group:hip";
   var group=memory.ActingFor(id)?.family;
   if(!string.IsNullOrEmpty(group))return "group:"+group;
   var label=memory.Action(id)?.label;
   if(label==null&&id?.StartsWith("daily.",StringComparison.Ordinal)==true)
    label=Array.Find(DailySet,d=>"daily."+d.id==id).label;
   return MotionFamily(label);
  }
  // Slot identifiers are meaningful only inside the same turn and model snapshot.
  [Serializable] sealed class MotionOffer {
   public string slot,label;
   public string[] cues;
   [NonSerialized] public GestureHint source;
  }
  MotionOffer[] OfferMotions(GesturePlan plan){
   if(plan.menu!=null)return plan.menu;
   if(plan.still||(!perched&&DialoguePosture!="standing")||plan.actions.Any(h=>h.requested))return Array.Empty<MotionOffer>();
   var ready=plan.actions.Where(h=>!h.requested&&h.state=="ready"&&(h.variant?.adapter is "vrma" or "daily")&&
    h.cues?.Any(RoleVocabulary.Known)==true&&(h.variant.adapter=="daily"||memory.Action(h.id) is {restSequence:false}))
    .OrderByDescending(h=>h.variant.preferred).ThenBy(h=>DailyPenalty(h.id)).ThenByDescending(h=>RoleVocabulary.Authored(h.variant)).ToArray();
   // Keep the slot mapping fixed for this turn. Reserve a first pass for
   // each cue and prefer shapes that did not just play on this avatar.
   string Family(GestureHint h)=>PlayedFamily(h.id);
   var used=RecentShows().SelectMany(PlayedChannels).Where(k=>k.StartsWith("action=",StringComparison.Ordinal))
    .Take(4).Select(k=>k.Substring(7)).ToArray();
   var recent=used.Select(PlayedFamily).Where(x=>x.Length>0).ToArray();
   ready=ready.OrderByDescending(h=>h.variant.preferred).ThenBy(h=>used.Contains(h.id)?2:recent.Contains(Family(h))?1:0)
    .ThenBy(h=>h.acting?.strength==3?1:0).ToArray();
   var menu=new List<MotionOffer>();
   var families=new HashSet<string>();
   foreach(var pass in new[]{0,1}){
    foreach(string cue in RoleVocabulary.Cues.Split('|')){
     if(menu.Count>=36||menu.Count(m=>m.cues.Contains(cue))>pass)continue;
     var h=ready.FirstOrDefault(x=>HasCue(x,cue)&&!families.Contains(Family(x)));
     if(h==null)continue;
     families.Add(Family(h));
     menu.Add(new MotionOffer{source=h,slot="m"+(menu.Count+1).ToString("D2"),
       label=Limit(h.label,21),cues=h.cues.Where(RoleVocabulary.Known).Take(4).ToArray()});
    }
   }
   return plan.menu=menu.ToArray();
  }
  static readonly string[] MicroNames={"tilt","nod","blink","lean_forward","small_laugh","shake","shrug"};
  static string MicroFor(string cue)=>cue switch{
   "laugh" or "tease"=>"small_laugh","hesitate" or "compare" or "idea" or "blank"=>"tilt",
   "listen" or "comfort" or "hug" or "expect"=>"lean_forward","deadpan" or "sour"=>"shrug",
   "decline"=>"shake","caught" or "startle" or "shy"=>"blink",_=>"nod"
  };
  // Resolve a proposal only against the ready items of this turn. No fuzzy
  // matching of imported IDs, paths or user commands. Preserve the raw arc.
  DialogueArc ResolveSpokenArc(DialogueArc a,GesturePlan plan,bool light,out string preferred){
   preferred=null;
   if(a!=null&&!RoleVocabulary.Known(a.accent)&&ToneCue(a.accent) is string alias)
    a=new DialogueArc{intent=a.intent,accent=alias,setup=a.setup,pivot=a.pivot,gesture=a.gesture,
     gaze=a.gaze,focusQuote=a.focusQuote,pace=a.pace,when=a.when};
   if(a==null||EmptyCue(a.gesture)||!RoleVocabulary.Known(a.accent))return a;
   string raw=a.gesture.Trim(),key=raw.ToLowerInvariant().Replace('-','_').Replace(' ','_');
   var offer=plan.menu?.FirstOrDefault(o=>o.slot==key);
   var chosen=offer?.source;
   if(chosen==null&&key!="clip"&&!MicroNames.Contains(key))chosen=Lookup(plan.actions,raw);
   bool micro=MicroNames.Contains(key);
   if(!micro&&key!="clip"&&chosen==null){
    // Repair a unique one-character typo only in the closed micro vocabulary.
    var near=MicroNames.Where(m=>m.Length>=4&&Math.Abs(key.Length-m.Length)<=1&&
     (m.Length==key.Length?Enumerable.Range(0,m.Length).Count(i=>m[i]!=key[i])==1:
      Enumerable.Range(0,Math.Max(m.Length,key.Length)).Any(i=>m.Length>key.Length?m.Remove(i,1)==key:key.Remove(i,1)==m))).ToArray();
    if(near.Length==1){key=near[0];micro=true;}
   }
   bool soft=light||Calm(plan)||a.intent=="comfort";
   if(!micro){
    bool directional=a.gaze is "left" or "right" or "up" or "down" or "self" or "aside";
    if(soft||directional||DialoguePosture!="standing")key=MicroFor(a.accent);
    else{
     var picked=PickMove(plan,a.accent,HasCue(chosen,a.accent)?chosen.id:null,clipsOnly:true);
     if(picked!=null&&HasCue(picked,a.accent)){preferred=picked.id;key="clip";}
     else key=MicroFor(a.accent);
    }
   }
   if(soft&&key is not ("tilt" or "nod" or "lean_forward" or "blink"))key="tilt";
   return new DialogueArc{gesture=key,gaze=a.gaze,focusQuote=a.focusQuote,pace=a.pace,when=a.when,
    intent=a.intent,accent=a.accent,setup=a.setup,pivot=a.pivot};
  }
  GestureHint PickMove(GesturePlan plan,string cue,string preferred=null,string face=null,string intent=null,string avoid=null,bool clipsOnly=false){
   if(plan==null||plan.still||plan.epoch!=bodyEpoch||plan.avatarRevision!=gestureAvatarRevision||holdDialoguePose)return null;
   var avatar=memory.Avatar(Settings.avatarId);
   var specific=Lookup(plan.actions,preferred);
   var faceHint=Lookup(plan.expressions,face);
   var used=RecentShows().SelectMany(PlayedChannels).ToArray();
   var recent=used.Where(k=>k.StartsWith("action=",StringComparison.Ordinal)).Select(k=>k.Substring(7)).ToArray();
   var families=recent.Select(PlayedFamily).Where(x=>x.Length>0).ToArray();
   int Score(GestureHint h){
    bool paired=faceHint?.description?.Contains("搭配「"+h.label+"」")==true;
    bool exact=HasCue(h,cue);
    bool wanted=h==specific;
    if(!exact&&!wanted&&!paired&&intent==null)return -1000;
    // A verified voice pick keeps its own timing and body. Never substitute
    // an unrelated preferred animation for its exact synchronized ID.
    if(clipsOnly&&specific!=null&&exact&&wanted)return 1000;
    if(!wanted&&h.acting?.strength==3&&cue is not ("celebrate" or "proud"))return -1000;
    if(intent!=null&&h.variant.intent!=intent&&h.role!=intent)return -1000;
    if(Calm(plan)&&!(exact&&SoftCue(cue)))return -1000;
    int score=(wanted?135:0)+(h.variant.preferred?150:0)+(exact?65:0)+(paired?29:0)+(CueOf(h)==cue&&cue!=null?12:0);
    if(h.id==avoid)score-=90;
    if(exact&&h.cues.Length>1)score+=3;
    if(exact&&RoleVocabulary.Authored(h.variant))score+=9;
    // A family penalty breaks runs of subtly different nods without overriding explicit picks.
    if(!wanted&&!h.variant.preferred&&families.Contains(PlayedFamily(h.id)))score-=46;
    if(!wanted&&!h.variant.preferred)score-=DailyPenalty(h.id);
    return score-72*recent.Count(id=>id==h.id||id==h.variant.intent);
   }
   return plan.actions.Where(h=>!h.requested&&h.state=="ready"&&h.variant!=null&&(!clipsOnly||h.variant.adapter is "vrma" or "daily"))
    .Select(h=>(h,score:Score(h))).Where(t=>t.score> -500).OrderByDescending(t=>t.score)
    .Select(t=>t.h).FirstOrDefault(h=>CatalogState(h.variant,false,avatar)=="ready"&&
     (!clipsOnly||h.variant.adapter=="daily"||memory.Action(h.id) is {restSequence:false}));
  }
 }
}
