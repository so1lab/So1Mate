using UnityEngine;
using System.Collections.Generic;

namespace Mori {
 // The normal rig is separate from the clip playback rig. Apply the carry
 // constraint after FastSpringBoneService (11010), before skinning.
 [DefaultExecutionOrder(11013)]
 internal sealed class LiftTailDriver : MonoBehaviour {
  CompanionTail tail;
  IReadOnlyList<Transform> chain;
  float[] freeLimits;
  bool forked;
  Quaternion[] neutral,filtered;
  float[] limits;
  Vector3 restAxis;
  float weight,releaseAfter;
  int lastHeld=-1,lastSeated=-1;
  float seated,curve,sway,lag;
  internal void CarryBend(float amount,float bodySwing,float drag){
   curve=amount;sway=bodySwing;
   lag=Mathf.Lerp(lag,Mathf.Clamp(drag,-1,1),1-Mathf.Exp(-Time.deltaTime*8));
  }
  internal void SupportSeat(float amount){
   lastSeated=Time.frameCount;seated=amount;enabled=true;
  }

  internal void Bind(CompanionTail rig) {
   tail=rig;
   // Use the same ancestry as motion playback. VRM spring joints can omit
   // the two connector bones at a fork even when their children are simulated.
   chain=rig.Chain;
   freeLimits=new float[chain.Count];
   neutral=new Quaternion[chain.Count];
   filtered=new Quaternion[chain.Count];
   limits=new float[chain.Count];
   // The runtime springs have been restored to their authored pose.
   for(int i=0;i<chain.Count;i++){
    var bone=chain[i];
    filtered[i]=neutral[i]=bone.localRotation;
    bool fin=rig.IsBranch(bone);
    forked|=fin;
    int depth=0;
    for(var p=bone.parent;p!=tail.Pivot;p=p.parent)depth++;
    limits[i]=fin?2.5f:Mathf.Min(5f,1.1f+depth*.55f);
    freeLimits[i]=fin?5f:Mathf.Min(18f,10f+depth*1.7f);
   }
   restAxis=tail.Pivot.InverseTransformPoint(tail.Tip.position).normalized;
   if(restAxis.sqrMagnitude<.5f)restAxis=tail.RestDirection;
   enabled=forked;
  }

  internal Quaternion CarryDirection(Vector3 worldDirection){
   lastHeld=Time.frameCount;
   releaseAfter=Time.time+.10f;
   enabled=true;
   var aim=Quaternion.FromToRotation(restAxis,tail.Pivot.parent.InverseTransformDirection(worldDirection));
   // Compensate the body's quarter turn as it hangs face down. Otherwise
   // the broad fin presents its thin edge, then snaps around on release.
   return forked?aim*Quaternion.AngleAxis(70f,restAxis):aim;
  }

  internal void ContinueFall(){
   // Releasing the mouse starts free fall, not idle. Let the landing
   // impulse pass before giving the solver full control again.
   if(weight>0)releaseAfter=Time.time+.14f;
  }

  void LateUpdate(){
   bool held=lastHeld==Time.frameCount;
   float dt=Mathf.Min(.065f,Time.deltaTime);
   if(held)weight=Mathf.MoveTowards(weight,1,dt/.21f);
   else if(Time.time>=releaseAfter)weight=Mathf.MoveTowards(weight,0,dt/.63f);
   if(lastSeated!=Time.frameCount)seated=Mathf.MoveTowards(seated,0,dt/.24f);
   if(!forked&&weight<=0&&seated<=0){enabled=false;return;}
   float mix=Mathf.SmoothStep(0,1,Mathf.Max(weight,seated));
   float follow=1-Mathf.Exp(-dt*15);
   for(int i=0;i<chain.Count;i++){
    if(limits[i]<=0)continue;
    var joint=chain[i];
    Quaternion raw=joint.localRotation;
    // Leave progressively more spring travel toward the fin. Never feed
    // the previous corrected pose back as the animation's new bind pose.
    // Do not crossfade back to a spinning simulation on release. Relax the
    // allowed bend continuously while preserving the fork's authored spread.
    float limit=forked?Mathf.Lerp(freeLimits[i],limits[i],mix):limits[i];
    var bent=Quaternion.RotateTowards(neutral[i],raw,limit);
    filtered[i]=Quaternion.Slerp(filtered[i],bent,follow);
    joint.localRotation=forked?filtered[i]:Quaternion.Slerp(raw,filtered[i],mix);
   }
   if(!held){
    curve=Mathf.MoveTowards(curve,0,dt/.22f);
    lag=Mathf.MoveTowards(lag,0,dt*5);
   }
   if(forked&&curve>0)tail.HangFromBack(Mathf.SmoothStep(0,1,curve),sway,lag);
  }
 }
}
