using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using UnityEngine;

namespace Mori {
 public sealed partial class So1MateApp {
  sealed class ExtensionEvent {
   public int cursor;
   public string topic,source,id,time,summary;
  }
  sealed class Presentation {
   public ExtensionActivity receipt;
   public string intent,bubble,actionId,expressionId,scene,avatar;
   public float expires;
   public bool automatic;
  }

  ExtensionCatalog extensions;
  ExtensionPipe extensionPipe;
  string extensionStartupError;
  readonly List<ExtensionActivity> extensionLog=new List<ExtensionActivity>();
  readonly List<ExtensionEvent> extensionEvents=new List<ExtensionEvent>();
  readonly List<Presentation> extensionQueue=new List<Presentation>();
  readonly Dictionary<(string,int),float> extensionCooldowns=new Dictionary<(string,int),float>();
  readonly Dictionary<(string,string),(string id,string fingerprint)> extensionKeys=new Dictionary<(string,string),(string,string)>();
  readonly Queue<(string,string)> extensionKeyOrder=new Queue<(string,string)>();
  int extensionCursor;
  string extensionBubbleOwner;
  ExtensionCatalog.Entry[] extensionShortcuts=Array.Empty<ExtensionCatalog.Entry>();
  int extensionPage;
  int ExtensionPages=>(extensionShortcuts.Length+ActionsPerPage-1)/ActionsPerPage;
  int VisibleExtensions=>Mathf.Max(0,Mathf.Min(ActionsPerPage,extensionShortcuts.Length-extensionPage*ActionsPerPage));

  void InitializeExtensions() {
   extensions=new ExtensionCatalog(profileDirectory);
   capabilityJournal=new CapabilityJournal(profileDirectory);
   RestoreExtensionHistory();
   RefreshExtensionShortcuts();
   if(!desktop.Available)return;
   try {extensionPipe=new ExtensionPipe(profileDirectory);LoadConnectors();}
   catch(Exception error){extensionStartupError="本机接口无法启动（"+error.GetType().Name+"）";}
  }

  void RefreshExtensionShortcuts(){
   var next=extensions.Entries.Where(entry=>entry.enabled&&entry.pinned).ToArray();
   if(extensionShortcuts.SequenceEqual(next))return;
   extensionShortcuts=next;
   extensionPage=0;pressedRingButton=-1;ringAnchored=false;
   if(next.Length==0&&extensionMenu)ringPage=RingPage.Main;
  }

  string ExtensionShortcutLabel(int index){
   if(index<VisibleExtensions)return extensionShortcuts[extensionPage*ActionsPerPage+index].manifest.name;
   if(index==VisibleExtensions)return "返回";
   return extensionPage==ExtensionPages-1?"第一页":"下一页";
  }

  void ActivateExtensionShortcut(int index){
   if(index==VisibleExtensions){ringPage=RingPage.Main;return;}
   if(index>VisibleExtensions){extensionPage=(extensionPage+1)%ExtensionPages;return;}
   var entry=extensionShortcuts[extensionPage*ActionsPerPage+index];
   if(entry.Id==MineId){controlsVisible=false;ToggleArcade();return;}
   var rule=entry.manifest.rules.First(r=>r.on=="command.invoked");
   controlsVisible=false;
   QueuePresentation(entry.Id,"桌面快捷入口",rule.intent,null,null,rule.bubble,false);
  }

  string ExtensionApiStatus=>extensionStartupError??extensionPipe?.Status??"当前环境未开启本机 API";
  ExtensionView[] ExtensionList()=>extensions?.Entries.Select(entry=>{
   var latest=extensionLog.FirstOrDefault(item=>item.pluginId==entry.Id);
   return new ExtensionView{manifest=entry.manifest,enabled=entry.enabled,automatic=entry.automatic,pinned=entry.pinned,
    paired=entry.tokenHash!=null,approvedTools=entry.approvedTools,lastStatus=latest?.status,lastDetail=latest?.detail,
    managedBinding=IsManagedConnector(entry.Id),accountBound=HasConnectorBinding(entry.Id),agentOnline=AgentOnline(entry.Id),
    delegateLease=entry.Id==Harness&&DelegationAvailable?delegateLease:null,
    delegateAuto=entry.Id==Harness&&AutomaticDelegation,agentRevision=entry.Id==Harness&&CanRevise};
  }).ToArray()??Array.Empty<ExtensionView>();

  ExtensionInspection InspectExtension(ControlRequest request) {
   try {
    string file=request.text;
    if(request.id=="focus"||request.id=="timer"||request.id=="tool"||request.id=="qq"||request.id=="mail"||request.id=="agent"||request.id=="dsh"||request.id=="mines")
     file=Path.Combine(Application.streamingAssetsPath,"MoriExtensions",request.id+".zip");
    return extensions.Inspect(file);
   } catch(ArgumentException error){return new ExtensionInspection{error=error.Message};}
     catch(InvalidOperationException error){return new ExtensionInspection{error=error.Message};}
     catch(Exception error)when(error is IOException or InvalidDataException or UnauthorizedAccessException or JsonException){
      return new ExtensionInspection{error="无法读取扩展包，请检查 ZIP 和清单格式。"};
     }
  }

  ExtensionPairing PairExtension(string id) {
   if(HasConnectorBinding(id))return new ExtensionPairing{error="该扩展通过账号绑定自动配对。解除账号绑定后可导出独立配对文件。"};
   if(extensionPipe==null||!ExtensionApiStatus.StartsWith("本机 API",StringComparison.Ordinal))
    return new ExtensionPairing{error=ExtensionApiStatus};
   try {
    bool replacing=extensions.Find(id)?.tokenHash!=null;
    string token=extensions.Pair(id);
    if(replacing){CancelPresentations(id,"本机配对已替换。",true);ResetCapabilityProvider(id,"本机配对已替换。");}
    Activity(id,"本机配对","已配对","可以用新生成的配对文件连接。");
    return new ExtensionPairing{pipe=extensionPipe.Name,pluginId=id,token=token,apiVersion=ExtensionCatalog.ApiVersion};
   } catch(ArgumentException error){return new ExtensionPairing{error=error.Message};}
     catch(Exception error)when(error is IOException or UnauthorizedAccessException or InvalidOperationException){
      return new ExtensionPairing{error="暂时无法保存配对信息。"};
     }
  }

  string ExtensionControl(ControlRequest request) {
   switch(request.action){
    case "extension_install":
     var id=extensions.Install(request.id,request.flag);
     ResetExtensionRuntime(id,"扩展版本已切换。");
     SyncConnector(id);
     Activity(id,"安装",request.flag?"已启用":"已安装","清单已验证，扩展档案已保存。");
     return request.flag?"扩展已安装并启用。":"扩展已安装。";
    case "extension_options":
     extensions.Configure(request.id,request.flag,request.enabled,request.value>0);
     if(!request.flag)ResetExtensionRuntime(request.id,"扩展已停用。");
     else if(!request.enabled)CancelPresentations(request.id,"自动回应已关闭。",true);
     SyncConnector(request.id);
     Activity(request.id,"设置",request.flag?"已启用":"已停用",request.enabled?"允许自动回应":"自动回应已关闭");
     return "扩展设置已保存。";
    case "extension_remove":
     if(HasConnectorBinding(request.id))UnbindConnector(request.id);
     extensions.Remove(request.id);ResetExtensionRuntime(request.id,"扩展已卸载。");
     SyncConnector(request.id);
     extensionLog.RemoveAll(item=>item.pluginId==request.id);extensionHistoryDirty=true;return "扩展已卸载。";
    case "extension_revoke":
     if(HasConnectorBinding(request.id)){UnbindConnector(request.id);return "账号绑定和本机配对已撤销。";}
     extensions.Revoke(request.id);CancelPresentations(request.id,"本机配对已撤销。");
     ResetCapabilityProvider(request.id,"本机配对已撤销。");
     Activity(request.id,"本机配对","已撤销","原配对文件失效。");return "已撤销本机配对。";
    case "extension_test":
     var entry=extensions.Find(request.id);
     if(entry?.enabled!=true)throw new ArgumentException("请先启用这个扩展。");
     if(entry.Id==MineId)return ToggleArcade();
     var rule=entry.manifest.rules.FirstOrDefault(r=>r.on=="command.invoked")??entry.manifest.rules.FirstOrDefault();
     if(rule==null)throw new ArgumentException("这个扩展没有可试用的行为。");
     QueuePresentation(entry.Id,"手动试用",rule.intent,null,null,rule.bubble,false);
     return "已请求试用，可查看执行记录。";
    default:throw new ArgumentException("无法识别这项扩展操作。");
   }
  }

  void CancelPresentations(string id,string note,bool automaticOnly=false) {
   ResetAgentNotices(id);
   if(noticeBatches.RemoveAll(item=>item.plugin==id)>0)extensionHistoryDirty=true;
   for(int i=extensionQueue.Count-1;i>=0;i--){
    var work=extensionQueue[i];
    if(work.receipt.pluginId!=id||automaticOnly&&!work.automatic)continue;
    Complete(work.receipt,"已取消",note);extensionQueue.RemoveAt(i);
   }
   if(!automaticOnly&&extensionBubbleOwner==id){desktopReplyUntil=0;extensionBubbleOwner=null;}
  }

  void ResetExtensionRuntime(string id,string note) {
   if(id==MineId)CloseArcade();
   CancelPresentations(id,note);
   ResetCapabilityProvider(id,note);
   for(int i=extensionKeyOrder.Count;i>0;i--){
    var key=extensionKeyOrder.Dequeue();
    if(key.Item1==id)extensionKeys.Remove(key);
    else extensionKeyOrder.Enqueue(key);
   }
   foreach(var key in extensionCooldowns.Keys.Where(k=>k.Item1==id).ToArray())extensionCooldowns.Remove(key);
  }

  ExtensionActivity Activity(string plugin,string topic,string status,string detail) {
   var result=new ExtensionActivity{id=Guid.NewGuid().ToString("N"),pluginId=plugin,topic=topic};
   Complete(result,status,detail);
   return result;
  }

  void Complete(ExtensionActivity entry,string status,string detail) {
   entry.status=status;entry.detail=detail;entry.time=DateTime.Now.ToString("MM-dd HH:mm:ss");
   extensionLog.Remove(entry);extensionLog.Insert(0,entry);
   if(extensionLog.Count>ExtensionActivityLimit)extensionLog.RemoveAt(ExtensionActivityLimit);
   extensionHistoryDirty=true;
  }

  ExtensionActivity QueuePresentation(string id,string topic,string intent,string actionId,string expressionId,string bubble,bool automatic,string scene=null) {
   if(extensionQueue.Count>=24||extensionQueue.Count(item=>item.receipt.pluginId==id)>=4)
    return Activity(id,topic,"已拒绝","该扩展的表现请求过多，请稍后再试。");
   var receipt=Activity(id,topic,"等待中","等待合适的桌面状态。");
   extensionQueue.Add(new Presentation{receipt=receipt,intent=intent,actionId=actionId,expressionId=expressionId,bubble=bubble,
    automatic=automatic,scene=scene,avatar=Settings.avatarId,expires=Time.unscaledTime+24});
   return receipt;
  }

  void EmitExtensionEvent(string topic,string source="host",string id=null,string summary=null) {
   if(extensions==null)return;
   extensionEvents.Add(new ExtensionEvent{cursor=++extensionCursor,topic=topic,source=source,id=id??Guid.NewGuid().ToString("N"),
    time=DateTime.UtcNow.ToString("o"),summary=summary});
   if(extensionEvents.Count>160)extensionEvents.RemoveAt(0);
   foreach(var entry in extensions.Entries) {
    if(!entry.enabled||!entry.automatic)continue;
    for(int i=0;i<entry.manifest.rules.Length;i++){
     var rule=entry.manifest.rules[i];
     if(rule.on!=topic)continue;
     if(topic.StartsWith("plugin.",StringComparison.Ordinal)&&!string.IsNullOrWhiteSpace(rule.bubble)){
      RecordExtensionNotice(entry,topic,i);continue;
     }
     var key=(entry.Id,i);
     if(extensionCooldowns.TryGetValue(key,out var until)&&Time.unscaledTime<until)continue;
     extensionCooldowns[key]=Time.unscaledTime+rule.cooldownSeconds;
     QueuePresentation(entry.Id,topic,rule.intent,null,null,rule.bubble,true);
    }
   }
   if(topic=="focus.ended")OnCapabilityFocusEnded();
  }

  void TickExtensions(){
   if(extensions==null)return;
   for(int i=0;i<6&&extensionPipe!=null&&extensionPipe.Take(out var request);i++){
    if(DateTime.UtcNow>request.Deadline)request.Result.TrySetResult(null);
    else request.Result.TrySetResult(HandleExtensionRpc(request.Json));
   }
   TickTaskSequence();
   TickDelegation();
   TickAgentNotices();
   TickCapabilities();
   for(int i=0;i<extensionQueue.Count;i++){
    var work=extensionQueue[i];
    if(Time.unscaledTime>=work.expires){Complete(work.receipt,"已过期","等待桌面空闲超时。");extensionQueue.RemoveAt(i--);continue;}
    if(work.receipt.topic=="pet.present"&&!SaveExtensionHistory())continue;
    var policy=PresentationNow;
    if(work.scene=="greeting"||work.intent=="wave"&&string.IsNullOrWhiteSpace(work.bubble)&&HasWelcomeRule()){
     extensionQueue.RemoveAt(i);
     if(work.avatar!=Settings.avatarId||!policy.AutomaticExtensionWindow||!policy.ExtensionGesture){
      Complete(work.receipt,"未执行","当前角色或桌面状态已改变。");break;
     }
     Complete(work.receipt,"播放中","正在应用当前角色的欢迎约定。");
     Welcome(false,phase=>Complete(work.receipt,phase=="completed"?"已完成":phase=="suppressed"?"未执行":phase=="failed"?"失败":"已中断",phase));
     break;
    }
    if(!(work.automatic?policy.AutomaticExtensionWindow:policy.ExtensionWindow))continue;
    bool bubble=!string.IsNullOrWhiteSpace(work.bubble);
    bool movement=!string.IsNullOrEmpty(work.intent)||!string.IsNullOrEmpty(work.actionId)||!string.IsNullOrEmpty(work.expressionId);
    if(bubble&&!policy.ExtensionBubble)continue;
    bool canMove=policy.ExtensionGesture;
    if(movement&&!canMove&&!bubble)continue;
    bool moved=movement&&canMove&&PlayExtensionGesture(work);
    if(bubble){
     SetDesktopReply(work.bubble,extensions.Find(work.receipt.pluginId)?.manifest.name??Settings.name,6);
     extensionBubbleOwner=work.receipt.pluginId;
    }
    Complete(work.receipt,movement&&!moved?bubble?"部分执行":"未执行":"已执行",
     movement&&!moved?bubble?"已显示气泡，当前动作保持。":"当前模型或授权无法执行该表现。":moved?"表现已交给桌宠播放。":"气泡已显示。");
    extensionQueue.RemoveAt(i);
    break;
   }
   DeliverExtensionNotice();
  }

  bool PlayExtensionGesture(Presentation work) {
   bool played=false;
   if(!string.IsNullOrEmpty(work.actionId)&&(memory.Action(work.actionId)?.autonomous!=true||work.automatic&&!MotionApproved(memory.Avatar(Settings.avatarId),work.actionId)))return false;
   if(!string.IsNullOrEmpty(work.actionId))played=TryPlay(work.actionId,"扩展请求 · "+work.receipt.topic,ActionPlayback.Once);
   else if(!string.IsNullOrEmpty(work.intent)){
    var pose=work.intent=="celebrate"?"Celebrate":work.intent=="wave"?"Wave":"Look";
    mind.Set(pose,"扩展回应 · "+work.receipt.topic,2.5f);played=true;
   }
   if(!string.IsNullOrEmpty(work.expressionId)&&pet.Expressions.Find(work.expressionId)!=null){Express(work.expressionId);played=true;}
   return played;
  }
 }
}
