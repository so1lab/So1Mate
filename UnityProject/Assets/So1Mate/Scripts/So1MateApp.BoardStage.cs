using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
namespace Mori {
 public sealed partial class So1MateApp {
  // One physical timeline per round. Worker threads can only deposit a revision-bound preview.
  sealed class BoardPreview {
   public string round,beat,think;
   public int revision,glance,other,risk;
   public int[] marks;
  }
  sealed class BoardStage {
   public volatile BoardPreview pending;
   public BoardPreview preview;
   public HashSet<int> marked=new HashSet<int>();
   public int mark,aim=-1;
   public float stepAt,hit=-10,decided,readyAt,extend,ponder,thrust,cheer,back;
   public bool thud;
   public float poseAt=-1;
   public string mode;
   public Vector2 cursor,eyes;
  }
  AudioSource arcadeAudio;
  AudioClip tapSound,blastSound,zipSound;
  static AudioClip LoadCue(string name){
   var path=Path.Combine(Application.streamingAssetsPath,"MoriExtensions","mines-"+name+".pcm");
   try{
    var info=new FileInfo(path);
    if(!info.Exists||info.Length<2||info.Length>96000||info.Length%2!=0)return null;
    byte[] pcm=File.ReadAllBytes(path);
    var samples=new float[pcm.Length/2];
    for(int i=0;i<samples.Length;i++)samples[i]=BitConverter.ToInt16(pcm,2*i)/32768f;
    var clip=AudioClip.Create(name,samples.Length,1,48000,false);clip.SetData(samples,0);return clip;
   }catch(IOException){return null;}catch(UnauthorizedAccessException){return null;}
  }
  void PrepareArcadeSound(){
   if(arcadeAudio!=null)return;
   arcadeAudio=gameObject.AddComponent<AudioSource>();arcadeAudio.playOnAwake=false;arcadeAudio.spatialBlend=0;
   tapSound=LoadCue("Tap");blastSound=LoadCue("Blast");zipSound=LoadCue("Zip");
  }
  void PlayCue(AudioClip clip,float volume,float pitch){
   if(!clip||!arcadeAudio||!MaySpeak||mind.Quiet||QuietCompany||speechPlayer?.options.speechEnabled!=true)return;
   arcadeAudio.pitch=pitch;
   arcadeAudio.PlayOneShot(clip,volume*Mathf.Clamp(speechPlayer.options.speechVolume/50f,0,1.25f));
  }
  string ArcadeFace(string cue)=>pet.Expressions.SceneFace(cue switch{
   string id when id.Length<64&&(id.StartsWith("blend:")||id.StartsWith("custom:"))=>id,
   "puzzled"=>ContactFace("puzzled"),"eager"=>"custom:满眼期待","sweat"=>"custom:心虚冒汗",
   "cautious"=>"custom:心虚冒汗","dizzy"=>"custom:晕乎乎","proud"=>"custom:得意哼哼",
   "hurt"=>"custom:可怜巴巴","smile"=>"custom:ClosedSmile","tease"=>"custom:猫猫偷笑",_=>null});
  bool AdvanceSurvey(ArcadeSession a,float now){
   var s=a.stage;
   if(s.pending!=null){
    s.preview=s.pending;s.pending=null;s.stepAt=now;s.mark=0;
    var p=s.preview;
    if(p.round!=a.round||p.revision!=a.board.revision||p.marks==null||p.marks.Length>5||
     p.glance<0||p.glance>=25||p.other< -1||p.other>=25)throw new InvalidDataException();
    if(p.think!=null){
     var id=ArcadeFace(p.think);
     var face=id==null?null:pet.Expressions.Find(id);
     if(face!=null)expressionPlayback.Show(id,face.binary?1:.8f,1.84f,false,.15f,.24f);
    }
   }
   var plan=s.preview;
   if(plan==null)return true;
   if(s.mark<plan.marks.Length){
    int i=plan.marks[s.mark];
    if(i<0||i>=25||a.board.cells[i]!='?')throw new InvalidDataException();
    if(now-s.stepAt>=(s.mark==0?.49f:.38f)){
     s.mark++;s.stepAt=now;
     s.marked.Add(i);s.hit=now;
     PlayCue(tapSound,.27f,1.57f);
     Debug.Log("ARCADE flag "+i);
    }
    return false;
   }
   return now-s.stepAt>=(plan.beat=="weigh"?1.36f:plan.beat=="careful"?.94f:.035f);
  }
  static Vector2 BoardCell(ArcadeSession a,int i)=>a.rect.position+new Vector2(49+60*(i%5),119+60*(i/5))*BoardScale;
  void StageArcade(ref Vector2 gaze,ref float nod,ref ContactPose contact,ref PetBody.ScreenPose body){
   var a=arcade;var s=a.stage;var d=a.choice;var p=s.preview;
   float now=Time.unscaledTime,t=now-s.stepAt,after=now-s.decided;
   var audience=a.audience;
   bool answering=audience.phase is "read" or "reply" or "beat";
   bool aside=audience.cue?.mode=="aside";
   float side=Mathf.Sign(a.rect.center.x-a.x);
   float reach=0,ponder=0,press=0,cheer=0,back=0;
   float delta=Time.unscaledDeltaTime;
   float Mix(float v,float target,float rate)=>Mathf.Lerp(v,target,1-Mathf.Exp(-rate*delta));
   float Ease(float lo,float hi,float x)=>Mathf.SmoothStep(0,1,Mathf.InverseLerp(lo,hi,x));
   float Push(float phase)=>Ease(.56f,.99f,phase);
   int aim=s.aim;
   s.mode="scan";
   if(a.board?.state is "lost" or "won"){
    aim=-1;back=1;s.mode="result";
    if(a.board.state=="won"){
     cheer=d==null?.12f:d.celebrate&&string.IsNullOrEmpty(d.gesture)?1-Ease(1.65f,2.45f,after):0;
     nod+=Mathf.Sin((now-a.changed)*9)*Mathf.Exp(-(now-a.changed)*1.7f)*9;
    }
   }else if(d!=null){
    aim=d.index;
    if(s.readyAt>0){
     float u=Mathf.Clamp01((now-s.readyAt)/Mathf.Max(.1f,d.reach));
     s.mode="tap";reach=1;press=Push(u);
    }else if(d.reason=="deduced"&&now<a.until){
     float phase=after/Mathf.Max(.01f,a.until-s.decided);
     s.mode="inspect";
     if(phase<.56f&&d.compare>=0&&d.compare!=d.index)aim=d.compare;
     ponder=Mathf.Clamp01((a.until-now)*.72f);reach=.18f+.62f*Ease(.52f,1,phase);
    }else if(d.hesitate>0){
     s.mode="weigh";
     float u=after/d.hesitate;
     if(d.compare>=0&&d.compare<25&&u>.19f&&u<.63f)aim=d.compare;
     reach=.45f+.38f*Ease(.54f,.95f,u);ponder=.52f*(1-Ease(.32f,.82f,u));
     back=.52f*Ease(.64f,1.0f,u)*(1-Ease(1,1.4f,u));
    }else{
     reach=d.reason=="opening"?.25f:.84f;
     if(d.glanceBack)back=Ease(.16f,.5f,after)*(1-Ease(1.22f,1.75f,after));
    }
   }else if(p!=null&&s.mark<p.marks.Length){
    s.mode="flag";aim=p.marks[s.mark];reach=1;press=Push(t/(s.mark==0?.49f:.38f));
   }else if(p!=null){
    aim=p.other>=0&&t%1.6f>.63f?p.other:p.glance;
    if(p.beat=="weigh"||p.beat=="careful"){
     ponder=1;s.mode="compare";
    }else if(p.beat=="inspect"||p.beat=="chain"||p.beat=="mark")reach=.76f;
    else ponder=.46f;
   }else if(a.board?.revision>0)reach=.72f;
   if(a.poll!=null&&a.poll.selected==null){
    var poll=a.poll;
    aim=(poll.deadline-now)%2>1?poll.first:poll.second;
    s.mode="vote";ponder=.72f;reach=.34f;back=.26f;press=0;
   }
   if(audience.phase!=null){
    s.mode=audience.phase;
    if(audience.phase=="check"){
     ponder=.66f;reach=.26f;back=.12f;
    }else if(answering){
     back=aside?(audience.phase=="read"?.63f:.32f):1;
     reach=aside?.4f:0;ponder=0;press=0;
     if(!aside)aim=-1;
    }else{aim=d.index;reach=.53f;back=0;ponder=.25f;}
   }
   bool directed=a.air!=null&&s.readyAt<=0&&a.poll==null&&(audience.phase==null||audience.phase=="reply");
   float timeOnAir=0;
   if(directed){
    timeOnAir=a.airVoice<0?-1:now-a.airVoice;
    float faceCam=a.air.lens*(1-Ease(1.48f,2.52f,timeOnAir));
    back=Mathf.Max(back,faceCam);
    reach*=1-.86f*faceCam;ponder*=1-.72f*faceCam;
   }
   audience.look=Mix(audience.look,answering?1:0,7);
   s.aim=aim;
   if(aim>=0)s.cursor=Vector2.Lerp(s.cursor,BoardCell(a,aim),1-Mathf.Exp(-delta*(press>.1f?29:13)));
   s.ponder=Mix(s.ponder,ponder,9);s.extend=Mix(s.extend,reach,14);
   s.thrust=press=Mathf.Max(press,s.thrust*Mathf.Exp(-delta*17));
   s.back=Mix(s.back,back,9);s.cheer=Mix(s.cheer,cheer,9);
   float watch=1-s.back;
   var focus=aim<0?a.rect.center:BoardCell(a,aim);
   var eyeTarget=new Vector2(side*(.86f+.12f*Mathf.Clamp01(Mathf.Abs(focus.x-a.x)/300)),
    Mathf.Clamp((feet.y-137-focus.y)/105,-1,1));
   s.eyes=Vector2.Lerp(s.eyes,eyeTarget*watch,1-Mathf.Exp(-delta*13));
   gaze=Vector2.Lerp(s.eyes,new Vector2(aside?side*.57f:0,answering&&audience.phase=="read"?.23f:0),audience.look);
   body.eyes=gaze*.68f;
   body.flickYaw=7-side*24*watch;
   body.turn=-side*(7*watch+5*press);
   body.bend=3*watch+6*s.ponder+4*press-5*s.cheer;
   body.twist=side*(s.ponder*4+press*2);
   contact.lean=side*(s.ponder*9+3*s.back);
   nod+=3*s.ponder-4*s.eyes.y+4*press-4*s.cheer;
   body.playSide=side;body.pointWeight=s.extend;body.press=press;
   body.ponder=s.ponder;body.cheer=s.cheer;
   if(directed){
    float elapsed=timeOnAir;
    if(elapsed<0){
     float take=Ease(0,.34f,now-a.airBegin);
     nod-=3*take;
     gaze=Vector2.Lerp(gaze,new Vector2(side*.22f,.14f),take);
     body.eyes=gaze*.68f;
    }else{
     var c=a.air;
     float shift=Ease(c.accentAt-.35f,c.accentAt,elapsed);
     float amount=Ease(0,.32f,elapsed)*(1-shift)*c.power;
     if(amount>.001f)PlayArcadeGesture(c.first,elapsed,amount,side,ref gaze,ref nod,ref contact,ref body);
     float age=elapsed-c.accentAt+.1f;
     float weight=Ease(0,.33f,age)*(1-Ease(1.09f,1.66f,age))*c.power;
     if(weight>.001f)PlayArcadeGesture(c.accent,age,weight,side,ref gaze,ref nod,ref contact,ref body);
     if(weight>.32f&&!a.airAccent){
      a.airAccent=true;
      if(desktop.IsolatedContact)Debug.Log($"AIR accent game={arcadeNumber} segment={c.segment} pose={c.accent} t={elapsed:F2} playing={speechPlayer?.Playing}");
     }
    }
   }else if(answering){
    float sec=now-audience.since;
    if(audience.phase=="reply"){
     float amount=Ease(0,.36f,sec)*(1-Ease(1.85f,2.58f,sec))*audience.cue.intensity;
     PlayArcadeGesture(audience.cue.gesture,sec,amount,side,ref gaze,ref nod,ref contact,ref body);
    }else{
     contact.lean-=side*6*audience.look;
     nod+=audience.look*(3*Mathf.Sin(sec*4.3f)-3);
    }
   }else if(d!=null&&audience.phase==null&&a.air==null&&d.direction==null&&!string.IsNullOrEmpty(d.gesture)){
    if(s.poseAt<0)s.poseAt=now;
    float age=now-s.poseAt;
    bool terminal=a.board.state!="playing";
    float length=terminal?2.48f:d.hesitate>0?1.42f:1.78f;
    float weight=Ease(0,.34f,age)*(1-Ease(length-.55f,length,age))*d.intensity;
    if(s.readyAt>0)weight*=1-Ease(0,.21f,now-s.readyAt);
    if(weight>.001f)PlayArcadeGesture(d.gesture,age,weight,side,ref gaze,ref nod,ref contact,ref body);
   }
   var origin=camera3d.WorldToScreenPoint(pet.GuideJoint(false,side));
   body.aim=(new Vector2(s.cursor.x-origin.x/Scale,(Screen.height-origin.y)/Scale-s.cursor.y)).normalized;
  }
  // One free arm. Core selects a performance, Unity applies a short envelope over the board pose.
  static void PlayArcadeGesture(string key,float t,float w,float side,ref Vector2 gaze,ref float nod,ref ContactPose contact,ref PetBody.ScreenPose body){
   float beat=Mathf.Sin(t*8.8f),wave=Mathf.Sin(t*5.4f),decay=Mathf.Exp(-1.5f*Mathf.Max(0,t-.52f));
   float tilt=0,bend=0,yaw=0,look=0,dip=0,open=0;
   Vector3 hand;
   switch(key){
    case "pump":case "rally":
     hand=new(.58f,(key=="pump"?.53f:.14f)+.22f*beat*decay,.4f);
     dip=-6+6*beat*decay;tilt=5;bend=-5+4*beat*decay;break;
    case "present":
     hand=new(.78f,.08f+.09f*wave,.28f);open=1;look=.44f;tilt=-8;dip=-5;yaw=8;break;
    case "pride":
     hand=new(.13f,.02f,.49f);tilt=6;dip=-12;bend=-8;yaw=-9;break;
    case "chuckle":
     hand=new(.11f,.12f,.64f);tilt=-7;dip=3+4*beat*decay;bend=5+3*beat*decay;break;
    case "salute":
     hand=new(-.09f,-.14f,.48f);open=.6f;
     bend=16*Mathf.Sin(Mathf.Clamp01((t-.14f)/1.45f)*Mathf.PI);dip=bend*.68f;break;
    case "shrug":
     hand=new(.59f,.24f+.09f*wave,.44f);open=1;tilt=12;dip=-4;bend=-3;break;
    case "freeze":
     hand=new(.56f,.09f,.55f);open=.89f;dip=-5;look=.78f;bend=-8;break;
    case "shake":
     hand=new(.54f,-.2f,.44f);open=.76f;yaw=18*beat*decay;tilt=6;dip=5;break;
    case "avert":
     hand=new(.31f,-.4f,.39f);look=-.92f;yaw=-17;tilt=-7;dip=10;break;
    case "lean":
     hand=new(.14f,.11f,.65f);look=.62f;bend=10;tilt=11;dip=4;break;
    case "nod":
     hand=new(.41f,.05f,.56f);dip=4+10*beat*decay;bend=4*beat*decay;tilt=4;break;
    case "exhale":
     hand=new(.39f,-.6f,.34f);bend=9;dip=9-6*wave*decay;tilt=-5;break;
    default:return;
   }
   body.gameHand=hand;body.gameWeight=w;body.gamePalm=open;
   body.bend+=bend*w;body.turn-=side*yaw*w;body.twist+=side*tilt*.42f*w;
   gaze=Vector2.Lerp(gaze,new Vector2(side*look,-dip*.03f),w);body.eyes=gaze*.68f;
   contact.lean+=side*tilt*w;nod+=dip*w;
  }
  void DrawArcadeAim(ArcadeSession a){
   var s=a.stage;
   if(s.aim<0||Flicking)return;
   if(s.mode=="compare"&&s.preview?.beat=="weigh"){
    var spot=s.cursor/BoardScale;
    float pulse=16+Mathf.Sin(Time.unscaledTime*9)*2;
    GUI.DrawTexture(new Rect(spot.x-pulse,spot.y-pulse,2*pulse,2*pulse),white,
     ScaleMode.StretchToFill,true,0,new Color(1,.88f,.61f,.93f),2,pulse);
   }
   if(s.extend<.36f)return;
   var pos=camera3d.WorldToScreenPoint(pet.PlayTip(Mathf.Sign(a.rect.center.x-a.x)));
   var start=new Vector2(pos.x,Screen.height-pos.y)/(Scale*BoardScale);
   var end=s.cursor/BoardScale;
   float weight=Mathf.InverseLerp(.36f,.83f,s.extend);
   float strength=Mathf.Max(s.thrust,1-Mathf.Clamp01((Time.unscaledTime-s.hit)/.23f));
   Color dot=new Color(1,.85f,.46f,weight*.96f);
   void Disc(Vector2 p,float z,Color c,float border=0)=>GUI.DrawTexture(new Rect(p.x-z,p.y-z,z*2,z*2),white,ScaleMode.StretchToFill,true,0,c,border,z);
   var axis=(end-start).normalized;
   float dist=(end-start).magnitude;
   for(float i=9+Time.unscaledTime*48%12;i<dist-18;i+=12){
    var pt=start+axis*i;
    if(a.rect.Contains(pt*BoardScale))break;
    Disc(pt,2.4f,dot);
   }
   Disc(start,4+strength*3,dot);
   Disc(end,16-strength*5,new Color(1,1,.94f,weight),3);
   if(strength>0)Disc(end,14+21*(1-strength),new Color(1,.72f,.21f,weight*strength),3);
  }
  void DrawBurst(float x,float y,float t){
   float u=1-Mathf.Pow(1-t,4);
   void Pop(float radius,Color color,float width){
    GUI.DrawTexture(new Rect(x-radius,y-radius,2*radius,2*radius),white,ScaleMode.StretchToFill,true,0,color,width,radius);
   }
   Pop(16+u*101,new Color(1,.7f,.16f,(1-t)*(1-t)),(1-t)*10);
   Pop(20+u*53,new Color(1,.95f,.7f,Mathf.Max(0,1-4*t)),0);
   for(int i=0;i<11;i++){
    var m=GUI.matrix;
    GUIUtility.RotateAroundPivot(i*360f/11,new Vector2(x,y));
    GUI.DrawTexture(new Rect(x-3,y+u*79,6,(i%2==0?47:33)*(1-t)),white,ScaleMode.StretchToFill,true,0,new Color(1,.92f,.63f,1-u*.88f),0,3);
    GUI.matrix=m;
   }
  }
 }
}