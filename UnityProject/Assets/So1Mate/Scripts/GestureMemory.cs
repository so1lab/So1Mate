using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace Mori {
 internal static partial class GestureMemory {
  sealed class Meaning {
   public readonly string Description,Mode;
   public readonly string[] Aliases;
   public Meaning(string description,string mode,params string[] aliases){Description=description;Mode=mode;Aliases=aliases;}
  }

  const string Context=GestureChatMode.Context,Request=GestureChatMode.Request,Off=GestureChatMode.Off;
  static readonly Dictionary<string,Meaning> Motions=new Dictionary<string,Meaning> {
   ["Idle_Loop"]=new Meaning("站在原地，身体轻轻起伏。适合示范待机或安静陪着用户。",Request,"站着","待机"),
   ["Walk_Loop"]=new Meaning("原地交替迈步，双臂轻摆。适合示范普通走路。",Request,"走路","走两步"),
   ["Crouch_Idle_Loop"]=new Meaning("屈膝低身，保持蹲姿。适合用户想看你蹲下时。",Request,"蹲下","蹲一会"),
   ["Idle_Talking_Loop"]=new Meaning("站着用手轻轻比划。适合说明一件小事或补充一个点子。",Context,"比划","解释"),
   ["KayKit_Waving"]=new Meaning("举手轻快地挥几下。适合问候、欢迎回来或道别。",Context,"挥手","挥个手","打招呼","你好","再见"),
   ["KayKit_Jump_Full_Short"]=new Meaning("原地轻轻跳一下，再屈膝落稳。适合庆祝好消息或小胜利。",Context,"小跳","跳一下","庆祝","成功","太好了"),
   ["KayKit_Idle_B"]=new Meaning("站着把重心从一边挪到另一边。适合犹豫或认真考虑时的轻微反应。",Context,"换重心","犹豫","想一想"),
   ["KayKit_PickUp"]=new Meaning("弯腰把手伸向地面，像捡起一个小东西。适合示范捡物动作。",Request,"弯腰捡","捡起来"),
   ["KayKit_Sneaking"]=new Meaning("低身、弯腿、小步前行。适合装作悄悄经过或玩捉迷藏。",Request,"悄悄走","偷偷走","蹑手蹑脚"),
   ["KayKit_Walking_Backwards"]=new Meaning("身体朝前，脚向后退步。适合演示退开一点。",Request,"后退","退一步"),
   ["KayKit_Sit_Floor_Down"]=new Meaning("弯曲双膝并坐到地面，会短暂停在坐姿。适合用户叫你坐下。",Request,"坐下","坐地上"),
   ["KayKit_Hit_A"]=new Meaning("身体受到惊吓般短促地后缩。适合轻度、友善的意外或惊喜，严肃话题只用表情。",Context,"吓一跳","受惊","意外"),
   ["KayKit_Lie_Down"]=new Meaning("慢慢放低身体躺到地面。适合示范躺下或休息。",Request,"躺下","躺一下"),
   ["KayKit_Sit_Floor_Idle"]=new Meaning("坐在地上轻微动头和身体。适合示范坐着陪伴。",Request,"坐着看","坐着陪"),
   ["KayKit_Work_A"]=new Meaning("双手在身前连续操作，像在忙一件小事。适合示范做手工。",Request,"双手忙","做手工"),
   ["KayKit_Work_B"]=new Meaning("双手在身前短暂摆弄。适合用拟态接住修东西、动手试试或做小实验的话题。空手表演，不表示真的操作了系统。",Context,"摆弄","调试小物件"),
   ["KayKit_Work_C"]=new Meaning("低头做一小段记录手势。适合听到清楚的口头约定或讨论清单时，俏皮地表示听进去了。不会把内容实际保存为记忆。",Context,"做记录","记笔记"),
   ["KayKit_Interact"]=new Meaning("用手在身前轻点一下。适合讲解时标出一个重点，或俏皮地示意「就是这儿」。空手表演，不表示点击了桌面。",Context,"轻点","点一下","按按钮"),
   ["Dance_Loop"]=new Meaning("短小的节奏律动，身体和手脚做一段舞步。适合用户明确想看一小段舞。",Request,"跳支舞","跳个舞","跳一段舞","跳舞")
  };
  static readonly Meaning Devil=new Meaning("约 17 秒的单人宅舞，包含抬手、换脚、摆胯和转向，尾巴跟随舞步。适合用户点名才不是恶魔呢，或明确想看宅舞。",Request,
   "才不是恶魔呢","デビルじゃないもん","跳宅舞","宅舞");

  static readonly Dictionary<string,Meaning> Faces=new Dictionary<string,Meaning> {
   ["preset:happy"]=new Meaning("嘴角上扬，开心地微笑。适合打招呼、道谢和分享好消息。",Context,"开心","微笑","高兴","笑一下"),
   ["preset:angry"]=new Meaning("皱眉，脸部带一点生气。适合用户明确演示生气，或玩笑式小抱怨。",Context,"生气","皱眉"),
   ["preset:sad"]=new Meaning("神情低落、嘴角与眉眼下垂。适合温和共情和表达遗憾。",Context,"难过","伤心","遗憾"),
   ["preset:relaxed"]=new Meaning("眉眼和脸部放松。适合安慰、陪伴或劝人慢慢来。",Context,"放松","休息","累了","压力"),
   ["preset:surprised"]=new Meaning("眼睛睁大，做出基础的吃惊脸。适合听到意外消息或有趣的新鲜事。",Context,"惊讶","吃惊","没想到"),
   ["preset:neutral"]=new Meaning("恢复自然脸，保留简洁平静的语气。适合严肃说明和中性回应。",Context,"自然","恢复自然"),
   ["preset:blink"]=new Meaning("双眼一起闭合。适合用户明确想看闭眼或眨眼。",Request,"双眼闭合","闭眼","眨一下眼"),
   ["preset:blinkLeft"]=new Meaning("短促地眨左眼，像打个俏皮暗号。适合一起接梗、悄悄达成共识或轻松调侃。",Context,"左眼闭合","眨左眼"),
   ["preset:blinkRight"]=new Meaning("短促地眨右眼，带一点得意。适合轻松默契、说完一个小玩笑或俏皮地道谢。",Context,"右眼闭合","眨右眼"),
   ["preset:lookUp"]=new Meaning("眼睛朝上。适合用户请你向上看。",Request,"向上看","往上看"),
   ["preset:lookDown"]=new Meaning("眼睛朝下。适合用户请你向下看。",Request,"向下看","往下看"),
   ["preset:lookLeft"]=new Meaning("眼睛看向角色的左侧。适合明确的左看指令。",Request,"向左看","往左看"),
   ["preset:lookRight"]=new Meaning("眼睛看向角色的右侧。适合明确的右看指令。",Request,"向右看","往右看"),
   ["preset:aa"]=new Meaning("张大嘴做 A 音口型。适合演示发音或口型。",Request,"A口型","啊口型"),
   ["preset:ih"]=new Meaning("做 I 音口型。适合演示发音或口型。",Request,"I口型"),
   ["preset:ou"]=new Meaning("嘴唇收圆，做 U 音口型。适合演示发音或口型。",Request,"U口型","呜口型"),
   ["preset:ee"]=new Meaning("做 E 音口型。适合演示发音或口型。",Request,"E口型"),
   ["preset:oh"]=new Meaning("嘴唇张圆，做 O 音口型。适合演示发音或口型。",Request,"O口型"),
   ["custom:Taffy smiles"]=new Meaning("工装肥鱼特有的塔菲笑。适合俏皮打趣、接梗或被夸时。",Context,"塔菲笑","俏皮","好笑"),
   ["custom:daze"]=new Meaning("眼神放空，露出发呆脸。适合轻松地走神、短暂卡壳或一时没反应过来。",Context,"发呆","走神","呆住"),
   ["custom:dislike"]=new Meaning("略带嫌弃的脸。适合开玩笑吐槽一个无伤大雅的情境。",Context,"嫌弃","吐槽"),
   ["custom:surprise"]=new Meaning("肥鱼特有的另一种夸张惊讶。适合有趣的反转或玩笑式震惊。",Context,"夸张惊讶","震惊","反转"),
   ["custom:think"]=new Meaning("切换到思考脸。适合还在琢磨、比较选择或者想确认细节。",Context,"思考","琢磨","想一想","怎么办"),
   ["custom:❤️"]=new Meaning("切换到爱心脸。适合收到夸奖、表达感谢或轻松分享喜欢的东西。",Context,"爱心","喜欢","可爱","谢谢")
  };

  static readonly Dictionary<string,string[]> ToneExpressions=new Dictionary<string,string[]>{
   ["shared_joke"]=new[]{"custom:Taffy smiles","preset:blinkRight","preset:blinkLeft","preset:happy"},
   ["playful_decline"]=new[]{"custom:dislike","custom:daze","preset:neutral"},
   ["gentle_decline"]=new[]{"preset:relaxed","preset:neutral"},
   ["firm_decline"]=new[]{"preset:neutral","preset:relaxed"},
   ["thinking"]=new[]{"custom:think","custom:daze","preset:neutral"},
   ["comfort"]=new[]{"preset:relaxed","preset:sad","preset:neutral"},
   ["surprise"]=new[]{"preset:surprised","custom:surprise"},
   ["gratitude"]=new[]{"custom:❤️","preset:happy"},
   ["contained_laughter"]=new[]{"blend:trying-not-to-laugh","blend:squint-smile","preset:happy"},
   ["embarrassment"]=new[]{"blend:embarrassed-smile","blend:shy-smile","custom:daze"}
  };

  internal static string[] ExpressionsForTone(string tone)=>tone!=null&&ToneExpressions.TryGetValue(tone,out var ids)?ids:null;
  internal static string[] ExpressionTones(string expression)=>ToneExpressions
   .Where(group=>Array.IndexOf(group.Value,expression)>=0).Select(group=>group.Key).ToArray();

  internal static string ConversationRole(string id)=>id switch{
   "14ee0062a8dc4f198278bec476fd2e10" or "f08ca5dffdfc414392da8c9cdcc1f371" or "97d1d881a3164139931442101c62af9d"=>"banter",
   "b1ac61b7852a4a92a57ea73b73bfd82d" or "d8246bfbafea43f6957dcf56430d60ab" or "KayKit_Idle_B"=>"hesitate",
   "d126c6182eff49f89984895b6f231909" or "43d75aadb70b43af9324d5113601ef23"=>"decline",
   _=>null
  };

  static Meaning Motion(ActionProfile item) {
   if(Motions.TryGetValue(item.id,out var meaning))return meaning;
   return item.label?.Contains("才不是恶魔呢")==true||item.label?.Contains("デビルじゃないもん")==true?Devil:null;
  }

  static string PreviousMotionDescription(string id)=>id switch{
   "KayKit_Work_B"=>"在身前摆弄手边的东西。适合示范调试小物件。",
   "KayKit_Work_C"=>"低头配合手部动作，像认真做记录。适合演示记笔记。",
   "KayKit_Interact"=>"用手在身前轻点一下。适合演示按按钮或示意某个位置。",
   _=>null
  };

  internal static bool UpgradeActionDefault(ActionProfile item) {
   var previous=PreviousMotionDescription(item.id);
   if(previous==null||item.chatMode!=Request||item.description!=previous)return false;
   var meaning=Motions[item.id];
   item.description=meaning.Description;item.chatMode=meaning.Mode;
   return true;
  }

  internal static bool IsOldFaceDefault(string id,string description,string mode)=>mode==Request&&(id switch{
   "preset:blinkLeft"=>description=="只闭合左眼。适合用户想看左眼眨眼或单眼俏皮示意。",
   "preset:blinkRight"=>description=="只闭合右眼。适合用户明确想看右眼眨眼。",
   _=>false
  });

  internal static float ExpressionDuration(string id,bool requested)=>!requested&&id=="preset:blink"?.22f:!requested&&(id is "preset:blinkLeft" or "preset:blinkRight")?.45f:!requested&&(id is "blend:knowing-wink" or "blend:mischief-wink" or "blend:mock-offended")?.72f:2.6f;

  internal static bool Seed(ActionProfile item) {
   var meaning=Motion(item);
   bool changed=string.IsNullOrWhiteSpace(item.description)||!Valid(item.chatMode);
   if(string.IsNullOrWhiteSpace(item.description))item.description=meaning?.Description??
    "导入动作「"+item.label+"」。可在管理页补充动作内容与适用情境。";
   if(!Valid(item.chatMode))item.chatMode=meaning?.Mode??GestureChatMode.Auto;
   return changed;
  }

  internal static void Seed(ExpressionProfile item,bool builtIn) {
   if(!string.IsNullOrEmpty(item.recipeTone))return;
   if(item.category!="自定义"||builtIn) {
    if(Faces.TryGetValue(item.id,out var meaning)){item.description=meaning.Description;item.chatMode=meaning.Mode;return;}
   }
   item.description="当前模型的自定义表情「"+item.label+"」。点名时可试播，具体神态与适用场景可在表情页补充。";
   item.chatMode=GestureChatMode.Auto;
  }

  internal static bool Valid(string mode)=>mode is Context or Request or Off or GestureChatMode.Auto;
  internal static bool Permitted(string mode,bool requested)=>mode==Context||requested&&(mode is Request or GestureChatMode.Auto);

  internal static int Match(ActionProfile skill,DialogueCue cue)=>Match(skill.id,skill.label,null,Motion(skill),cue);
  internal static int Match(ExpressionProfile skill,DialogueCue cue)=>Match(skill.id,skill.label,skill.name,Face(skill),cue);

  static Meaning Face(ExpressionProfile skill)=>Faces.TryGetValue(skill.id,out var meaning)?meaning:null;

  internal static bool MatchName(ActionProfile skill,string name)=>MatchName(skill.id,skill.label,null,Motion(skill),name);
  internal static bool MatchName(ExpressionProfile skill,string name)=>MatchName(skill.id,skill.label,skill.name,Face(skill),name);
  static bool MatchName(string id,string label,string rawName,Meaning meaning,string value){
   var name=Compact(value);
   return name.Length>0&&(name==Compact(id)||name==Compact(label)||name==Compact(rawName)||meaning?.Aliases.Any(alias=>name==Compact(alias))==true);
  }

  static readonly Regex NamedCommand=new Regex(@"^(?:(?:请你?|麻烦你?|给我|帮我|可以|能不能|能否)\s*)*(?:(?<action>(?:播放动作|试播动作|表演动作)\s*[：:]?|动作\s*[：:])\s*|(?<expression>(?:切换到表情|切换表情|显示表情|做个表情)\s*[：:]?|表情\s*[：:])\s*|(?:播放|试播|表演|跳一下|跳一段|做个|给我看看)\s*)(?<name>.+)$");
  internal static bool TryName(string prompt,out string name,out string kind){
   name=prompt.Trim().TrimEnd('。','！','!');kind=null;
   if(!Exclusions.Any(name.Contains)&&name.IndexOfAny(new[]{'，',',','。','；',';'})<0){
    var simple=Regex.Replace(name,@"^(?:(?:请你?|麻烦你?|给我|帮我|可以|能不能|能否)\s*)+","").TrimEnd('吧','呀','啦','嘛','呗','啊','呢','哟','吗','？','?');
    if(simple.Length>0&&simple!=name&&Motions.Values.Any(m=>m.Aliases.Contains(simple)))name=simple;
   }
   var match=NamedCommand.Match(name);
   if(match.Success){
    kind=match.Groups["action"].Success?"action":match.Groups["expression"].Success?"expression":null;
    name=match.Groups["name"].Value.Trim();
   }
   name=name.Trim(' ','《','》','「','」','“','”','"');
   return name.Length>0&&name.IndexOfAny(new[]{'？','?','，',',','；',';','\n','\r'})<0;
  }

  static int Match(string id,string label,string rawName,Meaning meaning,DialogueCue cue) {
   if(cue.Text.Length==0)return 0;
   if(MatchName(id,label,rawName,meaning,cue.Text))return 15;
   string text=cue.Text;
   int score=Math.Max(MatchWord(Compact(label),text,5),MatchWord(Compact(rawName),text,4));
   if(meaning!=null)foreach(var alias in meaning.Aliases)score=Math.Max(score,MatchWord(Compact(alias),text,3));
   return score;
  }

  static int MatchWord(string keyword,string prompt,int score) {
   if(keyword.Length==0)return 0;
   if(prompt==keyword)return score+10;
   return prompt.Contains(keyword)?score:0;
  }

  static readonly string[] Requests={"请","能不能","能否","可以","来个","来一段","做个","表演","示范","给我看","想看","一下","一个","试试","跳舞","跳宅舞"};
  static readonly string[] Exclusions={"不要","不需要","不许","不用","别动","别做","别跳","别挥","别笑","别眨","别看","别坐","别躺",
   "禁止","为什么","什么意思","怎么做","怎么实现","是什么","怎么设置","是怎么","怎样","上次","刚才"};
  static readonly string[] Stillness={"不要动","别动","别做动作","不要做动作","不用动作","只说话","先别表演"};

  internal readonly struct DialogueCue {
   internal readonly string Text;
   internal readonly bool Still,KeepPosition,NoJump;
   static readonly Regex ProhibitJump=new Regex(@"(?:别|不要|不用|不许|禁止)(?:再|乱|往下)?(?:跳|蹦|跃)");
   static readonly Regex PinPosition=new Regex(@"(?:留在原地|原地|(?:保持|继续|还是)?坐着|别下来|不要下来|别移动|不要移动|别走|不要走)");
   internal bool Blocks(string id,string intent,string label){
    if(!NoJump)return false;
    return id=="KayKit_Jump_Full_Short"||intent=="jump"||Regex.IsMatch(label??"","[跳蹦跃]");
   }
   readonly bool requested,excluded;
   internal DialogueCue(string prompt) {
    prompt??="";
    Text=Compact(prompt);
    Still=Stillness.Any(prompt.Contains)||DialogueInterruption.IsStop(prompt);
    NoJump=ProhibitJump.IsMatch(prompt);
    KeepPosition=NoJump||PinPosition.IsMatch(prompt);
    requested=Requests.Any(prompt.Contains);
    excluded=Exclusions.Any(prompt.Contains);
   }
   internal bool RequestsSkill(int score)=>score>0&&!excluded&&(score>=15||requested);
  }

  static string Compact(string value)=>string.IsNullOrEmpty(value)?"":string.Concat(value.Where(c=>!char.IsWhiteSpace(c)&&!char.IsPunctuation(c))).ToLowerInvariant();
 }
}
