using System;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Threading.Tasks;
using Newtonsoft.Json;
using UnityEngine;

namespace Mori {
 public sealed partial class So1MateApp {
  // Only Core produces the manifest. No file paths, ZIPs or code from the bridge.
  static bool IsBehaviorDesign(string s)=>!string.IsNullOrEmpty(s)&&!s.StartsWith(AttachmentMarker,StringComparison.Ordinal)&&
   (HasTaskWord(s,"扩展|插件|行为包|工具|技能|小游戏|新能力|统计器")&&HasTaskWord(s,"做|开发|生成|创建|新建|定制|写|修改|设计|制作|造|加一|建个|编个")||
    HasTaskWord(s,"^(?:使用技能|我的技能|已学技能|卸载技能|技能列表|查看技能)"));
  sealed class DraftWork {
   public DelegateTicket ticket;
   public Task<BehaviorVerdict> waiting;
   public string id;
   public byte[] zip;
   public float until;
  }
  DraftWork draftReview,draftPreview;
  bool CurrentDraft(DelegateTicket t)=>SameDelegate(t)&&t.epoch==delegateEpoch&&currentResponse==t.owner&&DelegationAvailable;
  void FinishDraft(DelegateTicket t,string status,string detail,bool show=true){
   t.owner.status=status;
   Complete(t.receipt,status=="completed"?"已安装":status=="cancelled"?"已取消":"未安装",detail);
   if(!show||t.owner!=currentResponse||memory.CurrentPersonaId!=t.persona||Settings.avatarId!=t.avatar)return;
   AddChat("notice",detail,"DSH · 行为扩展",t.owner);
   session.UseDisplayedReply(detail);
   SetDesktopReply(detail,"DSH · 行为扩展",4,true);
  }
  void ReceiveBehavior(DelegateTicket t,string status,string text,bool truncated){
   if(!CurrentDraft(t)||pendingQuestion!=null){FinishDraft(t,"cancelled","会话变化，已放弃制作。",false);return;}
   if(status!="completed"||truncated){FinishDraft(t,"failed","没有收到完整的扩展配置，未安装。");return;}
   try{
    var w=new DraftWork{ticket=t,id="local.d"+Guid.NewGuid().ToString("N").Substring(0,20)};
    var payload=JsonConvert.SerializeObject(new BehaviorReview{version=1,plan=t.behavior,id=w.id,raw=text,profile=Settings.connection,directory=profileDirectory});
    string exe=WorkerCall.CorePath;
    w.waiting=Task.Run(()=>JsonConvert.DeserializeObject<BehaviorVerdict>(WorkerCall.Run(exe,"--behavior-review-v1",payload,16000)));
    draftReview=w;
    Complete(t.receipt,"核验中","正在核对生成的行为与原需求。");
   }catch{FinishDraft(t,"failed","未能启动扩展核验，未安装。");}
  }
  static byte[] DraftZip(ExtensionManifest manifest){
   using var bytes=new MemoryStream();
   using(var archive=new ZipArchive(bytes,ZipArchiveMode.Create,true))
   using(var entry=archive.CreateEntry("manifest.json").Open()){
    var data=Encoding.UTF8.GetBytes(JsonConvert.SerializeObject(manifest));
    entry.Write(data,0,data.Length);
   }
   return bytes.ToArray();
  }
  void TickDraft(){
   if(draftPreview!=null&&(Time.realtimeSinceStartup>=draftPreview.until||!CurrentDraft(draftPreview.ticket))){
    ClearQuestion();return;
   }
   var w=draftReview;
   if(w==null)return;
   var t=w.ticket;
   if(!CurrentDraft(t)||pendingQuestion!=null){AbortDraft();return;}
   if(!w.waiting.IsCompleted)return;
   draftReview=null;
   try{
    var v=w.waiting.GetAwaiter().GetResult();
    if(v?.version!=1||v.id!=w.id)throw new InvalidDataException();
    if(v.manifest==null){FinishDraft(t,"failed",(v.error??"核验未通过。")+"未安装。");return;}
    w.zip=DraftZip(v.manifest);
    var m=extensions.CheckDraft(w.zip,w.id);
    var r=m.rules[0];var p=t.behavior;
    if(r.on!=p.trigger||r.cooldownSeconds!=p.seconds||(r.intent??"")!=(p.intent??"")||
      (!string.IsNullOrEmpty(p.exact)&&p.exact!=r.bubble))throw new InvalidDataException();
    string title="安装「"+m.name+"」？";
    string detail=title+"\n"+m.description+"\n「"+r.bubble+"」\n仅本机 · 无额外权限";
    ClearQuestion();
    pendingQuestion=new PetQuestion{id=Guid.NewGuid().ToString("N"),prompt=title,options=new[]{"安装并启用","放弃"}};
    questionBody=detail;pagedReply=null;desktopExpanded=false;
    if(desktopEditing&&editorQuestionId==null)editorQuestionId=pendingQuestion.id;
    w.until=Time.realtimeSinceStartup+120;
    draftPreview=w;t.owner.status="awaiting_confirmation";
    Complete(t.receipt,"待安装","核验通过，等待确认。");
    AddChat("notice",detail,"DSH · 核验通过",t.owner,true);
    session.UseDisplayedReply("已核验行为扩展，正在等待安装确认，尚未安装。");
   }catch(ArgumentException ex){FinishDraft(t,"failed","无法预览，"+ex.Message);}
    catch{FinishDraft(t,"failed","扩展包校验失败或超时，未安装。");}
  }
  void DismissDraft(){
   var w=draftPreview;if(w==null)return;
   draftPreview=null;w.zip=null;
   if(editorQuestionId==pendingQuestion?.id)editorQuestionId=null;
   FinishDraft(w.ticket,"cancelled","预览结束，未安装。",false);
  }
  void AbortDraft(){
   if(draftPreview!=null)ClearQuestion();
   if(draftReview==null)return;
   var t=draftReview.ticket;draftReview=null;
   FinishDraft(t,"cancelled","会话已切换，未安装。",false);
  }
  void AnswerDraft(string option,string answer){
   var w=draftPreview;draftPreview=null;
   var t=w.ticket;
   ClearQuestion();editorQuestionId=null;desktopReplyUntil=0;
   if(!CurrentDraft(t)||Time.realtimeSinceStartup>=w.until){FinishDraft(t,"cancelled","预览已失效，未安装。");return;}
   if(option!="first"){
    FinishDraft(t,"cancelled","已放弃草稿，未安装。",option!="write");
    if(option=="write")BeginChat("请 DSH 重新制作行为扩展，原需求为「"+t.behavior.goal+"」，修改要求为「"+answer+"」");
    return;
   }
   try{extensions.InstallDraft(w.zip,w.id);}
   catch(ArgumentException e){FinishDraft(t,"failed",e.Message);return;}
   catch{FinishDraft(t,"failed","无法保存扩展，未安装。");return;}
   Activity(w.id,"安装","已启用","生成的本机行为包已核验并经你确认。");
   FinishDraft(t,"completed","已安装并启用「"+extensions.Find(w.id).manifest.name+"」，可在能力与扩展中试用或卸载。");
  }
 }
}