using System;
using Unity.Collections;
using Unity.Jobs;
using UnityEngine;
using UniGLTF.Extensions.VRMC_vrm;
using UniVRM10;
using uLipSync;

namespace Mori {
 // Sample the same mono buffer as the Unity audio source, at its actual play head.
 // A 32 ms window centred on the current sample gives a little visual anticipation.
 internal sealed class SpeechMouth {
  [Serializable] internal sealed class Profile {public float[] Vivian,Serena,Spark,Mochi,Soda,So1Fish;
   internal float[] For(string name)=>name switch{
    "So1Fish"=>So1Fish?.Length==60?So1Fish:Spark,
    "Spark"=>Spark,"Mochi"=>Mochi,"Soda"=>Soda,"Serena"=>Serena,_=>Vivian
   };}
  internal const int Rate=24000, Window=768, Features=12;
  internal readonly float[] weights=new float[5];
  // For the commissioned rig: filter the vowel proportions separately from
  // the jaw envelope. A short consonant should close the lips without swapping
  // a narrow O for a wide I on consecutive 30 Hz frames.
  readonly float[] vowelMix=new float[5];
  readonly float[] articulated=new float[5];
  float jaw;
  bool sampled,started;
  internal bool SpeechSurface=>Active&&(!sampled||started);
  internal float[] Articulated=>sampled?articulated:weights;
  internal bool Active;
  internal float Articulation{get;private set;}
  internal float Rms;
  internal void Clear(){
   sampled=started=false;jaw=0;
   Array.Clear(articulated,0,5);Array.Clear(vowelMix,0,5);
   Active=false;Rms=Articulation=0;Array.Clear(weights,0,weights.Length);
  }

  internal static float Analyze(float[] data,int cursor,int length,float[] reference,float[] output,float[] calibration=null){
   int from=Math.Max(0,cursor-Window/2),to=Math.Min(length,cursor+Window/2);
   if(to<=from)return 0;
   using var input=new NativeArray<float>(Window,Allocator.TempJob);
   NativeArray<float>.Copy(data,from,input,from-cursor+Window/2,to-from);
   float power=Algorithm.GetRMSVolume(input);
   if(power<.0025f)return 0;
   using var means=new NativeArray<float>(Features,Allocator.TempJob);
   using var scales=new NativeArray<float>(Features,Allocator.TempJob);
   using var phonemes=new NativeArray<float>(reference,Allocator.TempJob);
   using var scores=new NativeArray<float>(5,Allocator.TempJob);
   using var mfcc=new NativeArray<float>(Features,Allocator.TempJob);
   using var info=new NativeArray<LipSyncJob.Info>(1,Allocator.TempJob);
   var std=scales;
   for(int i=0;i<Features;i++)std[i]=1;
   new LipSyncJob{input=input,outputSampleRate=Rate,targetSampleRate=16000,melFilterBankChannels=26,
    compareMethod=CompareMethod.CosineSimilarity,means=means,standardDeviations=scales,
    phonemes=phonemes,mfcc=mfcc,scores=scores,info=info}.Run();
   if(calibration!=null)mfcc.CopyTo(calibration);
   scores.CopyTo(output);
   return power;
  }

  readonly float[] result=new float[5];
  internal void Sample(float[] data,int cursor,int length,float[] reference){
   Array.Clear(result,0,5);
   Rms=Analyze(data,cursor,length,reference,result);
   Active=true;
   float total=0;
   for(int i=0;i<5;i++){
    if(!(result[i]>=0&&result[i]<=1))result[i]=0;
    total+=result[i];
   }
   if(total<.01f){result[0]=1;total=1;}
   // The existing stream is kept for other avatars. On the ink rig let
   // stressed syllables carry further and keep quiet syllables legible.
   float dt=Mathf.Min(.08f,Time.unscaledDeltaTime);
   float drive=Mathf.Max(0,Rms-.004f);
   float aperture=.94f*Mathf.Sqrt(drive/(drive+.057f));
   float follow=1-Mathf.Exp(-dt*(aperture>jaw?34:42));
   float move=jaw<.075f?1:1-Mathf.Exp(-dt*19);
   jaw=Mathf.Lerp(jaw,aperture,follow);
   if(jaw<.009f)jaw=0;
   for(int i=0;i<5;i++){
    if(drive>0)vowelMix[i]=Mathf.Lerp(vowelMix[i],result[i]/total,move);
    articulated[i]=jaw*vowelMix[i];
   }
   started|=jaw>.048f;
   sampled=true;
   float volume=Mathf.Sqrt(Mathf.InverseLerp(.004f,.125f,Rms));
   float blend=1-Mathf.Exp(-Mathf.Min(.08f,Time.unscaledDeltaTime)*32);
   Articulation=Mathf.Lerp(Articulation,Mathf.Clamp01(volume*1.7f),blend);
   for(int i=0;i<5;i++)
    weights[i]=Mathf.Lerp(weights[i],.82f*volume*result[i]/total,blend);
  }

  internal static int Channel(ExpressionPreset key)=>key switch{
   ExpressionPreset.aa=>0,ExpressionPreset.ih=>1,ExpressionPreset.ou=>2,
   ExpressionPreset.ee=>3,ExpressionPreset.oh=>4,_=>-1
  };
 }

 internal sealed partial class CompanionExpressions {
  internal float[] ActualSpeech(){
   var values=new float[5];
   foreach(var pair in avatar.Runtime.Expression.ActualWeights){
    int slot=SpeechMouth.Channel(pair.Key.Preset);
    if(slot<0&&talkVowels.Count!=0)slot=talkVowels.IndexOf(pair.Key);
    if(slot>=0)values[slot]=Mathf.Max(values[slot],pair.Value);
   }
   return values;
  }
  float MixSpeech(ExpressionPlayback playback,Entry e,float original){
   var mouth=playback.Mouth;
   if(!(talkVowels.Count==5?mouth.SpeechSurface:mouth.Active))return original;
   int slot=SpeechMouth.Channel(e.Key.Preset);
   if(slot>=0){
    if(OwnVowels(playback))return 0;
    if(talkVowels.Count==5&&HasSpeechFace(playback))return mouth.Articulated[slot];
    if(slot!=0)return mouth.weights[slot];
    float open=mouth.weights[0];
    if(!byId.ContainsKey("preset:ih"))open+=mouth.weights[1]*.45f;
    if(!byId.ContainsKey("preset:ou"))open+=mouth.weights[2]*.5f;
    if(!byId.ContainsKey("preset:ee"))open+=mouth.weights[3]*.45f;
    if(!byId.ContainsKey("preset:oh"))open+=mouth.weights[4]*.7f;
    return open;
   }
   // UniVRM subtracts the sum of blend overrides from the jaw, after binary rounding.
   if(e.MouthOverride==ExpressionOverrideType.none)return original;
   if(e.Profile.binary||e.MouthOverride==ExpressionOverrideType.block)return 0;
   // Let the original expression return in breath gaps. Hard blockers must stay off.
   return original*Mathf.Lerp(.84f,.22f,mouth.Articulation);
  }
 }
}
