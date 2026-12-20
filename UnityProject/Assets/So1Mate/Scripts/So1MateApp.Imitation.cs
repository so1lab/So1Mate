using UnityEngine;

namespace Mori {
 public sealed partial class So1MateApp {
  string mirrorTicket;
  bool imitating,mirrorReady;
  float mirrorStarted,mirrorErrorUntil,mirrorHeadAt,mirrorRoll,mirrorFaceAt,mirrorBodyAt;
  Vector3 mirrorFace,mirrorBody;
  struct MirrorArm {
   public float seen,fingersAt;
   public PetBody.ArmGoal goal;
   public void Locate(float[] p,float now){
    if(p==null||p.Length!=5)return;
    for(int i=0;i<5;i++)if(!(Mathf.Abs(p[i])<4))return;
    float dt=now-seen;
    float gain=!goal.valid||dt>.34f?1:1-Mathf.Exp(-22*Mathf.Clamp(dt,.012f,.16f));
    goal.valid=true;
    goal.wrist=Vector2.Lerp(goal.wrist,new Vector2(p[0],p[1]),gain);
    goal.elbow=Vector2.Lerp(goal.elbow,new Vector2(p[2],p[3]),gain);
    goal.tip=Mathf.Lerp(goal.tip,p[4],gain);
   }
   public float[] digits;
   public void Track(float[] data,float now){
    if(data==null||data.Length!=7)return;
    for(int i=0;i<7;i++)if(float.IsInfinity(data[i])||float.IsNaN(data[i]))return;
    digits=data;fingersAt=now;
   }
   public float[] Current(float now)=>now-fingersAt<.24f&&now-seen<.28f?digits:null;
   public Vector3 pose;
   public void Sample(float upper,float lower,float now){
    if(!(upper>=-80&&upper<=80&&lower>=-90&&lower<=150))return;
    float gain=now-seen>.2f?1:1-Mathf.Exp(-23*Mathf.Max(.01f,now-seen));
    seen=now;
    pose.x=Mathf.Lerp(pose.x,upper,gain);
    pose.y=Mathf.Lerp(pose.y,lower,gain);
   }
   public Vector3 Blend(float now,bool allowed){
    bool tracking=allowed&&now-seen<.28f;
    pose.z=Mathf.MoveTowards(pose.z,tracking?1:0,Time.unscaledDeltaTime*(tracking?9:4));
    return pose;
   }
  }
  MirrorArm mirrorL,mirrorR;
  string SetImitation(bool enable){
   if(enable==imitating)return handStatus;
   if(enable){
    if(!Settings.handEnabled||handPipe?.ready!=true||handPipe.listing)return "请先开启摄像头手势";
    if(Learning||handGrip||dragging||Flicking)return "请先结束校准或放下角色";
    if(!PreviewMessage("imitate"))return "摄像头尚未连接";
    mirrorStarted=Time.unscaledTime;mirrorErrorUntil=0;mirrorReady=false;
    mirrorL=mirrorR=default;mirrorL.seen=mirrorR.seen=mirrorHeadAt=-10;
    mirrorRoll=0;mirrorFaceAt=mirrorBodyAt=-10;mirrorFace=mirrorBody=Vector3.zero;
   }else{
    PreviewMessage("gestures");
    lessonResume=Time.unscaledTime+.6f;
   }
   if(!enable&&mirrorTicket!=null){BodyFeedback(mirrorTicket,"mirror","ended");mirrorTicket=null;}
   imitating=enable;
   LockGestures();
   return handStatus=enable?"正在启动镜像模仿…":"已退出模仿，恢复手势识别";
  }
  void FailImitation(){
   SetImitation(false);
   mirrorErrorUntil=Time.unscaledTime+4;
  }
  void ReceiveImitation(HandFrame f,float now){
   if(f.mirrorError||f.previewError){FailImitation();return;}
   if(!f.mirror)return;
   if(!f.preview){SetImitation(false);return;}
   mirrorReady=true;
   if(f.headOK&&Mathf.Abs(f.roll)<=35){
    float angle=Mathf.Sign(f.roll)*Mathf.Clamp(Mathf.Abs(f.roll)-2,0,25);
    mirrorRoll=Mathf.Lerp(mirrorRoll,angle,1-Mathf.Exp(-16*Mathf.Clamp(now-mirrorHeadAt,.012f,.18f)));
    mirrorHeadAt=now;
   }
   if(f.faceAxes&&f.headOK&&Mathf.Abs(f.facePitch)<=25&&Mathf.Abs(f.faceYaw)<=38){
    mirrorFace=Vector3.Lerp(mirrorFace,new Vector3(f.facePitch,-f.faceYaw,0),1-Mathf.Exp(-19*Mathf.Clamp(now-mirrorFaceAt,.012f,.18f)));
    mirrorFaceAt=now;
   }
   if(f.bodyOK&&Mathf.Abs(f.bodyPitch)<=17&&Mathf.Abs(f.bodyYaw)<=27&&Mathf.Abs(f.bodyRoll)<=22){
    mirrorBody=Vector3.Lerp(mirrorBody,new Vector3(f.bodyPitch,-f.bodyYaw,f.bodyRoll),1-Mathf.Exp(-28*Mathf.Clamp(now-mirrorBodyAt,.012f,.18f)));
    mirrorBodyAt=now;
   }
   if(f.lArm)mirrorL.Locate(f.lReach,now);
   if(f.rArm)mirrorR.Locate(f.rReach,now);
   if(f.lArm)mirrorL.Sample(f.lUpper,f.lLower,now);
   if(f.rArm)mirrorR.Sample(f.rUpper,f.rLower,now);
   if(f.lArm)mirrorL.Track(f.lDigits,now);
   if(f.rArm)mirrorR.Track(f.rDigits,now);
   bool l=mirrorL.Current(now)!=null,r=mirrorR.Current(now)!=null;
   handStatus=MirrorBusy?"镜像模仿 · 等角色空闲后继续":
    f.centering?"镜像模仿 · 请正对镜头稍停，记录自然姿势":
    (l||r)&&pet.DigitCount==0?"镜像模仿 · 当前模型缺少手指骨骼":
    l||r?"镜像模仿 · "+(l&&r?"双手":l?"画面左侧":"画面右侧")+"手指跟随中":
    f.lArm||f.rArm?"镜像模仿 · 手臂跟随中，请让指尖入镜":
    f.headOK&&f.bodyOK?"镜像模仿 · 头部和上半身跟随中":
    f.headOK?"镜像模仿 · 头部跟随中，请让双肩入镜":
    f.bodyOK?"镜像模仿 · 上半身跟随中，请看向镜头":"镜像模仿 · 请让脸和双肩入镜";
  }
  bool MirrorBusy=>dragging||TaskBusy||avatarLoading||Settings.focus||controlsVisible||
    stage!=null||room!=null||nearScene!=null||encore!=null||guidance!=null||desktopEditing||
    motions.Busy||motions.ManualBusy||mind.State is not ("Idle" or "Look" or "Perch");
  void ComposeImitation(ref PetBody.ScreenPose body,bool busy){
   if(!imitating||busy||MirrorBusy)return;
   float now=Time.unscaledTime;
   if(mirrorTicket==null&&mirrorReady&&(now-mirrorBodyAt<.21f||now-mirrorHeadAt<.18f||mirrorL.Current(now)!=null||mirrorR.Current(now)!=null)){
    mirrorTicket=System.Guid.NewGuid().ToString("N");BodyFeedback(mirrorTicket,"mirror","tracking");
   }
   if(now-mirrorBodyAt<.21f)body.mirrorTorso=mirrorBody;
   if(now-mirrorHeadAt<.18f){
    body.mirrorHead=true;
    body.mirrorTilt=Mathf.Clamp(mirrorRoll*1.2f-body.mirrorTorso.z,-28,28);
    if(now-mirrorFaceAt<.18f){
     body.mirrorPitch=Mathf.Clamp(mirrorFace.x-body.mirrorTorso.x*.7f,-24,24);
     body.mirrorYaw=Mathf.Clamp(mirrorFace.y-body.mirrorTorso.y,-40,40);
    }
   }
   body.goalL=mirrorL.goal;body.goalR=mirrorR.goal;
   body.leftDigits=mirrorL.Current(now);body.rightDigits=mirrorR.Current(now);body.mirrorLeft=mirrorL.Blend(now,true);
   body.mirrorRight=mirrorR.Blend(now,true);
  }
 }
}
