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
  internal void Clear(){Id=null;endsAt=0;manual=false;}
 }

 internal sealed partial class CompanionExpressions {
  sealed class Entry {
   public ExpressionKey Key;
   public ExpressionOverrideType MouthOverride;
   public bool OverridesEyes;
   public ExpressionProfile Profile;
   public Dictionary<Entry,float> Parts;
   public Entry GazePart;
   public ExpressionKey? SpeechVariant;
  }

  readonly Vrm10Instance avatar;
  readonly Dictionary<string,Entry> byId=new Dictionary<string,Entry>(StringComparer.Ordinal);
  readonly List<Entry> entries=new List<Entry>();
  readonly bool gazeUsesExpressions;
  internal List<ExpressionProfile> Profiles {get;}=new List<ExpressionProfile>();

  internal CompanionExpressions(Vrm10Instance avatar) {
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
   // A paired expression replaces only the mouth artwork for the duration of speech.
   // The user and dialogue planner see a single stable expression ID.
   const string suffix="custom:__So1MateSpeech_";
   foreach(var variant in entries.Where(e=>e.Profile.id.StartsWith(suffix,StringComparison.Ordinal)).ToArray()){
    if(!byId.TryGetValue("custom:"+variant.Profile.id.Substring(suffix.Length),out var face))continue;
    face.SpeechVariant=variant.Key;
    byId.Remove(variant.Profile.id);entries.Remove(variant);Profiles.Remove(variant.Profile);
   }
   AddRecipes();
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
   void Apply(Entry entry,float weight){
    bool speaking=entry.SpeechVariant.HasValue&&playback.Mouth.Active;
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

  LookAtInput SpokenLook(Vector2 aim){
   // Work in fractions of this avatar's eye calibration rather than assuming
   // that all bone and blend-shape rigs interpret the same angles equally.
   var look=avatar.Vrm.LookAt;
   float x=Mathf.Min(look.HorizontalOuter.CurveXRangeDegree,look.HorizontalInner.CurveXRangeDegree);
   float y=aim.y<0?look.VerticalDown.CurveXRangeDegree:look.VerticalUp.CurveXRangeDegree;
   float Angle(float input,float output)=>Mathf.Min(Mathf.Clamp(input,0,90)*.56f,7f*input/Mathf.Max(1,output));
   float yaw=Angle(x,Mathf.Max(look.HorizontalOuter.CurveYRangeDegree,look.HorizontalInner.CurveYRangeDegree));
   float pitch=aim.y*Angle(y,look.VerticalDown.CurveYRangeDegree);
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
   public LookAtInput? LookAt=>model.Active(playback,out var entry)?model.Gaze(entry,playback.Weight):source.LookAt??NeutralGaze;

   public AnimatedFace(CompanionExpressions model,IVrm10Animation source,ExpressionPlayback playback) {
    this.model=model;this.source=source;this.playback=playback;
    var weights=new Dictionary<ExpressionKey,Func<float>>();
    foreach(var entry in model.entries) {
     source.ExpressionMap.TryGetValue(entry.Key,out var original);
     float Weight()=>model.Active(playback,out var active)?ChannelWeight(active,entry,playback.Weight):original?.Invoke()??0;
     weights.Add(entry.Key,()=>entry.SpeechVariant.HasValue&&playback.Mouth.Active?0:model.MixSpeech(playback,entry,Weight()));
     if(entry.SpeechVariant is ExpressionKey partner)weights.Add(partner,()=>playback.Mouth.Active?Weight():0);
    }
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
