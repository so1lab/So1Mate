using System;
using System.Collections;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
namespace Mori {
 public sealed partial class So1MateApp {
  string reflectionKey,reflectionNote;
  bool composingReflection;
  bool ReflectionEnabled=>InquiriesEnabled&&!Settings.disableReflection;
  ReflectionView LiveReflection {
   get{
    var v=CurrentLifeView?.reflection;
    if(!ReflectionEnabled||v==null||v.cue=="music"&&!Settings.senseMusic||v.cue=="ledge"&&!Settings.windows)return null;
    return v;
   }
  }
  void AcceptReflection(LifeView view){
   var v=view.reflection;
   if(!view.supportsReflection||string.IsNullOrEmpty(v?.id)||!ReflectionEnabled||
     v.cue=="music"&&!Settings.senseMusic||v.cue=="ledge"&&!Settings.windows){
    view.reflection=null;reflectionNote=reflectionKey=null;return;
   }
   string key=view.persona+"/"+v.id+"/"+v.stage;
   if(!DiaryAI||Settings.connection.provider!="deepseek"||!hasApiKey)return;
   if(reflectionKey==key){v.note=reflectionNote;return;}
   if(composingReflection||LifeQuiet||LifeEngaged||dragging||view.attention?.hush==true||
     v.stage is not ("recalled" or "supported" or "mixed"))return;
   composingReflection=true;reflectionKey=key;reflectionNote=null;
   StartCoroutine(WriteReflection(v,key,diaryGeneration,view.persona));
  }
  IEnumerator WriteReflection(ReflectionView v,string key,int generation,string owner){
   using var cancel=new CancellationTokenSource();
   bool Valid()=>generation==diaryGeneration&&key==reflectionKey&&owner==memory.CurrentPersonaId&&
    ReflectionEnabled&&DiaryAI&&!LifeQuiet&&!LifeEngaged&&!dragging&&Settings.connection.provider=="deepseek"&&
    LiveReflection?.id==v.id&&LiveReflection.stage==v.stage;
   try{
    yield return null;
    if(!Valid())yield break;
    var payload=JsonUtility.ToJson(new ModelJob{profile=Settings.connection,persona=owner,directory=profileDirectory,
      reflectLife=true,context=JsonUtility.ToJson(new ReflectionView{stage=v.stage,question=v.question,earlier=v.earlier,update=v.update})});
    string core=WorkerCall.CorePath;
    var task=Task.Run(()=>WorkerCall.Run(core,"--model",payload,13000,cancel.Token));
    while(!task.IsCompleted){if(!Valid())cancel.Cancel();yield return null;}
    if(task.IsFaulted)_=task.Exception;
    if(task.IsCanceled||task.IsFaulted||!Valid())yield break;
    ModelWireResult result=null;
    try{result=JsonUtility.FromJson<ModelWireResult>(task.Result);}catch(ArgumentException){}
    var text=result?.reply?.text?.Trim();
    if(result?.status!=200||!string.IsNullOrEmpty(result.error)||string.IsNullOrEmpty(text)||text.Length>60||
       text.IndexOfAny(new[]{'\n','\r','<','>','{','}'})>=0)yield break;
    reflectionNote=text;LiveReflection.note=text;
   }finally{composingReflection=false;}
  }
  string ManageReflection(ControlRequest q){
   var view=CurrentLifeView;
   if(view?.supportsReflection!=true||view.persona!=q.id)throw new InvalidOperationException("请刷新当前角色。");
   if(q.extra=="dismiss"){
    if(LiveReflection==null||LiveReflection.id!=q.text)throw new InvalidOperationException("这件事已经变化。");
   }else{
    Settings.disableReflection=!q.flag;memory.Save();
    if(q.flag)return "已开启持续思考。";
   }
   reflectionKey=reflectionNote=null;InvalidateModelContext();
   if(view.reflection?.stage=="revisiting")StopInquiryBody();
   var e=Observe("receipt",view.reflection?.id);e.selection="reflection_drop";
   emotionCore.Send(e,r=>AcceptLifeView(e,r));
   return "已放下这个疑问。原有的生活手记仍然保留。";
  }
 }
}
