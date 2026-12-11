using System;
namespace Mori {
 [Serializable] public sealed class CoreEvent {
  public int version=1;
  public string id,kind,context,persona,avatar,tone,state,text,selection,outcome;
  public bool quiet,near,available,resting,recentEffort,recentSuccess;
  public string address,personaName,roleNote,posture;
  public DesktopObservation observation;
  public float duration,initiative,affinity;
 }
 [Serializable] public sealed class CoreDecision {
  public int version=1;
  public string id,kind,text,intent;
  public string[] options;
  public bool selfManagedChat, memoryImport,companionPlanning,reportedSuccess;
  public string pose,face,expressionStyle;
  public float duration;
 }
}
