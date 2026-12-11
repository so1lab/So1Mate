using System;
using System.IO;
using System.Text;
using System.Collections.Generic;
using System.Web.Script.Serialization;
class IndependentCore {
 static JavaScriptSerializer json=new JavaScriptSerializer{MaxJsonLength=int.MaxValue};
 static string S(Dictionary<string,object> o,string k){return o.ContainsKey(k)?Convert.ToString(o[k]):"";}
 static object Answer(Dictionary<string,object> q){
  string kind=S(q,"kind"); var a=new Dictionary<string,object>{{"version",1},{"id",q["id"]},{"kind","none"}};
  if(kind=="hello"){a["kind"]="ready";a["selfManagedChat"]=true;a["memoryImport"]=true;}
  if(kind=="question"){a["kind"]="ask";a["text"]="来自替代核心的问题";a["options"]=new[]{"测试甲","测试乙"};}
  if(kind=="answer"){a["kind"]="speak";a["text"]="替代核心收到 "+S(q,"text");}
  if(kind=="settled"){a["kind"]="react";a["intent"]="Look";a["text"]="替代核心落稳";a["duration"]=2;}
  return a;
 }
 static object Memory(Dictionary<string,object> q){
  string path=Path.Combine(S(q,"directory"),"offline-example-memory.json");
  using(var guard=new FileStream(path+".lock",FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None)){
  var data=File.Exists(path)?json.Deserialize<Dictionary<string,object>>(File.ReadAllText(path)):
    new Dictionary<string,object>{{"version",1},{"revision",0},{"life",q["life"]},{"memories",q["seed"]}};
  var rows=json.ConvertToType<List<Dictionary<string,object>>>(data["memories"])??new List<Dictionary<string,object>>();
  switch(S(q,"operation")){
   case "load":if(File.Exists(path))return data;break;
   case "import":
    if(S(q,"revision")!=S(data,"revision")||json.Serialize(rows)!=json.Serialize(q["expectedMemories"]))return new {version=1,error="档案已更改"};
    rows=json.ConvertToType<List<Dictionary<string,object>>>(q["seed"]);
    data["life"]=q["life"];data["revision"]=Convert.ToInt32(data["revision"])+1;break;
   case "upsert":var item=(Dictionary<string,object>)q["item"];rows.RemoveAll(row=>S(row,"id")==S(item,"id"));rows.Add(item);break;
   case "delete":rows.RemoveAll(row=>S(row,"id")==S(q,"id"));break;
   case "deleteLabel":rows.RemoveAll(row=>S(row,"label")==S(q,"label"));break;
   case "life":if(S(q,"revision")!=S(data,"revision"))throw new InvalidDataException();data["life"]=q["life"];data["revision"]=Convert.ToInt32(data["revision"])+1;break;
  }
  data["memories"]=rows;string tmp=path+".tmp";File.WriteAllText(tmp,json.Serialize(data));
  if(File.Exists(path))File.Replace(tmp,path,null);else File.Move(tmp,path);
  return data;
  }
 }
 static void Main(string[] args){
  using(var stdin=new StreamReader(Console.OpenStandardInput(),Encoding.UTF8))
  using(var stdout=new StreamWriter(Console.OpenStandardOutput(),new UTF8Encoding(false)){AutoFlush=true}){
   string line;
   while((line=stdin.ReadLine())!=null){
    var q=json.Deserialize<Dictionary<string,object>>(line);
    object r;
    if(args.Length==0)r=Answer(q);
    else if(args[0]=="--memory")r=Memory(q);
    else if(args[0]=="--model"){var profile=(Dictionary<string,object>)q["profile"];
     if(S(profile,"provider")!="core"||!string.IsNullOrEmpty(S(profile,"baseUrl")))throw new InvalidDataException("Expected offline routing");
     r=new {version=1,status=200,reply=new {text="替代模型回应 "+S(q,"prompt")},history=new[]{new {role="user",content=S(q,"prompt")},new {role="assistant",content="替代模型回应 "+S(q,"prompt")}}};}
    else throw new ArgumentException();
    stdout.WriteLine(json.Serialize(r));
   }
  }
 }
}
