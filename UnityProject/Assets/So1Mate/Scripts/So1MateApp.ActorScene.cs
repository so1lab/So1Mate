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
  bool actorTopic,peerAnnounced,peerDecisionPending;
  float nextPeerCheck,peerLookUntil,peerFirstSeen=-1,peerAbsentSince=-1,peerAskedAt=-10000;
  string stablePeer,candidatePeer,departedPeer,returningPeer;
  float candidateSince;
  int visitRevision;
  Vector2 peerLookTarget;
  string peerObserver,lastPeerLine;
  Vector2[] qaPeerTargets;
  bool CanSocialLook=>Settings.windows&&Settings.autonomous&&memory.CurrentPersona.NoticesOtherPets()&&
   !Settings.focus&&!QuietCompany&&!holdDialoguePose&&!mind.Quiet&&!DesktopObservationQuiet&&!avatarLoading&&
   !dragging&&!carrying&&!TaskBusy&&!motions.Busy&&!expressionPlayback.Manual&&!controlsVisible&&
   !desktopEditing&&!desktopExpanded&&!DesktopWaiting&&!WatchReportOffered&&pendingQuestion==null&&
   capabilityJobs.Count==0&&(mind.State=="Idle"||mind.State=="Look"||perched&&mind.State=="Perch");
  bool SocialGaze=>Time.unscaledTime<peerLookUntil&&CanSocialLook;
  bool FreeToAskPeer=>CanSocialLook&&Settings.connection.desktopBubble&&!memory.Preference("自主行为只做表情")&&
   Time.unscaledTime>=desktopReplyUntil&&Time.time>=speechUntil;
  Vector2[] SocialWindows()=>qaPeerTargets??desktop.ReadCompanionWindows();

  void TickSocialPeer(){
   float now=Time.unscaledTime;
   if(peerObserver!=memory.CurrentPersonaId){
    stablePeer=candidatePeer=departedPeer=returningPeer=null;visitRevision++;peerAbsentSince=-1;
    peerObserver=memory.CurrentPersonaId;peerAnnounced=false;peerFirstSeen=-1;peerLookUntil=0;lastPeerLine=null;
   }
   if(!Settings.windows||!Settings.autonomous){stablePeer=candidatePeer=departedPeer=returningPeer=null;peerAbsentSince=-1;peerLookUntil=0;return;}
   if(!CanSocialLook)peerLookUntil=0;
   if(now<nextPeerCheck||emotionCore?.Ready!=true)return;
   nextPeerCheck=now+(now<peerLookUntil?.45f:1.5f);
   var windows=SocialWindows();
   if(windows==null){candidatePeer=null;peerAbsentSince=-1;peerLookUntil=0;return;}
   var visible=windows.Where(v=>desktopMonitors.Any(m=>v.x>=m.left&&v.x<m.right&&v.y>=m.top&&v.y<m.bottom))
    .Select(v=>desktop.ToOverlay(Mathf.RoundToInt(v.x),Mathf.RoundToInt(v.y))/Scale)
    .OrderBy(v=>(v-feet).sqrMagnitude).ToArray();
   if(visible.Length==0){
    if(peerAbsentSince<0)peerAbsentSince=now;
    candidatePeer=null;
    if(now-peerAbsentSince>=8){
     peerAnnounced=false;
     if(stablePeer!=null){departedPeer=stablePeer;stablePeer=null;returningPeer=null;visitRevision++;Debug.Log("Peer visit: confirmed departure "+departedPeer);}
    }
    peerFirstSeen=-1;peerLookUntil=0;return;
   }
   peerAbsentSince=-1;peerLookTarget=visible[0];
   if(qaPeerTargets==null){
    var peer=visible.Length==1?ReadSingleDshPeer():null;
    if(peer==null){candidatePeer=null;return;}
    if(candidatePeer!=peer.id){candidatePeer=peer.id;candidateSince=now;return;}
    if(now-candidateSince<2)return;
    if(stablePeer!=peer.id){
     stablePeer=peer.id;visitRevision++;returningPeer=departedPeer==peer.id?peer.id:null;departedPeer=null;
     peerAnnounced=conversation.Any(l=>l.role=="assistant"&&l.personaId==peerObserver&&l.response?.actorRef=="dsh:"+peer.id);
     Debug.Log("Peer visit: "+(returningPeer==null?"present ":"returned ")+peer.id);
    }
    if(returningPeer!=null){
     if(FreeToAskPeer&&!peerDecisionPending&&!modelStatusLive.pending){peerDecisionPending=true;StartCoroutine(GreetReturningPeer(peer,visitRevision));}
     return;
    }
   }
   if(peerFirstSeen<0){peerFirstSeen=now;return;}
   if(peerDecisionPending||peerAnnounced||now-peerAskedAt<1800||!FreeToAskPeer)return;
   var e=Observe("peer_arrived");e.available=true;e.near=perched;
   var previous=currentResponse;
   peerDecisionPending=true;
   emotionCore.Send(e,r=>{
    peerDecisionPending=false;
    if(r?.kind!="peer_question"){nextPeerCheck=Time.unscaledTime+60;return;}
    bool apply=Current(e)&&previous==currentResponse&&FreeToAskPeer&&!string.IsNullOrWhiteSpace(r.text);
    if(apply){
     var live=SocialWindows();
     var nearest=live?.Select(v=>desktop.ToOverlay(Mathf.RoundToInt(v.x),Mathf.RoundToInt(v.y))/Scale)
      .Where(v=>v.x>=0&&v.x<=W&&v.y>=0&&v.y<=800).OrderBy(v=>(v-peerLookTarget).sqrMagnitude).ToArray();
     apply=nearest!=null&&nearest.Length>0;
     if(apply){
      peerLookTarget=nearest[0];peerAnnounced=true;peerAskedAt=Time.unscaledTime;
      peerLookUntil=peerAskedAt+2.2f;nextPeerCheck=peerAskedAt+.45f;lastPeerLine=r.text;actorTopic=true;
      var turn=new ResponseRecord{id=Guid.NewGuid().ToString("N"),personaId=memory.CurrentPersonaId,goal="notice_peer",delivery="normal",actionResult="none",expressionResult="none"};
      if(nearest.Length==1)BindPeer(turn,ReadSingleDshPeer(),"同桌");
      RecordTurnEffect(turn,"lookup","dsh-pet.window","succeeded");
      AddChat("assistant",r.text,"So1Mate Core · 发现同伴",turn);
     }
    }
    Receipt(e,r,apply);
   });
  }
  [Serializable] sealed class ReunionContext {public string role,style,peerName,alias,previousStance;}
  IEnumerator GreetReturningPeer(ActorDescription peer,int revision){
   var observer=memory.CurrentPersonaId;var previous=currentResponse;
   var reference="dsh:"+peer.id;
   var related=conversation.Where(l=>l.role=="assistant"&&l.personaId==observer&&l.response?.actorRef==reference);
   var alias=related.LastOrDefault(l=>!string.IsNullOrWhiteSpace(l.response.actorAlias))?.response.actorAlias;
   var stance=related.LastOrDefault(l=>(l.response.actorStanceKind is "affect" or "preference")&&
    !string.IsNullOrEmpty(l.response.actorStanceQuote)&&l.text.Contains(l.response.actorStanceQuote))?.response.actorStanceQuote;
   string greeting=(alias??peer.name)+"，回来啦。";
   if(ChatBackendAvailable&&!SelfManagedChat){
    var context=new ReunionContext{role=memory.CurrentPersona.name,style=memory.CurrentPersona.SelfDescription(),peerName=peer.name,alias=alias,previousStance=stance};
    var job=new ModelJob{reunion=true,context=JsonUtility.ToJson(context),profile=Settings.connection,persona=observer,directory=profileDirectory};
    string exe=WorkerCall.CorePath,payload=JsonUtility.ToJson(job);
    var task=System.Threading.Tasks.Task.Run(()=>WorkerCall.Run(exe,"--model",payload,18000));
    while(!task.IsCompleted)yield return null;
    if(task.IsFaulted)_=task.Exception;
    else if(task.Status==System.Threading.Tasks.TaskStatus.RanToCompletion){
     try{var line=JsonUtility.FromJson<ModelWireResult>(task.Result)?.reply?.text;
      if(!string.IsNullOrWhiteSpace(line)&&line.Length<=120)greeting=line.Trim();
     }catch(ArgumentException){}
    }
   }
   peerDecisionPending=false;
   if(visitRevision!=revision||returningPeer!=peer.id||observer!=memory.CurrentPersonaId||candidatePeer!=peer.id||
      Time.unscaledTime-candidateSince<2||!FreeToAskPeer||modelStatusLive.pending||currentResponse!=previous)yield break;
   var live=SocialWindows();
   if(live?.Length!=1||ReadSingleDshPeer()?.id!=peer.id)yield break;
   returningPeer=null;peerAnnounced=true;peerAskedAt=Time.unscaledTime;peerLookUntil=peerAskedAt+2.2f;
   peerLookTarget=desktop.ToOverlay(Mathf.RoundToInt(live[0].x),Mathf.RoundToInt(live[0].y))/Scale;
   var turn=new ResponseRecord{id=Guid.NewGuid().ToString("N"),personaId=observer,goal="greet_returning_peer",delivery="normal",actionResult="none",expressionResult="none"};
   BindPeer(turn,peer,alias);RecordTurnEffect(turn,"lookup","dsh-pet.window","succeeded","same_peer_returned");
   AddChat("assistant",greeting,"So1Mate Core · 同伴重逢",turn);actorTopic=true;
  }
  readonly Dictionary<string,(long size,long stamp,string description)> visualCatalog=new();

  // Descriptions reviewed against the actual reference image or VRM. Match by content, never by display name.
  string ReviewedAppearance(string path){
   try{
    var f=new FileInfo(path);
    if(!f.Exists||f.Length>128*1024*1024)return null;
    if(visualCatalog.TryGetValue(path,out var cached)&&cached.size==f.Length&&cached.stamp==f.LastWriteTimeUtc.Ticks)return cached.description;
    using var stream=f.OpenRead();using var sha=SHA256.Create();
    var key=BitConverter.ToString(sha.ComputeHash(stream)).Replace("-","").ToLowerInvariant();
    var description=key switch{
     "a2492c1301d98286dca1c7b7c365d19aefa217810985294d41b75e80c743426d"=>"蓝色长发、蓝眼睛，头上有橙色花饰，穿着浅色工装上衣和橙色格裙",
     "aea824cc43a95dd022a57d460ed901534a45fc2ac195f26ffc4d0d5beb0d7911"=>"棕色短发、齐刘海，眼睛是青绿色，穿着带绿色装饰的浅色衣裙",
     "90e6d4b2fe01e1ead9a02827ac9a9cc249161b4474dc61c37cee9034f72e8ebf"=>"蓝色长发，戴白色女仆头饰，穿深色裙子和白围裙，是小小的 Q 版造型",
     _=>null};
    visualCatalog[path]=(f.Length,f.LastWriteTimeUtc.Ticks,description);return description;
   }catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or ArgumentException){return null;}
  }
  ActorDescription CurrentAppearance(){
   var a=memory.Avatar(Settings.avatarId);
   if(a==null)return null;
   var custom=a.notes?.appearance;
   return new ActorDescription{id=a.id,name=a.name,appearance=!string.IsNullOrWhiteSpace(custom)?custom:
    ReviewedAppearance(a.id=="builtin"?ApplicationAsset("MoriMotionAvatar.vrm"):memory.AssetPath(a.id,".vrm")),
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

  bool TryActorQuestion(string prompt){
   bool pair=Regex.IsMatch(prompt,@"你们(?:俩|两|分别|都)|你和(?:它|她|那只)|(?:它|她|那只).{0,8}和你");
   bool other=Regex.IsMatch(prompt,@"那只|另一只|另外一只|旁边.{0,3}(?:那|的)|2[dD].{0,3}(?:鱼|宠)|二维.{0,3}(?:鱼|宠)")||
    (actorTopic||observedCompanions!=null)&&Regex.IsMatch(prompt,@"(?:她|它|同伴|小伙伴|对方)");
   bool change=Regex.IsMatch(prompt,@"谁.{0,4}(?:变了|换了|还在|不在|走了)|哪只.{0,4}(?:变|还在|换|不在)");
   bool look=Regex.IsMatch(prompt,@"什么样|样子|穿(?:着|的|什么)|长相|外观|造型|头发|发色|眼睛|是谁|叫什么|什么名字|什么角色|什么模型|一样吗|区别|还在|在吗|不见了|在不在|在干什么|在做什么");
   bool self=Regex.IsMatch(prompt,@"你(?:自己|现在|到底|当前|身上|看起来|穿|长|是|叫|的)");
   if(!(change||(look&&(pair||other||self))))return false;
   if(!pair&&!other&&!change&&Regex.IsMatch(prompt,@"你在做什么|你现在在做什么"))return false;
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
