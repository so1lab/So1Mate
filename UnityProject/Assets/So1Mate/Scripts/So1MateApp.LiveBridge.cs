using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Net;
using System.Net.Sockets;
using System.Text;
using UnityEngine;

namespace Mori {
 public sealed partial class So1MateApp {
  // A single opt-in loopback producer. Never expose the management pipe to a chat adapter.
  [Serializable] sealed class RoomPacket {
   public string token,id,actor,text,round,poll,kind,room,fan;
   public long at;
   public int version;
  }
  sealed class AudiencePort : IDisposable {
   internal readonly Socket socket=new Socket(AddressFamily.InterNetwork,SocketType.Dgram,ProtocolType.Udp);
   internal readonly string token=Guid.NewGuid().ToString("N");
   internal readonly byte[] buffer=new byte[2049];
   internal readonly Dictionary<string,string> actors=new();
   internal readonly HashSet<string> seen=new();
   internal readonly Queue<(string id,long at)> order=new();
   internal float heard=-1;
   internal bool talking,remember;
   internal string scope;
   internal readonly Dictionary<string,string> links=new();
   internal readonly Dictionary<string,string> reverse=new();
   internal readonly HashSet<string> arrivals=new(),anonymous=new();
   internal void ResetLinks(){links.Clear();reverse.Clear();arrivals.Clear();anonymous.Clear();scope=null;receipts.Clear();}
   internal readonly Queue<PublicPoll> receipts=new();
   internal int accepted,repeated,discarded,cast,blocked;
   internal string Pair=>((IPEndPoint)socket.LocalEndPoint).Port+"."+token;
   internal AudiencePort(){
    try{socket.Bind(new IPEndPoint(IPAddress.Loopback,0));socket.Blocking=false;}
    catch{socket.Dispose();throw;}
   }
   internal bool Remember(string id,long now){
    while(order.Count>0&&now-order.Peek().at>30000)seen.Remove(order.Dequeue().id);
    if(order.Count>=8192||!seen.Add(id))return false;
    order.Enqueue((id,now));return true;
   }
   public void Dispose(){socket.Dispose();}
  }
  AudiencePort roomPort;
  string fanSession;
  float welcomeAt=-1000;
  int welcomeCount;
  Task fanWrites=Task.CompletedTask;
  volatile bool fanFailed;
  object FanContext(IEnumerable<string> viewers){
   var p=roomPort;
   if(p?.remember!=true||!p.talking||p.scope==null||arcade==null)return null;
   var keys=viewers.Where(v=>v!=null&&p.links.ContainsKey(v)).Distinct().ToDictionary(v=>v,v=>p.links[v]);
   if(keys.Count==0&&p.links.Count==0)return null;
   return new{host=arcade.owner,room=p.scope,session=fanSession,keys,gap=Time.unscaledTime-welcomeAt,greeted=welcomeCount};
  }
  void SaveFanEvidence(ArcadeSession a,ArcadeReceipt line=null){
   var p=roomPort;
   if(p?.remember!=true||a!=arcade||a.board==null||!p.talking)return;
   if(line!=null&&(line.kind!="audience"||!gameReceipts.Contains(line)||string.IsNullOrEmpty(line.text)))return;
   var poll=line==null?p.receipts.LastOrDefault(x=>x.round==a.round):null;
   if(poll==null&&line==null)return;
   var context=line!=null?FanContext(new[]{line.viewer}):FanContext(poll.positions.Keys);
   if(context==null)return;
   var trace=line==null?gameReceipts.Where(x=>x.round==a.round&&x.kind=="choice").ToArray():new[]{line};
   var payload=Newtonsoft.Json.JsonConvert.SerializeObject(new{directory=profileDirectory,board=a.board,trace,fan=context,live=true,roomVersion=2,publicVotes=poll==null?null:new[]{poll}});
   var exe=WorkerCall.CorePath;
   fanWrites=fanWrites.ContinueWith(_=>{
    try{
     var result=WorkerCall.Run(exe,"--arcade-fans-v1",payload,4500);
     fanFailed=Newtonsoft.Json.Linq.JObject.Parse(result)["ok"]?.ToString()!="True";
    }catch(Exception){fanFailed=true;}
   },TaskScheduler.Default);
  }
  void FanSwitch(bool on){
   ClearAudience();gameReceipts.Clear();audienceLast=-1000;
   if(roomPort!=null){roomPort.ResetLinks();roomPort.remember=on;}
  }
  string EraseFans(){
   FanSwitch(false);
   if(!fanWrites.Wait(2800))return "仍在保存，请稍后再清空。";
   string reply=WorkerCall.Run(WorkerCall.CorePath,"--arcade-fans-v1",
    Newtonsoft.Json.JsonConvert.SerializeObject(new{directory=profileDirectory,clearFans=true}),4000);
   if(Newtonsoft.Json.Linq.JObject.Parse(reply)["ok"]?.ToString()!="True")return "清空未完成。";
   fanFailed=false;return "已清空本档案的所有跨场记录。";
  }
  bool roomPaused,roomMute;
  int voteDuration=12;
  bool InputReady=>roomPort==null||(roomPort.heard>=0&&Time.realtimeSinceStartup-roomPort.heard<6);
  string RoomState(){
   var p=roomPort;
   if(!LiveActive)return "未开播 · 先打开直播窗口";
   if(p==null)return roomPaused?"已接管 · 暂停扫雷和弹幕":"本地试播 · 可以在桌面棋盘手动发弹幕";
   string status=roomPaused?"已接管":InputReady?"本机已连接":p.heard<0?"等待本机连接":"连接已断开";
   return status+(fanFailed?" · 保存失败":p.remember?" · 跨场开启":"")+(p.talking?" · 留言与投票":" · 仅投票")+"  |  留言 "+p.accepted+"  有效票 "+(arcade?.poll?.votes.Count??0)+"  去重 "+p.repeated+"  拒收 "+p.discarded;
  }
  void SilenceArcade(){
   var a=arcade;if(a==null)return;
   if(a.ownsVoice&&speechPlayer?.Busy==true&&speechOwner==null&&stage==null&&!speechPreview)StopSpeech(false,"arcade");
   a.ownsVoice=false;a.pendingLine=null;a.pendingWords=a.pendingHook=null;a.caption=null;a.air=null;a.airCatch=false;
  }
  void ClearAudience(){
   var a=arcade;if(a==null)return;
   if(a.audience.phase!=null)SilenceArcade();
   ResetAudience(a);a.audience.queue.Clear();a.audience.next=0;
   if(a.poll?.selected==null)a.poll=null;else a.poll.owner=null;
   EndCommentEditor();
  }
  void EndRoom(){
   if(roomPort!=null){roomPort.Dispose();roomPort=null;}
   ClearAudience();roomPaused=roomMute=false;
   gameReceipts.Clear();audienceLast=-1000;
  }
  string RoomManage(string cmd){
   if(cmd=="room_forget")return EraseFans();
   if(!LiveActive) return "请先打开直播窗口。";
   switch(cmd){
    case "room_stop":
     CloseArcade();CloseBroadcast();return "互动及直播窗口已关闭。请在 OBS 中单独停止推流。";
    case "room_pause":
     roomPaused=!roomPaused;ClearAudience();
     if(roomPaused)SilenceArcade();
     return roomPaused?"已暂停棋局并清空待播弹幕。":"继续当前棋局。";
    case "room_mute":
     roomMute=!roomMute;if(roomMute)SilenceArcade();
     return roomMute?"游戏语音已静音，保留字幕。":"游戏语音已恢复。";
    case "room_time":
     voteDuration=voteDuration==12?15:voteDuration==15?10:12;
     return "下一次投票将使用 "+voteDuration+" 秒。";
    case "room_link":
     ClearAudience();gameReceipts.Clear();audienceLast=-1000;
     if(roomPort!=null){roomPort.Dispose();roomPort=null;return "已撤销配对，恢复本地试播。";}
     roomPort=new AudiencePort();return "本机入口已开启，复制配对码给可信适配器。默认仅接收投票。";
    case "room_pair":
     if(roomPort==null)return "请先开启本机入口。";
     GUIUtility.systemCopyBuffer=roomPort.Pair;return "已复制本场配对码，不要公开或展示给观众。";
    case "room_fans":
     if(roomPort?.talking!=true)return "请先开启本机入口并允许选读。";
     FanSwitch(!roomPort.remember);
     return roomPort.remember?"仅记住适配器授权的常客。":"本场已停止跨场读写。";
    case "room_text":
     if(roomPort==null)return "请先开启本机入口。";
     ClearAudience();roomPort.talking=!roomPort.talking;
     roomPort.ResetLinks();roomPort.remember=false;gameReceipts.Clear();audienceLast=-1000;
     return roomPort.talking?"已允许适配器的匿名留言参与模型选读和直播展示。":"仅接收投票。";
   }
   throw new ArgumentException();
  }
  static bool RoomId(string s)=>!string.IsNullOrEmpty(s)&&s.Length<=96&&s.All(c=>c>='a'&&c<='z'||c>='A'&&c<='Z'||c>='0'&&c<='9'||c=='_'||c=='-');
  string Admit(AudiencePort port,RoomPacket e,long now){
   var a=arcade;
   if(roomPaused||!LiveActive||a==null||a.board?.state!="playing"||a.round!=e.round||a.error!=null)return "inactive";
   bool entry=e.kind=="enter";
   if(!RoomId(e.actor)||!RoomId(e.id)||(!entry&&(string.IsNullOrWhiteSpace(e.text)||e.text.Length>96||e.text.Any(char.IsControl))))return "invalid";
   if(!port.Remember(e.id,now)){port.repeated++;return "duplicate";}
   if(!port.actors.TryGetValue(e.actor,out var actor)){
    if(port.actors.Count>=8192)return "capacity";
    port.actors[e.actor]=actor="u"+(port.actors.Count+1);
   }
   if(port.remember&&port.talking){
    if(!string.IsNullOrEmpty(e.fan)){
     if(!Guid.TryParseExact(e.room,"N",out var space)||!Guid.TryParseExact(e.fan,"N",out var id)||id==Guid.Empty||space==Guid.Empty)return "invalid";
     string scope=space.ToString("N"),link=id.ToString("N");
     if(port.anonymous.Contains(actor)||port.scope!=null&&scope!=port.scope||port.links.TryGetValue(actor,out var prev)&&prev!=link||
       port.reverse.TryGetValue(link,out var other)&&other!=actor)return "restricted";
     port.scope=scope;port.links[actor]=link;port.reverse[link]=actor;
    }else if(port.links.ContainsKey(actor))return "restricted";else port.anonymous.Add(actor);
    if(entry){
     if(!port.links.ContainsKey(actor)||!string.IsNullOrEmpty(e.poll)||!string.IsNullOrEmpty(e.text))return "restricted";
     if(!port.arrivals.Add(actor))return "duplicate";
     return EnqueueChat(a,"",actor,true)?"queued":"limited";
    }
   }
   if(entry)return "restricted";
   string txt=e.text.Trim();
   string vote=txt.ToUpperInvariant() switch {"A" or "选A"=>"A","B" or "选B"=>"B",_=>null};
   if(vote!=null){
    var p=a.poll;
    if(p==null||p.id!=e.poll||e.at<p.opened||!Vote(a,vote,actor,e.at))return "closed";
    port.cast++;return "vote";
   }
   if(!port.talking||!string.IsNullOrEmpty(e.poll))return "restricted";
   if(!EnqueueChat(a,txt,actor))return "limited";
   if(port.remember)port.arrivals.Add(actor); // Never greet a late entrance after this viewer has spoken.
   port.accepted++;return "queued";
  }
  void PumpRoom(){
   var port=roomPort;if(port==null)return;
   if(!InputReady&&port.heard>=0){ClearAudience();port.heard=-2;}
   for(int i=0;i<40;i++){
    try{
     if(!port.socket.Poll(0,SelectMode.SelectRead))break;
     EndPoint sender=new IPEndPoint(IPAddress.Any,0);
     int n=port.socket.ReceiveFrom(port.buffer,ref sender);
     if(n>2048||n<32||!IPAddress.IsLoopback(((IPEndPoint)sender).Address))continue;
     var e=JsonUtility.FromJson<RoomPacket>(Encoding.UTF8.GetString(port.buffer,0,n));
     if(e==null||e.version!=1||e.token!=port.token||!RoomId(e.id))continue;
     var now=DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
     string result="stale";
     if(e.at>=now-8000&&e.at<=now+250){
      if(e.kind=="ping"){port.heard=Time.realtimeSinceStartup;result="ready";}
      else if((e.kind=="comment"||e.kind=="enter")&&InputReady)result=Admit(port,e,now);
      else result="inactive";
     }
     if(result!="ready"&&result!="queued"&&result!="vote"&&result!="duplicate")port.discarded++;
     var a=arcade;var p=a?.poll;
     string reply=Newtonsoft.Json.JsonConvert.SerializeObject(new{e.id,result,paused=roomPaused,round=a?.round,revision=a?.board?.revision,
       playing=a?.board?.state=="playing",poll=p!=null&&p.task==null?p.id:null,
       remaining=p==null?0:Mathf.Max(0,p.deadline-Time.unscaledTime),votes=p?.votes.Count??0,allowText=port.talking,allowFans=port.remember});
     port.socket.SendTo(Encoding.UTF8.GetBytes(reply),sender);
    }catch(SocketException ex){if(ex.SocketErrorCode==SocketError.WouldBlock)break;}
    catch(ArgumentException){port.discarded++;}
   }
  }
 }
}
