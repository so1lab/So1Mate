using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using UnityEngine;

namespace Mori {
 public sealed partial class So1MateApp {
  PersonaTrialView personaTrial;

  PersonaProfile SelfDescriptionDraft(ControlRequest request){
   var current=memory.CurrentPersona;
   if(request.id!=current.id)throw new InvalidOperationException("角色已切换，请重新编辑。");
   string description=(request.description??"").Trim();
   if(description.Length>PersonaProfile.SelfDescriptionLimit)throw new ArgumentException("自述最多 1200 字。");
   return new PersonaProfile{id=current.id,name=Required(request.text,24,"角色名字"),selfDescription=description,
    tone=current.tone,initiative=current.initiative,expressionStrength=current.expressionStrength};
  }

  void SaveSelfDescription(ControlRequest request){
   var draft=SelfDescriptionDraft(request);
   var list=memory.Value.personas;
   int index=list.FindIndex(item=>item.id==draft.id);
   var previous=index<0?null:list[index];
   if(index<0)list.Add(draft);else list[index]=draft;
   try{memory.Save();}
   catch{if(index<0)list.Remove(draft);else list[index]=previous;throw;}
   personaTrial=null;InvalidateModelContext();
  }

  void StartPersonaTrial(ControlRequest request){
   if(personaTrial?.pending==true)throw new InvalidOperationException("上一句还在试镜。");
   var draft=SelfDescriptionDraft(request);
   string prompt=Required(request.extra,280,"试镜台词");
   var trial=new PersonaTrialView{personaId=draft.id,pending=true};
   personaTrial=trial;
   if(!ChatBackendAvailable){
    var description=draft.SelfDescription();
    bool rest=prompt.Contains("累")||prompt.Contains("难过")||prompt.Contains("安静");
    bool performance=prompt.Contains("跳")||prompt.Contains("表演");
    trial.text=rest?"我在，歇一会儿吧。":
     performance&&description.Contains("拒绝")?"再来一遍？我申请休息一下。":
     description.Contains("抽象")?"嗯……刚才我的脑袋加载了一下。":description.Contains("俏皮")||description.Contains("调皮")?"在呢。偷偷叫我有什么事？":"我听着呢。";
    trial.expression=rest?"放松":performance?"撇嘴":"眨眼";trial.action=rest?"保持当前姿态":"看过来";
    trial.detail="本地示例。连接模型后可以按自述试答更多场景。";
    trial.pending=false;return;
   }
   var plan=PlanGestures(prompt);
   var config=Settings.connection;
   if(SelfManagedChat)config=new ModelProfile{provider="core",baseUrl="",model="本地核心",enabled=true};
   else config=new ModelProfile{provider=config.provider,baseUrl=config.baseUrl,model=config.model,enabled=config.enabled,includeMemory=false};
   var context=ModelContext(prompt,plan,Array.Empty<CapabilityDefinition>(),draft);
   // This independent turn has no conversation history and never applies the model's decisions.
   var turn=new ConversationTurn(context,prompt,false,Array.Empty<ConversationMessage>(),CancellationToken.None,false);
   var backend=new ModelConnection(()=>profileDirectory,()=>draft.id);
   StartCoroutine(backend.Ask(config,turn,result=>{
    if(personaTrial!=trial)return;
    trial.pending=false;
    trial.detail=result.Error??"仅预览台词和动作建议。";
    trial.text=result.Reply?.text;
    string actionId=SelectDialogueAction(plan,result.Reply);
    trial.action=plan.actions.Find(a=>a.id==actionId)?.label??"保持当前动作";
    string expression=SelectDialogueExpression(plan,result.Reply);
    trial.expression=plan.expressions.Find(a=>a.id==expression)?.label??"保持当前表情";
   }));
  }

  [Serializable] sealed class KnowledgeDocument {
   public string id,name,updated,personaId,body;
  }
  [Serializable] sealed class KnowledgeFile { public List<KnowledgeDocument> documents; }
  List<KnowledgeDocument> knowledgeDocuments;
  string KnowledgePath=>Path.Combine(profileDirectory,"knowledge-v1.json");
  List<KnowledgeDocument> KnowledgeDocuments=>knowledgeDocuments??=ReadResidentHistory<KnowledgeFile>(KnowledgePath)?.documents??new List<KnowledgeDocument>();
  IEnumerable<KnowledgeDocument> CurrentKnowledge()=>KnowledgeDocuments.Where(x=>x!=null&&x.personaId==memory.CurrentPersonaId);
  KnowledgeEntry[] KnowledgeIndex()=>CurrentKnowledge().Select(x=>new KnowledgeEntry{id=x.id,name=x.name,updated=x.updated}).ToArray();

  void ImportKnowledge(ControlRequest request){
   var file=request.attachments?.Length==1?request.attachments[0]:null;
   string body=(file?.excerpt??"").Trim();
   if(string.IsNullOrWhiteSpace(body)||body.Length>32000)throw new ArgumentException("请提供含正文的资料，单份最多 32,000 字。");
   string name=Required(file.name,180,"资料名称");
   var next=KnowledgeDocuments.ToList();
   if(next.Count>=40)throw new InvalidOperationException("知识库已存 40 份资料，可以移除旧资料后继续导入。");
   next.Insert(0,new KnowledgeDocument{id=Guid.NewGuid().ToString("N"),name=name,body=body,
    updated=DateTimeOffset.Now.ToString("o",CultureInfo.InvariantCulture),personaId=memory.CurrentPersonaId});
   WriteResidentHistory(KnowledgePath,new KnowledgeFile{documents=next});knowledgeDocuments=next;
  }

  void RemoveKnowledge(string id){
   var document=CurrentKnowledge().FirstOrDefault(item=>item.id==id);
   if(document==null)throw new ArgumentException("找不到该资料。");
   var next=KnowledgeDocuments.Where(item=>item!=document).ToList();
   WriteResidentHistory(KnowledgePath,new KnowledgeFile{documents=next});knowledgeDocuments=next;
  }

  static string KnowledgeText(string value)=>Regex.Replace(value.ToLowerInvariant(),@"[^\p{L}\p{N}]","");
  bool TryKnowledgeAnswer(string question,out string reply){
   reply=null;
   var prefix=Regex.Match(question,@"^(?:查资料|查知识库|从知识库查|根据资料)[：:，,\s]*");
   var query=KnowledgeText(Regex.Replace(Limit(question.Substring(prefix.Length),120),
     @"请问|请帮我|帮我|告诉我|请告诉我|怎么|如何|是什么|吗$|呢$",""));
   if(query.Length<2){
    if(!prefix.Success)return false;
    reply="可以告诉我要在资料里查什么。";return true;
   }
   var grams=Enumerable.Range(0,query.Length-1).Select(i=>query.Substring(i,2)).Distinct().ToArray();
   int best=0;string passage=null;KnowledgeDocument source=null;
   foreach(var document in CurrentKnowledge()){
    foreach(string raw in Regex.Split(document.body,@"[\r\n]+")){
     string line=raw.Trim();
     if(line.Length==0)continue;
     string normalized=KnowledgeText(line);
     int score=normalized.IndexOf(query,StringComparison.Ordinal)>=0?grams.Length+3:
      grams.Count(g=>normalized.IndexOf(g,StringComparison.Ordinal)>=0);
     if(score<=best)continue;
     best=score;passage=line;source=document;
    }
   }
   int required=prefix.Success?Math.Max(1,(grams.Length+1)/2):Math.Max(3,(grams.Length*2+2)/3);
   if(source==null||best<required){
    if(!prefix.Success)return false;
    reply="没有在当前角色的资料里找到相关内容。";return true;
   }
   reply="我在《"+source.name+"》里找到这段：\n"+Limit(passage,850)+"\n\n来源 · "+source.name;
   return true;
  }
 }
}
