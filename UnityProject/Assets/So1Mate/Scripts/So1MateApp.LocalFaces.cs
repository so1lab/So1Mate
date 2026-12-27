using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;
using UniGLTF;
using UniVRM10;

namespace Mori {
 // Learned separately for each avatar. Only descriptors leave this component.
 [Serializable] internal sealed class LocalFaces {
  [Serializable] internal sealed class Sample {
   public string id,family,source,example,scene;
   public string[] cues;
   public float contrast,match;
   public bool flat;
   [NonSerialized] public float[] delta;
  }
  public string stamp;
  public List<Sample> items=new();
  static readonly Dictionary<string,string> scenes=new(){
   ["tease"]="逗趣、接梗",["shy"]="害羞地接受夸奖",["grateful"]="真心道谢",["laugh"]="忍笑或笑出声",
   ["celebrate"]="分享好消息",["startle"]="听到意外消息",["comfort"]="安慰或表示关切",
   ["listen"]="认真倾听",["hesitate"]="思索、犹豫",["sour"]="吃醋或小小不满",["expect"]="好奇、期待",
   ["relief"]="放松、松一口气",["decline"]="表达不满或拒绝",["proud"]="得意地邀功",["caught"]="被拆穿时的窘迫",
   ["sleepy"]="犯困、疲倦",["blank"]="一时愣住",["deadpan"]="无语、吐槽",["idea"]="想到点子",["hug"]="想亲近对方"
  };
  static string[] Seeds(ExpressionProfile face){
   var tags=RoleVocabulary.Face(face);
   if(tags.Length>0)return tags;
   var words=face.id switch {
    "preset:sad"=>"comfort listen","preset:angry"=>"decline",
    "blend:soft-sigh"=>"relief listen","blend:caught-off-guard"=>"caught startle",
    "blend:trying-not-to-laugh"=>"laugh tease","blend:knowing-wink"=>"proud tease",
    _=>null
   };
   if(words!=null)return words.Split(' ');
   if(!face.id.StartsWith("custom:",StringComparison.Ordinal))return Array.Empty<string>();
   string n=(face.label+" "+face.name).ToLowerInvariant();
   bool Any(params string[] keys)=>keys.Any(n.Contains);
   if(Any("害羞","脸红","shy","blush","照れ"))return new[]{"shy","grateful"};
   if(Any("思考","困惑","think","puzzl","考え"))return new[]{"hesitate","compare","listen"};
   if(Any("生气","angry","怒り"))return new[]{"decline"};
   if(Any("困倦","sleepy","眠い"))return new[]{"sleepy"};
   if(Any("难过","伤心","sad","悲し"))return new[]{"comfort"};
   if(Any("惊讶","surpris","びっくり"))return new[]{"startle"};
   if(Any("微笑","smile","笑顔"))return new[]{"grateful","relief"};
   if(Any("开心","happy","joy","嬉し"))return new[]{"celebrate"};
   if(Any("wink","眨眼"))return new[]{"tease"};
   return Array.Empty<string>();
  }
  // Compare signed changes in the central face crop. Ignore hair, backdrop and still pixels.
  // 3x3 pooling keeps the descriptor bounded and tolerates small edge changes.
  internal static float[] Features(Color32[] image,int width,int height){
   var v=new List<float>();
   for(int y=height/5;y<height*4/5;y+=3)
    for(int x=width/5;x<width*4/5;x+=3){
     float l=0,r=0;
     for(int j=0;j<3;j++)for(int i=0;i<3;i++){
      var c=image[(y+j)*width+x+i];
      l+=(c.r+2*c.g+c.b)*.25f;r+=c.r-c.g;
     }
     v.Add(l/9);v.Add(r/12);
    }
   return v.ToArray();
  }
  internal void Add(ExpressionProfile face,float[] image,float[] baseline){
   float norm=0;
   for(int i=0;i<image.Length;i++){
    float d=image[i]-baseline[i];
    image[i]=Mathf.Abs(d)<3?0:d;norm+=image[i]*image[i];
   }
   float length=Mathf.Sqrt(norm);
   if(length>0)for(int i=0;i<image.Length;i++)image[i]/=length;
   var cues=Seeds(face);
   var item=new Sample{id=face.id,family=RoleVocabulary.BaseLabel(face.label),delta=image,cues=cues,
    contrast=length/Mathf.Sqrt(image.Length),source=cues.Length>0?"名称与画面":"待确认"};
   item.flat=item.contrast<.22f;
   if(item.flat)item.source="变化微弱";
   items.Add(item);
  }
  static float Similarity(Sample a,Sample b){
   float dot=0;
   for(int i=0;i<a.delta.Length;i++)dot+=a.delta[i]*b.delta[i];
   return Math.Max(0,Math.Min(1,dot));
  }
  internal void Classify(){
   var seeds=items.Where(x=>!x.flat&&x.cues.Length>0).ToArray();
   for(int i=0;i<items.Count;i++){
    var a=items[i];
    if(a.flat)continue;
    for(int j=0;j<i;j++){
     var b=items[j];
     if(!b.flat&&(a.family==b.family||Similarity(a,b)>.94f)){a.family=b.family;break;}
    }
    if(a.cues.Length==0&&a.id.StartsWith("custom:",StringComparison.Ordinal)){
     var ranked=seeds.Select(b=>(b,score:Similarity(a,b))).OrderByDescending(x=>x.score).ToArray();
     if(ranked.Length==0)continue;
     var best=ranked[0];
     a.match=best.score;
     if(best.score<.86f||ranked.Any(x=>x.score>best.score-.06f&&!x.b.cues.Intersect(best.b.cues).Any()))continue;
     a.cues=best.b.cues;a.example=best.b.id;a.source="画面对照";
    }
    if(a.cues.Length>0)scenes.TryGetValue(a.cues[0],out a.scene);
   }
   foreach(var a in items)a.delta=null;
  }
  internal static bool Basic(Sample a)=>a.id=="preset:neutral"||
   a.id.StartsWith("preset:",StringComparison.Ordinal)&&a.cues.Length==0;

  static void Explain(Sample a,ExpressionProfile f,List<ExpressionProfile> faces){
   f.faceScene=a.scene;
   if(Basic(a)){
    f.faceConfidence="不评分";f.faceEvidence="基础通道";
    f.faceScene=f.id=="preset:neutral"?"自然基准":f.category;return;
   }
   if(a.flat||a.cues.Length==0){
    f.faceConfidence="低";f.faceScene="建议试播确认";
    f.faceEvidence=a.flat?"与自然脸差异很小":"缺少可靠的参照";return;
   }
   if(a.example!=null&&a.example.Length>0){
    f.faceConfidence=a.match>=.95f?"高":"中";
    f.faceEvidence="与「"+(faces.Find(x=>x.id==a.example)?.label??a.example)+"」相似 "+Mathf.RoundToInt(100*a.match)+"%";
   }else if(f.id.StartsWith("custom:",StringComparison.Ordinal)){
    f.faceConfidence="中";f.faceEvidence="名称或标签匹配";
   }else{
    f.faceConfidence="高";f.faceEvidence=f.id.StartsWith("blend:",StringComparison.Ordinal)?"已知组合":"VRM 标准表情";
   }
   if(string.IsNullOrEmpty(f.faceScene))f.faceScene=f.label;
  }
  internal void Apply(List<ExpressionProfile> faces){
   foreach(var f in faces){
    var a=items.Find(x=>x.id==f.id);
    if(a==null)continue;
    Explain(a,f,faces);
    f.visualFamily=a.family;f.faceCues=CompanionExpressions.RecipeCues(f.id)??a.cues;f.faceContrast=a.contrast;f.faceFlat=a.flat;
    f.faceNote=a.source+(a.flat?"":a.contrast>13?" · 明显":a.contrast>5?" · 适中":" · 轻微");
    if(f.id.StartsWith("preset:",StringComparison.Ordinal)&&a.cues.Length==0)f.faceNote="基础通道";
    if(f.id=="preset:neutral")f.faceNote="自然基准";
    if(!f.faceEdited&&f.id.StartsWith("custom:",StringComparison.Ordinal)&&!String.IsNullOrEmpty(a.scene)&&!a.flat)
     f.description="「"+f.label+"」适合"+a.scene+"。"+(a.example==null?"":"画面接近「"+faces.Find(x=>x.id==a.example)?.label+"」，建议先试播。");
   }
  }
 }
 public sealed partial class So1MateApp {
  readonly Dictionary<string,FaceAnalysisView> faceReports=new();
  FaceAnalysisView FaceStatus(string id){
   if(!faceReports.TryGetValue(id,out var report))faceReports[id]=report=new FaceAnalysisView{phase="idle"};
   return report;
  }
  string ReanalyzeFaces(string id){
   if(string.IsNullOrEmpty(id)||memory.Avatar(id)==null)throw new ArgumentException("请选择可用的角色。");
   if(FaceStatus(id).busy)return "该角色的表情正在分析中。";
   var faces=id==Settings.avatarId?pet.Expressions.Profiles:id==portraitId?portraitBody?.Expressions.Profiles:null;
   if(faces==null||avatarLoading)throw new InvalidOperationException("请等待角色预览加载完成后重试。");
   if(faces.Count==0||faces.Count>256)throw new InvalidOperationException("本地分析支持 1 至 256 项表情。");
   PrepareFaces(id,faces,true);
   return "已开始重新分析，原有描述与对话用法会保留。";
  }
  readonly Dictionary<string,LocalFaces> learnedFaces=new();
  readonly System.Threading.SemaphoreSlim faceStage=new(1,1);
  void ApplyDirectory(string id,LocalFaces data){
   learnedFaces[id]=data;
   var report=FaceStatus(id);
   report.total=report.done=data.items.Count;
   report.basic=data.items.Count(LocalFaces.Basic);
   report.recognized=data.items.Count(a=>!LocalFaces.Basic(a)&&!a.flat&&a.cues.Length>0);
   report.review=report.total-report.basic-report.recognized;
   report.phase="ready";report.revision++;report.notice=null;
   if(Settings.avatarId==id)data.Apply(pet.Expressions.Profiles);
   if(portraitId==id&&portraitBody!=null)data.Apply(portraitBody.Expressions.Profiles);
   Debug.Log("Local expression directory: "+data.items.Count+" samples, "+data.items.Count(x=>x.source=="画面对照")+" visual matches");
  }
  static string FaceStamp(string file,List<ExpressionProfile> faces){
   var info=file==null?null:new FileInfo(file);
   return "3/"+(info==null?Application.buildGUID:info.Length+"/"+info.LastWriteTimeUtc.Ticks)+"/"+string.Join("|",faces.Select(x=>x.id));
  }
  // Built-in silhouette groups work on a first launch without an analysis pass.
  // They are rotation hints only. Ready state, user tags and the measured cache win.
  static string BuiltinFaceFamily(string id)=>id switch {
   "custom:弯眼偷乐" or "custom:半月露齿笑"=>"ink.beam",
   "custom:挤眼猫嘴" or "custom:俏皮单眨眼"=>"ink.wink",
   "custom:平眼无语" or "custom:半眼吐槽"=>"ink.blank",
   "custom:压眉生气"=>"ink.pout","custom:泪汪大哭"=>"ink.tears","custom:弯眼微笑"=>"ink.soft",
   "custom:猫猫偷笑" or "custom:一肚子坏水" or "custom:恶作剧得逞" or "blend:side-smile"=>"ink.sly",
   "custom:Taffy smiles" or "custom:唐笑" or "custom:笑到睁不开" or "blend:squint-smile"=>"ink.beam",
   "custom:吐舌略略略" or "custom:挤眼大笑" or "blend:knowing-wink" or "blend:mischief-wink"=>"ink.wink",
   "custom:得意哼哼" or "custom:ClosedSmile" or "blend:trying-not-to-laugh"=>"ink.closed",
   "custom:傲娇撇嘴" or "custom:气鼓鼓" or "custom:酸溜溜" or "blend:jealous-pout" or "blend:worried-pout"=>"ink.pout",
   "custom:斜眼打量" or "custom:幽怨盯" or "custom:dislike" or "blend:skeptical" or "blend:mock-offended"=>"ink.glare",
   "custom:死鱼眼" or "custom:绿豆嫌弃" or "custom:豆豆眼" or "custom:无语黑线"=>"ink.blank",
   "custom:脸红躲闪" or "custom:偷偷瞄你" or "custom:心虚冒汗" or "blend:embarrassed-smile"=>"ink.avert",
   "custom:水汪汪" or "custom:可怜巴巴" or "custom:眼泪决堤"=>"ink.tears",
   "custom:满眼期待" or "custom:元气打气"=>"ink.stars",
   "custom:SoftSmile" or "blend:shy-smile" or "blend:apologetic" or "blend:soft-sigh"=>"ink.soft",
   "custom:think" or "blend:ponder-up" or "blend:hesitant"=>"ink.think",
   "custom:困困半睁眼" or "custom:困到睁不开" or "custom:哈欠连天"=>"ink.sleep",
   _=>id
  };
  async void PrepareFaces(string id,List<ExpressionProfile> faces,bool force=false){
   bool builtin=id=="builtin";
   if(!builtin&&!Guid.TryParseExact(id,"N",out _))return;
   var report=FaceStatus(id);
   report.total=faces.Count;
   if(faces.Count==0||faces.Count>256){report.phase="unsupported";report.notice=faces.Count==0?"该角色没有可分析的表情":"超过 256 项，保留原有标签";return;}
   if(!force&&learnedFaces.TryGetValue(id,out var known)){known.Apply(faces);return;}
   if(report.busy)return;
   string folder=builtin?Path.Combine(profileDirectory,"builtin.faces"):memory.AssetPath(id,".faces");
   string cache=Path.Combine(folder,"catalog.json");
   if(builtin)foreach(var f in faces)f.visualFamily??=BuiltinFaceFamily(f.id);
   if(builtin&&!force&&!File.Exists(cache))return;
   report.busy=true;report.phase="queued";report.done=0;report.notice=null;
   PetBody copy=null;Vrm10Instance vrm=null;
   await faceStage.WaitAsync();
   try{
    if(this==null||memory.Avatar(id)==null)return;
    report.phase="loading";
    string file=builtin?null:memory.AssetPath(id,".vrm");
    string stamp=FaceStamp(file,faces);
    if(!force&&File.Exists(cache)){
     LocalFaces saved=null;
     try{saved=JsonUtility.FromJson<LocalFaces>(File.ReadAllText(cache));}catch(ArgumentException){}
     if(saved?.stamp==stamp&&saved.items?.Count==faces.Count&&saved.items.All(x=>x!=null&&x.cues!=null)){
      ApplyDirectory(id,saved);return;
     }
    }
    await Task.Yield();
    if(!builtin)vrm=await Vrm10.LoadPathAsync(file,canLoadVrm0X:true,awaitCaller:new RuntimeOnlyAwaitCaller());
    if(this==null||memory.Avatar(id)==null)return;
    if(!builtin&&vrm==null)throw new InvalidDataException("VRM unavailable");
    var playback=new ExpressionPlayback();
    copy=new PetBody(playback,vrm?.gameObject);
    vrm=copy.Model.GetComponent<Vrm10Instance>();
    CreatePortraitStage();
    vrm.UpdateType=Vrm10Instance.UpdateTypes.None;
    copy.Root.position=PortraitOrigin+Vector3.right*24;
    copy.SetFacing(0);
    foreach(var part in copy.Root.GetComponentsInChildren<Transform>(true))part.gameObject.layer=PortraitLayer;
    foreach(var hit in copy.Root.GetComponentsInChildren<Collider>(true))hit.enabled=false;
    foreach(var renderer in copy.Root.GetComponentsInChildren<SkinnedMeshRenderer>(true))renderer.updateWhenOffscreen=true;
    FrameFace(copy,out var center,out var size);
    var data=new LocalFaces{stamp=stamp};
    Directory.CreateDirectory(folder);
    report.phase="sampling";
    float[] baseline=null;
    for(int i=-1;i<faces.Count;i++){
     if(i<0)playback.Clear();else playback.Show(faces[i].id,1,2,false);
     copy.Expressions.ApplyIdle(playback,0,0,0,0);
     vrm.Runtime.Process();
     // Unity updates the skinned vertex buffer after Update. A synchronous
     // read here would label the preceding expression with the next ID.
     await Task.Yield();
     if(this==null||memory.Avatar(id)==null||copy.Root==null)return;
     var prev=RenderTexture.active;
     var position=portraitCamera.transform.position;float zoom=portraitCamera.orthographicSize,light=portraitStageLight.intensity;
     try{
      portraitCamera.transform.position=new Vector3(center.x,center.y,PortraitOrigin.z-6);
      portraitCamera.orthographicSize=size;
      portraitStageLight.intensity=DisplayLight(.58f);
      portraitCamera.Render();RenderTexture.active=portraitTarget;
      portraitImage.ReadPixels(new Rect(0,0,PortraitWidth,PortraitHeight),0,0,false);
     }finally{
      RenderTexture.active=prev;portraitCamera.transform.position=position;
      portraitCamera.orthographicSize=zoom;portraitStageLight.intensity=light;
     }
     var v=LocalFaces.Features(portraitImage.GetPixels32(),PortraitWidth,PortraitHeight);
     if(i<0)baseline=v;
     else{
      // Never reuse an earlier visual guess as evidence for this analysis.
      var fresh=copy.Expressions.Find(faces[i].id);
      if(fresh==null)throw new InvalidDataException("Expression list changed");
      if(faces[i].faceEdited)fresh.description=faces[i].description;
      data.Add(fresh,v,baseline);
     }
     File.WriteAllBytes(Path.Combine(folder,(i+1).ToString("D3")+".jpg"),portraitImage.EncodeToJPG(89));
     report.done=i+1;
    }
    report.phase="matching";
    await Task.Run(data.Classify);
    if(this==null||memory.Avatar(id)==null||stamp!=FaceStamp(file,faces))return;
    report.phase="saving";
    File.WriteAllText(cache+".tmp",JsonUtility.ToJson(data,true));
    if(File.Exists(cache))File.Replace(cache+".tmp",cache,null);else File.Move(cache+".tmp",cache);
    ApplyDirectory(id,data);
   }catch(Exception ex){Debug.LogWarning("Local expression analysis: "+ex.GetType().Name+" "+ex.Message);}
   finally{
    report.busy=false;
    if(report.phase!="ready"){
     report.phase="failed";
     report.notice=report.revision>0?"分析未完成，已保留上次结果。请重试":"分析未完成，请检查模型后重试";
    }
    if(builtin&&copy?.Root!=null)foreach(var material in copy.Root.GetComponentsInChildren<Renderer>(true).SelectMany(r=>r.sharedMaterials).Distinct())
     if(material!=null)Destroy(material);
    if(copy?.Root!=null)Destroy(copy.Root.gameObject);
    else if(vrm!=null)Destroy(vrm.gameObject);
    faceStage.Release();
   }
  }
 }
}
