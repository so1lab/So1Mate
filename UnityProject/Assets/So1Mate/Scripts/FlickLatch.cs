using System;

namespace Mori {
 // Distances are fingertip gaps divided by palm span. No absolute screen
 // coordinate participates in the snap: translating the hand is harmless.
 internal sealed class FlickLatch {
  internal enum Result { Tracking, Cancel, Fire }
  internal bool Active {get;private set;}
  float started,nearAt,lastAt,lastGap,baseGap,baseIndex,peakAt,peakGap;
  bool confirming,quick;
  internal float Touch=.37f,Release=.66f;
  internal void Reset(){Active=false;confirming=false;}
  internal void Arm(float now,float middle,float index,bool early=false){
   quick=early;
   started=nearAt=lastAt=now;
   lastGap=baseGap=middle;baseIndex=index;
   Active=true;confirming=false;
  }
  internal bool Expired(float now){
   return now-started>3.5f||now-lastAt>.205f||now-nearAt>.46f;
  }
  internal Result Step(float now,float middle,float index,bool ambiguous){
   if(!Active||Expired(now)||ambiguous||index<=.35f||
      !(middle>=0&&middle<4&&index<5))return Result.Cancel;
   lastAt=now;
   float before=lastGap;lastGap=middle;
   if(quick&&now-started>.23f)return Result.Cancel;
   if(!quick&&middle<.49f&&index>middle+.065f){
    // A partly opening finger is still inside the release hysteresis band.
    // Do not replace the contact baseline with this intermediate sample.
    confirming=false;
    if(middle<Touch){nearAt=now;baseGap=middle;baseIndex=index;}
    return Result.Tracking;
   }
   // Require a fast rise followed by another separated frame. A single
   // misplaced fingertip or a slow uncurl should never release the latch.
   if(confirming){
    if(now-peakAt<=.145f&&middle>=Math.Max(.59f,peakGap*.69f)&&
       middle-baseGap>.30f&&index>.40f)return Result.Fire;
    confirming=false;
   }
   if(now-nearAt<=.165f&&middle>=(quick ? Math.Max(.72f,Release) : Release)&&middle-baseGap>(quick ? .46f : .39f)&&
      (!quick||middle-baseGap>1.25f*(index-baseIndex))&&
      middle-before>.10f&&index>.40f&&middle-baseGap>.45f*(index-baseIndex)){
    confirming=true;peakAt=now;peakGap=middle;
   }
   return Result.Tracking;
  }
 }
}
