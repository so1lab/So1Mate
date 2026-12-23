using System;
using System.Collections;
using System.IO;
using UnityEngine;

namespace Mori {
 public sealed partial class So1MateApp {
  IEnumerator CheckUpgrade() {
   if(string.IsNullOrEmpty(Environment.GetEnvironmentVariable("MORI_TEST_PROFILE"))) {
    Debug.LogError("--qa-upgrade requires an isolated MORI_TEST_PROFILE directory.");Application.Quit(1);yield break;
   }
   bool restore=Array.IndexOf(Environment.GetCommandLineArgs(),"--qa-upgrade-resume")>=0;
   yield return new WaitForSeconds(1);
   bool Check(bool pass,string title) {
    if(pass){Debug.Log("PASS: "+title);return true;}
    Debug.LogError("FAIL: "+title);Application.Quit(1);return false;
   }
   if(!restore) {
    HandleControl(new ControlRequest{action="personality",text="大肥鱼",tone="温和",value=.42f,flag=false,extra="23:00",expression="07:00"});
    HandleControl(new ControlRequest{action="appearance",value=.48f,second=.54f,third=7});
    HandleControl(new ControlRequest{action="memory_save",text="自主行为只做表情",extra="启用"});
    HandleControl(new ControlRequest{action="motion_save",id=DesktopMotions.BuiltInId(4),text="打招呼验收",value=.8f,second=1,flag=true});
    HandleControl(new ControlRequest{action="reaction",id=DesktopMotions.BuiltInId(4),text="靠近验收",value=9,flag=true,tone="靠近",expression="开心",extra="嗨"});
    HandleControl(new ControlRequest{action="watch",flag=true});
    float stop=Time.time+8;
    while(memory.Value.task?.phase=="checking"&&Time.time<stop)yield return null;
    if(!Check(memory.Value.task?.phase=="waiting"&&Settings.focus,"deferred real demo-folder result"))yield break;
    if(!Check(memory.Value.history.Count==0,"no early report while focused"))yield break;
    Application.Quit();yield break;
   }
   if(!Check(Settings.focus&&memory.Value.task?.phase=="waiting","pending watch restored from disk"))yield break;
   if(!Check(memory.Preference("自主行为只做表情")&&memory.Avatar("builtin").size==.48f&&Settings.reaction.name=="靠近验收","appearance, behavior and preference restored"))yield break;
   SetFocus(false);
   if(!Check(WatchReportOffered&&memory.Value.history.Count==0,"restored task offers its result after leaving focus"))yield break;
   if(!Check(ReportWatch(true)&&memory.Value.task.phase=="reported"&&memory.Value.history.Count==1,"one report after confirming"))yield break;
   if(!Check(!ReportWatch(true)&&memory.Value.history.Count==1,"reported task is never played twice"))yield break;
   HandleControl(new ControlRequest{action="memory_delete",id=memory.Value.memories[0].id});
   if(!Check(!new PetMemory(profileDirectory).Preference("自主行为只做表情"),"forgotten preference stays deleted"))yield break;
   HandleControl(new ControlRequest{action="capability",id="icons",flag=true});HandleControl(new ControlRequest{action="desktop_icon"});
   float scan=Time.time+6;
   while(iconScanning&&Time.time<scan)yield return null;
   if(!Check(!iconScanning&&managerNotice!=null,"desktop icon scanning completes"))yield break;
   Debug.Log("Desktop icon result: "+managerNotice);
   if(!Check(TryPlay(DesktopMotions.BuiltInId(4),"验收：配置后的动作"),"configured motion accepted"))yield break;
   yield return new WaitForSeconds(.65f);
   if(!Check(motions.ManualBusy,"configured motion actually playing"))yield break;
   motions.Stop();
   BeginWatch(null,true);memory.CancelCheck();
   yield return new WaitForSeconds(1.15f);
   if(!Check(memory.Value.task.phase=="cancelled","cancelled scan cannot report later"))yield break;
   var fixture=Environment.GetEnvironmentVariable("MORI_MANAGER_ROLE_FIXTURE");
   if(!Check(File.Exists(fixture),"set MORI_MANAGER_ROLE_FIXTURE to an external test VRM for import verification"))yield break;
   HandleControl(new ControlRequest{action="models_import",text=fixture});
   float loadBy=Time.time+10;
   while(avatarLoading&&Time.time<loadBy)yield return null;
   if(!Check(!avatarLoading&&Settings.avatarId!="builtin"&&memory.Value.avatars.Count==2,"local VRM copied and activated"))yield break;
   var previewRequest=new ControlRequest{id=Settings.avatarId,value=.55f,second=.65f,third=25,expression="preset:happy"};
   AvatarPreviewFrame frame;
   loadBy=Time.time+10;
   do {frame=PreviewAvatar(previewRequest);if(frame.image!=null)break;yield return new WaitForSeconds(.18f);}
   while(Time.time<loadBy);
   if(!Check(frame.image?.Length>1200&&Mathf.Approximately(pet.Root.localScale.x,AvatarProfile.DefaultSize)&&Mathf.Approximately(portraitLight.intensity,DisplayLight(AvatarProfile.DefaultLight)),"imported VRM preview stays separate from the active copy"))yield break;
   var activeAvatar=Settings.avatarId;
   previewRequest.id="builtin";
   loadBy=Time.time+8;
   do {frame=PreviewAvatar(previewRequest);if(frame.image!=null)break;yield return new WaitForSeconds(.18f);}
   while(Time.time<loadBy);
   if(!Check(frame.image?.Length>1200&&Settings.avatarId==activeAvatar,"inactive avatar can be previewed without switching the desktop"))yield break;
   var savedLook=new AvatarLook{avatarId="builtin",name="验收外观",size=.63f,light=.66f,facing=15};
   HandleControl(new ControlRequest{action="look_save",look=savedLook});
   var reloaded=new PetMemory(profileDirectory).Value.settings.looks.Find(item=>item.id==savedLook.id);
   if(!Check(reloaded!=null&&reloaded.size==.63f&&reloaded.facing==15,"a named look is persisted in the existing profile"))yield break;
   string vrma=Path.Combine(Application.streamingAssetsPath,"So1MateMotions","VRMA_Idle_Loop.vrma");
   int previousActions=memory.Value.actions.Count;
   HandleControl(new ControlRequest{action="motion_import",text=vrma});
   loadBy=Time.time+7;
   while(memory.Value.actions.Count<=previousActions&&Time.time<loadBy)yield return null;
   if(!Check(memory.Value.actions.Count==previousActions+1,"local VRMA validated and listed"))yield break;
   if(!Check(TryPlay(memory.Value.actions[^1].id,"验收：本地导入动作"),"local VRMA started on a loaded model"))yield break;
   yield return new WaitForSeconds(.65f);
   if(!Check(motions.ManualBusy,"local VRMA visible playback"))yield break;
   motions.Stop();
   HandleControl(new ControlRequest{action="models_use",id="builtin",look=savedLook});
   if(!Check(Settings.avatarId=="builtin"&&memory.Avatar("builtin").size==.63f&&Mathf.Abs(pet.Root.localScale.x-.63f)<.01f,
    "built-in avatar restored with staged appearance"))yield break;
   SetFocus(false);Settings.autonomous=true;ApplyPersonality();
   SaveReaction(new ReactionProfile{name="闲时验收",trigger="空闲",enabled=true});
   SaveReaction(new ReactionProfile{name="收到回执验收",trigger="任务完成",enabled=true});
   if(!Check(Settings.reactions.Count>=3,"multiple named behavior rules coexist"))yield break;
   mind.Set("Idle","等待行为验收",8);QueueReaction("任务完成");
   yield return new WaitForSeconds(2.5f);
   if(!Check(mind.Reason.Contains("收到回执验收"),"task completion reaction outranks idle"))yield break;
   Application.Quit();
  }
 }
}
