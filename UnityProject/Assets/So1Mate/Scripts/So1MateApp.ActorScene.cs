using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace Mori {
 public sealed partial class So1MateApp {
  [Serializable] sealed class ActorDescription {
   public string id,name,appearance,source;
  }
  [Serializable] sealed class SceneActors {
   public string personaId,personaName,previousModel,previousPersona,posture;
   public ActorDescription selfModel,other;
   public int visiblePeers=-1;
  }
  SceneActors lastActorScene;
  string previousLookName,previousPersonaName;
  bool actorTopic;
  float nextPeerCheck,peerLookUntil,peerAbsentSince=-1,candidateSince;
  string stablePeer,candidatePeer,departedPeer,peerObserver;
  Vector2 peerLookTarget;
  Vector2[] qaPeerTargets;
  bool CanSocialLook=>stage==null&&AttentionNow?.focus is not ("quiet" or "held" or "settle" or "user")&&Settings.windows&&Settings.autonomous&&memory.CurrentPersona.NoticesOtherPets()&&
   !Settings.focus&&!QuietCompany&&!holdDialoguePose&&!mind.Quiet&&!DesktopObservationQuiet&&!avatarLoading&&
   !dragging&&!carrying&&!TaskBusy&&!motions.Busy&&!expressionPlayback.Manual&&!controlsVisible&&
   !desktopEditing&&!desktopExpanded&&!DesktopWaiting&&!WatchReportOffered&&pendingQuestion==null&&
   capabilityJobs.Count==0&&maidPerformanceOwner==null&&(mind.State=="Idle"||mind.State=="Look"||perched&&mind.State=="Perch");
  bool SocialGaze=>Time.unscaledTime<peerLookUntil&&CanSocialLook;
  Vector2[] SocialWindows()=>qaPeerTargets??desktop.ReadCompanionWindows();

  void TickSocialPeer(){
   float now=Time.unscaledTime;
   if(peerObserver!=memory.CurrentPersonaId||!Settings.windows||!Settings.autonomous){
    stablePeer=candidatePeer=departedPeer=null;peerAbsentSince=-1;peerLookUntil=0;
    peerObserver=memory.CurrentPersonaId;
   }
   if(!Settings.windows||!Settings.autonomous)return;
   if(!CanSocialLook)peerLookUntil=0;
   if(now<nextPeerCheck)return;
   nextPeerCheck=now+(now<peerLookUntil?.45f:1.5f);
   var windows=SocialWindows();
   if(windows==null){candidatePeer=null;peerAbsentSince=-1;peerLookUntil=0;return;}
   var visible=windows.Where(v=>desktopMonitors.Any(m=>v.x>=m.left&&v.x<m.right&&v.y>=m.top&&v.y<m.bottom)).ToArray();
   if(visible.Length==0){
    if(peerAbsentSince<0)peerAbsentSince=now;
    candidatePeer=null;peerLookUntil=0;
    if(stablePeer!=null&&now-peerAbsentSince>=8){
     departedPeer=stablePeer;stablePeer=null;
     Debug.Log("Peer visit: confirmed departure "+departedPeer);
    }
    return;
   }
   peerAbsentSince=-1;
   if(visible.Length!=1){candidatePeer=null;return;}
   var window=visible[0];
   peerLookTarget=desktop.ToOverlay(Mathf.RoundToInt(window.x),Mathf.RoundToInt(window.y))/Scale;
   string peerId=qaPeerTargets!=null?"qa-peer":ReadSingleDshPeer()?.id;
   if(peerId==null){candidatePeer=null;return;}
   if(candidatePeer!=peerId){candidatePeer=peerId;candidateSince=now;return;}
   if(stablePeer==peerId||now-candidateSince<2)return;
   stablePeer=peerId;DiaryPeer(peerId);
   Debug.Log("Peer visit: "+(departedPeer==peerId?"returned ":"present ")+peerId+" (silent)");
   departedPeer=null;
   if(CanSocialLook)peerLookUntil=now+2.2f;
  }

  readonly Dictionary<string,(long size,long stamp,string description)> visualCatalog=new();
  const string ReviewedBuiltInAppearance="蓝色长发、蓝眼睛、橙色花饰，穿浅色连帽工装，领口有橙色蝴蝶结，浅棕色百褶裙，身后有蓝色鱼尾";
#if SO1MATE_OFFICIAL_AVATAR
  const string BundledDescription=ReviewedBuiltInAppearance;
#else
  const string BundledDescription=null;
#endif
  const string ReviewedMaidAppearance="蓝色长发，戴白色女仆头饰，穿深色裙子和白围裙，是小小的 Q 版造型";

  // Descriptions reviewed against the actual reference image or VRM. Match by content, never by display name.
  string ReviewedAppearance(string path){
   try{
    var f=new FileInfo(path);
    if(!f.Exists||f.Length>128*1024*1024)return null;
    if(visualCatalog.TryGetValue(path,out var cached)&&cached.size==f.Length&&cached.stamp==f.LastWriteTimeUtc.Ticks)return cached.description;
    using var stream=f.OpenRead();using var sha=SHA256.Create();
    var key=BitConverter.ToString(sha.ComputeHash(stream)).Replace("-","").ToLowerInvariant();
    var description=key switch{
     "1c53ae96a283aedf6b3e198a153fc643a3b64969d7e3e71a00f660b00c3270eb"=>ReviewedBuiltInAppearance,
     "a2492c1301d98286dca1c7b7c365d19aefa217810985294d41b75e80c743426d"=>"蓝色长发、蓝眼睛，头上有橙色花饰，穿着浅色工装上衣和橙色格裙",
     "aea824cc43a95dd022a57d460ed901534a45fc2ac195f26ffc4d0d5beb0d7911"=>"棕色短发、齐刘海，眼睛是青绿色，穿着带绿色装饰的浅色衣裙",
     "90e6d4b2fe01e1ead9a02827ac9a9cc249161b4474dc61c37cee9034f72e8ebf"=>ReviewedMaidAppearance,
     _=>null};
    visualCatalog[path]=(f.Length,f.LastWriteTimeUtc.Ticks,description);return description;
   }catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or ArgumentException){return null;}
  }
  ActorDescription CurrentAppearance(){
   var a=memory.Avatar(Settings.avatarId);
   if(a==null)return null;
   var custom=a.notes?.appearance;
   return new ActorDescription{id=a.id,name=a.name,appearance=!string.IsNullOrWhiteSpace(custom)?custom:
    a.id=="builtin"?BundledDescription:ReviewedAppearance(memory.AssetPath(a.id,".vrm")),
    source=!string.IsNullOrWhiteSpace(custom)?"user_profile":"model_reference"};
  }
  static JObject ActorConfig(string file){
   if(!File.Exists(file)||new FileInfo(file).Length>1024*1024)return null;
   return JObject.Parse(File.ReadAllText(file));
  }
  ActorDescription ReadSingleDshPeer(){
   try{
    var home=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),".dsh");
    var root=Path.Combine(home,"dsh-pet");
    var modules=Path.Combine(home,"profiles","desktop","node_modules");
    var dirs=Directory.Exists(modules)?Directory.GetDirectories(modules,".dafeiyu-dsh-pet-*"):Array.Empty<string>();
    var package=dirs.Length==1?Path.Combine(dirs[0],"assets"):null;
    var configured=ActorConfig(Path.Combine(root,"main-config.jsonc"));
    var rows=configured?["pets"] as JArray;
    if(rows==null&&package!=null)rows=ActorConfig(Path.Combine(package,"config.jsonc"))?["pets"] as JArray;
    var active=new List<(JObject pet,bool main)>();
    void Collect(JArray items,bool main){
     if(items==null)return;
     foreach(var pet in items.OfType<JObject>()){
      var display=(string)pet["display"];
      if(display==null||display=="both"||display=="desktop")active.Add((pet,main));
     }
    }
    Collect(rows,true);
    var packs=Path.Combine(root,"pet");
    if(Directory.Exists(packs))foreach(var file in Directory.GetFiles(packs,"*-config.json*"))Collect(ActorConfig(file)?["pets"] as JArray,false);
    if(active.Count!=1)return null;
    var item=active[0];var id=(string)item.pet["id"];var name=(string)item.pet["name"];
    if(string.IsNullOrWhiteSpace(id))return null;
    return new ActorDescription{id=id,name=Limit(string.IsNullOrWhiteSpace(name)?id:name,80),source="dsh_profile",
     appearance=item.main&&package!=null?ReviewedAppearance(Path.Combine(package,"main-character.png")):null};
   }catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or Newtonsoft.Json.JsonException or ArgumentException or InvalidCastException){return null;}
  }

  [Serializable] sealed class DesktopPresence {
   public string observedUtc,selfName,selfRegion,state,peerId,peerName,peerWindowRegion;
   public int visibleWindows=-1;
  }
  static bool SameDesktopPeer(DesktopPresence a,DesktopPresence b)=>
   a!=null&&b!=null&&a.state==b.state&&a.visibleWindows==b.visibleWindows&&
   // Unity round-trips null strings as empty. Unidentified windows have no comparable identity.
   (a.state!="visible"||!string.IsNullOrWhiteSpace(a.peerId)&&a.peerId==b.peerId&&
    (a.peerWindowRegion??"")== (b.peerWindowRegion??"")&&(a.peerName??"")== (b.peerName??""));
  DesktopPresence ObservePresence(){
   var sample=new DesktopPresence{observedUtc=DateTime.UtcNow.ToString("o"),selfName=memory.CurrentPersona.name,state="unknown"};
   if(!desktop.Available||!overlay)return sample;
   var monitors=desktop.ReadMonitors();
   if(monitors==null||monitors.Length==0)return sample;
   sample.selfRegion=OwnScreenRegion(monitors);
   if(!Settings.windows)return sample;
   var windows=desktop.ReadCompanionWindows();
   if(windows==null)return sample;
   var visible=windows.Where(p=>monitors.Any(m=>p.x>=m.left&&p.x<m.right&&p.y>=m.top&&p.y<m.bottom)).ToArray();
   sample.visibleWindows=visible.Length;
   if(visible.Length==0){sample.state="not_visible";return sample;}
   sample.state="unidentified";
   if(visible.Length==1){
    var peer=ReadSingleDshPeer();
    if(peer!=null){
     sample.state="visible";sample.peerId="dsh:"+peer.id;sample.peerName=peer.name;
     sample.peerWindowRegion=ScreenRegion(visible[0],monitors);
    }
   }
   return sample;
  }

  bool TryActorQuestion(string prompt,bool grounded=false){
   bool pair=Regex.IsMatch(prompt,@"你们(?:俩|两|分别|都)|你和(?:它|她|那只)|(?:它|她|那只).{0,8}和你");
   // Bare demonstratives also refer to people, pets and objects mentioned in chat.
   bool other=Regex.IsMatch(prompt,@"(?:那只|另一只|另外一只|旁边.{0,3}(?:那|的)).{0,5}(?:桌宠|桌伴|大肥鱼|同桌)|2[dD].{0,3}(?:鱼|宠)|二维.{0,3}(?:鱼|宠)")||
    (actorTopic||PeerReferent!=null)&&Regex.IsMatch(prompt,@"(?:那只|另一只|另外一只)(?=呢|叫|是|还|在|长|穿|[？?，。]|$)")||
    (actorTopic||observedCompanions!=null)&&Regex.IsMatch(prompt,@"(?:她|它|同伴|小伙伴|对方)");
   bool change=Regex.IsMatch(prompt,@"谁.{0,4}(?:变了|换了|还在|不在|走了)|哪只.{0,4}(?:变|还在|换|不在)");
   bool look=Regex.IsMatch(prompt,@"什么样|样子|穿(?:着|的|什么)|长相|外观|造型|头发|发色|眼睛|是谁|叫什么|什么名字|什么角色|什么模型|一样吗|区别|还在|在吗|不见了|在不在|在干什么|在做什么");
   bool self=Regex.IsMatch(prompt,@"你(?:自己|现在|到底|当前|身上|看起来|穿|长|是|叫|的)")&&
    Regex.IsMatch(prompt,@"什么样|样子|穿(?:着|的|什么)|长相|外观|造型|头发|发色|眼睛|是谁|叫什么|什么名字|什么角色|什么模型|你还在吗|你在不在");
   if(!(change||(look&&(pair||other||self))))return false;
   if(!pair&&!other&&!change&&(grounded||Regex.IsMatch(prompt,@"你在做什么|你现在在做什么")))return false;
   bool inspect=pair||other||change;
   var owner=currentResponse;owner.goal="inspect_actor";
   desktopLayoutOwner=owner;
   if(inspect&&Settings.windows)StartDesktopScan();
   RecordTurnEffect(owner,"lookup","mori.actors.inspect","running");
   StartCoroutine(AnswerActors(owner,inspect,pair||change||!other,change,prompt));return true;
  }
  IEnumerator AnswerActors(ResponseRecord owner,bool inspect,bool includeSelf,bool change,string prompt){
   if(inspect&&Settings.windows){
    float end=Time.unscaledTime+.44f;
    while(Time.unscaledTime<end&&desktopLayoutOwner==owner)yield return null;
   }
   if(desktopLayoutOwner!=owner||currentResponse!=owner)yield break;
   var scene=new SceneActors{personaId=memory.CurrentPersonaId,personaName=memory.CurrentPersona.name,selfModel=CurrentAppearance(),
    previousModel=previousLookName,previousPersona=previousPersonaName,posture=DialoguePosture};
   var parts=new List<string>();
   if(includeSelf){
    var model=scene.selfModel;
    string origin=change&&scene.previousModel!=null?"我刚从「"+scene.previousModel+"」换成了「"+model?.name+"」。":"";
    if(change&&scene.previousModel!=null&&scene.previousPersona==scene.personaName)origin+="角色身份还是原来的。";
    parts.Add(origin+"我是"+scene.personaName+"，现在用的是「"+model?.name+"」这套 3D 外观。"+
     (string.IsNullOrEmpty(model?.appearance)?"这套模型还没有已核对的外观描述。":model.appearance+"。"));
   }
   if(inspect){
    actorTopic=true;
    if(!Settings.windows)parts.Add("窗口感知没开启，我还不能确认另一只在不在。");
    else{
     var monitors=desktop.ReadMonitors();
     var windows=desktop.ReadCompanionWindows();
     scene.visiblePeers=windows?.Count(v=>monitors.Any(m=>v.x>=m.left&&v.x<m.right&&v.y>=m.top&&v.y<m.bottom))??-1;
     if(scene.visiblePeers==0)parts.Add("现在这张桌面上只看到我，2D 大肥鱼的窗口已经看不到了。");
     else if(scene.visiblePeers<0)parts.Add("这次没能核对 2D 桌宠的窗口。");
     else{
      scene.other=scene.visiblePeers==1?ReadSingleDshPeer():null;
      var peer=scene.other;BindPeer(owner,peer,peer!=null&&PeerReferent?.actorRef=="dsh:"+peer.id?PeerReferent.actorAlias:null);
      if(peer==null)parts.Add($"看到了 {scene.visiblePeers} 个 2D 桌宠窗口，但没能把窗口和单独的角色档案对应起来。");
      else parts.Add("旁边那只 2D 大肥鱼还在，档案里的名字叫「"+peer.name+"」。"+
       (Regex.IsMatch(prompt,@"在干什么|在做什么")?"我能确认它的窗口在这里，还没有读到它此刻的动作。":
       peer.appearance==null?"这次没有读到可核对的造型资料。":"按它的角色立绘，"+peer.appearance+"。"));
     }
    }
    observedCompanions=parts[parts.Count-1];companionsObservedAt=Time.unscaledTime;lastActorScene=scene;
   }
   desktopLayoutOwner=null;EndDesktopScan();var text=string.Join("",parts);
   RecordTurnEffect(owner,"lookup","mori.actors.inspect","succeeded",text);
   if(ChatBackendAvailable){BeginModelRequest(prompt,false);yield break;}
   ShowChatLine(text,"本机 · 角色与同伴");
  }
 }
}
