using System;
using System.Collections.Generic;
using System.Linq;
using UniGLTF.Extensions.VRMC_vrm;
using UniVRM10;
using UnityEngine;

namespace Mori {
 internal sealed class ExpressionPlayback {
  internal readonly SpeechMouth Mouth=new SpeechMouth();
  internal string Id {get;private set;}
  internal float Weight=>strength*
   (fadeIn>0?Mathf.SmoothStep(0,1,(Time.time-startedAt)/fadeIn):1)*
   (fadeOut>0?Mathf.SmoothStep(0,1,(endsAt-Time.time)/fadeOut):1);
  float strength,startedAt,endsAt,fadeIn,fadeOut;
  internal bool Manual => Id!=null&&Time.time<endsAt&&manual;
  internal string ActiveId => Time.time<endsAt?Id:null;
  bool manual;

  internal void Show(string id,float weight,float duration,bool preview,float fadeIn=0,float fadeOut=0) {
   if(!preview&&Manual)return;
   Id=id;strength=weight;startedAt=Time.time;endsAt=startedAt+duration;manual=preview;
   this.fadeIn=fadeIn;this.fadeOut=fadeOut;
  }
  // A dialogue clip has its own VRM rig. Share only this frame's expressive
  // overlay with it, never a timed preview or a second speech clock.
  int motionFrame=-1;
  internal string motionFace;
  internal float motionWeight;
  internal Vector2 motionEyes;
  internal bool MotionAccent=>Time.frameCount==motionFrame&&ActiveId==null;
  internal void SetMotionAccent(string face,float weight,Vector2 eyes){
   motionFrame=Time.frameCount;motionFace=face;motionWeight=weight;motionEyes=eyes;
  }
  internal void Clear(){Id=null;endsAt=0;manual=false;motionFrame=-1;}
 }

 internal sealed partial class CompanionExpressions {
  sealed class Entry {
   public ExpressionKey Key;
   public ExpressionOverrideType MouthOverride;
   public bool OverridesEyes;
   public ExpressionProfile Profile;
   public Dictionary<Entry,float> Parts;
   public Entry GazePart;
   public bool StageSigh;
   public ExpressionKey? SpeechVariant;
  }

  // Optional mouth-only clips keep native expressions and weighted recipes intact.
  // The target is the public expression ID, never an individual recipe ingredient.
  readonly List<(ExpressionKey key,string id)> talkOverlays=new();
  readonly List<ExpressionKey> talkVowels=new();
  readonly HashSet<string> talkIds=new(StringComparer.Ordinal);
  bool Speaking(ExpressionPlayback playback)=>talkVowels.Count==5?playback.Mouth.SpeechSurface:playback.Mouth.Active;
  bool HasSpeechFace(ExpressionPlayback playback){
   var id=playback.ActiveId??(playback.MotionAccent?playback.motionFace:null);
   return id!=null&&byId.TryGetValue(id,out var face)&&face.SpeechVariant.HasValue;
  }
  bool OwnVowels(ExpressionPlayback playback){
   if(talkVowels.Count!=5||!Speaking(playback))return false;
   string id=playback.ActiveId??(playback.MotionAccent?playback.motionFace:null);
   return id!=null&&talkIds.Contains(id)&&TalkWeight(playback,id)>0;
  }
  float TalkWeight(ExpressionPlayback playback,string id) {
   if(!Speaking(playback))return 0;
   if(playback.ActiveId is string face)return face==id&&playback.Weight>0?1:0;
   return playback.MotionAccent&&playback.motionFace==id&&playback.motionWeight>0?1:0;
  }
  readonly Vrm10Instance avatar;
  readonly Dictionary<string,Entry> byId=new Dictionary<string,Entry>(StringComparer.Ordinal);
  readonly List<Entry> entries=new List<Entry>();
  readonly bool gazeUsesExpressions;
  internal List<ExpressionProfile> Profiles {get;}=new List<ExpressionProfile>();

  // The ten simple clips and their private speech partners identify this rig
  // even when motion playback creates a second instance without a builtin ID.
  internal bool ReviewedFish {get;}
  internal bool SimpleFish {get;}
  internal static readonly string[] SimpleNames={
   "弯眼微笑","半月露齿笑","挤眼猫嘴","俏皮单眨眼","平眼无语","泪汪大哭","弯眼偷乐","半眼吐槽","晕晕圈圈","压眉生气"
  };
  static bool VisibleFishFace(string id)=>id is
   "preset:happy" or "preset:angry" or "preset:sad" or "preset:relaxed" or "preset:surprised" or
   "preset:blink" or "preset:blinkLeft" or "preset:blinkRight" or
   "custom:SoftSmile" or "custom:ClosedSmile" or "custom:Taffy smiles" or "custom:daze" or
   "custom:dislike" or "custom:surprise" or "custom:think" or "custom:❤️" ||
   (id.StartsWith("custom:",StringComparison.Ordinal)&&SimpleNames.Contains(id.Substring(7)));

  // Only migrate stored cues and internal scenes. Direct requests for removed IDs must fail.
  internal string SceneFace(string id){
   if(!SimpleFish||string.IsNullOrEmpty(id)||byId.ContainsKey(id))return id;
   var key=id.StartsWith("custom:",StringComparison.Ordinal)?id.Substring(7):id;
   return key switch {
    "斜眼打量" or "死鱼眼" or "绿豆嫌弃" or "blend:skeptical" or "blend:mock-offended"=>"custom:半眼吐槽",
    "幽怨盯" or "无语黑线" or "困困半睁眼" or "哈欠连天" or "blend:soft-sigh"=>"custom:平眼无语",
    "灵魂出窍" or "晕乎乎"=>"custom:晕晕圈圈",
    "心虚冒汗" or "被拆穿了" or "一脸问号" or "blend:caught-off-guard" or "blend:lightbulb"=>"preset:surprised",
    "傲娇撇嘴" or "哼不理你" or "酸溜溜" or "气鼓鼓" or "气到炸毛" or "blend:jealous-pout"=>"custom:压眉生气",
    "可怜巴巴" or "水汪汪" or "blend:worried-pout" or "blend:apologetic"=>"preset:sad",
    "眼泪决堤"=>"custom:泪汪大哭",
    "满眼期待" or "馋到流口水" or "飞吻"=>"custom:❤️",
    "吐舌略略略" or "元气打气" or "blend:knowing-wink" or "blend:mischief-wink"=>"custom:俏皮单眨眼",
    "一肚子坏水" or "猫猫偷笑" or "blend:side-smile"=>"custom:挤眼猫嘴",
    "挤眼大笑" or "唐笑" or "笑到睁不开"=>"custom:半月露齿笑",
    "恶作剧得逞" or "得意哼哼" or "嘴硬忍笑" or "blend:trying-not-to-laugh"=>"custom:弯眼偷乐",
    "困到睁不开" or "偷偷瞄你" or "脸红躲闪" or "假装乖巧" or "blend:squint-smile" or "blend:shy-smile" or "blend:embarrassed-smile"=>"custom:弯眼微笑",
    "blend:ponder-up" or "blend:hesitant"=>"custom:think",
    "豆豆眼"=>"custom:daze",_=>id
   };
  }
  static bool IsReviewedFish(bool builtIn,Func<string,bool> has) =>
   has("custom:ClosedSmile")&&has("custom:唐笑")&&has("custom:吐舌略略略")&&has("custom:恶作剧得逞")&&
   (builtIn||(has("custom:__So1MateLayer_Brow_sad")&&has("custom:__So1MateLayer_Eyes_dislike")&&
              has("custom:__So1MateLayer_Mouth_relaxed")));

  // Stable keys from the owner's 2026-12-23 review. Never apply the veto by
  // translated label or delete a user's edits from skills and saved scenes.
  internal static bool RetiredFishExpression(string id)=>id is
   "custom:SoftSmile" or "custom:Taffy smiles" or "custom:daze" or "custom:think" or
   "custom:气鼓鼓" or "custom:豆豆眼" or "custom:一脸问号" or "custom:假装乖巧" or
   "custom:偷偷瞄你" or "custom:憋不住了" or
   "blend:squint-smile" or "blend:knowing-wink" or "blend:mischief-wink" or
   "blend:shy-smile" or "blend:side-smile" or "blend:caught-off-guard" or
   "blend:lightbulb" or "blend:worried-pout" or "blend:trying-not-to-laugh" or "blend:embarrassed-smile";

  static bool PrivateClip(string id)=>id.StartsWith("custom:__So1Mate",StringComparison.Ordinal);

  internal CompanionExpressions(Vrm10Instance avatar,bool builtIn=false) {
   this.avatar=avatar;
   var humanoid=avatar.Humanoid;
   gazeUsesExpressions=avatar.Vrm.LookAt.LookAtType!=LookAtType.bone||
    humanoid.GetBoneTransform(HumanBodyBones.LeftEye)==null||humanoid.GetBoneTransform(HumanBodyBones.RightEye)==null;
   foreach(var (preset,clip) in avatar.Vrm.Expression.Clips) {
    // UniVRM creates placeholder clips for missing presets. Keep neutral as the selectable base face.
    if(preset!=ExpressionPreset.custom&&preset!=ExpressionPreset.neutral&&
       clip.MorphTargetBindings.Length==0&&clip.MaterialColorBindings.Length==0&&clip.MaterialUVBindings.Length==0&&
       clip.OverrideBlink==ExpressionOverrideType.none&&clip.OverrideLookAt==ExpressionOverrideType.none&&
       clip.OverrideMouth==ExpressionOverrideType.none)continue;
    var key=avatar.Vrm.Expression.CreateKey(clip);
    var profile=new ExpressionProfile {
     id=(preset==ExpressionPreset.custom?"custom:":"preset:")+key.Name,name=key.Name,
     category=Category(key),label=Label(key),binary=clip.IsBinary
    };
    if(byId.ContainsKey(profile.id))continue;
    var entry=new Entry{Key=key,Profile=profile,MouthOverride=clip.OverrideMouth,
     OverridesEyes=clip.OverrideLookAt!=ExpressionOverrideType.none||clip.OverrideBlink!=ExpressionOverrideType.none};
    entries.Add(entry);byId.Add(profile.id,entry);Profiles.Add(profile);
   }
   SimpleFish=byId.ContainsKey("custom:ClosedSmile")&&SimpleNames.All(n=>
    byId.ContainsKey("custom:"+n)&&byId.ContainsKey("custom:__So1MateSpeech_"+n));
   ReviewedFish=SimpleFish||IsReviewedFish(builtIn,byId.ContainsKey);
   // Remove physical tracks before pairing, loading recipes or building a
   // VRMA expression map. A retired face cannot return via a speech partner.
   void Remove(Entry e){
    byId.Remove(e.Profile.id);entries.Remove(e);Profiles.Remove(e.Profile);
   }
   if(SimpleFish){
    foreach(var e in entries.Where(e=>e.Profile.id.StartsWith("custom:",StringComparison.Ordinal)&&
      !PrivateClip(e.Profile.id)&&!VisibleFishFace(e.Profile.id)).ToArray())Remove(e);
    // Keep phonemes, gaze and the neutral reset bound to the renderer only.
    Profiles.RemoveAll(p=>!VisibleFishFace(p.id));
   }else if(ReviewedFish)foreach(var e in entries.Where(e=>RetiredFishExpression(e.Profile.id)).ToArray())Remove(e);

   // A paired expression replaces only the mouth artwork for the duration of speech.
   // The user and dialogue planner see a single stable expression ID.
   const string suffix="custom:__So1MateSpeech_";
   foreach(var variant in entries.Where(e=>e.Profile.id.StartsWith(suffix,StringComparison.Ordinal)).ToArray()){
    if(byId.TryGetValue("custom:"+variant.Profile.id.Substring(suffix.Length),out var face))
     face.SpeechVariant=variant.Key;
    Remove(variant);
   }
   if(!SimpleFish)AddRecipes();
   // Some native expressions already open the jaw. Route the five visemes to
   // the speech surface alone on those faces, leaving the underlying jaw at rest.
   const string vowelPrefix="custom:__So1MateVowel_";
   if(ReviewedFish&&Enumerable.Range(0,5).All(i=>byId.ContainsKey(vowelPrefix+i))){
    for(int i=0;i<5;i++){
     var channel=byId[vowelPrefix+i];talkVowels.Add(channel.Key);Remove(channel);
    }
   }
   const string talkPrefix="custom:__So1MateTalk_";
   foreach(var overlay in entries.Where(e=>e.Profile.id.StartsWith(talkPrefix,StringComparison.Ordinal)).ToArray()){
    string id=overlay.Profile.id.Substring(talkPrefix.Length);
    if(ReviewedFish&&byId.TryGetValue(id,out var face)&&!face.SpeechVariant.HasValue&&!PrivateClip(id))
     {talkOverlays.Add((overlay.Key,id));talkIds.Add(id);}
    Remove(overlay);
   }
   // A recipe retains its Entry references for rendering, but helpers must
   // never be addressable via Find, explicit playback or motion accents.
   foreach(var e in entries.Where(e=>PrivateClip(e.Profile.id))){
    byId.Remove(e.Profile.id);Profiles.Remove(e.Profile);
   }
  }

  // QA only, sampled after rendering. Do not infer a visible expression from the
  // previous receipt. A recipe is measured against its non-viseme component weights.
  internal float RenderedFaceWeight(string id){
   if(string.IsNullOrEmpty(id)||!byId.TryGetValue(id,out var selected))return 0;
   float observed=0,expected=0;
   void Sample(Entry entry,float target){
    if(target<=0||SpeechMouth.Channel(entry.Key.Preset)>=0)return;
    float actual=0;
    foreach(var pair in avatar.Runtime.Expression.ActualWeights){
     if(pair.Key.Equals(entry.Key)||entry.SpeechVariant is ExpressionKey alt&&pair.Key.Equals(alt))
      actual=Mathf.Max(actual,pair.Value);
    }
    if(entry.Profile.binary)actual=actual>=.5f?1f:0f;
    observed+=Mathf.Min(actual,target);expected+=target;
   }
   if(selected.Parts==null)Sample(selected,1);
   else foreach(var part in selected.Parts)Sample(part.Key,part.Value);
   return expected>0?Mathf.Clamp01(observed/expected):0;
  }

  internal ExpressionProfile Find(string value) {
   if(string.IsNullOrEmpty(value))return null;
   if(byId.TryGetValue(value,out var entry))return entry.Profile;
   return Profiles.FirstOrDefault(p=>p.label==value||p.name==value);
  }

  // The eyes recenter partway as the head catches up. Keep the eyelids clear
  // through that transfer, including a softer seated delivery.
  internal static float SpokenUpWeight(Vector2 eyes)=>Mathf.SmoothStep(0,1,eyes.y/.27f);
  // A lateral or downward glance also needs the pupils to remain visible.
  // The smile and speech shapes still play. Only the conflicting eyelid and
  // look-at channels yield, fading back as the pupils return to centre.
  internal static float SpokenEyeWeight(Vector2 eyes)=>Mathf.SmoothStep(0,1,eyes.magnitude/.27f);

  internal void ApplyIdle(ExpressionPlayback playback,float blink,float happy,float relaxed,float surprised,string cue=null,float strength=0,Vector2 eyes=default) {
   var expression=avatar.Runtime.Expression;
   bool local=OwnVowels(playback);
   for(int i=0;i<talkVowels.Count;i++)expression.SetWeight(talkVowels[i],local?playback.Mouth.Articulated[i]:0);
   foreach(var overlay in talkOverlays)expression.SetWeight(overlay.key,TalkWeight(playback,overlay.id));
   void Apply(Entry entry,float weight){
    bool speaking=entry.SpeechVariant.HasValue&&Speaking(playback);
    expression.SetWeight(entry.Key,speaking?0:MixSpeech(playback,entry,weight));
    if(entry.SpeechVariant is ExpressionKey partner)expression.SetWeight(partner,speaking?weight:0);
   }
   if(Active(playback,out var selected)) {
    foreach(var entry in entries)Apply(entry,ChannelWeight(selected,entry,playback.Weight));
    avatar.Runtime.LookAt.LookAtInput=Gaze(selected,playback.Weight);
   } else {
    float attention=SpokenEyeWeight(eyes);
    foreach(var entry in entries) {
     float weight=entry.Key.Preset switch {
      ExpressionPreset.blink=>blink, ExpressionPreset.happy=>happy,
      ExpressionPreset.relaxed=>relaxed, ExpressionPreset.surprised=>surprised, _=>0
     };
     if(cue!=null&&byId.TryGetValue(cue,out var contact))
      weight=weight*(1-strength)+ChannelWeight(contact,entry,strength);
     if(attention>0){
      // Fade only competing channels of a recipe. An intentional blink is
      // passed in separately and must still reach the eyelids during speech.
      if(entry.Key.IsBlink)weight=Mathf.Lerp(weight,entry.Key.Preset==ExpressionPreset.blink?blink:0,attention);
      else if(entry.Key.IsLookAt||entry.OverridesEyes)weight*=1-attention;
      else if(entry.Key.Preset is ExpressionPreset.happy or ExpressionPreset.relaxed)weight*=1-.45f*attention;
     }
     Apply(entry,weight);
    }
    avatar.Runtime.LookAt.LookAtInput=eyes.sqrMagnitude>.00001f?SpokenLook(eyes):NeutralGaze;
   }
  }

  internal void CloseSpeech(float open){
   var expression=avatar.Runtime.Expression;
   foreach(var entry in entries){
    if(entry.Key.Preset==ExpressionPreset.aa)expression.SetWeight(entry.Key,open);
    if(entry.Key.Preset==ExpressionPreset.oh)expression.SetWeight(entry.Key,open*.18f);
   }
  }

  bool Active(ExpressionPlayback playback,out Entry entry) {
   var id=playback.ActiveId;
   entry=null;
   return id!=null&&byId.TryGetValue(id,out entry);
  }

  internal IVrm10Animation WithPlayback(IVrm10Animation source,ExpressionPlayback playback)
   =>new AnimatedFace(this,source,playback);

  // Scope the higher-contrast speech projection to a single rendered frame.
  // This leaves tracking, previews, idle posture and imported motions alone.
  int directedFrame=-1;
  internal void DirectPupils(){directedFrame=Time.frameCount;}

  LookAtInput SpokenLook(Vector2 aim){
   // Work in fractions of this avatar's eye calibration rather than assuming
   // that all bone and blend-shape rigs interpret the same angles equally.
   var look=avatar.Vrm.LookAt;
   float x=Mathf.Min(look.HorizontalOuter.CurveXRangeDegree,look.HorizontalInner.CurveXRangeDegree);
   float y=aim.y<0?look.VerticalDown.CurveXRangeDegree:look.VerticalUp.CurveXRangeDegree;
   float Angle(float input,float output)=>Mathf.Min(Mathf.Clamp(input,0,90)*.56f,7f*input/Mathf.Max(1,output));
   float yaw=Angle(x,Mathf.Max(look.HorizontalOuter.CurveYRangeDegree,look.HorizontalInner.CurveYRangeDegree));
   float pitch=aim.y*Angle(y,look.VerticalDown.CurveYRangeDegree);
   if(directedFrame==Time.frameCount){
    // Drive both eyes from one bounded target. The larger map is the
    // safety limit, so neither eye exceeds its calibration on asymmetric rigs.
    float Project(float input,float output,float degrees){
     float limit=gazeUsesExpressions?.83f:degrees;
     return Mathf.Clamp(input,0,90)*Mathf.Min(.88f,limit/Mathf.Max(.01f,output));
    }
    aim=Vector2.ClampMagnitude(aim,1);
    yaw=Project(x,Mathf.Max(look.HorizontalOuter.CurveYRangeDegree,look.HorizontalInner.CurveYRangeDegree),6.2f);
    pitch=aim.y*Project(y,look.VerticalDown.CurveYRangeDegree,4.6f);
   }
   if(aim.y>0){
    // UniVRM maps the input range to degrees on bones and to a weight on
    // expression rigs. Ease toward the limit while preserving eye lead.
    float u=Mathf.Clamp01(aim.y);
    float limit=gazeUsesExpressions?.85f:11f;
    pitch=u*(2-u)*Mathf.Clamp(y,0,90)*Mathf.Min(.96f,limit/Mathf.Max(1,look.VerticalUp.CurveYRangeDegree));
   }
   return new LookAtInput{YawPitch=new LookAtEyeDirection(-aim.x*yaw,pitch)};
  }
  static LookAtInput NeutralGaze => new LookAtInput{YawPitch=new LookAtEyeDirection(0,0)};

  LookAtInput Gaze(Entry entry,float weight) {
   if(entry.Parts!=null){
    if(entry.GazePart==null)return NeutralGaze;
    weight=ChannelWeight(entry,entry.GazePart,weight);entry=entry.GazePart;
   }
   if(!entry.Key.IsLookAt)return NeutralGaze;
   var maps=avatar.Vrm.LookAt;
   var key=entry.Key.Preset;
   var curve=key is ExpressionPreset.lookLeft or ExpressionPreset.lookRight?maps.HorizontalOuter:
    key==ExpressionPreset.lookUp?maps.VerticalUp:maps.VerticalDown;
   // UniVRM derives these weights from gaze when the model uses expression-driven eyes.
   float angle=weight*(gazeUsesExpressions?curve.CurveXRangeDegree/Mathf.Max(1,curve.CurveYRangeDegree):Mathf.Min(28,curve.CurveXRangeDegree));
   var direction=key switch {
    ExpressionPreset.lookLeft=>new LookAtEyeDirection(-angle,0),
    ExpressionPreset.lookRight=>new LookAtEyeDirection(angle,0),
    ExpressionPreset.lookUp=>new LookAtEyeDirection(0,angle),
    _=>new LookAtEyeDirection(0,-angle)
   };
   return new LookAtInput{YawPitch=direction};
  }

  sealed class AnimatedFace : IVrm10Animation {
   readonly CompanionExpressions model;
   readonly IVrm10Animation source;
   readonly ExpressionPlayback playback;
   public (INormalizedPoseProvider,ITPoseProvider) ControlRig=>source.ControlRig;
   public IReadOnlyDictionary<ExpressionKey,Func<float>> ExpressionMap {get;}
   public LookAtInput? LookAt {
    get {
     if(model.Active(playback,out var entry))return model.Gaze(entry,playback.Weight);
     if(playback.MotionAccent){
      if(playback.motionEyes.sqrMagnitude>.00001f)return model.SpokenLook(playback.motionEyes);
      if(playback.motionFace!=null&&model.byId.TryGetValue(playback.motionFace,out entry))
       return model.Gaze(entry,playback.motionWeight);
     }
     return source.LookAt??NeutralGaze;
    }
   }

   public AnimatedFace(CompanionExpressions model,IVrm10Animation source,ExpressionPlayback playback) {
    this.model=model;this.source=source;this.playback=playback;
    var weights=new Dictionary<ExpressionKey,Func<float>>();
    foreach(var entry in model.entries) {
     Func<float> original=null;
     if(!PrivateClip(entry.Profile.id))source.ExpressionMap.TryGetValue(entry.Key,out original);
     float Weight(){
      if(model.Active(playback,out var active))return ChannelWeight(active,entry,playback.Weight);
      if(!playback.MotionAccent)return original?.Invoke()??0;
      bool use=playback.motionFace!=null&&model.byId.TryGetValue(playback.motionFace,out active);
      float value=use?ChannelWeight(active,entry,playback.motionWeight):original?.Invoke()??0;
      // Keep the clip's viseme stream and the selected speech-safe face.
      if(entry.Key.IsLookAt||entry.Key.IsBlink||entry.OverridesEyes)
       value*=1-SpokenEyeWeight(playback.motionEyes);
      return value;
     }
     weights.Add(entry.Key,()=>entry.SpeechVariant.HasValue&&model.Speaking(playback)?0:model.MixSpeech(playback,entry,Weight()));
     if(entry.SpeechVariant is ExpressionKey partner)weights.Add(partner,()=>model.Speaking(playback)?Weight():0);
    }
    for(int i=0;i<model.talkVowels.Count;i++){
     int slot=i;
     weights.Add(model.talkVowels[i],()=>model.OwnVowels(playback)?playback.Mouth.Articulated[slot]:0);
    }
    foreach(var overlay in model.talkOverlays)
     weights.Add(overlay.key,()=>model.TalkWeight(playback,overlay.id));
    ExpressionMap=weights;
   }
   public void ShowBoxMan(bool enable)=>source.ShowBoxMan(enable);
   // The containing action still owns the source GameObject and destroys it when playback ends.
   public void Dispose(){}
  }

  static string Category(ExpressionKey key) {
   if(key.Preset==ExpressionPreset.custom)return "自定义";
   if(key.IsBlink)return "眨眼";
   if(key.IsLookAt)return "视线";
   if(key.IsMouth)return "口型";
   return key.Preset==ExpressionPreset.neutral?"基础":"情绪";
  }

  static string Label(ExpressionKey key)=>key.Preset switch {
   ExpressionPreset.happy=>"开心", ExpressionPreset.angry=>"生气", ExpressionPreset.sad=>"难过",
   ExpressionPreset.relaxed=>"放松", ExpressionPreset.surprised=>"惊讶", ExpressionPreset.neutral=>"自然",
   ExpressionPreset.blink=>"双眼闭合", ExpressionPreset.blinkLeft=>"左眼闭合", ExpressionPreset.blinkRight=>"右眼闭合",
   ExpressionPreset.lookUp=>"向上看", ExpressionPreset.lookDown=>"向下看",
   ExpressionPreset.lookLeft=>"向左看", ExpressionPreset.lookRight=>"向右看",
   ExpressionPreset.aa=>"A 口型", ExpressionPreset.ih=>"I 口型", ExpressionPreset.ou=>"U 口型",
   ExpressionPreset.ee=>"E 口型", ExpressionPreset.oh=>"O 口型",
   _=>key.Name switch {
    "SoftSmile"=>"浅浅一笑", "ClosedSmile"=>"闭眼甜笑",
    "Taffy smiles"=>"塔菲笑", "daze"=>"发呆", "dislike"=>"嫌弃",
    "surprise"=>"惊讶（自定义）", "think"=>"思考", "❤️"=>"爱心", _=>key.Name
   }
  };
 }
}
