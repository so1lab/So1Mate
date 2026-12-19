using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace Mori {
 internal static partial class GestureMemory {
  static readonly Regex StagedMotion=new Regex("抱臂|倚栏|打电话|持物|开锁|说话循环|地坐|椅坐|坐姿|坐着|蹲|趴|仰卧|躺|跪|翻滚|滑步|冲刺|闪避|带位移|追逐|游泳|攀|倒地|长版|武器|劈砍|攻击|舞蹈|宅舞|挥砍|踢击|Root.?Motion|Crouch|Crawl|Climb|Roll|Sprint|Attack|Dodge|Death",RegexOptions.IgnoreCase);
  static readonly (string role,Regex names)[] MotionKinds={
   ("decline",new Regex("摇头|婉拒|谢绝|耸肩|摊手|Shake.?Head|Decline|Shrug",RegexOptions.IgnoreCase)),
   ("thanks",new Regex("鞠躬|欠身|致谢|道谢动作|Bow",RegexOptions.IgnoreCase)),
   ("greet",new Regex("挥手|招呼|道别|挥别|Wave|Greet",RegexOptions.IgnoreCase)),
   ("startle",new Regex("受惊|吓得|惊得|回身惊讶|Startle",RegexOptions.IgnoreCase)),
   ("laugh",new Regex("捧腹|发笑|笑弯|忍笑|Laugh",RegexOptions.IgnoreCase)),
   ("celebrate",new Regex("鼓掌|拍手|欢呼|庆祝|惊喜举臂|Cheer|Clap",RegexOptions.IgnoreCase)),
   ("mimic",new Regex("学小鸟|学小鱼|扑翅|空气敲鼓|空中写字|扶一下帽檐|喝水拟态|抱肩发抖|打寒颤|伸展打哈欠",RegexOptions.IgnoreCase)),
   ("banter",new Regex("捂脸|躲猫猫|露脸|短拍律动|短交互|击掌|比心|比个?V|打趣|俏皮|High.?Five|Wink",RegexOptions.IgnoreCase)),
   ("comfort",new Regex("失落|沮丧|难过|悲伤|Sadness",RegexOptions.IgnoreCase)),
   ("hesitate",new Regex("站立待机|自然站立|换重心|犹豫|歪头|侧头|偏头|思考|环视|倾听|低头|抬头|伸展|Idle|Look.?Around|Tilt.?Head|Think|Stretch",RegexOptions.IgnoreCase)),
   ("social",new Regex("点头|举手|指一指|讲解|称赞|赞同|致意|比划|解释|说话|Nod|Talk",RegexOptions.IgnoreCase)),
   ("mime",new Regex("作业.*单段|身前交互|轻点|做记录|摆弄|整理手势|敲击|Interac[t]|Work[_ -][ABC]",RegexOptions.IgnoreCase))
  };
  internal static bool IsActionRole(string value)=>value!=null&&MotionKinds.Any(rule=>rule.role==value);

  internal static string CatalogRole(ActionProfile item){
   if(item==null)return null;
   string known=ConversationRole(item.id);
   if(known!=null)return known;
   string label=item.label??"";
   if(item.restSequence||item.danceTail)return null;
   string key=RoleVocabulary.BaseLabel(label);
   if(key=="抱臂站立"||key=="抱臂别过脸")return "decline";
   if(key=="站立说话循环")return "social";
   if(key=="小跳")return "celebrate";
   if(key=="展示臂力")return "banter";
   if(key=="站着打电话"||key=="假装刷手机"||key=="仰头喝水")return "mimic";
   if(StagedMotion.IsMatch(label)||Regex.IsMatch(label,"坐椅|骷髅|步行|跑动|快跑|碎步|冲锋|提膝|攻击|击打|受击|倒下|起身|持械|躺姿|[①②③④⑤⑥]"))return null;
   var fromName=MotionKinds.FirstOrDefault(rule=>rule.names.IsMatch(label)).role;
   if(fromName!=null)return fromName;
   // The first sentence describes the pose. Later suggestions and source notes can contain other action names.
   var description=(item.description??"").Split('。','\n')[0];
   if(description.StartsWith("导入动作",StringComparison.Ordinal)||StagedMotion.IsMatch(description))return null;
   return MotionKinds.FirstOrDefault(rule=>rule.names.IsMatch(description)).role;
  }

  // Local reaction rules and ambient behavior never grant extension or RPC access.
  internal static bool DailyCandidate(ActionProfile action){
   if(action==null||action.restSequence||action.danceTail)return false;
   if(action.chatMode!=GestureChatMode.Auto&&action.chatMode!=GestureChatMode.Context)return false;
   return !string.IsNullOrEmpty(action.catalogIntent)||CatalogRole(action)!=null;
  }
  internal static bool BroadenMotionDefault(ActionProfile action){
   if(action.chatMode!=Request||action.chatModeCustomized||!Guid.TryParseExact(action.id,"N",out _)||
      CatalogRole(action)==null)return false;
   action.chatMode=GestureChatMode.Auto;
   return true;
  }

  static readonly (string tone,Regex words)[] FaceKinds={
   ("thinking",new Regex("思考|琢磨|迟疑|疑问|困惑|困った|考え|think|puzzl|confus|curious",RegexOptions.IgnoreCase)),
   ("playful_decline",new Regex("嫌弃|吐槽|撇嘴|得意|ドヤ|dislik|smirk|pout|skepti|daze",RegexOptions.IgnoreCase)),
   ("shared_joke",new Regex("笑|喜悦|开心|俏皮|wink|smil|laugh|happy|joy|grin",RegexOptions.IgnoreCase)),
   ("comfort",new Regex("放松|关切|难过|哭|安慰|平静|涙|relax|sad|comfort|calm|concern|cry",RegexOptions.IgnoreCase)),
   ("surprise",new Regex("惊讶|震惊|びっくり|surpris|shock|gasp",RegexOptions.IgnoreCase)),
   ("gratitude",new Regex("爱心|害羞|脸红|照れ|heart|blush|shy|gratitude",RegexOptions.IgnoreCase))
  };

  internal static string[] CatalogTones(ExpressionProfile face){
   if(!string.IsNullOrEmpty(face.recipeTone))return new[]{face.recipeTone};
   if(face.id.StartsWith("custom:",StringComparison.Ordinal)){
    var curated=RoleVocabulary.CustomTones(face);
    if(curated!=null)return curated;
   }
   var known=ExpressionTones(face.id);
   if(known.Length>0)return known;
   if(!face.id.StartsWith("custom:",StringComparison.Ordinal))return known;
   string text=face.label+" "+face.name+" "+(face.description??"").Split('。','\n')[0];
   return FaceKinds.Where(rule=>rule.words.IsMatch(text)).Select(rule=>rule.tone).ToArray();
  }

  internal static bool AutomaticFace(ExpressionProfile face,DialogueCue cue){
   if(face.faceFlat&&face.id.StartsWith("custom:",StringComparison.Ordinal)&&!face.faceEdited)return false;
   if(face.id=="preset:blink")return true;
   if(face.id is "preset:lookUp" or "preset:lookDown" or "preset:lookLeft" or "preset:lookRight")
    return Match(face,cue)>0;
   return CatalogTones(face).Length>0;
  }

  internal static bool BroadenFaceDefault(string id,string mode,bool customized)=>mode==Request&&!customized&&
   (id.StartsWith("custom:",StringComparison.Ordinal)||id is "preset:blink" or "preset:lookUp" or "preset:lookDown" or "preset:lookLeft" or "preset:lookRight");
 }
}
