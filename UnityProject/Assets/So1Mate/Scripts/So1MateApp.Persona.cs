using System;
using System.Collections.Generic;
using UnityEngine;

namespace Mori {
 public sealed partial class So1MateApp {
  void SavePersona(ControlRequest request){
   if(request.id!=null&&request.id!=memory.CurrentPersonaId)throw new InvalidOperationException("角色已切换，请重新打开性格页。");
   var persona=new PersonaProfile{id=memory.CurrentPersonaId,name=Required(request.text,24,"角色称呼"),
    selfDescription=memory.CurrentPersona.selfDescription,
    tone=request.tone is "温和" or "简洁"?request.tone:"俏皮",initiative=Bound(request.value,0,1),
    expressionStrength=request.second>0?Bound(request.second,.15f,1):memory.CurrentPersona.expressionStrength};
   int index=memory.Value.personas.FindIndex(item=>item.id==persona.id);
   if(index<0)memory.Value.personas.Add(persona);
   else memory.Value.personas[index]=persona;
  }

  void LinkPersona(string avatarId,string rootId){
   var avatar=memory.Avatar(avatarId)??throw new ArgumentException("找不到该外观。");
   var target=memory.Avatar(rootId)??throw new ArgumentException("找不到该角色。");
   if(target.id!=rootId||memory.PersonaId(target)!=rootId)
    throw new ArgumentException("请选择角色的主外观。");
   if(rootId!=avatarId&&(avatarId=="builtin"||memory.Value.avatars.Exists(item=>item.id!=avatarId&&item.personaId==avatarId)))
    throw new InvalidOperationException("这个外观是其他外观正在使用的主角色。");
   var previous=avatar.personaId;
   avatar.personaId=rootId==avatarId?null:rootId;
   try{memory.Save();}catch{avatar.personaId=previous;throw;}
   if(avatarId==Settings.avatarId){ApplyPersonality();InvalidateModelContext();}
  }

  static bool KnownScene(string scene)=>scene is "greeting" or "comfort" or "celebrate";

  SceneGesture SceneFor(AvatarProfile avatar,string scene){
   return avatar.gestures?.Find(item=>item.scene==scene)??new SceneGesture{scene=scene,
    expressionId=scene=="comfort"?"preset:relaxed":"preset:happy",
    actionId=avatar.id!="builtin"?null:scene=="greeting"?"KayKit_Waving":scene=="celebrate"?"KayKit_Jump_Full_Short":null};
  }

  SceneGesture ReadScene(ControlRequest request){
   if(request.id!=Settings.avatarId||avatarLoading)throw new InvalidOperationException("请先将此外观应用到桌面。");
   if(!KnownScene(request.tone))throw new ArgumentException("请选择一个有效场景。");
   string action=string.IsNullOrEmpty(request.extra)?null:request.extra;
   if(action!=null&&memory.Action(action)==null)throw new ArgumentException("这个动作已不存在。");
   var face=pet.Expressions.Find(request.expression);
   if(face==null&&!string.IsNullOrEmpty(request.expression))throw new ArgumentException("这个模型没有该表情。");
   return new SceneGesture{scene=request.tone,actionId=action,expressionId=face?.id,line=Limit(request.description,80)};
  }

  void SaveScene(ControlRequest request){
   var scene=ReadScene(request);
   if(scene.actionId!=null&&(!MotionApproved(memory.Avatar(request.id),scene.actionId)||!GestureMemory.Permitted(memory.Action(scene.actionId).chatMode,false)))
    throw new InvalidOperationException("请先在当前模型上试播并确认动作正常，并在动作库允许自动对话使用。");
   var avatar=memory.Avatar(request.id);
   var previous=avatar.gestures;
   avatar.gestures=previous==null?new List<SceneGesture>():new List<SceneGesture>(previous);
   avatar.gestures.RemoveAll(item=>item.scene==scene.scene);
   avatar.gestures.Add(scene);
   try{memory.Save();}catch{avatar.gestures=previous;throw;}
   gestureAvatarRevision++;
  }

  void PreviewScene(ControlRequest request){
   var scene=ReadScene(request);
   if(!PresentationNow.DialogueGesture)throw new InvalidOperationException("请先结束专注、拖动或手动试播。");
   PlayScene(scene,true);
  }

  bool PresentScene(string scene,bool still){
   if(!KnownScene(scene)||!PresentationNow.DialogueGesture)return false;
   PlayScene(SceneFor(memory.Avatar(Settings.avatarId),scene),false,still);
   return true;
  }

  void PlayScene(SceneGesture scene,bool preview,bool still=false){
   var persona=memory.CurrentPersona;
   var action=memory.Action(scene.actionId);
   if(!still&&action!=null&&(preview||MotionApproved(memory.Avatar(Settings.avatarId),action.id)&&!placedHigh&&Time.time>=nextChatMotion&&GestureMemory.Permitted(action.chatMode,false))&&
      TryPlay(action.id,preview?"试播场景表现":"场景回应",ActionPlayback.Once)){
    if(preview)previewMotionId=action.id;
    else{lastChatMotion=action.id;nextChatMotion=Time.time+5;lastChatMotionUntil=Time.time+15;}
   }
   var face=pet.Expressions.Find(scene.expressionId);
   if(face!=null&&(preview||GestureMemory.Permitted(face.chatMode,false)))
    expressionPlayback.Show(face.id,face.binary?1:persona.expressionStrength,2.6f,false);
  }
 }
}
