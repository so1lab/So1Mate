using System;
namespace Mori {
 // All distances use palm spans. The target and the identity of the hand
 // are checked by the host. A disappearance can never count as a release.
 internal sealed class FlickLatch {
  internal enum Result { Tracking, Cancel, Fire }
  internal bool Active {get;private set;}
  internal string Reason {get;private set;}
  internal float Touch=.37f,Release=.66f;
  float started,lastAt,nearAt,lastGap,baseGap,baseIndex,peakAt,peakGap,uncertainAt;
  bool confirming,quick;
  internal void Reset(){Active=confirming=quick=false;Reason=null;uncertainAt=-1;}
  internal void Arm(float now,float middle,float index,bool early=false){
   Reset();Active=true;quick=early;
   started=lastAt=nearAt=now;
   lastGap=baseGap=middle;baseIndex=index;
  }
  internal string Expiry(float now){
   if(!Active)return null;
   if(now-lastAt>(quick?.16f:.43f))return "手部遮挡过久";
   if(now-started>(quick?.23f:6f))return "蓄力超时";
   if(uncertainAt>=0&&now-uncertainAt>.13f)return "食指与拇指捏合";
   if(now-nearAt>.58f)return "未检测到快速弹开";
   return null;
  }
  internal bool Expired(float now)=>Expiry(now)!=null;
  internal bool Obscured(float now)=>Active&&now-lastAt>.115f;
  Result Cancel(string why){Reason=why;return Result.Cancel;}
  internal Result Step(float now,float middle,float index,bool ambiguous){
   if(!Active)return Cancel("未锁定");
   var why=Expiry(now);if(why!=null)return Cancel(why);
   if(!(middle>=0&&middle<4&&index>=0&&index<5))return Cancel("关键点异常");
   float dt=now-lastAt;lastAt=now;
   bool uncertain=ambiguous||index<=.35f;
   if(uncertain){
    if(uncertainAt<0)uncertainAt=now;
    confirming=false;
    return Result.Tracking;
   }
   // Reacquire in a folded pose. Do not turn motion across missing samples
   // or an index pinch into a high velocity impulse.
   if(dt>.16f||uncertainAt>=0){
    uncertainAt=-1;confirming=false;
    if(middle>Touch+.17f||index<middle+.07f)return Cancel("恢复追踪时手指已松开");
    nearAt=now;lastGap=baseGap=middle;baseIndex=index;
    return Result.Tracking;
   }
   float before=lastGap;lastGap=middle;
   if(confirming){
    confirming=false;
    if(now-peakAt<=.15f&&middle>=Math.Max(.59f,peakGap*.69f)&&
       middle-baseGap>.30f&&index>.40f)return Result.Fire;
   }
   float travel=middle-baseGap;
   float delta=middle-before;
   float speed=delta/Math.Max(.012f,dt);
   float age=now-nearAt;
   if(age<=.18f&&middle>=(quick?Math.Max(.72f,Release):Release)&&
      travel>(quick?.46f:.32f)&&index>.40f&&delta>.065f&&
      (speed>2.6f||travel/Math.Max(.02f,age)>3.4f)&&
      travel>(quick?1.25f:.60f)*(index-baseIndex)){
    confirming=true;peakAt=now;peakGap=middle;
    return Result.Tracking;
   }
   // A wider hold band than the initial touch avoids losing a side-on
   // pinch. Keep the last close sample through the first release frames.
   if(!quick&&middle<=Math.Min(.55f,Touch+.16f)&&index>middle+.07f&&
      (middle<=Touch||delta<.085f)){
    nearAt=now;baseGap=middle;baseIndex=index;
   }
   return Result.Tracking;
  }
 }
}
