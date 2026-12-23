using System;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace Mori {
 public sealed partial class So1MateApp {
  sealed class RpcFault : Exception {
   public readonly int Code;
   public RpcFault(int code,string message):base(message){Code=code;}
  }

  string HandleExtensionRpc(string json) {
   JToken request;
   try {request=ExtensionCatalog.ReadJson(json);}
   catch(JsonException){return RpcError(null,-32700,"Parse error").ToString(Formatting.None);}
   if(request is JArray batch){
    if(batch.Count==0||batch.Count>12)return RpcError(null,-32600,"Invalid batch").ToString(Formatting.None);
    var replies=new JArray();
    foreach(var item in batch){var reply=ExtensionRpcItem(item);if(reply!=null)replies.Add(reply);}
    return replies.Count==0?null:replies.ToString(Formatting.None);
   }
   return ExtensionRpcItem(request)?.ToString(Formatting.None);
  }

  JObject ExtensionRpcItem(JToken item) {
   if(item is not JObject call||call["jsonrpc"]?.Type!=JTokenType.String||(string)call["jsonrpc"]!="2.0"||
      call["method"]?.Type!=JTokenType.String||call["id"] is JToken invalidId&&
      invalidId.Type is not (JTokenType.Null or JTokenType.String or JTokenType.Integer))
    return RpcError(null,-32600,"Invalid request");
   var id=call["id"];
   try {
    var p=call["params"] as JObject;
    if(call["params"]!=null&&p==null)throw new RpcFault(-32602,"Expected named parameters");
    p??=new JObject();
    var extension=extensions.Authenticate(RpcText(p,"pluginId",56),RpcText(p,"token",64));
    if(extension==null)throw new RpcFault(-32001,"Pairing required");
    var result=ExtensionRpcResult((string)call["method"],p,extension);
    return id==null?null:new JObject{["jsonrpc"]="2.0",["id"]=id.DeepClone(),["result"]=result};
   } catch(RpcFault fault){return id==null?null:RpcError(id,fault.Code,fault.Message);}
     catch(Exception error){
      Debug.LogWarning("Extension request failed: "+error.GetType().Name);
      return id==null?null:RpcError(id,-32603,"Internal error");
     }
  }

  static JObject RpcError(JToken id,int code,string message)=>new JObject{
   ["jsonrpc"]="2.0",["id"]=id?.DeepClone()??JValue.CreateNull(),
   ["error"]=new JObject{["code"]=code,["message"]=message}};

  static string RpcText(JObject args,string key,int limit,bool required=false) {
   var value=args[key];
   if(value==null&&!required)return null;
   var result=value?.Type==JTokenType.String?(string)value:null;
   if(string.IsNullOrWhiteSpace(result)||result.Length>limit||result.Any(char.IsControl))
    throw new RpcFault(-32602,"Invalid "+key);
   return result;
  }

  static void Need(ExtensionCatalog.Entry extension,string permission) {
   if(!extension.manifest.permissions.Contains(permission))throw new RpcFault(-32003,"Permission required: "+permission);
  }

  JToken ExtensionRpcResult(string method,JObject p,ExtensionCatalog.Entry extension) {
   switch(method){
    case "agent.task.pull":case "agent.task.result":
     return DelegateRpc(method,p,extension);
    case "agent.link":case "agent.notice.submit":case "agent.notice.get":case "agent.notice.cancel":
     return AgentRpc(method,p,extension);
    case "host.info":
     return JObject.FromObject(new{apiVersion=ExtensionCatalog.ApiVersion,appVersion=Application.version,pluginId=extension.Id,
      permissions=extension.manifest.permissions,automatic=extension.automatic,
      agentNoticeVersion=emotionCore?.Ready==true&&emotionCore.AgentNotices?1:0,
      features=new[]{"capabilities.poll","capabilities.complete","capability-receipts","presentation-state","durable-presentation-keys","greeting-scene-v1","perception.snapshot","agent-notice-v1","agent-task-v1"},approvedTools=extension.approvedTools});
    case "capabilities.poll":return PollCapability(p,extension);
    case "capabilities.complete":return CompleteCapability(p,extension);
    case "perception.snapshot":
     Need(extension,"perception.read");
     var observed=desktopObservation;
     if(observed==null)return JObject.FromObject(new{version=1,status="unavailable"});
     return JObject.FromObject(new{version=1,status="available",observed.observedUtc,observed.monitorCount,
      observed.session,observed.petFocus,observed.fullscreen,observed.power,observed.network});
    case "pet.state.get":
     Need(extension,"pet.read");
     var state=JObject.FromObject(new {avatar=new{id=Settings.avatarId,name=memory.Avatar(Settings.avatarId)?.name},
      focused=Settings.focus,previewing=motions.LoopingPreview,intents=ExtensionCatalog.Intents,
      actions=memory.Value.actions.Where(action=>action.autonomous).Select(action=>new{action.id,action.label}),
      expressions=pet.Expressions.Profiles.Select(face=>new{face.id,face.label})});
     if(p["includePresentation"]!=null){
      if(p["includePresentation"].Type!=JTokenType.Boolean)throw new RpcFault(-32602,"Invalid includePresentation");
      if((bool)p["includePresentation"]){
       var policy=PresentationNow;
       bool automatic=extension.automatic&&policy.AutomaticExtensionWindow;
       state["presentation"]=JObject.FromObject(new{gesture=automatic&&policy.ExtensionGesture,bubble=automatic&&policy.ExtensionBubble,scenes=new[]{"greeting"}});
      }
     }
     return state;
    case "events.subscribe":
     Need(extension,"events.read");
     return JObject.FromObject(new{cursor=extensionCursor,topics=extension.manifest.subscriptions});
    case "events.poll":
     Need(extension,"events.read");
     if(p["cursor"]?.Type!=JTokenType.Integer||!int.TryParse(p["cursor"].ToString(Formatting.None),out int cursor)||
        cursor<0||cursor>extensionCursor)throw new RpcFault(-32602,"Invalid cursor");
     var batch=extensionEvents.Where(item=>item.cursor>cursor&&extension.manifest.subscriptions.Contains(item.topic)).Take(24).ToArray();
     bool missed=extensionEvents.Count>0&&cursor<extensionEvents[0].cursor-1;
     return JObject.FromObject(new{cursor=batch.Length==24?batch[23].cursor:extensionCursor,missed,events=batch});
    case "events.publish":
     Need(extension,"events.publish");
     string name=RpcText(p,"name",48,true);
     if(!extension.manifest.publishes.Contains(name))throw new RpcFault(-32003,"Event is outside the declared namespace");
     string eventId=RpcText(p,"eventId",64,true),summary=RpcText(p,"summary",160);
     var eventKey=(extension.Id,"event:"+eventId);
     string eventFingerprint=JsonConvert.SerializeObject(new{name,summary});
     var known=FindRepeatedExtensionKey(eventKey,eventFingerprint);
     if(known!=null){
      EnsureExtensionHistorySaved();
      return JObject.FromObject(new{id=known,duplicate=true});
     }
     string topic=ExtensionCatalog.Topic(extension.Id,name);
     string emittedId=Guid.NewGuid().ToString("N");
     EmitExtensionEvent(topic,extension.Id,emittedId,summary);
     Activity(extension.Id,topic,"已接收","扩展事件已接收。");
     RememberExtensionKey(eventKey,emittedId,eventFingerprint);
     EnsureExtensionHistorySaved();
     return JObject.FromObject(new{id=emittedId,duplicate=false});
    case "pet.present":
     Need(extension,"pet.present");
     if(!extension.automatic)throw new RpcFault(-32003,"Automatic presentation is disabled");
     string key=RpcText(p,"requestKey",64,true),intent=RpcText(p,"intent",24),action=RpcText(p,"actionId",80),
      face=RpcText(p,"expressionId",160),bubble=RpcText(p,"bubble",96);
     string scene=RpcText(p,"scene",24);
     if(scene!=null&&(scene!="greeting"||intent!=null||action!=null||face!=null||bubble!=null))throw new RpcFault(-32602,"Use greeting scene alone");
     var presentationKey=(extension.Id,"presentation:"+key);
     string presentationFingerprint=scene==null?JsonConvert.SerializeObject(new{intent,action,face,bubble}):JsonConvert.SerializeObject(new{scene});
     known=FindRepeatedExtensionKey(presentationKey,presentationFingerprint);
     if(known!=null){EnsureExtensionHistorySaved();return JObject.FromObject(new{id=known,duplicate=true});}
     if(intent!=null&&(!ExtensionCatalog.Intents.Contains(intent)||action!=null)||
        scene==null&&intent==null&&action==null&&face==null&&bubble==null)throw new RpcFault(-32602,"Invalid presentation");
     if(action!=null&&memory.Action(action)?.autonomous!=true)throw new RpcFault(-32003,"Action is unavailable for autonomous use");
     if(face!=null&&pet.Expressions.Profiles.All(profile=>profile.id!=face))throw new RpcFault(-32004,"Expression unavailable");
     var receipt=QueuePresentation(extension.Id,"pet.present",intent,action,face,bubble,true,scene);
     RememberExtensionKey(presentationKey,receipt.id,presentationFingerprint);
     EnsureExtensionHistorySaved();
     return JObject.FromObject(new{id=receipt.id,duplicate=false,status=receipt.status});
    case "operations.get":
     string receiptId=RpcText(p,"operationId",64,true);
     var result=extensionLog.Find(record=>record.pluginId==extension.Id&&record.id==receiptId);
     if(result!=null)return JObject.FromObject(result);
     return PublicCapabilityReceipt(receiptId,extension.Id)??throw new RpcFault(-32004,"Operation unavailable");
    default:throw new RpcFault(-32601,"Method not found");
   }
  }

  void EnsureExtensionHistorySaved(){
   if(!SaveExtensionHistory())throw new RpcFault(-32005,"Extension history is temporarily unavailable");
  }

  string FindRepeatedExtensionKey((string,string) key,string input) {
   if(!extensionKeys.TryGetValue(key,out var previous))return null;
   if(previous.fingerprint!=ExtensionCatalog.Hash(input))throw new RpcFault(-32007,"Request key already used with different arguments");
   return previous.id;
  }

  void RememberExtensionKey((string,string) key,string result,string input) {
   extensionKeys.Add(key,(result,ExtensionCatalog.Hash(input)));extensionKeyOrder.Enqueue(key);
   if(extensionKeyOrder.Count>ExtensionKeyLimit)extensionKeys.Remove(extensionKeyOrder.Dequeue());
  }
 }
}
