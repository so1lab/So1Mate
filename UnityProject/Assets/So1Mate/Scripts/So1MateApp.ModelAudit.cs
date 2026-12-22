using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace Mori {
 public sealed partial class So1MateApp {
  static string AssetRevision(string path){
   var file=new FileInfo(path);
   return file.Exists?file.Length+"@"+file.LastWriteTimeUtc.Ticks:null;
  }

  string MotionRevision(AvatarProfile avatar,string actionId){
   if(avatar==null||memory.Action(actionId)==null)return null;
   int index=DesktopMotions.BuiltInIndex(actionId);
   // The embedded prefab is immutable for the lifetime of this player build.
   var modelRevision=avatar.id=="builtin"?"Companion@"+Application.buildGUID:AssetRevision(memory.AssetPath(avatar.id,".vrm"));
   if(index<0&&!Guid.TryParseExact(actionId,"N",out _))return null;
   var clip=index<0?memory.AssetPath(actionId,".vrma"):ApplicationAsset("So1MateMotions/VRMA_"+actionId+".vrma");
   string clipRevision=AssetRevision(clip);
   return modelRevision==null||clipRevision==null?null:modelRevision+"/"+clipRevision;
  }

  static string ApplicationAsset(string file)=>Path.Combine(UnityEngine.Application.streamingAssetsPath,file);

  IEnumerator CheckBundledModels(){
   bool Check(bool passed,string label){
    if(passed){Debug.Log("PASS: "+label);return true;}
    Debug.LogError("FAIL: "+label+" · "+modelStatus);Application.Quit(1);return false;
   }
   if(!Check(!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("MORI_TEST_PROFILE")),"isolated distribution profile"))yield break;
   yield return new WaitForSecondsRealtime(2);
   mind.Autonomous=false;
   if(!Check(Settings.avatarId=="builtin"&&memory.Value.avatars.Count==1&&memory.Avatar("builtin")!=null&&
     memory.Value.actions.Count>=DesktopMotions.Labels.Length,"clean launch with one embedded companion and bundled motions"))yield break;
#if SO1MATE_OFFICIAL_AVATAR
   if(!Check(memory.Avatar("builtin").name=="守一大肥鱼"&&pet.Expressions.Profiles.Count==82&&pet.Tail!=null,
     "official Shouyi avatar with 82 expressions and tail"))yield break;
#endif
   {
    const string id="builtin";
    HandleControl(new ControlRequest{action="models_use",id=id});
    float deadline=Time.unscaledTime+20;
    while(avatarLoading&&Time.unscaledTime<deadline)yield return null;
    mind.Autonomous=false;
    if(!Check(!avatarLoading&&Settings.avatarId==id&&pet.Expressions.Profiles.Count>0,"switched to "+memory.Avatar(id).name+" with expressions"))yield break;
    if(!Check(MotionRevision(memory.Avatar(id),DesktopMotions.BuiltInId(4))!=null,"bundled wave has an embedded model revision"))yield break;
    HandleControl(new ControlRequest{action="motion_play",id=DesktopMotions.BuiltInId(4)});
    deadline=Time.unscaledTime+15;
    while(motions.Playback==null&&Time.unscaledTime<deadline)yield return null;
    if(!Check(motions.Playback!=null&&motions.LoopingPreview,"played bundled wave on "+memory.Avatar(id).name))yield break;
    yield return new WaitForSecondsRealtime(.35f);
    if(!Check(motions.RetargetingActive&&motions.MotionFace!=null&&!pet.Model.gameObject.activeSelf&&motions.Playback!=null&&motions.Playback.time>0,"motion rig advanced independently of idle body"))yield break;
    HandleControl(new ControlRequest{action="stop_motion"});
    if(!Check(pet.Model.gameObject.activeSelf&&motions.MotionFace==null,"idle body restored after wave"))yield break;
   }
   Application.Quit();
  }

  bool MotionApproved(AvatarProfile avatar,string action){
   return avatar!=null&&memory.Action(action)!=null&&(DesktopMotions.BuiltInIndex(action)>=0||
    Guid.TryParseExact(action,"N",out _)&&File.Exists(memory.AssetPath(action,".vrma")));
  }

  void UpdatePortraitTrial(ControlRequest request){
   if((portraitTrial??"")== (request.extra??""))return;
   portraitMotions.Stop();portraitTrial=string.IsNullOrEmpty(request.extra)?null:request.extra;portraitTrialPlayed=false;portraitTrialError=null;
   var avatar=memory.Avatar(request.id);
   portraitTrialRevision=MotionRevision(avatar,portraitTrial);
   if(string.IsNullOrEmpty(portraitTrial))return;
   if(portraitTrialRevision==null){portraitTrialError="没有找到可试播的动作。";return;}
   int index=DesktopMotions.BuiltInIndex(portraitTrial);
   var action=memory.Action(portraitTrial);
   portraitMotions.Play(index,message=>portraitTrialError=message,
    customPath:index<0?memory.AssetPath(action.id,".vrma"):null,speed:action.speed,danceTail:action.danceTail,loopPreview:!action.restSequence,restSequence:action.restSequence,
    softSeat:action.restSequence&&(action.desktopRestRole??PetMemory.DesktopRestRole(action.label))=="sit",label:action.label,intent:action.catalogIntent);
  }

  void ApproveModelTrial(ControlRequest request){
   var avatar=memory.Avatar(request.id)??throw new ArgumentException("这个外观已经不存在。");
   var revision=MotionRevision(avatar,request.extra);
   if(!portraitTrialPlayed||portraitId!=avatar.id||portraitTrial!=request.extra||revision==null||revision!=portraitTrialRevision)
    throw new InvalidOperationException("请在工作台试播该动作，确认能正常播放后再保存。");
   var previous=avatar.motionApprovals;
   avatar.motionApprovals=previous==null?new List<MotionApproval>():new List<MotionApproval>(previous);
   avatar.motionApprovals.RemoveAll(item=>item.actionId==request.extra);
   avatar.motionApprovals.Add(new MotionApproval{actionId=request.extra,revision=revision});
   try{memory.Save();}catch{avatar.motionApprovals=previous;throw;}
   gestureAvatarRevision++;
  }

  async void DeleteAvatar(AvatarProfile avatar){
   avatarLoading=true;
   try{
    await System.Threading.Tasks.Task.Yield();
    if(Settings.avatarId==avatar.id)await LoadAvatar(memory.Avatar("builtin"),null,false);
    if(portraitRequestedId==avatar.id)portraitRequestedId=null;
    if(portraitId==avatar.id)DisposePortraitBody();
    bool cleaned=memory.DeleteAvatar(avatar);
    modelStatus=managerNotice=cleaned?"已删除 "+avatar.name:"已从列表删除，模型文件将在下次启动时清理。";
   }catch(Exception error){
    UnityEngine.Debug.LogWarning("Model deletion: "+error.GetType().Name);
    modelStatus=managerNotice="模型删除失败，已保留该模型。";
   }finally{avatarLoading=false;}
  }

  void DiscardStagedModel(string id){
   var avatar=memory.Avatar(id);
   if(avatar?.staged!=true||avatarLoading)throw new InvalidOperationException("找不到待应用的外观。");
   int index=memory.Value.avatars.IndexOf(avatar);
   memory.Value.avatars.RemoveAt(index);
   try{memory.Save();}catch{memory.Value.avatars.Insert(index,avatar);throw;}
   if(portraitId==id)DisposePortraitBody();
   try{File.Delete(memory.AssetPath(id,".vrm"));}
   catch(IOException){UnityEngine.Debug.LogWarning("Could not remove the discarded VRM cache.");}
   catch(UnauthorizedAccessException){UnityEngine.Debug.LogWarning("Could not remove the discarded VRM cache.");}
  }
 }
}
