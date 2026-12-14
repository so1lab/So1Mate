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
  public int left,top,width,height;
  public bool primary;
  public string jpeg;
 }
 [Serializable] public sealed class ModelJob {
  public bool vision;
  public ScreenFrame[] screens;
  public bool performanceV2;
  public IdeaOffer idea;public bool planLife,reviewDiary,reflectLife,shareReflection,askTopic;
  public int version=1;
  public ModelProfile profile;
  public string context,prompt,persona,directory;
  public bool test,attachment,afterChoice,reunion,shareLife;
  public ConversationMessage[] history;
 }
 [Serializable] public sealed class ConversationMessage {
  public string role,content;
  // Session-only. Carried on the latest user turn, never serialized verbatim to a provider.
  public string[] userCorrections;
  public string exchangeMode,exchangeCue;public long exchangeUntil;public int exchangeTurns;
  public bool superseded;
 }
 [Serializable] public sealed class PerformanceDraft {
  public int version;
  public TurnSegment[] segments;
  public string actionSegmentId,intent;
  public PerformanceBeat[] beats;
 }
 [Serializable] public sealed class BondFeedback {public string key,direction,quote;}
 [Serializable] public sealed class ConversationReply {public string performanceCue;public bool textOnly;public string comparisonQuote;public bool receiptOnly;public string[] interestAdds,interestDrops;public string answerKind,gestureBeat;public int[] matches;public IdeaProposal proposal;public BondFeedback[] bondFeedback;public string shareReplyQuote,topicBridge,interestWord,interestQuote,interestStatus;public string feelingEvent,feelingQuote,shareKind;public string lifeKind,lifeVote,lifeQuote;public PerformanceDraft performance;public bool isCorrection,describeAction;public string retractQuote,correctionEvidence,choicePrompt;public string[] options;public string exchangeMode,exchangeCue,sceneFocus,stanceKind,visualEffect; public string discussedActor,stanceQuote,targetActor,bodyScope,participation,bodyRequest,moveDirection,text,responseGoal,delivery,expressionStyle,expressionTone,company,actionIntent,actionId,actionAnchor,moveId,expression,rememberLabel,rememberValue,intent,scene;}
 [Serializable] public sealed class ModelWireResult {public bool visionRead;public int version=1,status;public string error;public int input,output;public bool usageKnown;public ConversationReply reply;public ConversationMessage[] history;}
}
