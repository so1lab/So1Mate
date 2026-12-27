using System;
using System.Collections;
using System.Collections.Generic;
using System.Threading;

namespace Mori {
 internal sealed class ConversationResult {
  public string runtimeStatus;
  internal string runtimeAck;
  public bool reviewScreen;
  public CoachingReceipt coaching;
  public StudyReport studyReport;
  public WidgetOrder order;
  public SkillRecipe skill;
  public BehaviorPlan behavior;
  public ResearchReceipt research;
  public string agentProposal,agentPick,studyBrief,showSkill;
  public string agentFollowup;
  public int agentBase,agentOther;
  public bool agentAutoSafe;
  public SpeechDirective Speech;
  public ConversationReply Reply;
  public ConversationMessage[] History;
  public string Error;
  public int Milliseconds,Input,Output;
 }

 internal interface IConversationBackend {
  IEnumerator Ask(ModelProfile profile,ConversationTurn turn,Action<ConversationResult> finished);
 }

 internal sealed class ConversationTurn {
  internal string runtimeSession;
  internal bool runtimeLearn;
  internal Func<bool?> pendingLearningPolicy;
  internal bool runtimeHistory;
  internal ConversationMessage[] runtimeResume;
  internal string delegateSession;
  internal SubjectFrame subject;
  internal AgentReceipt[] agentReceipts;
  internal string agentLastStatus,agentIssue;
  internal AgentReceipt agentPending;
  internal string agentPick;
  internal int agentFocus,receiptEpoch;
  internal bool agentCanRevise;
  internal int delegateEpoch;
  public Action<ModelProgress> Progress;
  internal ListeningReceipt hearing;
  public bool prepareAudio,useModelPipe; public string growthState,growthAvatar; public string[] selfChoices; public string aesthetic; public CompanionFrame world; public string[] valueLedger,relationshipLedger,promiseLedger;
  public string traceId,parentId,batchId;
  public int inputCount=1;
  internal string[] receiptKeys;
  internal TaskOffer[] taskMenu;
  internal TaskRecovery recovery;
  public ScreenFrame[] screens;
  public string personaDescription,avatarRoleNote;
  public bool performanceV2;
  public readonly string Context,Prompt;
  public readonly bool Test,AfterChoice;
  public readonly ConversationMessage[] History;
  public readonly CancellationToken Cancellation;
  internal ConversationTurn(string context,string prompt,bool test,ConversationMessage[] history,CancellationToken cancellation,bool afterChoice) {
   Context=context;Prompt=prompt;Test=test;AfterChoice=afterChoice;History=history;Cancellation=cancellation;
  }
 }

 // Only the active turn can append model context or authorize UI work after a callback.
 internal sealed class ConversationSession {
  readonly List<ConversationMessage> history=new List<ConversationMessage>();
  CancellationTokenSource cancellation;
  ConversationTurn active;
  public IReadOnlyList<ConversationMessage> History=>history;
  internal ConversationTurn Active=>active;
  public bool WaitingForReply=>active!=null&&!active.Test;
  public ModelStatus Status {get;private set;}
  public string RetryPrompt {get;private set;}
  public int RetryInputCount {get;private set;}=1;
  public bool RetryAfterChoice {get;private set;}

  public void Configure(string endpoint) {
   Cancel();
   Status=new ModelStatus{endpoint=endpoint,phase="尚未测试"};
  }

  public ConversationTurn Begin(string context,string prompt,bool test,bool afterChoice=false) {
   if(active!=null)throw new InvalidOperationException("上一条请求还在处理。");
   cancellation=new CancellationTokenSource();
   active=new ConversationTurn(context,prompt,test,test?Array.Empty<ConversationMessage>():history.ToArray(),cancellation.Token,afterChoice);
   if(!test)ForgetRetry();
   Status=new ModelStatus{endpoint=Status.endpoint,phase=test?"测试中":"等待回复",pending=true};
   return active;
  }

  public bool Cancel() {
   if(active==null)return false;
   active=null;
   var source=cancellation;cancellation=null;
   Status.pending=false;Status.phase="已取消";
   Status.detail="已停止等待。请求若已抵达服务商，仍可能计入用量。";
   try {source.Cancel();} finally {source.Dispose();}
   return true;
  }

  public void ClearContext() {Cancel();history.Clear();ForgetRetry();}
  public void ForgetRetry() {RetryPrompt=null;RetryAfterChoice=false;RetryInputCount=1;}

  public void AppendShare(string text) {
   if(active!=null||string.IsNullOrWhiteSpace(text))return;
   history.Add(new ConversationMessage{role="assistant",content=text});
   if(history.Count>64)history.RemoveRange(0,history.Count-64);
  }

  public void DiscardUnshownReply() {
   if(history.Count>0&&history[history.Count-1].role=="assistant"&&history[history.Count-1].content=="")
    history.RemoveAt(history.Count-1);
  }

  public void UseDisplayedReply(string text) {
   if(history.Count>0&&history[history.Count-1].role=="assistant")
    history[history.Count-1].content=text;
  }

  public bool Finish(ConversationTurn turn,ConversationResult result) {
   if(active!=turn||active==null)return false;
   active=null;cancellation.Dispose();cancellation=null;
   if(result.Error==null&&string.IsNullOrWhiteSpace(result.Reply?.text))result.Error="服务未返回可显示的文本。";
   Status.pending=false;Status.milliseconds=result.Milliseconds;
   Status.inputTokens=result.Input;Status.outputTokens=result.Output;
   Status.phase=result.Error==null?"连接正常":"连接失败";
   Status.detail=result.Error??result.runtimeStatus??(turn.Test?"模型服务通过连接测试。":"收到了模型回复。");
   if(!turn.Test){
    if(result.Error!=null){RetryPrompt=turn.Prompt;RetryAfterChoice=turn.AfterChoice;RetryInputCount=turn.inputCount;}
    else {history.Clear();if(result.History!=null)history.AddRange(result.History);}
   }
   return true;
  }

 }
}
