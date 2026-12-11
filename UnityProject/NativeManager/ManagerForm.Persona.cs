using System;
using System.Linq;
using System.Windows.Forms;
using Mori;

internal sealed partial class ManagerForm {
 static readonly string[] SceneNames={"打招呼","安慰","庆祝"};
 static readonly string[] SceneIds={"greeting","comfort","celebrate"};
 int sceneTab;

 bool showReason,showMemories;
 static string RelationStamp(ControlSnapshot s){
  var r=s.relationship;
  return (r==null?"":r.personaId+"/"+r.revision)+"/"+(s.task==null?"":s.task.phase)+"/"+DateTime.Today.ToString("yyyy-MM-dd");
 }
 void RelationshipHome(){
  var r=state.relationship??new RelationshipView();
  var avatar=state.avatars.Find(a=>a.id==state.settings.avatarId);
  bool today=r.quietDay==DateTime.Today.ToString("yyyy-MM-dd");
  bool agreed=today||!string.IsNullOrEmpty(r.mode);
  var intro=Card(null,106);
  var portrait=Place(intro,new PictureBox{SizeMode=PictureBoxSizeMode.Zoom,AccessibleName="角色头像",
   Image=new System.Drawing.Bitmap(AppArtwork.Mark)},17,17,69,69);
  var roleName=Place(intro,TextLabel(state.persona.name,13,true),100,19,260,31);
  var appearance=Description(intro,"当前外观  ·  "+(avatar==null?"":avatar.name),53,28);
  var profile=At(intro,"角色档案",intro.Width-126,37,()=>{memoryTab=1;Render();},false,106);
  profile.Anchor=AnchorStyles.Top|AnchorStyles.Right;
  Action layout=()=>{
   int width=Math.Max(1,intro.ClientSize.Width-242);
   roleName.SetBounds(100,19,width,31);
   appearance.SetBounds(100,53,width,28);
  };
  intro.SizeChanged+=(_,__)=>layout();
  layout();
  var status=new Label();
  var refresh=new Timer{Interval=260};
  int attempts=0;
  if(avatar!=null){
   refresh.Tick+=async (_,__)=>{
    refresh.Stop();
    bool loaded=false;
    await RefreshPortrait(portrait,status,()=>new ControlRequest{action="avatar_preview",id=avatar.id,
     value=avatar.size,second=avatar.light,third=avatar.facing,closeUp=true},null,_frame=>loaded=true);
    if(!portrait.IsDisposed&&!loaded&&++attempts<16)refresh.Start();
   };
   refresh.Start();
  }
  intro.Disposed+=(_,__)=>{refresh.Dispose();status.Dispose();if(portrait.Image!=null)portrait.Image.Dispose();};
  var main=Card(agreed?"我们的约定":"初次相处",184,true);
  string phrase=today?"今天先安静，明天恢复原来的欢迎方式。":r.mode=="gentle"?"你回来时，我轻轻看你一眼。":r.mode=="wave"?"你回来时，我挥挥手就好。":r.mode=="quiet"?"你回来时，我会安静陪着。":r.mode=="speak"?"你回来时，我会喊你一声。":"我们可以从打声招呼开始。";
  Strong(main,phrase,43);
  Description(main,today?"仅今天有效":agreed?"你说过「"+r.source+"」":"你可以直接跟我说「以后我回来时，挥挥手就好」。",80,40);
  At(main,agreed?"试试这个约定":"看看它怎么打招呼",20,130,()=>Send(new ControlRequest{action="relation_preview",id=r.personaId,value=r.revision}),true,157);
  At(main,agreed?"改一句":"教它一句",190,130,()=>OpenChatBesidePet("以后我回来时，"),false,96);
  if(agreed)At(main,today?"结束今天的安静":"忘掉约定",300,130,()=>Send(new ControlRequest{action=today?"relation_resume":"relation_forget",id=r.personaId,value=r.revision}),false,157);
  if(!string.IsNullOrEmpty(r.lastId)){
   var last=Card("最近一次",showReason?153:111);
   Description(last,r.lastTime+"   "+r.lastResult,49,34).Width=330;
   At(last,showReason?"收起":"为什么",380,45,()=>{showReason=!showReason;Render();},false,98);
   if(showReason)Description(last,"当时依据  ·  "+r.lastReason,97,36);
  }
  if(state.task!=null&&state.task.personaId==state.persona.id&&state.task.phase=="waiting")
   Description(Card("它还记挂着",94),"目录已经查完，结果等你有空时汇报。");
  var details=Card("我们记得的事",showMemories?177:91);
  At(details,showMemories?"收起":"展开",20,45,()=>{showMemories=!showMemories;Render();},false,87);
  if(showMemories){At(details,"相处偏好",20,94,()=>{memoryTab=2;Render();});At(details,"共同经历",149,94,()=>{memoryTab=3;Render();});At(details,r.pauseLearning?"恢复记忆建议":"暂停记忆建议",278,94,()=>Send(new ControlRequest{action="relation_learning",id=r.personaId,value=r.revision,flag=!r.pauseLearning}),false,141);
    Description(details,"明确告诉我的约定始终可以修改。",137,26);}
 }
 void PersonalityPreview(NumericUpDown strength,ComboBox tone){
  var avatar=state.avatars.First(item=>item.id==state.settings.avatarId);
  var card=Card("性格试镜",303);
  var scene=Choice(card,"试一个场景",20,50,170,SceneNames,null);
  var sample=Description(card,"",114,56);
  sample.Width-=205;sample.Anchor=AnchorStyles.Left|AnchorStyles.Top;
  Description(card,"预览台词和表情。",180,25).Width=206;
  Action refresh=()=>{
   int index=scene.SelectedIndex;
   sample.Text=index==1?(tone.Text=="简洁"?"我在。":"我在这儿陪你，慢一点也可以。"):
    index==2?(tone.Text=="俏皮"?"太好了，我们庆祝一下！":"做完了，真好。"):
    tone.Text=="俏皮"?"在呢。要我在旁边陪你吗？":"你好，我在这里。";
  };
  scene.SelectedIndexChanged+=(_,__)=>refresh();
  tone.SelectedIndexChanged+=(_,__)=>refresh();
  refresh();
  AddAvatarPreview(card,()=>{
   int index=scene.SelectedIndex;
   var saved=avatar.gestures==null?null:avatar.gestures.Find(item=>item.scene==SceneIds[index]);
   return new ControlRequest{action="avatar_preview",id=avatar.id,value=avatar.size,second=avatar.light,third=avatar.facing,
    expression=saved==null?(index==1?"preset:relaxed":"preset:happy"):saved.expressionId,
    expressionWeight=(float)strength.Value/100,closeUp=true};
  });
 }

 void PersonaScenes(AvatarProfile avatar,bool active){
  var owner=Card("外观归属",132);
  var roots=state.avatars.Where(item=>string.IsNullOrEmpty(item.personaId)&&item.id!=avatar.id&&!item.staged).ToArray();
  var names=new[]{"作为独立角色"}.Concat(roots.Select(item=>item.name)).ToArray();
  var link=Choice(owner,"与哪位角色共用性格和经历",20,45,255,names,null);
  link.SelectedIndex=Array.FindIndex(roots,item=>item.id==avatar.personaId)+1;
  link.Enabled=avatar.id!="builtin";
  At(owner,"保存归属",289,64,()=>Send("persona_link",avatar.id,extra:link.SelectedIndex==0?avatar.id:roots[link.SelectedIndex-1].id),true)
   .Enabled=link.Enabled;
  if(!active){
   Description(Card("表现搭配",90),"先把此外观应用到桌面，就可以测试它的动作和表情。");
   return;
  }
  var card=Card("表现搭配",339,true);
  var scene=Choice(card,"场景",20,46,155,SceneNames,SceneNames[sceneTab]);
  scene.SelectionChangeCommitted+=(_,__)=>{sceneTab=scene.SelectedIndex;Render();};
  var saved=avatar.gestures==null?null:avatar.gestures.Find(item=>item.scene==SceneIds[sceneTab]);
  var defaultAction=avatar.id!="builtin"?null:sceneTab==0?"KayKit_Waving":sceneTab==2?"KayKit_Jump_Full_Short":null;
  var actions=state.actions.ToArray();
  var faces=CurrentExpressions.ToArray();
  var action=Choice(card,"动作",20,110,215,new[]{"仅表情或气泡"}.Concat(actions.Select(item=>item.label)),null);
  action.SelectedIndex=Array.FindIndex(actions,item=>item.id==(saved==null?defaultAction:saved.actionId))+1;
  var face=Choice(card,"当前模型的表情",251,110,220,new[]{"跟随自然表情"}.Concat(faces.Select(item=>item.label)),null);
  face.SelectedIndex=Array.FindIndex(faces,item=>item.id==(saved==null?(sceneTab==1?"preset:relaxed":"preset:happy"):saved.expressionId))+1;
  var line=Input(card,"本地回应台词（可空）",saved==null?null:saved.line,20,172,330);
  At(card,"验证动作",370,190,()=>{roleTab=4;Render();},false,104);
  Func<string,ControlRequest> request=command=>new ControlRequest{action=command,id=avatar.id,tone=SceneIds[sceneTab],
   extra=action.SelectedIndex>0?actions[action.SelectedIndex-1].id:null,
   expression=face.SelectedIndex>0?faces[face.SelectedIndex-1].id:null,description=line.Text};
  At(card,"桌面试播",20,247,()=>Send(request("scene_preview")),false,105);
  At(card,"保存搭配",139,247,()=>Send(request("scene_save")),true,105);
  Description(card,"自动播放同时受性格、专注和手动动作影响。",286,35);
 }
}
