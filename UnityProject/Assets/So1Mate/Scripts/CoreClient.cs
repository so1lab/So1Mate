using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using UnityEngine;
namespace Mori {
 internal sealed class CoreClient : IDisposable {
  public volatile TurnPresence Presence;
  public volatile int AttendMs;
  internal sealed class Item {
   public CoreEvent request;
   public CoreDecision reply;
   public Action<CoreDecision> finish;
  }
  // Preserve edge ordering. Leave room behind observation traffic for contact
  // transitions and receipts. The host journal remains authoritative.
  const int NormalCapacity=64;
  readonly BlockingCollection<Item> outgoing=new BlockingCollection<Item>(NormalCapacity+16);
  readonly ConcurrentQueue<Item> incoming=new ConcurrentQueue<Item>();
  readonly string path;
  volatile bool stopping;
  public volatile bool Coordinates,Cognition,Gaits,AgentNotices,AgentDelegation,AgentFollowup,AgentLedger;
  public volatile bool BoundedSteps;
  public volatile bool ToolPlans;
  public volatile bool Recovery;
  public volatile bool GoalRecovery;
  public volatile bool VerifyOutcomes;
  public volatile bool ModelPipe;
  public volatile bool DisplayReceipts,Ready,PerformanceV2,SelfManagedChat,MemoryImport,CompanionPlanning,ActivityLoop,LifeLoop,LifeGrowth,LifeHabits,LifeGoals,LifeSharing,ContactCues,AffectiveState,BondLearning,LifeIdeas,Episodic;
  public Action<CoreEvent,AffectView> OnAffect;
  readonly string lifeDirectory;
  readonly Thread worker;
  public CoreClient(string path,string lifeDirectory=null){
   this.path=path;this.lifeDirectory=lifeDirectory;
   worker=new Thread(Run){IsBackground=true,Name="So1Mate core transport"};worker.Start();
  }
  public void Send(CoreEvent e,Action<CoreDecision> finish=null){
   bool edge=e.kind is "body_feedback" or "receipt" or "lift" or "release" or "settled" or "agent_ledger"||e.selection=="life_signal";
   if(!edge&&outgoing.Count>=NormalCapacity||!outgoing.TryAdd(new Item{request=e,finish=finish})){
    finish?.Invoke(null);
    if(edge)UnityEngine.Debug.LogWarning("Core queue full, transition not delivered: "+e.kind);
   }
  }
  string touchPersona,touchAvatar;
  string[] touch;
  internal string[] Touch(string id,string avatar)=>touchPersona==id&&touchAvatar==avatar?touch:null;
  string timelinePersona,timelineAvatar;
  string[] timeline;
  float timelineTime;
  internal string[] Timeline(string persona,string avatar)=>
   timelinePersona==persona&&timelineAvatar==avatar&&UnityEngine.Time.realtimeSinceStartup-timelineTime<600?timeline:null;
  public void Pump(){while(incoming.TryDequeue(out var item)){
   if(item.reply?.touchValid==true){
    touch=item.reply.touch;touchPersona=item.request.persona;touchAvatar=item.request.avatar;
   }
   if(item.reply?.chronicle is {Length:>0} rows){
    timeline=rows;timelinePersona=item.request.persona;timelineAvatar=item.request.avatar;
    timelineTime=UnityEngine.Time.realtimeSinceStartup;
   }
   if(AffectiveState&&item.reply?.affect!=null)OnAffect?.Invoke(item.request,item.reply.affect);
   item.finish?.Invoke(item.reply);
  }}
  void Run(){
   Process child=null;
   DateTime retry=DateTime.MinValue;
   try{
    foreach(var item in outgoing.GetConsumingEnumerable()){
     if(stopping)break;
     try{
      if(child==null&&DateTime.UtcNow>=retry){
       var start=new ProcessStartInfo(path){UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,RedirectStandardOutput=true,StandardOutputEncoding=new UTF8Encoding(false)};
       if(lifeDirectory!=null)start.EnvironmentVariables["SO1MATE_LIFE_DIRECTORY"]=lifeDirectory;
       child=Process.Start(start);
       var hello=new CoreEvent{id=Guid.NewGuid().ToString("N"),kind="hello",persona=item.request.persona};
       var caps=Exchange(child,hello);
       if(caps.kind!="ready")throw new IOException("Core handshake failed");
       Gaits=caps.gaitVersion==1;Coordinates=caps.coordinationVersion==1;Cognition=Coordinates&&caps.cognitionVersion==1;BoundedSteps=caps.delegationVersion==1&&caps.automaticSteps==3&&caps.readRetries==1;
       ToolPlans=caps.toolPlanVersion==1;
       Recovery=ToolPlans&&caps.recoveryVersion==1;
       GoalRecovery=Recovery&&caps.goalRecoveryVersion==1;
       VerifyOutcomes=caps.outcomeVersion==1;
       ModelPipe=caps.modelPipe==1;
       Presence=caps.presence;
       AttendMs=caps.attendMs>=150&&caps.attendMs<=800?caps.attendMs:0;
       DisplayReceipts=caps.displayReceipts;PerformanceV2=caps.performanceV2;ActivityLoop=caps.activityLoop;LifeLoop=caps.lifeLoop;LifeGrowth=caps.lifeGrowth;LifeHabits=caps.lifeHabits;LifeGoals=caps.lifeGoals;LifeSharing=caps.lifeSharing;ContactCues=caps.contactCues;AffectiveState=caps.affectiveState;BondLearning=caps.bondLearning;LifeIdeas=caps.lifeIdeas;Episodic=caps.episodic;
       AgentNotices=caps.agentNoticeVersion==1;
       AgentDelegation=AgentNotices&&caps.agentDelegateVersion==1;
       AgentFollowup=AgentDelegation&&caps.agentFollowupVersion==1;
       AgentLedger=AgentFollowup&&caps.agentLedgerVersion==1;
       SelfManagedChat=caps.selfManagedChat;CompanionPlanning=caps.companionPlanning;MemoryImport=caps.memoryImport;Ready=true;
      }
      if(child!=null&&(item.request.kind!="activity"||ActivityLoop))item.reply=Exchange(child,item.request);
     }catch(Exception ex){
      if(!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("MORI_TEST_PROFILE")))
       UnityEngine.Debug.LogWarning("Core exchange failed: "+item.request.kind+" "+ex.GetType().Name);
      Gaits=false;Cognition=false;Ready=false;AgentNotices=false;AgentDelegation=false;AgentFollowup=false;AgentLedger=false;Coordinates=false;ModelPipe=false;BoundedSteps=false;DisplayReceipts=false;LifeLoop=false;LifeGrowth=false;LifeHabits=false;LifeGoals=false;LifeSharing=false;ContactCues=false;AffectiveState=false;BondLearning=false;LifeIdeas=false;Episodic=false;CompanionPlanning=false;MemoryImport=false;SelfManagedChat=false;Close(child);child=null;retry=DateTime.UtcNow.AddSeconds(2);}
     if(item.finish!=null||item.reply?.touchValid==true||item.reply?.chronicle!=null)incoming.Enqueue(item);
    }
   }finally{Close(child);}
  }
  CoreDecision Exchange(Process child,CoreEvent request){
   var bytes=Encoding.UTF8.GetBytes(JsonUtility.ToJson(request)+"\n");
   var input=child.StandardInput.BaseStream;
   var write=input.WriteAsync(bytes,0,bytes.Length);
   if(!write.Wait(1500))throw new TimeoutException();
   input.Flush();
   var read=child.StandardOutput.ReadLineAsync();
   if(!read.Wait(1800)||read.Result==null)throw new IOException("Core timeout or exit");
   var reply=JsonUtility.FromJson<CoreDecision>(read.Result);
   if(reply==null||reply.version!=1||reply.id!=request.id||reply.kind=="error")throw new IOException("Invalid core reply");
   return reply;
  }
  static void Close(Process child){
   if(child==null)return;
   try{child.StandardInput.Close();if(!child.WaitForExit(150))child.Kill();}catch(InvalidOperationException){}catch(IOException){}
   finally{child.Dispose();}
  }
  public void Dispose(){outgoing.CompleteAdding();if(!worker.Join(650))stopping=true;}
 }
}
