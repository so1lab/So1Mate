using System;
using System.Collections.Generic;

namespace Mori {
 internal static class StockAvatar {
#if SO1MATE_OFFICIAL_AVATAR
  public const string Name="守一大肥鱼";
#else
  public const string Name="我的桌伴";
#endif
 }


 [Serializable] public sealed class BroadcastLayout {
  public int size=100,x=65,y=93,boardSize=100,boardX=31,boardY=53,background=0;
  public string image="";
  public bool hideBoard,hideCaptions,fixedCamera;
  public bool portrait,moreRoom,rotateForObs;
  public void Limit(){
   size=Math.Max(45,Math.Min(145,size));boardSize=Math.Max(50,Math.Min(125,boardSize));
   x=Math.Max(0,Math.Min(100,x));y=Math.Max(0,Math.Min(100,y));
   boardX=Math.Max(0,Math.Min(100,boardX));boardY=Math.Max(0,Math.Min(100,boardY));
   if(background<0||background>2)background=0;
   if(background!=2)image="";
  }
 }
 [Serializable] public sealed class BroadcastFrame {
  public const int Side=768,Foot=692,Offset=16384,Bytes=Side*Side*4;
  public BroadcastLayout layout;
  public string cells,status,state,caption,speaker;
  public int[] flags;
  public int round,last,step,aim,first=-1,second=-1,votesA,votesB;
  public string poll,aside,goal,label,streak,shot;
  public float zoom,optical,focus,tipX,tipY,press,burst;
  public int pick=-1,seconds;
  public bool boardRight;
  public float lift,depth;
 }

 // Stable movement vocabulary shared by Core, the player and the manager.
 // Match the pack key, including when an older local import has a different ID.
 public static class TravelStyles {
  static readonly string[] Names={"","small","stroll","swing","brisk","shy","sway","jog","bounce","quick","knees","sprint","prance"};
  public static string Name(int index){return index>0&&index<Names.Length?Names[index]:null;}
  public static int Index(string style){return Array.IndexOf(Names,style);}
  public static string Token(ActionProfile action){return action==null?null:Name(FromKey(action.packKey));}
  public static int FromKey(string key){return Array.IndexOf(Keys,key);}
  static readonly string[] Keys={
   "", "18dbb5398f675292b0d67995f14898bc","6b259c97e6ae5e65ba108e671a08089e","675b53c4ca9058ac8344c50fc7dcab35",
   "94470b4eedfd54f2b1bc3de29edb21ff","dc85872cb24f5515bb64a60c9161a349","8c522d24ce03526c88ebaa0665278e08",
   "da70b30705ab54daa4303d08aeefecc3","853943f6bbf052678c8bdff061500f1c","186f3bc1e1b95ad792bf282011611e45",
   "7da4005c7e045e83beed0f65bee532d7","03b0ee264d91572291d5307e266905a5","9f643ff6041a5d369c44cfd2fab9aef0"
  };
 }
 public static class DialogueInterruption {
  const string StopWords=@"(?:请\s*)?(?:你\s*)?(?:就|这回|现在|暂时)?\s*(?:先\s*)?(?:别动|不要动|不许动|停下动作|先停一下|只说话|别做动作|不要做动作)";
  static readonly System.Text.RegularExpressions.Regex Stop=new System.Text.RegularExpressions.Regex(@"(?:^|[，,。；;！!\n])\s*"+StopWords+@"(?=$|[，,。；;！!？?\s]|了|吧)");
  static readonly System.Text.RegularExpressions.Regex Only=new System.Text.RegularExpressions.Regex("^"+StopWords+@"(?:了|吧)?[。！!？?\s]*$");
  public static bool IsStop(string text){return Stop.IsMatch(text??"");}
  public static bool IsOnlyStop(string text){return Only.IsMatch(text??"");}
 }

 // Local IPC only. Never include window handles or input values in a model job.
 [Serializable] public sealed class ProbeRequest {
  public long root;
  public int x,y;
  public bool windows,icons,desktop,selection;
  public string name;
 }
 [Serializable] public sealed class ProbeReading {
  public long root;
  public int l,t,r,b;
  public string label,kind,status;
  public bool icon,enabled;
 }
 [Serializable] public sealed class GuideWidget {
  public string id;
  public long handle;
  public bool enabled;
 }
 [Serializable] public sealed class GuideWindow {
  public long root;
  public int change;
  public string changed;
  public GuideWidget[] widgets;
 }
 [Serializable] public sealed class MeetingState {
  public int version,step;
  public bool paused,complete;
  public string firstDay,verifiedProvider,verifiedModel;
 }
 [Serializable] public sealed class MeetingInput {
  public string op,value,provider;
  public int step;
  public bool recall,web,files,compute;
 }
 [Serializable] public sealed class MeetingPacket {
  public MeetingState state;
  public MeetingInput input;
  public ModelProfile profile;
  public bool runtime,verified,saved;
  public string error,nickname,permission;
  public float initiative;
 }
 [Serializable] public sealed class ControlRequest {
  public MeetingInput meeting;
  public BroadcastLayout broadcast;
  public GuideWindow guideWindow;
  public string action, id, text, extra, tone, expression, description, chatMode, catalogIntent;
  public float value, second, third;
  public float expressionWeight;
  public int sinceChatRevision,editorHeightDip,bondRevision,faceRevision;
  public long voiceStartedTicks,voiceCommitTicks;
  public int voiceEnergy; // 0..100, local metering only, never an instruction
  public bool voicePhrase;
  public string voicePreview; // ASR-only, ephemeral. Never merge into the editor draft.
  public bool voiceCapturing,voiceUnclear;
  public bool flag, enabled, closeUp, faceAnalysis, restSequence, localMotion, hasLocalMotion, hasTravelStyle, skipTravel;
  public ModelProfile connection;
  public ReactionProfile reaction;
  public AvatarLook look;
  public AvatarNotes avatarNotes;
  public DisplayProfile display;
  public ConnectorInput connector;
  public ChatAttachment[] attachments;
 }

 [Serializable] public sealed class PetQuestion {
  public string id,prompt;public string[] options;
 }
 [Serializable] public sealed class ChatAttachment {
  public string name,excerpt;public long size;public bool truncated;
 }
 [Serializable] public sealed class FaceAnalysisView {
  public int total,done,recognized,basic,review,revision;
  public string phase,notice;
  public bool busy;
 }
 [Serializable] public sealed class AvatarPreviewFrame {
  public FaceAnalysisView analysis;
  public BodyFitView bodyFit;
  public string image,notice,trial;
  public bool humanoid,tail;
  public string[] approvedActions;
  public List<ExpressionProfile> expressions;
 }


 [Serializable] public sealed class DesktopObservation {
  public int version=1, monitorCount, idleSeconds=-1, batteryPercent=-1;
  public string playback="disabled",track,artist,audio="disabled",audioOutput;
  public bool folderWatching;
  public int folderChanges;
  public string observedUtc, session="unknown", network="unknown", power="unknown", posture, pointer;
  public bool windowAvailable, fullscreen, petFocus, editing, reading, seated;
 }
 [Serializable] public sealed class DesktopMonitor {
  public int left,top,right,bottom,workLeft,workTop,workRight,workBottom;
  public bool primary;
 }

 [Serializable] public sealed class ModelUsageEntry {
  public string at,provider,model,kind,outcome,traceId;
  public string turnId,batchId,parentId,attemptId,route;
  public int inputRevision,elapsedMs,requestBytes,contextBytes,catalogBytes,historyBytes,worldBytes,systemBytes;
  // Milliseconds from request start. No prompt or response fragments in the usage ledger.
  public int uploadMs,headersMs,firstContentMs,firstDraftMs;
  public string reviewMode;
  public bool draftChanged;
  public int cacheHitTokens,cacheMissTokens;
  public bool shortLead;
  public int input,output;
  public bool known;
 }
 [Serializable] public sealed class ModelUsageGroup {
  public string day,provider,model,kind;
  public int requests,unknown;
  public long input,output;
 }
 [Serializable] public sealed class ModelUsageView {
  public ModelUsageGroup[] groups;
  public ModelUsageEntry[] recent;
  public string error;
 }

 [Serializable] public sealed class ModelKeyPresence {public bool stored;}

 [Serializable] public sealed class LifeInterest {
  public string kind,last,source;
  public int completed,signal;
  public float preference,benefit;
 }
 [Serializable] public sealed class HabitView {
  public string id,kind,context;
  public int days;
  public bool established,matching,paused;
 }
 [Serializable] public sealed class DiaryEntry {
  public string id,category,topic,actor,appearance,fact,emotion,date,related;
  public long utc,first;
  public int importance,count;
  public bool measured,retired,pinned;
  public float benefit;
 }
 [Serializable] public sealed class DiaryInsight {
  public string topic,description,judgment;
  public string[] evidence;
  public int sign;
 }
 [Serializable] public sealed class DiaryTrait {
  public string topic,title,description,theme;
  public int days,observed;
  public float weight;
  public string[] evidence;
 }
 [Serializable] public sealed class DiaryView {
  public DiaryTrait[] traits,conversationTopics;
  public string persona,status,stamp;
  public DiaryEntry[] entries;
  public DiaryInsight[] insights;
 }
 [Serializable] public sealed class IdeaView {
  public string id,origin,trigger,title,route,phase,progress,result,completedSteps,adjustment;
  public int done,total,changes;
 }
 [Serializable] public sealed class GoalView {
  public string id,title,why,phase,detail;
  public int retries;
 }
 [Serializable] public sealed class AffectView {
  public string persona,mode,feeling,source;
  public int revision;
  public float pleasure,arousal,irritation,curiosity,attachment,security,fatigue,jealousy;
 }
 [Serializable] public sealed class Impression {
  public string key,title,summary,basis,positive,negative;
  public int direction;
  public bool confirmed,recorded;
 }
 [Serializable] public sealed class BondView {
  public int revision;
  public bool paused;
  public string summary;
  public Impression[] items;
 }
 [Serializable] public sealed class WishView {
  public string id,kind,title,why,phase,detail;
  public int days;
 }
 [Serializable] public sealed class ReflectionView {
  public string id,kind,cue,question,earlier,stage,update,note,firstOutcome,laterOutcome;
  public long opened,recalled,reviewed;
 }
 [Serializable] public sealed class InquiryView {
  public string id,kind,cue,trigger,basis,question,phase,outcome,execution;
 }
 [Serializable] public sealed class AttentionView {
  public string focus,title,scene,reason,recent,change,previousScene;
  public bool hush,block,playing;
 }
 [Serializable] public sealed class LifeView {
  public string drive,drivePhase,driveReason,opportunity,appraisal;
  public float urgency;

  public bool supportsTopics,supportsReflection;
  public ReflectionView reflection;
  public bool supportsInquiry;
  public InquiryView inquiry;
  public bool supportsAttention;
  public AttentionView attention;
  public bool supportsWishes;
  public WishView wish;
  public BondView bond;
  public IdeaView idea;
  public AffectView affect;
  public GoalView goal;
  public HabitView[] habits;
  public string situation;
  public bool habitsPaused;
  public LifeInterest[] interests;
  public string[] recent;
  public string current,status,persona;
  public int revision;
  public float energy,curiosity,boredom;
 }
 [Serializable] public sealed class ControlSnapshot {
  public bool standaloneReady,voiceReady;
  public int audioPageRequest;
  public string userNickname;
  public McpServerProfile mcpDiscovered;
  public string speechPhase,speechDetail;
  public int speechSeconds;
  public string guideHighlight;
  public LifeView lifeView;
  public string lifeShareStatus,ideaStatus;
  public DiaryView diary;
  public string appVersion;
  public DesktopObservation desktopObservation;
  public bool desktopLayoutPending;
  public DesktopMonitor[] desktopMonitors;
  public string folderWatchStatus,folderWatchChangedAt;
  public int folderWatchChanges;
  public KnowledgeEntry[] knowledge;
  public PersonaTrialView personaTrial;
  public string importTicket;
  public PetQuestion question;
  public PersonaProfile persona;
  public RelationshipView relationship;
  public int handPageRequest,actionLibraryRequest,organizeReviewRequest;
  public float desktopX,desktopY;
  public string dialogueAttention;
  public CapabilityRun desktopTask;
  public string status, reason, lastResult, notice, chat, aiStatus, modelStatus;
  public bool ok, hasKey, busy,canRetryChat;
  public PetSettings settings;
  public List<AvatarProfile> avatars;
  public List<ActionProfile> actions;
  public List<ExpressionProfile> expressions;
  public string previewExpression,previewMotionId;
  public List<MemoryItem> memories, history;
  public List<string> events;
  public WatchTask task;
  public List<ChatLine> conversation;
  public ModelStatus connectionStatus;
  public ChatMemorySuggestion suggestion;
  public OperationSuggestion operation;
  public List<DesktopIcon> desktopIcons;
  public int chatRevision;
  public bool conversationUnchanged;
  public ExtensionView[] extensions;
  public ExtensionActivity[] extensionActivity;
  public string extensionNotice,extensionApiStatus;
  public string capabilityNotice;
  public CapabilityFolder capabilityFolder;
  public CapabilityView[] capabilityTools;
  public CapabilityRun[] capabilityRuns;
  public BroadcastLayout broadcast;
  public bool broadcasting,arcadePlaying,roomLinked,roomText,roomPause,roomMute,roomFans;
  public string roomState;
  public int roomSeconds;
  public DisplayRuntime displayRuntime;
  public string handStatus,handBackend;
  public string handLearning,handLesson;
  public bool handPreview,handPreviewReady,handImitation;
  public string[] handDevices;
  public float[] handTest;
 }

 [Serializable] public sealed class PetSettings {
  public MeetingState firstMeet;
  public bool handEnabled,handGpu;
  public bool handFingerTouch;
  public bool handRequireV; // Legacy serialized key for the optional palm wake gate.
  public string handCamera;
  public float handGrabClose,handGrabOpen,handFlickTouch,handFlickRelease;
  public bool disableScreenVision;
  public bool senseMusic,senseAudio,allowFullscreenActivity;
  public DesktopOperationSettings desktopOperations;
  public string name=StockAvatar.Name, tone="俏皮", deepSeekModel="deepseek-flash";
  public string avatarId="builtin", quietFrom="23:00", quietTo="07:00";
  public bool disableIdeas,modelIdeas,disableDiary,disableDiaryAI,disableWishes,disableAttention,disableInquiry,disableReflection;
  public long ideaNextUtc;
  public int ideaDay,ideaCount;
  public bool shareLife,shareAwaiting,disableTopicQuestions;
  public long shareNextUtc,questionNextUtc;
  public int shareDay,shareCount,shareAttemptDay,shareAttempts;
  public long shareRetryUtc;
  public bool autonomous=true, focus, quietHours, rememberHistory=true;
  public bool saveLocalConversation=true;
  public int conversationHistorySchema;
  public bool windows=true, icons, guideExternal, demoFiles=true, deepSeek, modelMemory;
  public float initiative=.60f;
  public ReactionProfile reaction=new ReactionProfile();
  public List<ReactionProfile> reactions;
  public List<AvatarLook> looks;
  public ModelProfile connection;
  public int connectionSchema;
  public DisplayProfile display;
 }

 [Serializable] public sealed class DesktopOperationSettings {
  public bool media,app,folder,appsMigrated;
  public bool playback;
  public string playbackGrant;
  public string appPath,folderPath,mediaGrant,appGrant,folderGrant;
  public List<DesktopAppAuthorization> apps;
 }

 [Serializable] public sealed class DesktopAppAuthorization {
  public string id,name,path,grant;
  public bool gameContext;
  public bool enabled;
 }

 [Serializable] public sealed class DisplayProfile {
  public static readonly int[] FrameRates={24,30,45,60,90,120,144,165,240};
  public static readonly int[] IdleLimits={0,15,24,30};
  public static readonly int[] SampleCounts={0,2,4,8};
  public const int MinLight=60,MaxLight=140;
  public int shadowMode; // 0 interaction, 1 disabled, 2 continuous
  public int targetFps=60,idleFps,msaa=4,lightPercent=100;
  public bool sync,enhancedAvatar=true;

  public static DisplayProfile Normalize(DisplayProfile value) {
   if(value==null)return new DisplayProfile();
   return new DisplayProfile{
    targetFps=Array.IndexOf(FrameRates,value.targetFps)>=0?value.targetFps:60,
    idleFps=Array.IndexOf(IdleLimits,value.idleFps)>=0?value.idleFps:0,
    shadowMode=value.shadowMode>=0&&value.shadowMode<=2?value.shadowMode:0,
    msaa=Array.IndexOf(SampleCounts,value.msaa)>=0?value.msaa:4,
    lightPercent=value.lightPercent>=MinLight&&value.lightPercent<=MaxLight?value.lightPercent:100,
    sync=value.sync,enhancedAvatar=value.enhancedAvatar
   };
  }
 }

 [Serializable] public sealed class DisplayRuntime {
  public float fps,refreshRate;
  public int width,height,targetFps,renderInterval,msaa;
  public int voiceFirstMs,voiceFrames,voiceUnderruns;
  public bool voiceReady;
  public bool synced;
 }

 [Serializable] public sealed class AvatarLook {
  public string id,name,avatarId;
  public float size,light,facing;
 }

 [Serializable] public sealed class ReactionProfile {
  public string name="探头打招呼", motionId="", expression="开心", trigger="靠近";
  public string id;
  public string line="";
  public float cooldown=42;
  public bool enabled=true;
 }

 [Serializable] public sealed class McpToolProfile {
  public string name,description;
  public bool enabled;
 }
 [Serializable] public sealed class McpServerProfile {
  public string name,entry,hash,fingerprint,seal;
  public string[] args;
  public bool enabled;
  public McpToolProfile[] tools;
 }
 [Serializable] public sealed class ModelProfile {
  public string provider="deepseek",baseUrl="https://api.deepseek.com",model="deepseek-flash";
  public string agentRuntime="builtin";
  public bool agentWorkspace,agentCompute,agentExport;
  // The shipped bits and independently granted local providers have separate namespaces.
  public int agentMcpInstalled,agentMcpEnabled;
  public McpServerProfile[] agentMcpServers;
  public bool enabled,includeMemory,desktopBubble=true,disableWeb;
 }

 [Serializable] public sealed class ModelStatus {
  public string endpoint,phase="就绪",detail;
  public int milliseconds,inputTokens,outputTokens;
  public bool pending;
 }

 [Serializable] public sealed class TurnSegment {public string id,text,paintedUtc;public int firstPage;}
 [Serializable] public sealed class BodyContract {
  public string successCondition,requestedTarget,substitution,basis;
 }
 [Serializable] public sealed class PerformanceBeat {
  public string id,segment,when,gesture,tone,gaze,pause,cue,actionId,expression,focusQuote;
 }
 [Serializable] public sealed class TurnPlan {
  public BodyContract body;
  public string performanceIntent,pace;
  public PerformanceBeat[] beats;
  public int version;
  public TurnSegment[] segments;
  public string actionId,actionIntent,expressionId,actionSegmentId,goal,delivery,operationId,visualEffectId;
  public bool stayStill;
 }
 [Serializable] public sealed class TurnEffect {
  public string traceId,parentId;
  public string id,channel,target,variantId,segmentId,state,detail,startedUtc,endedUtc;
  public string preparedUtc,accentUtc,releasedUtc;
 }
 // Only the host advances these records. A snapshot carries no authority to execute.
 [Serializable] public sealed class DelegationProgress {
  public string id,goal,phase,reason;
  public int step,revision,readRetries;
  public bool verified;
 }
 [Serializable] public sealed class SpeechReceipt {
  public int expected,submitted,completed,playedMs;
  public bool filtered;
  public string state,reason;
 }
 [Serializable] public sealed class ResearchSource {
  public string url,title,quote,via;
 }
 [Serializable] public sealed class LessonEvent {
  public string id,utc,kind,scene,line,stamp;
 }
 [Serializable] public sealed class LearnedRoutine {
  public LessonEvent[] events;
  public int simulationUses;
  public string lastLiveApplied,lastSimulationApplied;
  public string publicPolicy;
  public int revisedAfterTrial;
  public int version,trials,applications,approvals,corrections,liveUses;
  public string name,when,avoid,how,keywords,stage,pattern,lastApplied,stamp;
  public bool paused,liveAllowed;
 }
 // A rehearsal is conversational evidence only. Nothing here grants permission to act.
 [Serializable] public sealed class CoachingReceipt {
  public int version;
  public string id,owner,utc,aim,scene,advice,line,kind;
  public string deliverable,publicFocus;
  public bool delivered;
 }
 [Serializable] public sealed class StudyReport {
  public int version;
  public string owner,studyId,markdown,title;
  public bool save;
 }
 [Serializable] public sealed class ResearchReceipt {
  // Private teaching context. Never forwarded in an external ticket.
  public CoachingReceipt brief;
  public bool videoRequested;
  public string mediaBasis;
  public string studiedUtc;
  public string executor,taskId;
  public LearnedRoutine routine;
  public string lessonEvent;
  public string aim,parentStudy,reflection,experiment,extraQuery;
  public int version,searches,fetches,pages;
  public bool archive,saved;
  public string coaching;
  public string id,owner,utc,query,topic,state,reason,note,method;
  public ResearchSource[] sources;
 }
 [Serializable] public sealed class ResponseRecord {
  public bool runtimeShared;
  [NonSerialized] public string runtimeAck;
  public ResearchReceipt unfinishedStudy;
  public string studyPhase,studyFailure;
  public CoachingReceipt coaching;
  public string studyFile,studyFileState;
  public ResearchReceipt research;
  [NonSerialized] internal Action commitLesson;
  // Session and rig identity for short-lived delivery evidence. Never restore
  // a prior character's last pose with the saved conversation.
  [NonSerialized] internal object performanceSession;
  [NonSerialized] internal int performanceAvatarRevision;
  [NonSerialized] internal bool historyExcluded;
  public SpeechReceipt speech;
  [NonSerialized] public string pendingChoice,pendingLine,valueQuestion;
  public string listenOp,postureOp,viewOp,viewKey,choiceQuote,reactionCue;
  public string modelReturnedUtc,interruptSource,interruptUtc,interruptReceivedUtc;
  public DelegationProgress delegation;
  [NonSerialized] public BodyContract pendingBody;
  [NonSerialized] public bool interruptedLine;
  public string traceId,parentId,threadId,threadOp,commitment,commitmentState;
  // id stays the turn key. traceId is the legacy lineage and may change on resume.
  public string turnId,batchId,submittedUtc,replyReadyUtc,firstPaintUtc;
  public int inputRevision;
  public string presentationReason;
  public string bodyReason;
  public TurnPlan plan;
  public List<TurnEffect> effects;
  public string relatedOperationId,actorRef,actorName,actorAlias,actorStanceKind,actorStanceQuote;public int[] peerBounds;public float moveTargetY,moveToY;
  public string id,personaId,goal,delivery,action,expression,actionResult,expressionResult,operationId,status,detail,completionPosture;
  public string movement,movementResult,movementReason,requestPosture;
  public int actionPage;
  public float moveFromX,moveToX,moveTargetX;
 }
 [Serializable] public sealed class ChatLine {
  [NonSerialized] internal bool historyExcluded;
  public ResponseRecord response;
  public string personaId;
  public string role,text,time,source,selfChoice;
 }

 [Serializable] public sealed class DesktopInputState {
  public string personaName;
  public bool open,waiting,submitted,startDictation;
  public int x,y,width,height,dpi;
  public long returnWindow;
  public string draft;
 }

 [Serializable] public sealed class ChatMemorySuggestion {
  public string label,content;
 }

 [Serializable] public sealed class OperationSuggestion {
  public string id,label,receiptId,plan,reviewId;
 }

 [Serializable] public sealed class BodyFitView {
  public bool original,builtin;
  public float weight,armRatio,legRatio,stride,armDegrees;
 }
 [Serializable] public sealed class AvatarProfile {
  public bool originalMotion;
  public string personaId;
  public List<SceneGesture> gestures;
  public List<MotionApproval> motionApprovals;
  public List<MotionPreference> motionPreferences;
  public bool staged;
  public string id="builtin", name=StockAvatar.Name;
  public const float DefaultSize=.63f, DefaultLight=.56f;
  public float size=DefaultSize, light=DefaultLight, facing;
  public AvatarNotes notes;
  public bool notesInitialized;
 }

 [Serializable] public sealed class RelationshipView {
  public string personaId,mode,source,quietDay,lastId,lastTime,lastResult,lastReason;
  public int revision;
  public bool pauseLearning;
 }
 [Serializable] public sealed class KnowledgeEntry {
  public string material;
  public LearnedRoutine routine;
  public string id,name,updated;
 }
 [Serializable] public sealed class PersonaTrialView {
  public string personaId,text,action,expression,detail;
  public bool pending;
 }
 // WinForms uses CRLF, while stored drafts and external clients can also use LF.
 // Normalize before counting so opening a multiline profile never consumes extra space.
 public static class ProfileText {
  public static string Normalize(string text){return (text??"").Replace("\r\n","\n").Replace('\r','\n');}
  public static string Checked(string text,string label,int limit){
   string normalized=Normalize(text);
   if(normalized.Length>limit)throw new ArgumentException(label+"最多 "+limit+" 字。");
   return normalized.Trim();
  }
 }

 [Serializable] public sealed class PersonaProfile {
  public const int SelfDescriptionLimit=5000;
  public const string PreviousDefaultSelfDescription="我调皮可爱，还有点呆。偶尔慢半拍，接上话又会突然冒一句抽象发言，或者对眼前的事轻轻毒舌一句。我会偷懒、耍皮、做鬼脸捣乱，也会拒绝反复表演。熟了以后我会更皮一点。你在认真办事，或者心情不好时，我会收起玩笑，把事情说清楚，或者安静陪着你。";
  public string selfDescription;
  public const string DefaultSelfDescription=PreviousDefaultSelfDescription+"我还有点爱吃醋。发现你桌边多了一只大肥鱼，会瞄它一眼，酸溜溜地问一句怎么又来了一只。你解释了我就收住。";
  public string SelfDescription(){return string.IsNullOrWhiteSpace(selfDescription)||selfDescription==PreviousDefaultSelfDescription?DefaultSelfDescription:selfDescription;}
  public bool NoticesOtherPets(){
   var text=SelfDescription();
   return text.Contains("吃醋")&&!System.Text.RegularExpressions.Regex.IsMatch(text,@"(?:不|别|不会|不要|不爱|从不|不再|不喜欢)(?:再|爱|乱|随便)?吃醋");
  }

  public string id,name,tone;
  public float initiative,expressionStrength=.75f;
 }

 [Serializable] public sealed class MotionApproval {
  public string actionId,revision;
 }

 [Serializable] public sealed class SceneGesture {
  public string scene,actionId,expressionId,line;
 }

 [Serializable] public sealed class AvatarNotes {
  public const int RoleLimit=10000;
  public const int MaxLength=2000;
  public string role,design,appearance;
 }

 [Serializable] public sealed class MotionPreference {public string intent,posture,variantId;}
 [Serializable] public sealed class MotionCapabilityView {
  public string id,label,intent,role,posture,bodyParts,strength,adapter,description,mode,fit,state;
  public bool preferred;
 }
 [Serializable] public sealed class MotionDirectoryView {
  public bool ok;
  public string modelId,modelName,posture,currentPosture;
  public MotionCapabilityView[] entries;
 }
 public static class MotionIntents {
  public static readonly string[] Ids={"","wave","nod","shake","shrug","clap","thanks","greet","startle","laugh","celebrate","cold","stretch","mimic","banter","comfort","hesitate","social","mime","decline"};
  public static readonly string[] Labels={"根据名称和说明","挥手","点头","摇头","耸肩","拍手","道谢","招呼或道别","受惊","大笑","庆祝","打寒颤","伸展或哈欠","拟态","打趣","安慰","犹豫或思考","交流手势","模拟操作","婉拒"};
  public static string Label(string id){int i=Array.IndexOf(Ids,id);return i>0?Labels[i]:"待归类";}
 }
 [Serializable] public sealed class ActionProfile {
  public string id,label,description,chatMode,catalogIntent;
  public string packKey,packKind,packSection;
  public bool packUseNormalized;
  public float speed=1;
  public int repetitions=1;
  // autonomous remains the legacy, explicit permission for external callers.
  public bool autonomous,danceTail,restSequence,chatModeCustomized;
  public bool localMotion,localMotionConfigured,skipTravel;
  public string desktopRestRole;
 }

 [Serializable] public sealed class ExpressionProfile {
  public string id,name,label,category,description,chatMode,recipeTone;
  public string visualFamily,faceNote,faceScene,faceConfidence,faceEvidence;
  public string[] faceCues;
  public float faceContrast;
  public bool faceFlat,faceEdited;
  public bool binary;
 }

 public static class GestureChatMode {
  public const string Auto="auto", Context="context", Request="request", Off="off";
 }

 [Serializable] public sealed class MemoryItem {
  public string id, label, content, source, updated;
  public string personaId;
  public bool localOnly;
 }

 [Serializable] public sealed class WatchTask {
  public string id, phase, target, result, created, expires,personaId;
  public bool reportOnRequest,waitForFocusExit, isDemo, reportOfferDismissed;
 }

 [Serializable] public sealed class DesktopIcon {
  public string name;
  public int x,y;
 }

 [Serializable] public sealed class DesktopIcons {
  public string status;
  public bool truncated;
  public List<DesktopIcon> items = new List<DesktopIcon>();
 }
}

