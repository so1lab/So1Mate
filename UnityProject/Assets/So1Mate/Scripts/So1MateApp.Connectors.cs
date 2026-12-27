using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Newtonsoft.Json;
using UnityEngine;
using Process=System.Diagnostics.Process;
using ProcessStartInfo=System.Diagnostics.ProcessStartInfo;

namespace Mori {
 public sealed partial class So1MateApp {
  sealed class StoredConnector {
   public string account,host,secret,route,token;
   public int port;
  }
  sealed class ConnectorReport {
   public string phase,detail;
   public bool ok;
  }
  sealed class ConnectorSlot {
   public string id,manifest,credential,phase,detail,probeDetail;
   public bool probeFailed,startRequested;
   public StoredConnector binding,candidate;
   public Task<ConnectorReport> probe;
   public Process worker;
  }

  readonly Dictionary<string,ConnectorSlot> connectorSlots=new Dictionary<string,ConnectorSlot>();
  readonly ConcurrentQueue<(ConnectorSlot slot,Process worker,ConnectorReport report)> connectorReports=
   new ConcurrentQueue<(ConnectorSlot,Process,ConnectorReport)>();
  string ConnectorRuntime=>Path.Combine(Application.streamingAssetsPath,"MoriExtensions","Runtime","So1MateConnectors.exe");
  float nextConnectorUpdate;

  void LoadConnectors(){
   foreach(string sample in new[]{"qq","mail"}){
    try {
     var manifest=ExtensionCatalog.ReadPackage(Path.Combine(Application.streamingAssetsPath,"MoriExtensions",sample+".zip"));
     var slot=new ConnectorSlot{id=manifest.id,manifest=JsonConvert.SerializeObject(manifest),
      credential="MoriLab/MoriPet/Connector/"+ExtensionCatalog.Hash(profileDirectory.ToUpperInvariant())+"/"+manifest.id};
     connectorSlots.Add(slot.id,slot);
     string value=ModelCredentials.ReadCredential(slot.credential);
     if(!string.IsNullOrEmpty(value)){
      slot.binding=JsonConvert.DeserializeObject<StoredConnector>(value);
      slot.startRequested=true;
     }
    } catch(Exception error) when(error is IOException or InvalidOperationException or UnauthorizedAccessException or ArgumentException or JsonException){
     UnityEngine.Debug.LogWarning("Connector settings: "+error.GetType().Name);
    }
   }
  }

  bool OfficialConnector(ConnectorSlot slot){
   var entry=extensions.Find(slot.id);
   return entry!=null&&JsonConvert.SerializeObject(entry.manifest)==slot.manifest;
  }

  bool IsManagedConnector(string id)=>id!=null&&connectorSlots.TryGetValue(id,out var slot)&&OfficialConnector(slot);
  bool HasConnectorBinding(string id)=>id!=null&&connectorSlots.TryGetValue(id,out var slot)&&slot.binding!=null;

  ConnectorStatus ConnectorRequest(ControlRequest request){
   if(!IsManagedConnector(request.id))return new ConnectorStatus{detail="请先从「浏览示例」安装或更新官方连接包。"};
   var slot=connectorSlots[request.id];
   try {
    switch(request.action){
     case "connector_status":return ConnectorView(slot);
     case "connector_bind":
      if(slot.probe!=null)throw new InvalidOperationException("正在验证账号，请等待结果。");
      if(!File.Exists(ConnectorRuntime))throw new InvalidOperationException("连接器组件缺失，请使用完整的 Windows 构建。");
      if(extensionPipe==null)throw new InvalidOperationException("本机扩展接口尚未可用。");
      var candidate=ValidateConnector(slot,request.connector);
      string executable=ConnectorRuntime;
      slot.candidate=candidate;
      slot.probeFailed=false;
      slot.probeDetail="正在向服务商验证账号。";
      slot.probe=Task.Run(()=>ProbeConnector(executable,slot.id,candidate));
      return ConnectorView(slot);
     case "connector_unbind":
      UnbindConnector(slot.id);
      return ConnectorView(slot);
     default:return new ConnectorStatus{detail="无法识别此连接操作。"};
    }
   } catch(Exception error) when(error is ArgumentException or InvalidOperationException){var result=ConnectorView(slot);result.ok=false;result.detail=error.Message;return result;}
     catch(Exception error) when(error is IOException or UnauthorizedAccessException or JsonException){var result=ConnectorView(slot);result.ok=false;result.detail="连接设置暂时无法访问，请重试。";return result;}
  }

  ConnectorStatus ConnectorView(ConnectorSlot slot){
   var saved=slot.binding;
   bool paused=saved!=null&&extensions.Find(slot.id)?.enabled!=true;
   string detail=paused?"扩展已停用，账号配置保留在 Windows 凭据管理器。":slot.detail;
   if(!string.IsNullOrEmpty(slot.probeDetail)&&detail!=slot.probeDetail)
    detail=string.IsNullOrEmpty(detail)?slot.probeDetail:slot.probeDetail+" "+detail;
   return new ConnectorStatus{ok=!slot.probeFailed,configured=saved!=null,pending=slot.probe!=null,account=saved?.account,
    host=saved?.host,port=saved?.port??(slot.id=="mori.qq"?18765:993),phase=paused?"paused":slot.phase??(saved==null?"unbound":"connecting"),
    callback=slot.id=="mori.qq"&&saved!=null?$"http://127.0.0.1:{saved.port}/qq/callback/{saved.route}":null,
    detail=detail??"请填写账号凭据，验证成功后会保存绑定。"};
  }

  static StoredConnector ValidateConnector(ConnectorSlot slot,ConnectorInput input){
   if(input==null)throw new ArgumentException("请输入账号配置。");
   bool qq=slot.id=="mori.qq";
   string account=(input.account??"").Trim(),host=qq?"":(input.host??"").Trim().ToLowerInvariant();
   if(qq? !Regex.IsMatch(account,@"\A[0-9]{1,32}\z") :
      account.Length>254||!Regex.IsMatch(account,@"\A[!-?A-~]+@[A-Za-z0-9.-]+\z")||account.Count(c=>c=='@')!=1)
    throw new ArgumentException(qq?"请输入开放平台的数字 AppID。":"请输入完整的邮箱地址。");
   if(!qq&&(host.Length>253||Uri.CheckHostName(host)==UriHostNameType.Unknown))
    throw new ArgumentException("请输入 IMAP 服务器主机名，例如 imap.qq.com。");
   if(input.port<1||input.port>65535)throw new ArgumentException("请输入 1 到 65535 之间的端口。");
   var saved=slot.binding;
   bool sameEndpoint=saved!=null&&saved.account==account&&(qq||saved.host==host&&saved.port==input.port);
   string secret=input.secret;
   if(string.IsNullOrEmpty(secret)&&sameEndpoint)secret=saved.secret;
   if(string.IsNullOrEmpty(secret)||secret.Length>250||secret.Any(c=>c<32||c>126)||string.IsNullOrWhiteSpace(secret))
    throw new ArgumentException(qq?"请输入机器人 AppSecret。":"请输入邮箱应用授权码。");
   return new StoredConnector{account=account,host=host,port=input.port,secret=secret,
    route=qq?(saved?.account==account?saved.route:Guid.NewGuid().ToString("N")):null};
  }

  static Process OpenConnectorProcess(string executable,string mode,string id){
   return Process.Start(new ProcessStartInfo(executable,mode+" "+id){
    UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,RedirectStandardOutput=true,
    StandardOutputEncoding=Encoding.UTF8,WorkingDirectory=Path.GetDirectoryName(executable)
   })??throw new InvalidOperationException("无法启动连接器。");
  }

  static void SendConnectorInput(Process process,object payload){
   process.StandardInput.WriteLine(JsonConvert.SerializeObject(payload,new JsonSerializerSettings{StringEscapeHandling=StringEscapeHandling.EscapeNonAscii}));
   process.StandardInput.Flush();
  }

  static ConnectorReport ProbeConnector(string executable,string id,StoredConnector binding){
   try {
    using var process=OpenConnectorProcess(executable,"probe",id);
    SendConnectorInput(process,new{binding});
    process.StandardInput.Close();
    var output=process.StandardOutput.ReadToEndAsync();
    if(!process.WaitForExit(22000)){process.Kill();return new ConnectorReport{detail="账号验证超时，请检查网络后重试。"};}
    if(!output.Wait(1000))return new ConnectorReport{detail="连接器没有返回验证结果。"};
    return JsonConvert.DeserializeObject<ConnectorReport>(output.Result)??new ConnectorReport{detail="连接器没有返回验证结果。"};
   } catch(Exception error) when(error is IOException or InvalidOperationException or System.ComponentModel.Win32Exception or JsonException or AggregateException){
    return new ConnectorReport{detail="无法运行账号验证，请检查完整的 Windows 构建。"};
   }
  }

  void ConnectorTick(){
   while(connectorReports.TryDequeue(out var message)){
    var slot=message.slot;
    if(slot.worker!=message.worker||!OfficialConnector(slot))continue;
    var report=message.report;
    if(report.phase=="callback"&&slot.phase=="receiving")continue;
    slot.phase=report.phase;
    slot.detail=report.detail??(report.phase=="receiving"?"已收到 QQ 平台签名的消息通知。":"已响应回调验证请求，等待签名消息。");
   }
   if(Time.realtimeSinceStartup<nextConnectorUpdate)return;
   nextConnectorUpdate=Time.realtimeSinceStartup+.25f;
   foreach(var slot in connectorSlots.Values){
    if(slot.probe?.IsCompleted==true)FinishConnectorProbe(slot);
    if(slot.worker!=null&&slot.worker.HasExited){
     StopConnector(slot);
     ResetCapabilityProvider(slot.id,"账号连接器已退出。");
     if(slot.phase!="error"){slot.phase="error";slot.detail="账号连接器已退出，可在绑定页重新验证并启动。";}
    }
    if(slot.startRequested&&ExtensionApiStatus.StartsWith("本机 API",StringComparison.Ordinal)){
     slot.startRequested=false;
     if(OfficialConnector(slot)&&extensions.Find(slot.id).enabled&&slot.binding!=null)StartConnector(slot);
    }
   }
  }

  void FinishConnectorProbe(ConnectorSlot slot){
   var result=slot.probe.Status==TaskStatus.RanToCompletion?slot.probe.Result:new ConnectorReport{detail="验证未完成，请重试。"};
   var candidate=slot.candidate;
   slot.probe=null;slot.candidate=null;slot.probeFailed=!result.ok;
   slot.probeDetail=result.detail;
   if(!result.ok||!OfficialConnector(slot))return;
   try {
    var saved=slot.binding;
    var entry=extensions.Find(slot.id);
    bool sameAccount=saved!=null&&saved.account==candidate.account&&saved.host==candidate.host&&saved.secret==candidate.secret&&
     (slot.id=="mori.qq"||saved.port==candidate.port);
    candidate.token=sameAccount?saved.token:null;
    ModelCredentials.SaveCredential(slot.credential,slot.id,JsonConvert.SerializeObject(candidate));
    slot.binding=candidate;
    if(!entry.enabled)extensions.Configure(slot.id,true,entry.automatic,entry.pinned);
    if(!sameAccount){
     StopConnector(slot);
     extensions.Revoke(slot.id);
     ResetExtensionRuntime(slot.id,"账号绑定已更新，请重新授权对应能力。");
    }else if(saved.port!=candidate.port){
     StopConnector(slot);
     ResetExtensionRuntime(slot.id,"QQ 回调端口已更新。");
    }
    if(slot.worker==null){slot.phase="connecting";slot.detail=null;slot.startRequested=true;}
   } catch(Exception error) when(error is IOException or InvalidOperationException or ArgumentException or UnauthorizedAccessException){
    slot.probeFailed=true;slot.probeDetail="验证通过，但本机绑定未完整保存。请重新验证绑定。";
   }
  }

  void StartConnector(ConnectorSlot slot){
   if(vaultQA)return;
   if(slot.worker!=null)return;
   try {
    var binding=slot.binding;
    if(extensions.Authenticate(slot.id,binding.token)==null){
     binding.token=extensions.Pair(slot.id);
     ModelCredentials.SaveCredential(slot.credential,slot.id,JsonConvert.SerializeObject(binding));
    }
    var process=OpenConnectorProcess(ConnectorRuntime,"worker",slot.id);
    slot.worker=process;
    process.OutputDataReceived+=(_,args)=>{
     if(string.IsNullOrEmpty(args.Data))return;
     try {
      var report=JsonConvert.DeserializeObject<ConnectorReport>(args.Data);
      if(report!=null)connectorReports.Enqueue((slot,process,report));
     } catch(JsonException){}
    };
    process.BeginOutputReadLine();
    SendConnectorInput(process,new{binding,pairing=new{pipe=extensionPipe.Name,pluginId=slot.id,binding.token}});
   } catch(Exception error) when(error is IOException or InvalidOperationException or ArgumentException or UnauthorizedAccessException or System.ComponentModel.Win32Exception){
    StopConnector(slot);slot.phase="error";slot.detail="账号连接器未能启动。请检查完整安装目录或重新验证。";
   }
  }

  void SyncConnector(string id){
   if(!connectorSlots.TryGetValue(id,out var slot))return;
   if(IsManagedConnector(id)&&extensions.Find(id).enabled){slot.startRequested=slot.binding!=null;return;}
   slot.probe=null;slot.candidate=null;slot.probeDetail=null;slot.startRequested=false;
   StopConnector(slot);
  }

  void UnbindConnector(string id){
   if(!connectorSlots.TryGetValue(id,out var slot))return;
   slot.probe=null;slot.candidate=null;slot.startRequested=false;slot.probeDetail=null;slot.probeFailed=false;
   StopConnector(slot);
   ModelCredentials.DeleteCredential(slot.credential);
   slot.binding=null;slot.phase=null;slot.detail=null;
   if(extensions.Find(id)!=null)extensions.Revoke(id);
   ResetExtensionRuntime(id,"账号绑定和本机授权已撤销。");
  }

  static void StopConnector(ConnectorSlot slot){
   if(slot.worker==null)return;
   var process=slot.worker;slot.worker=null;
   try {if(!process.HasExited){process.Kill();process.WaitForExit(500);}}
   catch(InvalidOperationException){}
   catch(System.ComponentModel.Win32Exception){}
   finally{process.Dispose();}
  }

  void StopConnectors(){foreach(var slot in connectorSlots.Values)StopConnector(slot);}
 }
}
