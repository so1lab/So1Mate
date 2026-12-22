using System;
using System.Collections.Generic;
using UnityEngine;
using Newtonsoft.Json;
namespace Mori {
 // Blender 30 fps model-space vectors. Never copy the original rig's local joint axes.
 internal sealed class DailyPose {
  static Dictionary<int,float[]> library;
  internal int id;
  internal bool release;
  internal float weight,phase,side,initialYaw;
  float[] data;
  int i,j;
  float blend;
  internal float Length=>id<0?duration:data==null?0:(data.Length/42-1)/30f;
  float At(int k)=>Mathf.Lerp(data[i+k],data[j+k],blend);
  internal Vector3 Axis(int k)=>new Vector3(At(k),At(k+1),At(k+2));
  float duration;
  internal bool Load(int clip){
   if(clip<0){
    id=clip;data=null;
    duration=clip switch{-19=>2.20f,-20=>2.87f,-21=>3.95f,-22=>1.25f,_=>Everyday.Duration(clip)};
    return duration>0;
   }
   if(library==null){
    var file=Resources.Load<TextAsset>("DailyMotion02");
    if(!file)return false;
    library=JsonConvert.DeserializeObject<Dictionary<int,float[]>>(file.text);
   }
   if(!library.TryGetValue(clip,out data)||data.Length<84||data.Length%42!=0)return false;
   id=clip;return true;
  }
  internal void Frame(float t){
   phase=Mathf.Clamp01(t/Length);
   if(id<0){weight=BeatCurve.Hold(phase,0,.18f,.8f,1);return;}
   float frame=phase*(data.Length/42-1);
   i=Mathf.FloorToInt(frame)*42;j=Math.Min(data.Length-42,i+42);blend=frame-i/42;
   weight=Mathf.SmoothStep(0,1,Mathf.Min(phase,1-phase)*6);
  }
 }
 public sealed partial class PetBody {
  internal DailyPose daily;
  void DailyAxes(ref Vector3 lu,ref Vector3 ll,ref Vector3 ru,ref Vector3 rl){
   var p=daily;
   if(p==null||p.id==29||p.id==30||p.release)return;
   if(p.id is -31 or -32){PlayfulAxes(p,ref lu,ref ll,ref ru,ref rl);return;}
   if(p.id<=-23){EverydayAxes(p,ref lu,ref ll,ref ru,ref rl);return;}
   if(p.id<0){ResponseAxes(p,ref lu,ref ll,ref ru,ref rl);return;}
   void Apply(ref Vector3 a,int k){
    var v=p.Axis(k);v.x*=leftSide;
    if(v.y<-.52f)v.x+=Mathf.Sign(v.x)*Fit.ArmOut*.20f;
    a=Vector3.Slerp(a,v,p.weight);
   }
   Apply(ref lu,6);Apply(ref ll,9);Apply(ref ru,24);Apply(ref rl,27);
  }
  // Match the wrist to this avatar's face. Preserve the authored elbow arc on approach.
  void FitDailyHand(DailyPose p){
   if(p.id is not (8 or 19 or 24))return;
   var a=animator.GetBoneTransform(HumanBodyBones.RightUpperArm);
   var b=animator.GetBoneTransform(HumanBodyBones.RightLowerArm);
   var h=animator.GetBoneTransform(HumanBodyBones.RightHand);
   if(!a||!b||!h)return;
   float u=p.phase;
   float reach=p.id==24?Mathf.InverseLerp(.47f,.59f,u)*Mathf.InverseLerp(.91f,.79f,u):
    Mathf.InverseLerp(.09f,.26f,u)*Mathf.InverseLerp(.9f,.72f,u);
   float w=Mathf.SmoothStep(0,1,reach)*p.weight;
   if(w<=0)return;
   var offset=p.id==19?new Vector3(-.79f,-.36f,-.13f):
    p.id==8?new Vector3(-.39f,-.32f,-.47f):new Vector3(-.41f+.075f*Mathf.Sin(u*46),-.16f,-.45f);
   var target=FaceCenterWorld+offset*FaceRadiusWorld;
   ReachHand(a,b,h,target,Vector3.up,Vector3.left,w*(p.id==19?1:Mathf.Lerp(.72f,1,Fit.Weight)));
   if(p.id==24&&rightHandRig!=null){
    var rig=rightHandRig;rig.active=true;
    for(int i=0;i<15;i++)if(rig.joint[i])
     rig.joint[i].localRotation=rig.neutral[i]*Quaternion.AngleAxis(w*BendAngles[i<3?i:3+i%3]*.83f,rig.bend[i]);
   }
  }
  void DailyFinish(){
   var p=daily;if(p==null)return;
   if(p.id is -31 or -32){PlayfulFinish(p);return;}
   if(p.id<=-23){EverydayFinish(p);return;}
   if(p.id<0){if(p.id==-22)BrakeStep(p);else CloseToFace(p);return;}
   if(p.id!=29&&p.id!=30&&!p.release){
    FitDailyHand(p);
    void Hand(HumanBodyBones bone,HumanBodyBones finger,int k){
     var hand=animator.GetBoneTransform(bone);var tip=animator.GetBoneTransform(finger);
     if(!hand||!tip)return;
     var aim=p.Axis(k);aim.x*=leftSide;
     var delta=Quaternion.FromToRotation((tip.position-hand.position).normalized,model.TransformDirection(aim));
     hand.rotation=Quaternion.RotateTowards(hand.rotation,delta*hand.rotation,48*p.weight);
    }
    Hand(HumanBodyBones.LeftHand,HumanBodyBones.LeftMiddleProximal,12);
    Hand(HumanBodyBones.RightHand,HumanBodyBones.RightMiddleProximal,30);
   }
   if(p.id<21||p.id>23)return;
   void Leg(bool left,int k){
    var up=p.Axis(k);var down=p.Axis(k+3);
    float x=p.side*Mathf.Sign(model.right.x);
    up.x*=x;down.x*=x;
    var thigh=left?HumanBodyBones.LeftUpperLeg:HumanBodyBones.RightUpperLeg;
    var calf=left?HumanBodyBones.LeftLowerLeg:HumanBodyBones.RightLowerLeg;
    var foot=left?HumanBodyBones.LeftFoot:HumanBodyBones.RightFoot;
    var a=animator.GetBoneTransform(thigh);var b=animator.GetBoneTransform(calf);var c=animator.GetBoneTransform(foot);
    if(!a||!b||!c)return;
    var keep=c.rotation;
    void Align(Transform joint,Transform end,Vector3 v){
     var q=Quaternion.FromToRotation(end.position-joint.position,model.TransformDirection(v));
     joint.rotation=Quaternion.Slerp(Quaternion.identity,q,p.weight)*joint.rotation;
    }
    Align(a,b,up);Align(b,c,down);c.rotation=keep;
   }
   bool first=leftSide*model.right.x*p.side>0;
   Leg(first,18);Leg(!first,36);
  }
 }
 public sealed partial class So1MateApp {
  static readonly (int id,int clip,string label,string intent,string cues,string detail)[] DailySet={
   (1,15,"停手听你","hesitate","listen","收回想插话的手，听你继续"),
   (2,29,"回眸等你","greet","expect","听到呼唤，转向对方等下文"),
   (3,19,"侧耳探听","hesitate","listen","没听清，侧耳往前探"),
   (4,30,"回神看你","hesitate","blank","从思考中回神，重新看向你"),
   (5,26,"请你继续","social","listen","单掌摊开让对方接着说"),
   (6,27,"嘴硬后认错","apology","caught shy","先叉腰，松手躲开视线，欠身道歉"),
   (7,17,"轻声宽慰","comfort","comfort","双手轻压，稍微靠近，再安静地听"),
   (8,28,"如释重负","hesitate","relief","松肩，轻轻呼出一口气"),
   (9,9,"别脸偷看","banter","sour","抱臂别过脸，悄悄看回来"),
   (15,29,"窗沿侧耳听","hesitate","listen","坐稳后微微前倾，歪头听你说"),
   (16,8,"窗沿掩嘴偷笑","laugh","laugh tease","保持坐姿，抬手掩嘴笑两下"),
   (17,24,"犯困揉眼","sleepy","sleepy","困到低头，回神后揉眼睛"),
   (19,-19,"偏头反问","banter","tease hesitate","手抬到一半，偏头停顿确认，再单手摊开。适合难以置信的反问"),
   (20,-20,"憋不住笑","laugh","laugh tease","先掩嘴忍笑，肩头轻颤，再弯腰笑起来，最后缓下来。适合真的被逗乐"),
   (21,-21,"窗沿托腮听","hesitate","listen expect","停下晃脚，肘靠膝盖，手托脸颊听对方讲故事"),
   (23,-23,"松肩换重心","hesitate","relief listen","站久了轻轻换支撑腿，肩膀反向摆回，适合放松的停顿"),
   (24,-24,"交手等你","hesitate","expect listen","双手在身前轻轻交叠，微倾身等你接着说"),
   (25,-25,"托肘讲解","social","explain idea","一手托肘理清思路，再向前摊掌补充重点，适合解释一件事"),
   (26,-26,"左右权衡","social","compare hesitate","分别看向两边手掌，一左一右比较两个方案，最后看回你"),
   (27,-27,"远远招手","wave","expect","先挥手示意，再举高手招呼远处的人，适合主动叫人"),
   (28,-28,"得意偷瞄","banter","proud tease","单手叉腰扬起下巴，闭眼得意一下，再偷瞄你的反应"),
   (29,-29,"雀跃迎接","celebrate","celebrate hug","屈膝蓄力，张开双臂小跳迎接，再屈膝站稳，适合开心重逢"),
   (30,-30,"窗沿舒展","stretch","sleepy relief","坐稳后左右拉伸手臂，举高手伸懒腰，放松落肩"),
   (31,-31,"窗沿平衡","startle","startle relief","坐在窗沿上忽然失去平衡，两手张开，一只脚伸出去，稳住后再坐好"),
   (32,-32,"轻快小舞步","celebrate","celebrate tease","在原地附近点步换重心，双手交替翻开，最后斜伸手亮相。适合轻快庆祝和俏皮接梗"),
   (18,25,"胸前摆摆手","decline","decline","手掌在胸前轻摆，委婉地说不用了")
  };
  static bool DailyLedgeOnly(int id)=>id is 15 or 16 or 21 or 30 or 31;
  static bool DailyOnLedge(int id)=>DailyLedgeOnly(id)||id is 17 or 25 or 26;
  IEnumerable<MotionCapabilityView> DailyEntries(bool seat){
   foreach(var d in DailySet){
    if(seat?!DailyOnLedge(d.id):DailyLedgeOnly(d.id))continue;
    yield return new MotionCapabilityView{id="daily."+d.id,label=d.label,intent=d.intent,role=IntentRole(d.intent),
     posture=seat?"ledge":"standing",bodyParts=d.id is 23 or 29 or 31 or 32?"full_body":"upper_body",strength=d.id is 27 or 29 or 32?"normal":"gentle",adapter="daily",
     description=d.detail+"。[cue:"+d.cues.Replace(" ",",")+"]"};
   }
  }
  readonly DailyPose dailyPose=new DailyPose();
  int dailyId;
  float dailyStart,dailyX,dailyDX,dailyDeadline,dailyLastSide=-100;
  bool dailyResume,wasSleeping;
  float dailyReleaseUntil;
  void OnDailyLift(){
   dailyResume=taskRunning||activity!=null||TaskBusy;
   dailyReleaseUntil=Time.time+120;
  }
  void DailyReturn(){
   if(dailyResume&&!dragging&&mind.State!="Fall"&&Time.time>=landingUntil){
    dailyResume=false;
    if(Time.time<dailyReleaseUntil&&SafeDaily&&(!QuietCompany||taskRunning)){
     if(taskRunning||TaskBusy||activity!=null)StartDaily(14,null,null,goal.x<feet.x?-1:1);
     else StartDaily(8);
    }
   }
   if(wasSleeping&&mind.State=="Idle"&&SafeDaily&&!QuietCompany&&dailyId==0)StartDaily(17);
   wasSleeping=mind.State=="Sleep";
  }
  bool dailySeat;
  Action<string> dailyDone;
  ResponseRecord dailyOwner;
  bool DailyTurning=>dailyId==10;
  bool SafeDaily=>pet!=null&&!dragging&&!avatarLoading&&!holdDialoguePose&&!imitating&&!controlsVisible&&!Flicking&&(!carrying||taskRunning)&&
   !Settings.focus&&!mind.Quiet&&!motions.ManualBusy&&mind.State!="Fall"&&Time.time>=landingUntil&&stage==null&&!ComplaintPoseActive&&!MaidPerformanceActive;
  bool DailyReady(MotionCapabilityView e)=>CanNod&&(!perched||CanUseSeatedGesture)&&
    (dailyId==0||dailyOwner==null)&&(!recentRoleMotions.TryGetValue(e.id,out float until)||Time.time>=until);
  void EndDaily(string status){
   if(dailyId==0)return;
   var finish=dailyDone;var owner=dailyOwner;
   dailyId=0;dailyOwner=null;dailyDone=null;
   if(pet!=null)pet.daily=null;
   if(finish!=null)finish(status);else if(owner!=null)SetGestureReceipt(owner,status);
  }
  bool StartDaily(int id,ResponseRecord owner=null,Action<string> finish=null,float side=1){
   if(pet==null||holdDialoguePose||dragging||avatarLoading||imitating||Flicking||motions.ManualBusy||mind.State=="Fall"||
      (DailyLedgeOnly(id)&&!perched)||(perched&&!DailyOnLedge(id)&&id is not (1 or 2 or 3 or 4 or 5 or 8)))return false;
   if(dailyId!=0&&(dailyOwner!=null||dailyDone!=null)&&owner==null)return false;
   EndDaily("interrupted");
   int clip=Array.Find(DailySet,r=>r.id==id).clip;
   if(clip==0)clip=id switch{10=>21,11=>22,12=>23,13=>29,14=>30,22=>-22,_=>0};
   if(!dailyPose.Load(clip))return false;
   dailyPose.release=id==1&&owner==null;
   dailyPose.initialYaw=pet.Root.localEulerAngles.y;
   dailyPose.side=side>=0?1:-1;
   dailyStart=Time.time;dailyId=id;dailyDone=finish;dailySeat=perched;dailyOwner=owner;
   dailyX=feet.x;dailyDX=0;
   if(id==12||id==7&&owner!=null&&!QuietCompany&&Time.unscaledTime>=holdDialogueTravelUntil&&string.IsNullOrEmpty(owner.movement)&&guidance==null){
    float distance=id==12?48:13;
    dailyDX=Mathf.Clamp(feet.x+dailyPose.side*distance,DesktopEdgeInset,W-DesktopEdgeInset)-feet.x;
   }
   if(owner!=null){
    recentRoleMotions["daily."+id]=Time.time+9;
    if(finish==null){SetGestureReceipt(owner,"started");NoteDailyClip("daily."+id);}
   }
   return true;
  }
  bool StartDailyHint(GestureHint h,ResponseRecord owner,Action<string> finish=null){
   if(!int.TryParse(h.id.Substring(6),out int id)||!StartDaily(id,owner,finish,lifeSide))return false;
   if(h.keepPosition)dailyDX=0;
   return true;
  }
  float lifeSide=>feet.x<W*.5f?1:-1;
  void DailyUpdate(Vector2 cursor){
   pet.daily=null;
   DailyReturn();AttendPosture();CompanionPause();
   if(dailyId!=0){
    bool occupied=Settings.focus||mind.Quiet||dragging||Flicking||avatarLoading||perched!=dailySeat||holdDialoguePose||imitating||
     maidOrPopup||motions.ManualBusy||mind.State=="Fall"||mind.State=="Sleep"||
     dailyDone!=null&&stage==null||dailyDone==null&&stage!=null||seatedGesture!=SeatedGesture.None||
     Time.time<dialogueNodUntil||mind.State=="Walk"&&!DailyTurning||DailyTurning&&dialogueWalk==null;
    if(occupied)EndDaily("interrupted");
    else if(Time.time>=dailyStart+dailyPose.Length)EndDaily("completed");
   }
   if(dailyId==0&&SafeDaily&&!QuietCompany&&!DesktopObservationQuiet&&!TaskBusy&&!DesktopEngaged&&!perched&&
      !placedHigh&&Time.unscaledTime>=holdDialogueTravelUntil&&mind.State=="Idle"&&guidance==null&&!motions.Busy&&!QuestionPinned&&!desktopEditing){
    bool over=Mathf.Abs(cursor.x-feet.x)<38&&Mathf.Abs(cursor.y-feet.y+135)<88;
    if(!over||!Settings.autonomous||!mind.Autonomous||Input.GetMouseButton(0)||Input.GetMouseButton(1)||handGrip||gestureAwake)dailyDeadline=0;
    else if(dailyDeadline==0)dailyDeadline=Time.time+2.4f;
    else if(Time.time>=dailyDeadline&&Time.time-dailyLastSide>100&&(cursor-previousMouse).sqrMagnitude>1){
     float away=cursor.x<feet.x?1:-1;
     if(feet.x+away*48>DesktopEdgeInset&&feet.x+away*48<W-DesktopEdgeInset&&StartDaily(12,null,null,away))
      dailyLastSide=Time.time;
     dailyDeadline=0;
    }
   }else dailyDeadline=0;
   previousMouse=cursor;
   if(dailyId==0)return;
   dailyPose.Frame(Time.time-dailyStart);pet.daily=dailyPose;
   if(dailyDX!=0){
    float u=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.17f,.76f,dailyPose.phase));
    feet.x=dailyX+dailyDX*u;
   }
  }
  Vector2 previousMouse;
  bool maidOrPopup=>MaidPerformanceActive||ComplaintPoseActive;
  void DailyStyle(ref Vector2 gaze,ref float nod,ref ContactPose c,ref PetBody.ScreenPose pose){
   var p=pet.daily;if(p==null)return;
   float u=p.phase,w=p.weight;
   if(p.id is -31 or -32){PlayfulStyle(p,ref gaze,ref nod,ref c,ref pose);return;}
   if(p.id<=-23){EverydayStyle(p,ref gaze,ref nod,ref c,ref pose);return;}
   if(p.id<0){ResponseStyle(p,ref gaze,ref nod,ref c,ref pose);return;}
   var chest=p.Axis(0);var head=p.Axis(3);
   pose.bend+=(chest.x-5.9f)*w;pose.turn+=chest.y*w;pose.twist+=chest.z*w;
   nod+=(head.x-2)*w;c.lean+=head.z*w;
   float yaw=Mathf.Clamp(head.y/29,-1,1);
   if(dailyId==2||dailyId==14)yaw=(1-Mathf.SmoothStep(0,1,u*1.5f))*p.side;
   if(dailyId==13)yaw=Mathf.Lerp(p.side,0,Mathf.SmoothStep(0,1,u*2));
   if(dailyId==15){pose.bend+=4*w;c.lean-=2*head.z*w;}
   if(dailyId==10)yaw=p.side;
   if(dailyId==3){c.lean-=head.z*2*w;pose.twist-=chest.z*2*w;}
   if(dailyId==9)yaw=-.94f*Mathf.SmoothStep(0,1,u*3)*(1-Mathf.SmoothStep(0,1,(u-.65f)*4));
   gaze=Vector2.Lerp(gaze,new Vector2(yaw,-head.x*.017f),w);
   if(dailyId==9||dailyId==2||dailyId==13||dailyId==14)pose.eyes.x=yaw*w;
   if(dailyId==9&&u>.48f)pose.eyes.x=Mathf.Lerp(yaw,.85f,Mathf.SmoothStep(0,1,(u-.48f)*8))*w;
   if(dailyId==8)c.blink=Mathf.Max(c.blink,w*Mathf.Clamp01(1-Mathf.Abs(u-.56f)*7));
   if(dailyId==16){c.smile+=.7f*w;c.blink=Mathf.Max(c.blink,w*.65f);}
   if(dailyId==17){
    float close=Mathf.Max(Mathf.InverseLerp(.41f,.33f,u),Mathf.InverseLerp(.48f,.57f,u)*Mathf.InverseLerp(.84f,.78f,u));
    c.blink=Mathf.Max(c.blink,w*close);pose.eyes=Vector2.zero;
   }
   if(dailyId==10)pose.turn-=p.side*12*w;
   if(dailyId==11)pose.bend+=w*2;

  }
 }
}
