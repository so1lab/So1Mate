namespace Mori {
 // Evaluated on the Unity thread when a request is offered and again when it is played.
 internal readonly struct PresentationPolicy {
  public readonly bool BodyAvailable, DialogueSpeech, DialogueGesture, AutomaticReaction;
  public readonly bool ExtensionWindow, AutomaticExtensionWindow, ExtensionBubble, ExtensionGesture;
  public readonly bool AmbientMovement;

  public PresentationPolicy(bool physical, bool onFloor, bool quiet, bool menu, bool manipulating,
   bool manualMotion, bool anyMotion, bool manualFace, bool editing, bool reportOffered,
   bool chatWaiting, bool bubbleSpace) {
   BodyAvailable=physical&&!manualMotion;
   DialogueSpeech=BodyAvailable&&!quiet&&!menu;
   DialogueGesture=DialogueSpeech&&!manualFace;
   AutomaticReaction=DialogueGesture&&onFloor&&!editing&&!anyMotion&&!chatWaiting&&!reportOffered;
   AmbientMovement=BodyAvailable&&onFloor&&!menu&&!editing&&!chatWaiting;
   ExtensionWindow=!menu&&!manipulating&&!reportOffered;
   AutomaticExtensionWindow=ExtensionWindow&&!quiet;
   ExtensionGesture=ExtensionWindow&&BodyAvailable&&!manualFace&&!editing&&!chatWaiting;
   ExtensionBubble=ExtensionWindow&&!editing&&!chatWaiting&&bubbleSpace;
  }
 }

 public sealed partial class So1MateApp {
  PresentationPolicy PresentationNow=>new PresentationPolicy(CanPerform,!placedHigh,mind.Quiet||DesktopObservationQuiet,controlsVisible||room!=null||encore!=null,
   dragging||planOpen||mind.State=="Fall",motions.ManualBusy,motions.Busy,expressionPlayback.Manual,
   desktopEditing,WatchReportOffered,DesktopWaiting,DesktopChatVisible&&!desktopExpanded&&
   UnityEngine.Time.unscaledTime>=desktopReplyUntil&&UnityEngine.Time.time>=speechUntil);
 }
}
