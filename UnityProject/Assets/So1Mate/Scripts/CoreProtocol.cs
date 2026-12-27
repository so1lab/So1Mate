using System;
namespace Mori {
 // Optional v1 cognition extension. Never includes conversation text, a path or ASR draft.
 [Serializable] public sealed class ChannelFact {
  public string kind,key,subject,state,reason,turn,note;
  public int input; public long validUntil;
 }
 [Serializable] public sealed class CompanionFrame {
  public int cognitionVersion,contextEpoch;
  public bool listening,voiceRestricted,privateHistory,lessSharing,playing,performing;
  public string mood,interruptionId;
  public ChannelFact[] observed,recent;
  public string handMode; public string[] touch;
  public string[] chronicle;
  public int revision;
  public string drive,driveReason,opportunity,appraisal,drivePhase;
  public string scanResult,interruptedBody,recovery,priorLife,priorMotive,priorResult;
  public string persona,avatar,posture,activityId,activity,reason,progress,operationId,operation,status,observation,turn;
  public bool held,quiet,chat,manual,task,recovering;
 }
 [Serializable] public sealed class CompanionIntent {
  public int revision;
  public string focus,body,voice,work,reason,subject;
  public bool allowLife,waitForBody;
  public int cognitionVersion,contextEpoch;
  public bool allowShare,allowGesture,allowSpeech;
  public ChannelFact[] recent;
 }
 [Serializable] public sealed class GaitQuery {
  public string scene;
  public bool running;
  public string[] styles;
 }
 [Serializable] public sealed class CoreEvent {
  public AgentLedgerEvent agentLedger;
  public GaitQuery gait;
  public CompanionFrame frame;
  public int version=1;
  public string traceId,parentId;
  public string id,kind,context,persona,avatar,tone,state,text,selection,outcome,topicBridge,topicTicket;
  public int affectRevision,bondRevision,sequence;
  public DiaryEntry diaryEvent;public DiaryInsight review;
  public IdeaProposal proposal;
  public bool quiet,near,available,resting,recentEffort,recentSuccess;
  public string address,personaName,roleNote,posture;
  public DesktopObservation observation;
  public ActivityEvent activity;
  public LifeInput life;
  public float duration,initiative,affinity,distance;
 }
 // Optional activityLoop capability. Outer envelope remains v1.
 [Serializable] public sealed class ActivityEvent {
  public string traceId,parentId;
  public string activityId,kind,phase,reason,grip,attention;
  public int sequence;
  public bool eligible;
 }
 [Serializable] public sealed class LifeInput {
  public bool motivationV1;
  // A temporary reference, never a transcript or a persistent user preference.
  public string conversationRef;
  public int conversationTurns;
  public bool sharedCreation;
  public bool displayReceipts;
  public bool ideas,canPlan,wishes,musicPermission,windowPermission;
  public long playbackProbe;
  public bool wonderEnabled,reflectEnabled,diaryReady,storyEnabled,topicsEnabled,allowTalkTopics;
  public bool memoryReflection;
  public bool allowFullscreen,attend,held,task,responding,audioPermission;
  public bool enabled,window,sit,music,engaged,game,ledgeNearby,goals,suppressed,sharing,canShare;
  public string running,attention,description,avatarRoleNote;
 }
 [Serializable] public sealed class LifeChoice {
  public string motivation;
  public bool planned;
  public string inquiryId;
  public string wishId;
  public string kind,motive,attention,goalId,goalTitle;
  public float seconds,energy,boredom,curiosity,social,play,affection,autonomy;
  public float[] scores,probabilities,learned,habitWeights;
  public string habitContext;
 }
 [Serializable] public sealed class LifeShare {
  public bool freshExperience;
  public string conversationRef,engagement;
  public string ticket,kind,reason,reviewId,topicSource,lens,bridge,theme;
  public bool personal;
 }
 // Optional hello extension. Curves are unitless, angle offsets in degrees.
 [Serializable] public sealed class TurnPresence {
  public int previewVersion;
  public int version,pauseMs,sustainMs,refractoryMs,settleMs;
  public PresenceCue[] cues;
  public string[] warmStyles,lingerStyles;
 }
 [Serializable] public sealed class PresenceCue {
  public string phase,look;
  public float expressionGain;
  public float eyeX,eyeY,pitch,tilt,lean,blink,smile;
  public int riseMs,holdMs,fadeMs;
 }
 [Serializable] public sealed class CoreDecision {
  public int agentNoticeVersion,agentDelegateVersion;
  public int agentFollowupVersion;
  public int agentLedgerVersion;
  public AgentLedgerState agentLedger;
  public string agentResultText;
  public int gaitVersion;
  public string gaitMood;
  public float gaitPace;
  public TurnPresence presence;
  public bool touchValid;
  public string[] touch;
  public string[] chronicle;
  public int cognitionVersion,coordinationVersion; public CompanionIntent next;
  public bool displayReceipts;
  // Optional hello policy. No new request kinds or implicit permissions.
  public int delegationVersion,automaticSteps,readRetries,toolPlanVersion;
  public int recoveryVersion,goalRecoveryVersion;
  public int outcomeVersion;
  public bool lifeIdeas,episodic;public DiaryView diary;
  public IdeaOffer ideaOffer;
  public bool lifeLoop,lifeGrowth,lifeHabits,lifeGoals,lifeSharing,contactCues,affectiveState,bondLearning;
  public AffectView affect;
  public LifeShare share;
  public LifeView lifeView;
  public LifeChoice life;
  public bool activityLoop,performanceV2;
  public int modelPipe;
  public int attendMs;
  public string activityId;
  public int sequence;
  public int version=1;
  public string id,kind,text,intent;
  public string[] options;
  public bool selfManagedChat, memoryImport,companionPlanning,reportedSuccess;
  public string pose,face,expressionStyle;
  public float duration,strength;
 }
}
