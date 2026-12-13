using UnityEngine;

namespace Mori {
 public sealed partial class So1MateApp {
  const string MondayTitle="小剧场 · 我养你啊";
  const string MondayThought="唔……",MondayPitch="老老实实上班赚钱，很枯燥吧？",MondayOffer="要不……我帮你炒股吧！";
  const string MondayDoubleTake="啊？你在想什么？",MondayPunch="你不上班，我拿什么补仓啊？";
  const float OfferAt=2.91f,DoubleTakeAt=.59f,PunchAt=2.86f,GrinAt=2.27f;

  // The user supplies both lines. Bind them to the desktop scene, never guess by keywords.
  bool MondayInputOpen=>encore?.monday==true&&encore.queued==null&&
   (encore.part is EncorePart.Work or EncorePart.Pitch or EncorePart.Offer)&&nearScene?.retreat is not >=0;

  void MondayAnswer(EncoreScene e){
   e.available=float.PositiveInfinity;
   if(e.part==EncorePart.Work){e.part=EncorePart.Muse;return;}
   e.part=EncorePart.Confused;
   nearScene.depart=CloseNow-nearScene.started+PunchAt+GrinAt+1.33f;
  }

  void MondayPrelude(EncoreScene e,float t){
   bool wait=e.part==EncorePart.Work;
   if(!wait&&e.reply==null&&t>=.53f)EncoreLine(MondayThought);
   if(!wait&&t>=2.28f&&perched){
    e.hopping=true;e.seated=false;
    ReturnGround();
   }
   if(e.hopping)TickFall();
   if(!wait&&t>=2.49f&&mind.State!="Fall"&&Time.time>=landingUntil){
    e.hopping=false;
    if(!StartCloseUp(MondayPitch,e.owner)){
     ClearEncore();ShowChatLine("等我站稳再来吧。",e.title);return;
    }
    e.owner.goal="encore";
    RecordTurnEffect(e.owner,"visual","close_up","started","小跑到屏幕前。");
    e.part=EncorePart.Pitch;e.reply=null;e.since=nearScene.started;
    nearScene.pace=1.33f;
    nearScene.depart=nearScene.SpeechAt+OfferAt+50;
    return;
   }
   float side=feet.x>W*.5f?-1:1;
   float listen=wait?0:CloseEase(0,.39f,t);
   float ponder=wait?0:ClosePulse(t,.27f,.91f,1.58f);
   float idea=wait?0:CloseEase(1.49f,1.76f,t)*(1-CloseEase(2.04f,2.45f,t));
   float brace=wait?0:ClosePulse(t,1.94f,2.24f,2.51f);
   var pose=new ContactPose{blink=wait?0:ClosePulse(t,1.28f,1.41f,1.55f),
    face=idea>0?e.idea:e.ponder,weight=idea>0?idea:ponder*.88f,smile=.32f*idea};
   bool air=mind.State=="Fall";
   pet.Root.position=World(feet);
   pet.Animate(Time.time,perched?"Perch":air?"Fall":"Idle",
    new Vector2(side*(.6f*(1-listen)-.52f*ponder),.33f*ponder),1,false,0,
    nod:6*ponder-9*idea+7*brace,perchProgress:perched?Mathf.Clamp01((Time.time-seatStarted)/seatDuration):0,
    fallClearance:air?Mathf.Max(0,Ground()-feet.y):-1,headTilt:side*(13*ponder-6*idea),
    upperBodyTurn:side*(8*(1-listen)+4*ponder),contact:pose,seatSwing:wait?2:2*(1-listen));
  }

  void TickMondayClose(EncoreScene e,float t){
   void Speak(EncorePart next,string line){
    e.part=next;e.since=CloseNow;nearScene.line=line;EncoreLine(line);
   }
   if(e.part==EncorePart.Pitch&&nearScene.spoke&&t>=nearScene.SpeechAt+OfferAt){
    Speak(EncorePart.Offer,MondayOffer);
    e.available=CloseNow+1.85f;e.deadline=e.available+45;
    nearScene.depart=e.deadline-nearScene.started+.5f;
   }else if(e.part==EncorePart.Confused){
    if(e.reply==null&&t>=DoubleTakeAt){nearScene.line=MondayDoubleTake;EncoreLine(nearScene.line);}
    else if(t>=PunchAt)Speak(EncorePart.Punch,MondayPunch);
   }
  }

  float MondayVoice(float first)=>encore.part switch{
   EncorePart.Offer or EncorePart.Punch=>EncoreAge,
   EncorePart.Confused=>EncoreAge-DoubleTakeAt,_=>first
  };
  float MondayCaption(){
   float t=EncoreAge;
   return encore.part switch{
    EncorePart.Pitch=>1-CloseEase(OfferAt-.39f,OfferAt-.14f,t-nearScene.SpeechAt),
    EncorePart.Offer or EncorePart.Punch=>CloseEase(0,.19f,t),
    EncorePart.Confused=>encore.reply==null?0:CloseEase(DoubleTakeAt,DoubleTakeAt+.15f,t)*(1-CloseEase(PunchAt-.65f,PunchAt-.4f,t)),
    _=>0
   };
  }

  void MondayAct(EncoreScene e,float t,ref ContactPose face,ref PetBody.ScreenPose body,
    ref float gaze,ref float tilt,ref float pitch,float lean){
   float side=nearScene.side;
   if(e.part==EncorePart.Pitch){
    float hurry=ClosePulse(t,0,.61f,1.29f);
    body.bend+=hurry*7;body.lift*=1+.24f*hurry;
    pitch-=hurry*4;
    face.smile+=lean*.12f;
    return;
   }
   // Keep the hands planted while the eyes, chin and shoulders change the tone.
   float angle,look,dip;
   if(e.part==EncorePart.Offer){
    float wink=ClosePulse(t,.32f,.69f,1.18f),boast=ClosePulse(t,.03f,.76f,1.82f);
    face.face=e.wink;face.weight=wink*lean;
    face.smile=lean*(.23f+.18f*boast);
    angle=9-17*boast+1.6f*Mathf.Sin(t*1.86f);look=.12f-.25f*boast;
    dip=-5*boast;
   }else if(e.part==EncorePart.Confused){
    float blink=ClosePulse(t,.02f,.14f,.27f)+ClosePulse(t,.29f,.39f,.53f);
    float recoil=ClosePulse(t,.06f,.52f,1.38f);
    face.blink=blink*lean;face.smile=0;
    face.face=e.puzzled;face.weight=.56f*ClosePulse(t,.3f,.83f,2.39f)*lean;
    angle=9-22*CloseEase(.1f,.86f,t);look=.24f*recoil;
    body.bend-=3.2f*recoil*lean;dip=-5*recoil;
   }else{
    float nearer=CloseEase(0,.63f,t),nod=ClosePulse(t,.92f,1.24f,1.68f);
    float grin=CloseEase(GrinAt,GrinAt+.34f,t);
    float laugh=grin*Mathf.Sin((t-GrinAt)*14);
    face.face=e.smirk;face.weight=grin*lean;face.smile=grin*.2f*lean;
    angle=-13+17*nearer+6*grin;look=-.13f*grin;
    body.bend+=lean*(nearer*1.67f+laugh*1.22f);
    dip=-2*nearer+4.5f*nod+1.5f*laugh;
   }
   gaze=Mathf.Lerp(gaze,side*look,lean);
   tilt=Mathf.Lerp(tilt,side*angle,lean);
   pitch+=dip*lean;
  }

  void DrawMondaySpark(){
   float f=ClosePulse(EncoreAge,1.48f,1.74f,2.21f);
   if(f<=0)return;
   float side=feet.x>W*.5f?1:-1;
   float scale=pet.Root.localScale.y;
   var pos=new Vector2(feet.x+side*66*scale,feet.y-(perched?184:244)*scale-9*f);
   var before=GUI.matrix;
   for(int i=0;i<2;i++){
    var p=pos+new Vector2(i*side*13,17*i);
    GUI.matrix=before*Matrix4x4.TRS(p,Quaternion.Euler(0,0,12*side),Vector3.one);
    float r=f*(i==0?13:7);
    for(int j=0;j<2;j++){
     float w=j==0?2.8f:1.5f;
     var c=j==0?new Color(.96f,.49f,.04f,f):new Color(1,.98f,.65f,f);
     GUI.DrawTexture(new Rect(-r,-w,2*r,2*w),white,ScaleMode.StretchToFill,true,0,c,0,w);
     GUI.DrawTexture(new Rect(-w,-r,2*w,2*r),white,ScaleMode.StretchToFill,true,0,c,0,w);
    }
   }
   GUI.matrix=before;
  }
 }
}
