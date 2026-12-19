using System;
namespace Mori {
 [Serializable] public sealed class CoreEvent {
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
  // A temporary reference, never a transcript or a persistent user preference.
  public string conversationRef;
  public int conversationTurns;
  public bool sharedCreation;
  public bool displayReceipts;
  public bool ideas,canPlan,wishes,musicPermission,windowPermission;
  public long playbackProbe;
  public bool wonderEnabled,reflectEnabled,diaryReady,storyEnabled,topicsEnabled,allowTalkTopics;
  public bool allowFullscreen,attend,held,task,responding,audioPermission;
  public bool enabled,window,sit,music,engaged,game,ledgeNearby,goals,suppressed,sharing,canShare;
  public string running,attention,description;
 }
 [Serializable] public sealed class LifeChoice {
  public bool planned;
  public string inquiryId;
  public string wishId;
  public string kind,motive,attention,goalId,goalTitle;
  public float seconds,energy,boredom,curiosity,social,play,affection,autonomy;
  public float[] scores,probabilities,learned,habitWeights;
  public string habitContext;
 }
 [Serializable] public sealed class LifeShare {
  public string conversationRef,engagement;
  public string ticket,kind,reason,reviewId,topicSource,lens,bridge,theme;
  public bool personal;
 }
 [Serializable] public sealed class CoreDecision {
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
