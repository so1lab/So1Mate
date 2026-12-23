using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Mori {
 internal sealed partial class CompanionExpressions {
  sealed class Recipe {
   internal readonly string id,label,description,tone;
   internal readonly (string id,float weight)[] parts;
   internal Recipe(string id,string label,string description,string tone,params (string,float)[] parts){
    this.id="blend:"+id;this.label=label;this.description=description;this.tone=tone;this.parts=parts;
   }
  }

  static readonly Recipe[] Recipes={
   new("squint-smile","眯眼笑","笑起来时双眼微眯，像听见可爱的笑话。","shared_joke",("preset:happy",.85f),("preset:blink",.49f)),
   new("knowing-wink","得意眨眼","嘴角上扬，短眨右眼，适合接梗或轻松炫耀。","shared_joke",("preset:happy",.75f),("preset:blinkRight",1f)),
   new("mischief-wink","调皮左眨眼","轻轻一笑再眨左眼，适合共享暗号或小小恶作剧。","shared_joke",("preset:happy",.44f),("preset:blinkLeft",.97f)),
   new("shy-smile","垂眼含笑","带着小笑意垂下眼睛，适合被夸时害羞或轻声道谢。","gratitude",("preset:happy",.65f),("preset:lookDown",.8f)),
   new("side-smile","斜眼憋笑","侧目加轻微笑意，像察觉到一个好玩的细节，努力忍着没笑。","shared_joke",("preset:happy",.47f),("preset:lookLeft",.85f),("preset:blink",.15f)),
   new("caught-off-guard","笑着愣住","笑意还没收，嘴微张，适合遇到突然好笑的反转。","surprise",("preset:happy",.58f),("preset:oh",.62f)),
   new("lightbulb","恍然大悟","微张嘴并稍微抬眼，接上一点笑意，适合终于想通时。","surprise",("preset:happy",.43f),("preset:oh",.49f),("preset:lookUp",.7f)),
   new("apologetic","歉意垂眼","轻皱眉，视线落下。适合温和拒绝、道歉或替对方觉得可惜。","gentle_decline",("preset:sad",.65f),("preset:lookDown",.8f)),
   new("soft-sigh","无奈叹气","眼睛略垂，嘴轻收圆，像无奈地叹了口气。","gentle_decline",("preset:sad",.57f),("preset:ou",.55f),("preset:blink",.21f)),
   new("worried-pout","委屈鼓嘴","眉眼带点低落，嘴唇收圆，适合温和地表达委屈。","comfort",("preset:sad",.92f),("preset:ou",.68f),("preset:lookDown",.45f)),
   new("skeptical","怀疑地看","略带嫌弃地往侧面看，适合开玩笑质疑或婉拒奇怪的要求。","playful_decline",("custom:dislike",.65f),("preset:lookRight",.82f)),
   new("mock-offended","装作嫌弃","小皱眉的同时短眨眼，像故意板着脸把一句玩笑推回去。","playful_decline",("custom:dislike",.56f),("preset:blinkRight",.83f)),
   new("jealous-pout","吃醋撇嘴","眉头皱起，嘴唇微收，适合知道自己有点吃醋时闹小脾气。","playful_decline",("custom:dislike",1f),("preset:angry",.47f),("preset:ou",.25f)),
   new("hesitant","迟疑欲言","嘴略张，眼神往一边挪一点，适合想回答又需要再斟酌。","thinking",("preset:sad",.24f),("preset:ee",.45f),("preset:lookRight",.65f)),
   new("ponder-up","抬眼琢磨","轻收圆唇，视线微微向上，像在回想一个细节。","thinking",("preset:ou",.33f),("preset:lookUp",.82f)),
   new("trying-not-to-laugh","抿笑忍住","嘴角微微抿着，眼睛半眯，像努力忍住笑。","contained_laughter",("preset:happy",.62f),("preset:ee",.45f),("preset:blink",.29f)),
   new("embarrassed-smile","尴尬一笑","嘴角轻轻抬起，眉眼带一点为难，适合友善地认领小失误。","embarrassment",("preset:happy",.48f),("preset:sad",.3f),("preset:lookDown",.38f))
  };

  // These IDs are defined by VRM or by this host. An imported custom expression
  // with a similar display name must never inherit another model's permissions.
  internal static string[] RecipeCues(string id)=>id switch {
   "preset:angry"=>new[]{"decline","sour"},
   "blend:side-smile"=>new[]{"laugh","tease"},
   "blend:caught-off-guard"=>new[]{"startle","caught","blank"},
   "blend:apologetic"=>new[]{"decline","comfort","listen"},
   "blend:soft-sigh"=>new[]{"relief","listen","deadpan"},
   "blend:worried-pout"=>new[]{"hurt","shy"},
   "blend:skeptical"=>new[]{"compare","deadpan","decline"},
   "blend:mock-offended"=>new[]{"decline","tease","sour"},
   _=>null
  };

  // Local sub-shapes are never candidates. Each authored native delta splits into
  // disjoint regions. Equal weights reconstruct the reviewed pose exactly.
  const string LayerPrefix="custom:__So1MateLayer_";
  static readonly string[] Regions={"Brow","Eyes","Mouth"};
  static readonly (string id,float weight)[] SighParts={
   (LayerPrefix+"Brow_sad",.85f),(LayerPrefix+"Eyes_dislike",.73f),
   (LayerPrefix+"Mouth_sad",.22f),("preset:blink",.185f),("preset:lookDown",.42f),
   ("preset:ou",.54f),("preset:oh",.19f)
  };

  Dictionary<Entry,float> ComposeParts(Recipe recipe){
   var channels=new Dictionary<Entry,float>();
   bool sigh=ReviewedFish&&recipe.id=="blend:soft-sigh"&&SighParts.All(p=>byId.ContainsKey(p.id));
   foreach(var part in sigh?SighParts:recipe.parts){
    var family=part.id switch{
     "preset:sad"=>"sad","custom:dislike"=>"dislike","preset:angry"=>"angry","preset:relaxed"=>"relaxed",_=>null
    };
    // Fall back as one unit for older rigs and other characters.
    if(ReviewedFish&&family!=null&&Regions.All(r=>byId.ContainsKey(LayerPrefix+r+"_"+family))){
     foreach(string region in Regions)channels.Add(byId[LayerPrefix+region+"_"+family],part.weight);
    }else{
     if(!byId.TryGetValue(part.id,out var entry))return null;
     channels.Add(entry,part.weight);
    }
   }
   return channels;
  }

  void AddRecipes(){
   if(byId.TryGetValue("preset:angry",out var angry))angry.Profile.faceCues=RecipeCues(angry.Profile.id);
   foreach(var recipe in Recipes){
    if(ReviewedFish&&RetiredFishExpression(recipe.id))continue;
    var parts=ComposeParts(recipe);
    if(parts==null)continue;
    var gaze=parts.Keys.FirstOrDefault(entry=>entry.Key.IsLookAt);
    var profile=new ExpressionProfile{
     id=recipe.id,name=recipe.id.Substring(6),label=recipe.label,description=recipe.description,
     category="组合",chatMode=GestureChatMode.Auto,recipeTone=recipe.tone,faceCues=RecipeCues(recipe.id)
    };
    byId.Add(profile.id,new Entry{Profile=profile,Parts=parts,GazePart=gaze,
     StageSigh=recipe.id=="blend:soft-sigh"&&parts.Keys.Any(p=>p.Profile.id==LayerPrefix+"Eyes_dislike")});
    Profiles.Add(profile);
   }
  }

  static float ChannelWeight(Entry active,Entry physical,float strength){
   if(active.Parts==null)return active==physical?strength:0;
   if(!active.Parts.TryGetValue(physical,out var amount))return 0;
   // Share the current fade with clip playback and idle. On a sigh the
   // downward glance leads the breath. On release, the lips settle first.
   if(active.StageSigh){
    bool lip=physical.Key.IsMouth||physical.Profile.id==LayerPrefix+"Mouth_sad";
    strength=Mathf.SmoothStep(0,1,lip?Mathf.InverseLerp(.4f,1f,strength):Mathf.InverseLerp(0,.8f,strength));
   }
   return Mathf.Clamp01(amount*strength);
  }
 }
}
