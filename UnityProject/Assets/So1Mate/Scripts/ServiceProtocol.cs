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
 [Serializable] public sealed class ModelJob {
  public int version=1;
  public ModelProfile profile;
  public string context,prompt,persona,directory;
  public bool test,attachment,afterChoice,reunion;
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
  public string actionSegmentId;
 }
 [Serializable] public sealed class ConversationReply {public PerformanceDraft performance;public bool isCorrection,describeAction;public string retractQuote,correctionEvidence,choicePrompt;public string[] options;public string exchangeMode,exchangeCue,sceneFocus,stanceKind; public string discussedActor,stanceQuote,targetActor,bodyScope,participation,bodyRequest,moveDirection,text,responseGoal,delivery,expressionStyle,expressionTone,company,actionIntent,actionId,actionAnchor,moveId,expression,rememberLabel,rememberValue,intent,scene;}
 [Serializable] public sealed class ModelWireResult {public int version=1,status;public string error;public int input,output;public bool usageKnown;public ConversationReply reply;public ConversationMessage[] history;}
}
