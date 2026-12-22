using UnityEngine;
using B=UnityEngine.HumanBodyBones;
using static Mori.BeatCurve;

namespace Mori {
 // Changes are made to the live retargeted body. Keep ingress/egress from the rest clip.
 internal sealed partial class DesktopKinetics {
  bool daydream,flutter;
  internal void Drift(){daydream=enabled=true;}
  internal bool Musing=>enabled&&daydream&&clip!=null&&clip.normalizedTime is >.31f and <.68f;
  internal bool Paddling=>enabled&&flutter&&clip!=null&&clip.normalizedTime is >.28f and <.73f&&listen<.3f;
  void Daydream(float t){
   // Align each heel with the floor even for a long-legged rig. Keep the ankles
   // away from the support hand and raise the knees instead of raising the pelvis.
   float plant=Hold(t,.105f,.256f,.704f,.874f);
   if(plant>0){
    var dir=transform.forward;
    var lateral=transform.right*sign;
    void Fold(PetBody.ApproachLeg leg,float which){
     float length=leg.Span*root.lossyScale.y;
     var target=hip.position+length*(dir*(.695f+.045f*which)+lateral*(.122f*which-.20f));
     target.y=root.position.y+root.lossyScale.y*.146f;
     var saved=leg.ankle.rotation;
     leg.Solve(basis,target,Vector3.up+dir*.19f,0,plant);
     var neutral=Quaternion.AngleAxis(-52,Vector3.Cross(Vector3.up,dir))*basis.rotation*leg.RestFoot;
     leg.ankle.rotation=Quaternion.Slerp(saved,neutral,plant);
    }
    Fold(left,1);Fold(right,-1);
   }
   float settle=Hold(t,.19f,.325f,.657f,.796f);
   if(settle<=0)return;
   var up=Vector3.up;
   var fore=transform.forward;
   var support=transform.right*sign;
   float size=root.lossyScale.y;
   float thought=Hold(t,.27f,.401f,.59f,.732f);
   float turn=Hold(t,.44f,.573f,.64f,.768f);
   Turn(B.Spine,-7*settle,7*sign*settle,-sign*9*settle);
   Turn(B.Head,-9*thought,(19*thought-30*turn)*sign,sign*16*thought);
   var upper=Bone(B.LeftUpperArm);var lower=Bone(B.LeftLowerArm);var hand=Bone(B.LeftHand);
   var anchor=hip.position+size*(support*.50f-fore*.22f);
   anchor.y=root.position.y+.093f*size;
   PetBody.ReachHand(upper,lower,hand,anchor,up,support,settle);
   if(palmL!=null)hand.rotation=Quaternion.Slerp(hand.rotation,
     Quaternion.LookRotation(Vector3.down,(support-fore*.25f).normalized)*Quaternion.Inverse(palmL.frame),settle);
   var a=Bone(B.RightUpperArm);var b=Bone(B.RightLowerArm);var r=Bone(B.RightHand);
   var head=Bone(B.Head);
   float span=Vector3.Distance(a.position,b.position)+Vector3.Distance(b.position,r.position);
   var cheek=head.position+span*(-support*.39f+fore*.32f-up*(.082f+.088f*fit.Weight));
   var knee=Bone(B.RightLowerLeg).position;
   PetBody.ReachHand(a,b,r,cheek,up,(knee-a.position).normalized-support*.47f,thought);
   if(palmR!=null)r.rotation=Quaternion.Slerp(r.rotation,Quaternion.LookRotation((support-fore*.5f).normalized,up)*Quaternion.Inverse(palmR.frame),thought);
   PetBody.RelaxHand(palmR,.38f*thought);
  }

  // Alternating knee flexion, a short double kick and a rest, all within the prone section.
  static float Scull(float t,bool left){
   float q=left?0:.077f;
   float f=t-q;
   return Hold(f,.237f,.291f,.315f,.394f)+.88f*Hold(f,.389f,.452f,.47f,.558f)
     +.83f*Hold(t,.582f+q*.39f,.661f,.681f,.758f);
  }
  void ProneGlance(float t,Vector3 forward){
   float up=Hold(t,.28f,.37f,.415f,.53f);
   float lean=Hold(t,.467f,.56f,.637f,.74f);
   float tilt=Hold(t,.225f,.36f,.46f,.61f);
   Turn(B.Head,-8*up+8*lean,19*tilt-13*lean,-11*tilt+13*lean);
   if(lean<=0)return;
   // Bring a palm to the chin; the other forearm remains on the support plane.
   var b=Bone(B.RightLowerArm);var h=Bone(B.RightHand);
   float radius=Vector3.Distance(b.position,h.position);
   var toward=Bone(B.Head).position+radius*(forward*.65f+Vector3.down*.01f)-b.position;
   if(toward.sqrMagnitude<.0001f)return;
   b.rotation=Quaternion.Slerp(b.rotation,Quaternion.FromToRotation(h.position-b.position,toward)*b.rotation,lean);
   if(palmR!=null)h.rotation=Quaternion.Slerp(h.rotation,Quaternion.LookRotation(-forward,Vector3.up)*Quaternion.Inverse(palmR.frame),lean);
  }
 }

 public sealed partial class So1MateApp {
  float balanceAfter,edgeDrift;
  void SenseLedge(float dx){
   // Reject single-pixel jitter. Integrate signed motion so oscillation cancels.
   if(!SafeDaily||dailyId!=0||QuietCompany||TaskBusy||DesktopEngaged||!CanUseSeatedGesture||
      Time.time<balanceAfter||Time.time<seatStarted+seatDuration+.12f||seatedGesture!=SeatedGesture.None||
      session.WaitingForReply||Voicing(currentResponse)||Time.time<dialogueNodUntil){
    edgeDrift=0;return;
   }
   edgeDrift=Mathf.Exp(-7.5f*Time.deltaTime)*edgeDrift+dx;
   if(Mathf.Abs(edgeDrift)<24)return;
   if(StartDaily(31,null,null,Mathf.Sign(edgeDrift)))balanceAfter=Time.time+7;
   edgeDrift=0;
  }
  void PlayfulStyle(DailyPose p,ref Vector2 gaze,ref float nod,ref ContactPose face,ref PetBody.ScreenPose body){
   float t=p.phase,w=p.weight;
   if(p.id==-31){
    float sway=PlayBeat.Sway(t)*p.side;
    float dip=Hold(t,.025f,.19f,.34f,.65f);
    body.twist+=sway*15;body.bend+=9*dip;body.turn-=sway*8;
    nod+=8*dip;face.lean-=sway*11;
    face.blink=Mathf.Max(face.blink,Hold(t,.09f,.14f,.16f,.212f));
    face.smile+=.34f*Hold(t,.61f,.75f,.85f,1);
    var look=new Vector2(-.72f*sway,-dip*.84f);
    gaze=Vector2.Lerp(gaze,look,w);body.eyes=look*w;return;
   }
   float beat=PlayBeat.Count(t),bounce=PlayBeat.Bounce(beat),shift=PlayBeat.Shift(beat);
   float glint=Hold(t,.737f,.79f,.83f,.88f);
   body.bend+=w*(3+4*bounce);body.turn+=13*shift;body.twist+=11*shift;
   face.lean-=8*shift;nod+=w*(bounce*5-2);
   face.smile+=.82f*w;face.blink=Mathf.Max(face.blink,.87f*glint);
   var focus=new Vector2(-.51f*shift,.21f*glint);
   gaze=Vector2.Lerp(gaze,focus,w);body.eyes=focus*w;
  }
 }
 internal static class PlayBeat {
  internal static float Sway(float t)=>Hold(t,.02f,.18f,.21f,.45f)-.63f*Hold(t,.31f,.47f,.51f,.7f)+.19f*Hold(t,.62f,.73f,.75f,.94f);
  internal static float Count(float t)=>Mathf.Clamp((t-.06f)*9.1f,0,8);
  internal static float Bounce(float b)=>Mathf.Pow(Mathf.Sin(Mathf.PI*b),2);
  internal static float Shift(float b)=>Mathf.Sin(b*Mathf.PI*.5f);
  // The free foot steps out, taps, then closes before the weight moves to the other side.
  internal static float Tap(float b)=>Hold(b,0,.79f,1.26f,1.94f);
 }
 public sealed partial class PetBody {
  Vector3 DanceOffset(DailyPose p){
   float b=PlayBeat.Count(p.phase);
   float x=PlayBeat.Shift(b);
   float crouch=.026f+.073f*PlayBeat.Bounce(b);
   return hips.parent.InverseTransformVector(new Vector3(.095f*x,-crouch,0)*p.weight*Root.lossyScale.y);
  }
  void PlayfulAxes(DailyPose p,ref Vector3 a,ref Vector3 b,ref Vector3 c,ref Vector3 d){
   float t=p.phase;
   if(p.id==-31){
    float sway=PlayBeat.Sway(t)*p.side;
    float spread=Hold(t,.015f,.19f,.51f,.92f);
    float y=sway*Mathf.Sign(model.right.x)*leftSide;
    a=Vector3.Slerp(a,new Vector3(leftSide,-.2f+.47f*y,.32f),spread);
    b=Vector3.Slerp(b,new Vector3(leftSide,.07f+.33f*y,.38f),spread);
    c=Vector3.Slerp(c,new Vector3(-leftSide,-.24f-.47f*y,.32f),spread);
    d=Vector3.Slerp(d,new Vector3(-leftSide,.18f-.33f*y,.39f),spread);return;
   }
   float beat=PlayBeat.Count(t);
   void Arm(ref Vector3 upper,ref Vector3 lower,float side){
    float screen=side*Mathf.Sign(model.right.x);
    float hit=Mathf.Max(0,PlayBeat.Shift(beat)*screen);
    float across=Hold(beat,3.04f,3.76f,4.08f,4.74f);
    float finish=Hold(beat,6.31f,7,7.41f,8);
    float flip=Hold(beat,1.8f,2.5f,3.22f,3.72f)+Hold(beat,4.6f,5.1f,5.5f,6.1f);
    Vector3 u=new Vector3(side*.54f,-.82f,.34f);
    Vector3 l=new Vector3(-side*.42f,.87f,.52f);
    u=Vector3.Slerp(u,new Vector3(side,.14f,.22f),hit);
    l=Vector3.Slerp(l,new Vector3(side*.85f,.5f-flip*.68f,.43f),hit);
    u=Vector3.Slerp(u,new Vector3(.08f*side,-.57f,.83f),across);
    l=Vector3.Slerp(l,new Vector3(-side,.34f+.21f*screen,.24f),across);
    u=Vector3.Slerp(u,new Vector3(side,screen*.63f,.24f),finish);
    l=Vector3.Slerp(l,new Vector3(side*.72f,screen,.32f),finish);
    upper=Vector3.Slerp(upper,u,p.weight);lower=Vector3.Slerp(lower,l,p.weight);
   }
   Arm(ref a,ref b,leftSide);Arm(ref c,ref d,-leftSide);
  }
  void PlayfulFinish(DailyPose p){
   float t=p.phase,w=p.weight;
   if(p.id==-31)return;
   float beat=PlayBeat.Count(t),size=Root.lossyScale.y;
   var fwd=model.forward;
   Vector3 Goal(PetBody.ApproachLeg leg,float side){
    float b=Mathf.Repeat(beat+(side>0?2:0),4);
    float open=PlayBeat.Tap(b);
    float lift=PlayBeat.Bounce(b)*Hold(b,0,.29f,1.76f,2);
    return leg.Goal(Root,fwd,.066f*open,.32f*lift)+Vector3.right*(side*size*.158f*open);
   }
   float sign=leftSide*Mathf.Sign(model.right.x);
   var l=Goal(approachLeft,sign);var r=Goal(approachRight,-sign);
   float drop=Mathf.Max(approachLeft.Drop(l,size),approachRight.Drop(r,size));
   hips.position-=Vector3.up*(drop*w);
   approachLeft.Solve(Root,l,fwd,0,w);approachRight.Solve(Root,r,fwd,0,w);
  }
 }
}

