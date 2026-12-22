using System;
using System.Collections;
using System.Linq;
using System.IO;
using UniVRM10;
using UnityEngine;

namespace Mori {
 public sealed partial class So1MateApp {
  IEnumerator CheckExpressions() {
   if(string.IsNullOrEmpty(Environment.GetEnvironmentVariable("MORI_TEST_PROFILE"))) {
    Debug.LogError("Expression verification requires an isolated profile.");Application.Quit(1);yield break;
   }
   yield return new WaitForSeconds(1.2f);
   mind.Autonomous=false;Settings.reactions.Clear();speechUntil=0;
   bool Check(bool test,string title) {
    if(test){Debug.Log("PASS: "+title);return true;}
    Debug.LogError("FAIL: "+title);Application.Quit(1);return false;
   }
   var faces=pet.Expressions.Profiles;
   var model=pet.Model.GetComponent<Vrm10Instance>();
#if SO1MATE_OFFICIAL_AVATAR
   if(!Check(faces.Count(f=>f.id.StartsWith("preset:"))==18&&faces.Count(f=>f.category=="自定义")==47&&
    faces.Count(f=>f.category=="组合")==17&&faces.Select(f=>f.id).Distinct().Count()==82,
    "18 presets, 47 custom channels and 17 recipes"))yield break;
#else
   if(!Check(faces.Select(f=>f.id).Distinct().Count()==faces.Count,"unique expression identifiers"))yield break;
#endif
   foreach(var face in faces) {
    HandleControl(new ControlRequest{action="expression",id=face.id,value=.65f,flag=true});
    yield return null;
    yield return new WaitForEndOfFrame();
    if(!Check(face.category=="组合"?pet.Expressions.CheckRecipe(face.id,.65f):HasRenderedExpression(model,face,face.binary?1:.65f),"preview reaches actual mesh: "+face.id))yield break;
   }
   if(!faces.Any(f=>f.id=="preset:angry")||!faces.Any(f=>f.id=="preset:happy")){
    Debug.Log("No angry/happy presets on this avatar. Verified available expressions.");
    Application.Quit();yield break;
   }
   var saved=new ReactionProfile{name="表情验收",expression="preset:angry",enabled=true};
   SaveReaction(saved);
   if(!Check(Settings.reactions.Single().expression=="preset:angry","authored expression persists in an autonomous behavior"))yield break;
   HandleControl(new ControlRequest{action="expression_reset"});
   if(!Check(ModelContext("验收").Contains("preset:angry")&&!ModelContext("验收").Contains("preset:blinkLeft"),
    "model chat uses current facial expressions and leaves procedural animation to Unity"))yield break;
   yield return null;
   yield return new WaitForEndOfFrame();
   if(!Check(!expressionPlayback.Manual&&HasRenderedExpression(model,faces.Single(f=>f.id=="preset:angry"),0),
     "reset clears the previous expression and restores the live face"))yield break;

   var dance=Environment.GetEnvironmentVariable("MORI_EXPRESSION_DANCE");
   motions.Play(File.Exists(dance)?-1:4,_=>{},customPath:File.Exists(dance)?dance:null);
   float deadline=Time.realtimeSinceStartup+10;
   Vrm10Instance visible=null;
   while(visible==null&&Time.realtimeSinceStartup<deadline) {
    yield return new WaitForEndOfFrame();
    var avatar=pet.Root.GetComponentInChildren<Vrm10Instance>();
    if(avatar!=model)visible=avatar;
   }
   var custom=faces.Single(f=>f.id=="preset:angry");
   var happy=faces.Single(f=>f.id=="preset:happy");
   bool checkFaceTrack=Environment.GetEnvironmentVariable("MORI_EXPRESSION_FACE_TRACK")=="1";
   if(checkFaceTrack&&!Check(visible!=null&&HasRenderedExpression(visible,happy,.42f),"authored face track plays with the VRMA body"))yield break;
   HandleControl(new ControlRequest{action="expression",id=custom.id,value=1,flag=true});
   yield return null;
   yield return new WaitForEndOfFrame();
   if(!Check(visible!=null&&HasRenderedExpression(visible,custom,1),"preview also reaches the active VRMA avatar"))yield break;
   if(checkFaceTrack&&!Check(HasRenderedExpression(visible,happy,0),"manual preview takes priority over the authored face track"))yield break;
   HandleControl(new ControlRequest{action="expression_reset"});
   yield return null;
   yield return new WaitForEndOfFrame();
   if(!Check(HasRenderedExpression(visible,custom,0),"reset releases the animated avatar's facial channels"))yield break;
   if(checkFaceTrack&&!Check(HasRenderedExpression(visible,happy,.42f),"authored face track resumes after reset"))yield break;
   motions.Stop();
   HandleControl(new ControlRequest{action="expression",id="preset:happy",value=1});
   yield return new WaitForSeconds(3.2f);
   if(!Check(!expressionPlayback.Manual&&expressionPlayback.ActiveId==null,"timed preview returns to normal"))yield break;
   var fixture=Environment.GetEnvironmentVariable("MORI_EXPRESSION_AVATAR");
   if(File.Exists(fixture)) {
    HandleControl(new ControlRequest{action="models_import",text=fixture});
    deadline=Time.realtimeSinceStartup+12;
    while(Settings.avatarId=="builtin"&&Time.realtimeSinceStartup<deadline)yield return null;
    if(!Check(pet.Expressions.Profiles.Select(f=>f.id).SequenceEqual(new[]{"preset:angry","preset:neutral"}),
     "changing avatars replaces the catalog with that VRM's authored expressions"))yield break;
    HandleControl(new ControlRequest{action="models_use",id="builtin"});
    deadline=Time.realtimeSinceStartup+12;
    while(Settings.avatarId!="builtin"&&Time.realtimeSinceStartup<deadline)yield return null;
    if(!Check(pet.Expressions.Profiles.Select(f=>f.id).SequenceEqual(faces.Select(f=>f.id)),"switching back restores all built-in expressions"))yield break;
   }
   Application.Quit();
  }

  static bool HasRenderedExpression(Vrm10Instance model,ExpressionProfile face,float expected) {
   var vrm=model.Vrm.Expression;
   var keyClip=vrm.Clips.First(c=>vrm.CreateKey(c.Clip).Name==face.name&&
    (c.Preset==ExpressionPreset.custom)==(face.category=="自定义"));
   var key=vrm.CreateKey(keyClip.Clip);
   if(!model.Runtime.Expression.ActualWeights.TryGetValue(key,out float actual)||Mathf.Abs(expected-actual)>.02f) {
    Debug.LogWarning($"Expression {face.id}: expected {expected:F2}, actual {actual:F2}.");
    return false;
   }
   foreach(var binding in keyClip.Clip.MorphTargetBindings) {
    var target=string.IsNullOrEmpty(binding.RelativePath)?model.transform:model.transform.Find(binding.RelativePath);
    var renderer=target==null?null:target.GetComponent<SkinnedMeshRenderer>();
    if(renderer==null||Mathf.Abs(renderer.GetBlendShapeWeight(binding.Index)-expected*binding.Weight*100)>2) {
     Debug.LogWarning($"Blend shape {binding.RelativePath}[{binding.Index}]: {renderer?.GetBlendShapeWeight(binding.Index):F2}.");
     return false;
    }
   }
   return true;
  }
 }
 internal sealed partial class CompanionExpressions {
  internal bool CheckRecipe(string id,float amount){
   var parts=byId[id].Parts;
   if(parts==null||parts.Count<2)return false;
   var actual=avatar.Runtime.Expression.ActualWeights;
   foreach(var pair in parts){
    var entry=pair.Key;
    float expected=Mathf.Clamp01(pair.Value*amount);
    if(!actual.TryGetValue(entry.Key,out float result)||Mathf.Abs(result-expected)>.02f)return false;
   }
   return true;
  }
 }
}
