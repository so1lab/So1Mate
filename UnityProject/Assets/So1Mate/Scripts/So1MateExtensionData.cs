using System;

namespace Mori {
 [Serializable] public sealed class ExtensionManifest {
  public int manifestVersion,apiVersion;
  public string id,name,version,author,description,kind,license;
  public string[] permissions,subscriptions,publishes;
  public ExtensionRule[] rules;
  public ExtensionTool[] tools;
 }

 [Serializable] public sealed class ExtensionTool {
  public string id,name,description;
 }

 [Serializable] public sealed class CapabilityView {
  public string id,provider,name,description;
  public bool approved,available;
 }

 [Serializable] public sealed class CapabilityRun {
  public string observation;
  public string executionRoute,replaces;
  public string verification;
  public int verificationAttempts;
  public DelegationProgress delegation;
  public string id,toolId,provider,name,source,scope,status,detail,createdAt,updatedAt,requestKey,completionKey,grantId;
  public ResponseRecord response;
  internal CapabilityRun Copy(){return (CapabilityRun)MemberwiseClone();}
 }

 [Serializable] public sealed class CapabilityFolder {
  public string path,grantId;
  public bool afterFocus;
  public string[] baseline;
 }

 [Serializable] public sealed class ExtensionRule {
  public string on,intent,bubble;
  public int cooldownSeconds;
 }

 [Serializable] public sealed class ExtensionView {
  public ExtensionManifest manifest;
  public bool enabled,automatic,pinned,paired;
  public string[] approvedTools;
  public string lastStatus,lastDetail;
  public bool managedBinding,accountBound,agentOnline;
  public string delegateLease;
  public bool delegateAuto,agentRevision;
 }

 [Serializable] public sealed class ConnectorInput {
  public string account,host,secret;
  public int port;
 }

 [Serializable] public sealed class ConnectorStatus {
  public bool ok,configured,pending;
  public string phase,detail,account,host,callback;
  public int port;
 }

 [Serializable] public sealed class SubjectRound {
  public string owner,session,utc,activity,outcome;
  public int steps,opened,total;
  public bool studio;
 }
 [Serializable] public sealed class ExtensionActivity {
  public string id,pluginId,time,topic,status,detail;
  public SubjectRound subjectRound;
 }

 [Serializable] public sealed class ExtensionInspection {
  public string ticket,error,previousVersion;
  public ExtensionManifest manifest;
  public string[] addedPermissions,addedSubscriptions,addedPublishes;
 }

 [Serializable] public sealed class ExtensionPairing {
  public string pipe,pluginId,token,error;
  public int apiVersion;
 }
}
