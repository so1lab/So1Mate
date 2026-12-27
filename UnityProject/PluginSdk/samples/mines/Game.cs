using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Collections.Generic;
using System.Web.Script.Serialization;

// The sole owner of hidden cells. No host, model or profile dependencies.
internal sealed class MineBoard {
 const int Size=5, Count=5;
 readonly char[] cells=new string('?',Size*Size).ToCharArray();
 readonly HashSet<int> mines=new HashSet<int>();
 int revision;
 string round, state="new";
 sealed class Command {
  public int version,revision,index;
  public string round,op;
 }
 IEnumerable<int> Around(int i) {
  for(int y=Math.Max(0,i/Size-1);y<=Math.Min(Size-1,i/Size+1);y++)
   for(int x=Math.Max(0,i%Size-1);x<=Math.Min(Size-1,i%Size+1);x++)
    if(y*Size+x!=i)yield return y*Size+x;
 }
 void Reveal(int i) {
  if(cells[i]!='?')return;
  int n=Around(i).Count(mines.Contains);
  cells[i]=(char)('0'+n);
  if(n==0)foreach(var j in Around(i))Reveal(j);
 }
 object Accept(Command c) {
  Guid id;
  if(c==null||c.version!=1||!Guid.TryParseExact(c.round,"N",out id))throw new InvalidDataException();
  if(c.op=="start"&&state=="new"&&c.revision==0){round=c.round;state="playing";}
  else if(c.op=="open"&&c.round==round&&state=="playing"&&c.revision==revision&&c.index>=0&&c.index<cells.Length&&cells[c.index]=='?'){
   if(revision==0){
    var pool=Enumerable.Range(0,cells.Length).Except(Around(c.index)).Where(i=>i!=c.index).ToList();
    var rng=new Random(Guid.NewGuid().GetHashCode());
    while(mines.Count<Count){int k=rng.Next(pool.Count);mines.Add(pool[k]);pool.RemoveAt(k);}
   }
   revision++;
   if(mines.Contains(c.index)){
    state="lost";
    foreach(int i in mines)cells[i]=i==c.index?'!':'*';
   }else{
    Reveal(c.index);
    if(cells.Count(x=>x=='?')==Count)state="won";
   }
  }else throw new InvalidDataException();
  return new {version=1,game="mines",round,revision,state,size=Size,mines=Count,cells=new string(cells),last=revision==0?-1:c.index};
 }
 static int Main(){
  var game=new MineBoard();
  var json=new JavaScriptSerializer{MaxJsonLength=512};
  using(var input=new StreamReader(Console.OpenStandardInput(),Encoding.UTF8))
  using(var output=new StreamWriter(Console.OpenStandardOutput(),new UTF8Encoding(false)){AutoFlush=true}){
   string s;
   while((s=input.ReadLine())!=null){
    try{output.WriteLine(json.Serialize(game.Accept(json.Deserialize<Command>(s))));}
    catch(Exception){output.WriteLine("{\"error\":\"invalid_command\"}");}
   }
  }
  return 0;
 }
}