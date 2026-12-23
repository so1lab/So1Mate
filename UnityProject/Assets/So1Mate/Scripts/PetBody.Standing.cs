using UnityEngine;

namespace Mori {
 public sealed partial class So1MateApp {
  // A standing pose never claims a task, emits speech or changes the desktop position.
  // It yields to real attention targets and to the same locks as touch reactions.
  PetBody.StandingFrame QuietStance(string pose,bool watch,Vector2 gaze){
   bool free=pose=="Idle"&&mind.Autonomous&&CanShowContact&&!PresenceBlocked&&!LifeEngaged&&
    !watch&&!placedHigh&&!perched&&!ListeningNow&&speechPlayer?.Busy!=true&&
    !expressionPlayback.Mouth.Active&&expressionPlayback.ActiveId==null&&
    !PointVisible&&!handGrip&&!handNear&&guidance==null&&Time.time>=pointAtUntil&&
    dailyId==0&&contactBeat==null&&living==null&&activity==null&&!MusicSwayAllowed&&
    !motions.Blending&&Mathf.Abs(dialogueAttention)<.03f&&seatedGesture==SeatedGesture.None;
   var mood=Feeling;
   var frame=pet.Standing.Sample(free,PointerClose,lookTarget!=null,gaze,
    mood?.fatigue??.3f,mood?.pleasure??.5f,feelingBlend);
   // A relaxed base stance remains available even when larger autonomous beats are off.
   // A spoken beat can use only eyes or head. Physical arm cues are gated in TuckHands.
   frame.pockets=pose=="Idle"&&mind.State=="Idle"&&!placedHigh&&!perched&&!dragging&&!Flicking&&
    !imitating&&!handGrip&&nearScene==null&&!SocialGaze&&!MaidPerformanceActive&&!ComplaintPoseActive&&
    !PointVisible&&guidance==null&&seatedGesture==SeatedGesture.None&&dailyId==0&&
    living==null&&activity==null&&!MusicSwayAllowed&&!motions.Busy;
   // Keep the gaze, blink and weight shifts. The hoodie takes precedence
   // over incidental sleeve and palm beats, not over requested performances.
   if(frame.pockets&&pet.HasHoodie)frame.cuff=frame.palm=0;
   return frame;
  }
 }

 public sealed partial class PetBody {
  internal readonly StandingRhythm Standing=new StandingRhythm();
  ApproachLeg standLeft,standRight;

  internal struct StandingFrame {
   internal bool pockets;
   internal float weight,shift,pitch,tilt,turn,lean,roll,blink,smile,tail,elbows,cuff,palm,side;
   internal Vector2 look,eyes;
   internal float attention;
  }

  // Local posture variation is sampled per avatar. A glance leads the head;
  // weight and sleeves follow it, then settle at slightly different times.
  internal sealed class StandingRhythm {
   enum Beat { Rest, Glance, Sleeves, Palm, Loosen, Listen }
   readonly System.Random rng=new System.Random();
   float Range(float low,float high)=>Mathf.Lerp(low,high,(float)rng.NextDouble());
   int lastFrame=-2;
   float enabledFor,age,span,pause,side,scale,high,nearWeight,breathing;
   float settled,nearAge;
   Vector2 anchor;
   float blinkIn,blinkAge=1,blinkDuration=.16f;
   bool second;
   Beat beat,previous;
   internal bool ReviewAll;
   int reviewIndex;
   internal string Current=>enabledFor==0?"Yield":nearWeight>.5f?"Near":age>=span?"Rest":beat.ToString();
   static float Rise(float t,float a,float b)=>Mathf.SmoothStep(0,1,Mathf.InverseLerp(a,b,t));
   static float Arc(float t,float a,float b,float c,float d)=>Rise(t,a,b)*(1-Rise(t,c,d));
   void Pick(float fatigue,float pleasure,float upset){
    if(beat!=Beat.Rest)previous=beat;
    float roll=Range(0,1);
    Beat next=roll<.26f?Beat.Glance:roll<.46f?Beat.Sleeves:roll<.62f?Beat.Palm:
     roll<.77f?Beat.Loosen:Beat.Listen;
    if(pleasure>.7f&&rng.Next(5)==0)next=Beat.Listen;
    if(fatigue>.62f&&Range(0,1)<.46f)next=Beat.Loosen;
    if(upset>.28f)next=Range(0,1)<.6f?Beat.Glance:Beat.Sleeves;
    if(next==previous)next=previous==Beat.Glance?Beat.Listen:Beat.Glance;
    if(ReviewAll)next=(Beat)(1+reviewIndex++%5);
    beat=next;age=0;
    side=side==0||rng.Next(4)==0?(rng.Next(2)==0?-1:1):-side;
    scale=Range(.82f,1.04f)*Mathf.Lerp(1,.83f,fatigue);
    high=Range(.08f,.43f);
    span=beat switch{
     Beat.Palm=>Range(2.9f,3.85f),Beat.Loosen=>Range(2.5f,3.3f),
     Beat.Sleeves=>Range(3.2f,4.6f),_=>Range(3.4f,5.1f)
    };
    pause=Range(1.1f,2.8f)+fatigue*.65f;
    if(rng.Next(5)==0)pause+=Range(1.2f,2.5f);
    if(ReviewAll){span=3.55f;pause=1;scale=.97f;}
    if(blinkIn<.65f)blinkIn=Range(.02f,.12f);
   }

   internal StandingFrame Sample(bool free,bool near,bool directed,Vector2 gaze,float tired,float pleasure,float upset){
    float dt=Mathf.Min(.1f,Time.deltaTime);
    bool gap=Time.frameCount!=lastFrame+1;lastFrame=Time.frameCount;
    // Only a new approach or meaningful pointer movement gets a full look.
    if(!near||gap||(anchor-gaze).sqrMagnitude>.036f){nearAge=0;anchor=gaze;}
    else nearAge+=dt;
    if(!free||gap){
     enabledFor=nearWeight=settled=0;beat=Beat.Rest;age=span=0;
     blinkAge=1;second=false;
     return default;
    }
    if(enabledFor==0){pause=Range(.6f,1.45f);blinkIn=Range(.65f,2.4f);}
    enabledFor+=dt;age+=dt;
    bool notice=near&&nearAge<1.75f&&!directed;
    if(age>span+pause&&!notice)Pick(tired,pleasure,upset);
    breathing+=dt*(1.53f+.19f*Mathf.Sin(enabledFor*.61f)-.19f*tired);
    nearWeight=Mathf.MoveTowards(nearWeight,notice?1:0,dt*(notice?3.7f:2.2f));
    float attend=Rise(nearWeight,0,1);
    blinkIn-=dt;blinkAge+=dt;
    if(blinkIn<=0){
     blinkAge=0;blinkDuration=Range(.155f,.22f)+tired*.045f;
     second=!second&&rng.Next(7)==0;
     blinkIn=second?Range(.31f,.45f):Range(2.5f,5.4f);
    }
    float weight=Rise(enabledFor,0,.42f);
    float u=span>0?age/span:1;
    float body=Arc(u,.07f,.31f,.69f,1)*scale;
    float head=Arc(u,.035f,.19f,.62f,.88f)*scale;
    float eyes=Arc(u,0,.055f,.58f,.75f);
    float arm=Arc(u,.12f,.34f,.67f,.92f)*scale*(1-.65f*attend);
    float breath=Mathf.Sin(breathing);
    // Stay on the supporting leg between beats instead of always returning to attention.
    float transfer=Rise(u,.04f,.48f);
    settled=Mathf.Lerp(settled,side,1-Mathf.Exp(-dt*transfer*3.6f));
    float tilt=body*side;
    var f=new StandingFrame{
     weight=weight,side=side,shift=tilt*.098f,roll=-tilt*2.1f,
     tilt=side*head*5.8f,pitch=breath*.7f,lean=body*2.4f+breath*.8f,
     turn=-tilt*5,elbows=.022f*breath,tail=-tilt*9f,
     blink=Arc(blinkAge/blinkDuration,0,.38f,.47f,1),
     attention=eyes, look=new Vector2(side*.57f,high),
     smile=head*.095f,eyes=Vector2.zero
    };
    switch(beat){
     case Beat.Sleeves:
      f.cuff=arm;f.look=new Vector2(-side*.14f,-.57f);f.pitch+=head*7;
      f.tilt*=.55f;f.turn*=.47f;f.shift*=.72f;break;
     case Beat.Palm:
      f.palm=arm;f.look=new Vector2(side*.44f,-.45f);
      f.pitch+=head*6;f.lean+=body*1.7f;f.tilt*=-.9f;break;
     case Beat.Loosen:
      f.elbows+=arm*.66f;f.pitch-=head*5;f.lean-=body*6;
      f.look=new Vector2(side*.18f,.29f);f.shift*=.4f;f.tilt*=.35f;
      f.blink=Mathf.Max(f.blink,Arc(u,.29f,.36f,.48f,.58f));break;
     case Beat.Listen:
      f.tilt*=1.8f;f.look=new Vector2(side*.16f,.05f);f.turn*=.5f;
      f.lean+=body*3.2f;f.smile*=1.7f;break;
    }
    f.shift=f.shift*.72f+.039f*settled;
    f.tilt+=settled*1.9f;
    f.roll-=settled*.85f;
    if(directed){f.attention=0;f.turn*=.3f;f.pitch=breath*.7f;}
    f.eyes=f.look*eyes*(.77f-.52f*head);
    if(directed)f.eyes=Vector2.zero;
    f.look=Vector2.Lerp(f.look,Vector2.ClampMagnitude(gaze,1),attend);
    f.attention=Mathf.Max(f.attention,attend);
    if(!directed)f.eyes=Vector2.Lerp(f.eyes,gaze*.38f,attend);
    f.tilt=Mathf.Lerp(f.tilt,Mathf.Clamp(gaze.x*14,-7,7),attend);
    f.lean+=attend*4;
    f.smile=(f.smile+.13f*attend)*Mathf.Clamp01(pleasure+.52f)*(1-Mathf.Clamp01(upset*3));
    return f;
   }
  }

  void EaseSleeves(StandingFrame f,float handSide,ref Vector3 upper,ref Vector3 lower){
   float sideSign=handSide*Mathf.Sign(model.right.x);
   float relaxed=Mathf.Clamp01(.44f-f.shift*sideSign*5);
   float ease=f.elbows+f.shift*sideSign*.53f;
   lower.x-=handSide*relaxed*f.weight*.33f;
   lower.z+=relaxed*f.weight*.34f;
   upper.x+=handSide*ease*f.weight;
   upper.z-=ease*f.weight*.38f;
   lower.z+=ease*f.weight*.42f;
   float both=f.cuff*f.weight*(sideSign==f.side?1:.84f);
   upper=Vector3.Lerp(upper,new Vector3(handSide*.29f,-.79f,.50f),both);
   lower=Vector3.Lerp(lower,new Vector3(-handSide*.86f,-.22f,.76f),both);
   if(sideSign==f.side){
    float hand=f.palm*f.weight;
    upper=Vector3.Lerp(upper,new Vector3(handSide*.52f,-.84f,.54f),hand);
    lower=Vector3.Lerp(lower,new Vector3(-handSide*.46f,.66f,.69f),hand);
   }
  }
  static void EaseFingers(HandRig hand,StandingFrame f){
   if(hand==null)return;
   RelaxHand(hand,f.weight*(.29f+.15f*f.cuff-.12f*f.palm));
   // ApplyHand will return these joints to neutral when another pose takes over.
   hand.active=true;
  }
  void SettleStance(float weight){
   Vector3 forward=model.forward;
   Vector3 left=standLeft.Goal(facing,forward,0,0),right=standRight.Goal(facing,forward,0,0);
   float scale=facing.lossyScale.y;
   float drop=Mathf.Max(standLeft.Drop(left,scale),standRight.Drop(right,scale));
   hips.position-=Vector3.up*(drop*weight);
   standLeft.Solve(facing,left,forward,0,weight);
   standRight.Solve(facing,right,forward,0,weight);
  }
 }
}
