using System;
using UnityEngine;

namespace Mori {
 public sealed partial class So1MateApp {
  float GrabClose=>Settings.handGrabClose>0?Mathf.Clamp(Settings.handGrabClose,.235f,.345f):.31f;
  float GrabOpen=>Settings.handGrabOpen>0?Mathf.Clamp(Settings.handGrabOpen,.49f,.66f):.55f;
  float FlickTouch=>Settings.handFlickTouch>0?Mathf.Clamp(Settings.handFlickTouch,.32f,.43f):.37f;
  float FlickRelease=>Settings.handFlickRelease>0?Mathf.Clamp(Settings.handFlickRelease,.61f,.77f):.66f;
  string lessonKind="",lessonResult="";
  bool Learning=>lessonKind!="";
  int lessonCount,lessonStage,lessonFrames;
  float lessonDeadline,lessonLast,lessonResume,lessonReady,measure,contact;
  Vector2 lessonAnchor;
  readonly float[] lessonA=new float[3],lessonB=new float[3];
  string LessonTitle=>(lessonKind=="flick"?"弹指":"抓取")+"校准  ·  已完成 "+lessonCount+" / 3";
  float evidence,lessonGood,lessonMissing,lessonFeedbackUntil;
  string lessonFeedback;
  float LessonProgress=>(lessonCount+(lessonStage==3?0:
   lessonStage==0?Mathf.Min(.45f,lessonFrames*.21f):.55f+Mathf.Min(.38f,lessonFrames*.19f)))/3f;
  string LessonStep{
   get{
    if(lessonStage==3)return "这次成功了！收手或移出镜头，再做下一次";
    if(Time.unscaledTime<lessonFeedbackUntil)return lessonFeedback;
    if(lessonKind=="grab")return lessonStage==0?"食指和拇指捏住，中指可以自然弯曲":"捏合已识别，现在分开食指和拇指";
    return lessonStage==0?"紫色中指抵住黄色拇指，绿色食指移开":"扣指已识别，弹开中指并保持张开一瞬";
   }
  }
  void LessonHint(string reason,float now){
   lessonFeedback=reason;lessonFeedbackUntil=now+.18f;
  }
  string LessonText=>Learning?LessonTitle+"   "+LessonStep:lessonResult;
  string ConfigureLesson(ControlRequest req){
   if(req.id=="cancel"){
    if(Learning)EndLesson("校准已取消，原设置未改变");
    return lessonResult;
   }
   if(req.id!="grab"&&req.id!="flick")return "请选择校准项目";
   if(Learning)return "请先完成或取消当前校准";
   if(req.flag){
    if(req.id=="grab")Settings.handGrabClose=Settings.handGrabOpen=0;
    if(req.id=="flick")Settings.handFlickTouch=Settings.handFlickRelease=0;
    memory.Save();
    return lessonResult="已恢复该手势的默认识别参数";
   }
   if(!Settings.handEnabled||handPipe?.ready!=true||handPipe.listing)return lessonResult="请先开启摄像头，等候识别就绪";
   if(handGrip||Flicking||dragging)return lessonResult="请先放下角色，等动作完成";
   LockGestures();lessonKind=req.id;lessonCount=0;lessonDeadline=Time.unscaledTime+120;
   lessonLast=-10;lessonMissing=-1;ResetSample(0);
   if(!previewActive)PreviewMessage("show");
   return LessonText;
  }
  void ResetSample(int stage){
   lessonStage=stage;lessonFrames=0;measure=evidence=lessonFeedbackUntil=0;lessonGood=-10;
  }
  void EndLesson(string result){
   lessonResult=result;lessonKind="";lessonResume=Time.unscaledTime+.7f;
   LockGestures();
   Array.Clear(lessonA,0,3);Array.Clear(lessonB,0,3);
  }
  static float Median(float[] values){
   Array.Sort(values);return values[1];
  }
  void CompleteSample(float a,float b){
   lessonA[lessonCount]=a;lessonB[lessonCount]=b;
   if(++lessonCount<3){ResetSample(3);return;}
   float low=Median(lessonA),high=Median(lessonB);
   if(lessonKind=="grab"){
    Settings.handGrabClose=Mathf.Clamp(low+.115f,.235f,.345f);
    Settings.handGrabOpen=Mathf.Clamp(Mathf.Lerp(low,high,.55f),.49f,.66f);
   }else if(lessonKind=="flick"){
    Settings.handFlickTouch=Mathf.Clamp(low+.145f,.32f,.43f);
    Settings.handFlickRelease=Mathf.Clamp(Mathf.Lerp(low,high,.73f),.61f,.77f);
   }
   memory.Save();
   EndLesson(LessonTitle+"   已保存，下次启动自动使用");
  }
  // Measure only positive observations. A short dropout pauses the current
  // step. A long absence discards that attempt, never the completed ones.
  bool Evidence(float now,float duration){
   float dt=now-lessonGood;
   if(dt>.19f){lessonFrames=0;evidence=0;measure=0;}
   if(lessonFrames++>0)evidence+=Mathf.Min(.065f,dt);
   lessonGood=now;lessonFeedbackUntil=0;
   return lessonFrames>=2&&evidence>=duration;
  }
  void LearnFrame(HandFrame f,float now){
   bool seen=f.state=="hand"&&f.gap>=0&&f.gap<5&&f.px>=0&&f.px<=1&&f.py>=0&&f.py<=1;
   if(lessonStage==3){
    bool released=!seen||(
      lessonKind=="grab"?f.gap>.52f:!f.cocked&&f.middleGap>.54f);
    if(released){if(Evidence(now,.14f))ResetSample(0);}
    else {lessonFrames=0;evidence=0;}
    return;
   }
   if(!seen){
    if(lessonMissing<0)lessonMissing=now;
    if(now-lessonMissing>.32f)ResetSample(0);
    if(now-lessonMissing>.14f)LessonHint("没有跟到手，请让手掌和指尖完整入镜",now);
    return;
   }
   lessonMissing=-1;
   if(now-lessonLast>.36f)ResetSample(0);
   lessonLast=now;
   var palm=new Vector2(f.px*W/.8f,f.py*Ground()/.84f);
   if(lessonKind=="grab"){
    if(lessonStage==0){
     if(f.gap>=.35f){LessonHint("用绿色食指捏住黄色拇指，稍停一下",now);return;}
     if(f.cocked){LessonHint("请让绿色食指和黄色拇指接触",now);return;}
     if(f.pinchBlocked){LessonHint("食指与拇指前后错开或出框，请调整角度",now);return;}
     if(Evidence(now,.065f)){contact=f.gap;ResetSample(1);}
    }else if(!f.pinchBlocked&&f.gap>.52f){
     if(Evidence(now,.04f))CompleteSample(contact,f.gap);
    }
    return;
   }
   bool touching=(f.cocked||f.middlePose||f.flickProbe)&&f.middleGap>=0&&f.middleGap<.43f&&f.gap>.37f;
   if(lessonStage==0){
    if(touching){
     if(Evidence(now,.024f)){contact=f.middleGap;lessonAnchor=palm;lessonReady=now;ResetSample(1);}
    }else if(f.ambiguous||f.gap<=.37f||f.gap<=f.middleGap+.075f)
     LessonHint("移开绿色食指，用紫色中指抵住黄色拇指",now);
    else if(f.middleGap>=.43f)LessonHint("中指和拇指还没贴合，再靠近一点",now);
    else LessonHint("手指前后错开或被遮挡，稍转手腕再扣指",now);
    return;
   }
   if(touching){
    lessonReady=now;lessonAnchor=palm;ResetSample(1);contact=Mathf.Lerp(contact,f.middleGap,.14f);
    return;
   }
   if(now-lessonReady>1.4f||Vector2.Distance(palm,lessonAnchor)>.24f*W){
    ResetSample(0);LessonHint("请保持手掌位置，再扣住中指试一次",now);return;
   }
   if(f.ambiguous||f.gap<=.36f){LessonHint("食指离开拇指，再弹开中指",now);return;}
   // Learn the two endpoints separately. Speed and target checks remain
   // mandatory in live mode, but a slow demonstration can teach the span.
   if(f.middleGap>=.61f&&f.middleGap-contact>.395f&&f.middleGap<4){
    bool ready=Evidence(now,.018f);
    measure=Mathf.Max(measure,f.middleGap);
    if(ready)CompleteSample(contact,measure);
   }else LessonHint("已扣好，请把紫色中指弹得再开些",now);
  }
 }
}
