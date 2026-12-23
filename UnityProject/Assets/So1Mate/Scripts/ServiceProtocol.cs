using System;
using System.Collections.Generic;
namespace Mori {
 [Serializable] public sealed class MemoryRequest {
  public int version=1;
  public string directory,operation,id,label;
  public MemoryItem item;
  public List<MemoryItem> seed;
  public List<MemoryItem> expectedMemories;
  public LifeSnapshot life;
  public int revision;
 }
 [Serializable] public sealed class LifeSnapshot {public List<MemoryItem> history;public List<RelationshipView> relationships;public WatchTask task;}
 [Serializable] public sealed class MemorySnapshot {
  public int version=1;
  public List<MemoryItem> memories;
  public LifeSnapshot life;
  public int revision;
  public string error;
 }
 [Serializable] public sealed class IdeaOffer {
  public string ticket,trigger,feeling,preference,lastActivity;
  public string[] choices;
 }
 [Serializable] public sealed class IdeaProposal {
  public string aim,fallback;
  public string[] steps;
 }
 [Serializable] public sealed class ScreenFrame {
  public bool localPatch,locate;
  public int anchorX,anchorY;
  public int left,top,width,height;
  public bool primary;
  public string jpeg;
 }
 // Keys are scoped to this request. Never carry paths, arguments or grants.
 [Serializable] public sealed class TaskOffer {
  public string key,kind,label;
 }
 [Serializable] public sealed class TaskStep {
  public string key,when,quote;
 }
 [Serializable] public sealed class TaskRecovery {
  public string failure,failedLabel,request;
  public int completed,remaining;
  public int goalVersion;
  public string[] goals;
  public TaskOffer[] achieved;
  public string[] reserved;
 }
 // Shared by the host and the reference Core. A recovery plan can bind
 // explicit needs to menu handles, never introduce its own executable data.
 public static class GoalCoverage {
  public const string AutoBundle=@"(?:如果|要是|若)?(?:打不开|启动失败|无法启动)(?:就|可以)?自动组合已授权(?:的)?应用";
  // Consent is used only by the host after a failure. It is never a new
  // unconditional step, nor a second condition on the original file scan.
  public static string PlanningText(string prompt){
   return System.Text.RegularExpressions.Regex.Replace(prompt,@"[，,；;]\s*"+AutoBundle+@"(?=\s*(?:[，,；;。！!]|$))","");
  }
  public static bool Inspect(string goal){
   return System.Text.RegularExpressions.Regex.IsMatch(goal??"", @"^(?:检查|清点|查看|统计|扫描|看看)(?:一下)?(?:授权|指定)(?:的)?(?:文件夹|目录)(?:里)?(?:有没有新增|有无新增|的新增文件|的文件数量)?$");
  }
  public static bool Valid(string prompt,TaskRecovery state,TaskOffer[] menu,TaskStep[] bindings){
   if(state==null||state.goalVersion!=1||(state.failure!="app_missing"&&state.failure!="app_exited")||String.IsNullOrWhiteSpace(prompt)||
      state.goals==null||state.goals.Length<2||state.goals.Length>3||
      bindings==null||bindings.Length!=state.goals.Length||menu==null||menu.Length>16)return false;
   var options=new Dictionary<string,TaskOffer>();
   var done=state.achieved??new TaskOffer[0];
   if(done.Length>state.completed)return false;
   for(int i=0;i<menu.Length+done.Length;i++){
    bool prior=i>=menu.Length;
    var item=prior?done[i-menu.Length]:menu[i];
    if(item==null||item.key!=(prior?"done"+(i-menu.Length):"alt"+i)||
       (item.kind!="app"&&item.kind!="inspect")||String.IsNullOrWhiteSpace(item.label)||
       item.label.Length>80||item.label==state.failedLabel)return false;
    options.Add(item.key,item);
   }
   var seen=new HashSet<string>();int cursor=0;
   for(int i=0;i<bindings.Length;i++){
    TaskStep step=bindings[i];TaskOffer item;
    if(step==null||step.when!="success"||String.IsNullOrEmpty(step.key)||!seen.Add(step.key)||
       !options.TryGetValue(step.key,out item)||String.IsNullOrWhiteSpace(step.quote)||
       step.quote.Length>48||step.quote!=state.goals[i]||Inspect(step.quote)!=(item.kind=="inspect"))return false;
    int start=prompt.IndexOf(step.quote,cursor,StringComparison.Ordinal);
    if(start<0)return false;
    cursor=start+step.quote.Length;
   }
   return true;
  }
 }
 // Fail closed if a planner drops or reverses an explicit folder condition.
 // This guard can reject a plan, never grant permission or select a tool.
 public static class TaskConditions {
  public static bool Consistent(string text,string condition){
   if(String.IsNullOrWhiteSpace(text)||text.Length>600)return false;
   text=GoalCoverage.PlanningText(text);
   // A fallback is not another unconditional step. Unsupported named
   // branches must not be flattened into sequential launches.
   const string failure=@"(?:如果|要是|若)?(?:打不开|启动失败|无法启动|不行)";
   text=System.Text.RegularExpressions.Regex.Replace(text,failure+@"[，, ]*(?:就|可以|请|自动|自己|直接)*(?=(?:换|改用|找|选)(?:个|一个|用)?同(?:类|用途|功能)|停下|停止|算了|结束)","");
   if(System.Text.RegularExpressions.Regex.IsMatch(text,failure))return false;
   bool negative=System.Text.RegularExpressions.Regex.IsMatch(text,@"(?:没(?:有)?|无|未发现)(?:任何)?(?:新增|新文件|新东西|变化|新内容)");
   bool positive=System.Text.RegularExpressions.Regex.IsMatch(text,@"(?:有|出现|发现)(?:了)?(?:新增|新文件|新东西|新内容)|新增(?:文件)?(?:才|就|的话)");
   bool gate=System.Text.RegularExpressions.Regex.IsMatch(text,@"如果|要是|若|否则|只有|才(?:去|帮|能|打开)|(?:新增|新文件|新东西|新内容|变化)(?:文件)?(?:才|就|的话|时)|(?:有|没|无)(?:有)?(?:新增文件|新增|新文件|变化|新东西|新内容)[，, ]*再|有的话|没有的话");
   if(condition==null)return !gate;
   if(!gate&&!negative&&!positive)return false;
   if(negative)return condition=="unchanged";
   if(positive)return condition=="added";
   return condition=="added"||condition=="unchanged";
  }
 }
 // Ephemeral nonverbal receipt. Contains no ASR text or inferred user facts.
 [Serializable] public sealed class ListeningReceipt {
  public int version,revision;
  public string first,last;
  public bool withdrawn;
 }
 // Optional growth v1. The host transports a private Core snapshot and actual output receipts.
 [Serializable] public sealed class GrowthDelivery {
  public string id,prior,avatar,action,face,voice;
  public bool bodyDone,faceShown,interrupted;
 }
 [Serializable] public sealed class GrowthRank { public string id; public int bias; }
 // Only for the current conversation with a paired agent. Indexes are relative
 // to the immutable snapshot for this turn. Keys never contain native DSH IDs.
 [Serializable] public sealed class AgentReceipt {
  public string task,category,request,edit,result;
  public int revision,parent,created;
 }
 [Serializable] public sealed class AgentLedgerRow {
  public AgentReceipt value;
  public string[] edits;
 }
 [Serializable] public sealed class AgentLedgerState {
  public AgentLedgerRow[] rows;
  public int focus,sequence;
  public string status,issue,token;
  public AgentReceipt pending;
 }
 [Serializable] public sealed class AgentLedgerEvent {
  public string op,token,status,issue;
  public AgentLedgerRow row;
  public int focus;
 }
 [Serializable] public sealed class AgentCheckJob {
  public ModelProfile profile;
  public AgentReceipt candidate;
  public string previous,excerpt;
  public string[] priorEdits;
 }
 [Serializable] public sealed class AgentCheckResult {
  public string status,detail;
 }
 [Serializable] public sealed class ModelJob {
  public string agentLastStatus,agentIssue;
  public AgentReceipt agentPending;
  public AgentReceipt[] agentReceipts;
  public string agentPick;
  public int agentFocus;
  public bool agentCanRevise;
  // Available only for one direct user turn, never a background observation or an attachment.
  public bool agentDelegate;
  // Optional current character inputs for non-chat paths. Never include model credits.
  public string personaDescription,avatarRoleNote;
  public string growthState,growthAvatar; public GrowthDelivery deliveryProof;
  public ListeningReceipt hearing;
  public TaskRecovery recovery;
  public TaskOffer[] taskMenu;
  public string traceId,parentId,turnId,batchId;
  public int inputRevision;
  public bool vision;
  public ScreenFrame[] screens;
  public bool performanceV2;
  public int speechProtocol;
  // Optional progress frames and scored speech. A v1 peer still returns one final envelope.
  public int liveProtocol;
  public bool prepareAudio;
  public IdeaOffer idea;public bool planLife,reviewDiary,reflectLife,shareReflection,askTopic;
  public int version=1;
  public ModelProfile profile;
  public string context,prompt,persona,directory;
  public string[] selfChoices; public string aesthetic; public bool distillStyle,reviewValues; public CompanionFrame world; public string[] valueLedger,relationshipLedger,promiseLedger; public bool learnRelationship;
  public bool test,attachment,afterChoice,reunion,shareLife;
  public ConversationMessage[] history;
 }
 [Serializable] public sealed class ConversationMessage {
  public string role,content,evaluationAngle;
  // Session-only. Carried on the latest user turn, never serialized verbatim to a provider.
  public string[] userCorrections;
  public string exchangeMode,exchangeCue;public long exchangeUntil;public int exchangeTurns;
  public bool superseded;
  // A resolved social exchange remains available for deliberate recall only.
  public bool comparison,settledComparison;
  public string sourceMode;
 }
 [Serializable] public sealed class DialogueArc {
  public string pace,intent,setup,pivot,accent,gesture,gaze,when,focusQuote;
  // A legacy "face" hint may accompany a deliberate eye-only beat. This
  // never authorizes a clip, an unrelated gesture or an unquoted look.
  public bool SpokenLookOnly(string text){
   if((!String.IsNullOrWhiteSpace(gesture)&&gesture!="none")||String.IsNullOrEmpty(text)||
      !(gaze=="user"||gaze=="aside"||gaze=="up"||gaze=="down"||gaze=="self"||gaze=="left"||gaze=="right"))return false;
   string q=(focusQuote??"").Trim();
   if(q.Length<2||q.Length>18||!Array.Exists(q.ToCharArray(),Char.IsLetterOrDigit))return false;
   int i=text.IndexOf(q,StringComparison.Ordinal);
   return i>=0&&i==text.LastIndexOf(q,StringComparison.Ordinal);
  }
 }
 [Serializable] public sealed class PerformanceDraft {
  public string pace;
  public int version;
  public TurnSegment[] segments;
  public string actionSegmentId,intent;
  public PerformanceBeat[] beats;
 }
 [Serializable] public sealed class BondFeedback {public string key,direction,quote;}
 [Serializable] public sealed class ConversationReply {
  // Optional Core-derived receipt dependencies, never model-supplied.
  public string recallSources;
  public string imprint,reviewedGrowth; public GrowthRank[] faceRanks;
  // Local exclusions for automatic speech only, scoped to the offered catalog.
  public string[] speechAvoid;
  // Optional local director output. Revalidate against this turn and avatar.
  public string faceCue,afterSpeechId,afterSpeechFace;
  public string evaluationAngle,tasteMark; public bool assessValues; public string[] reviewedValues,reviewedRelationship,reviewedPromises; public string relation,pact;
  public TaskStep[] taskSteps;
  public bool visualFound;
  public int spotX,spotY;
  public string guideId;
  // Optional embodied conversation v1. A requested posture is never an execution receipt.
  public string postureOp,postureQuote,listenOp,viewOp,viewKey,choiceQuote,reactionCue;
  // Router-only suggestions. Actual provenance and execution stay with the host.
  public string contextNeed,sourceMode,quickText,quickKind,sourceVerdict,storyUse;
  public string topicSeed,topicRelation;
  public bool recheckPeer;
  public DialogueArc arc;public bool newSubject;public string threadOp,threadId,threadQuote,claimQuote;public string performanceCue;public bool textOnly;public string comparisonQuote;public bool receiptOnly;public string[] interestAdds,interestDrops;public string answerKind,gestureBeat,operationRef;public int[] matches;public IdeaProposal proposal;public BondFeedback[] bondFeedback;public string shareReplyQuote,topicBridge,interestWord,interestQuote,interestStatus;public string feelingEvent,feelingQuote,shareKind;public string lifeKind,lifeVote,lifeQuote;public PerformanceDraft performance;public bool isCorrection,describeAction;public string retractQuote,correctionEvidence,choicePrompt;public string[] options;public string exchangeMode,exchangeCue,sceneFocus,stanceKind,visualEffect; public string discussedActor,stanceQuote,targetActor,bodyScope,participation,bodyRequest,moveDirection,text,responseGoal,delivery,expressionStyle,expressionTone,company,actionIntent,actionId,actionAnchor,moveId,expression,rememberLabel,rememberValue,intent,scene;}
 // Optional Core envelope. Remote ConversationReply JSON cannot set this field.
 // Only the final displayed text may be spoken. A cue carries no command or clip ID.
 [Serializable] public sealed class SpeechBeat {
  public string text,focus,gesture,gaze,cue,style,pace,catalogId;
  // Optional, turn-local expression hint. The client must check its live catalog.
  public string faceId,faceCue;
  // Optional Core direction for this spoken segment. Zero keeps the legacy envelope.
  public string gazeMode,faceFlow;
  public int facePeak,faceRest,faceAttackMs,eyePower;
  // Optional Core directions. Zero / false preserve legacy timing.
  public int eyeLeadMs;
  public string eyeFrom;
  public bool joinSpeech;
  public int pauseMs;
  public bool pinned;
 }
 [Serializable] public sealed class ModelProgress {
  public int version,revision;
  public string turn,kind,attention,text,style,pace;
 }
 [Serializable] public sealed class SpeechDirective {
  public SpeechBeat[] beats;
  public int version,revision,lead;
  public string turn,mode,style,leadStyle,pace,focus,gesture,gaze;
 }
 [Serializable] public sealed class ModelWireResult {
  public string agentFollowup,agentProposal,agentPick;
  public int agentBase,agentOther;
  public bool agentAutoSafe;
  public string hearingCheck;public SpeechDirective speech;public bool visionRead;public int version=1,status;public string error;public int input,output;public bool usageKnown;public ConversationReply reply;public ConversationMessage[] history;
 }
}
