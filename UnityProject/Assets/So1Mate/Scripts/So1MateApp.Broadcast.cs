using System;
using System.IO;
using System.Linq;
using System.Collections;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using UnityEngine;
using UnityEngine.Rendering;
using Process=System.Diagnostics.Process;

namespace Mori {
 public sealed partial class So1MateApp {
  // Private local transport. Never give the capture process a management pipe or a desktop frame.
  [DllImport("kernel32.dll",CharSet=CharSet.Unicode)] static extern IntPtr CreateFileMappingW(IntPtr file,IntPtr security,uint access,uint high,uint low,string name);
  [DllImport("kernel32.dll")] static extern IntPtr MapViewOfFile(IntPtr file,uint access,uint high,uint low,UIntPtr bytes);
  [DllImport("kernel32.dll")] static extern bool UnmapViewOfFile(IntPtr view);
  [DllImport("kernel32.dll",EntryPoint="CloseHandle")] static extern bool ReleaseBroadcastMap(IntPtr map);
  BroadcastLayout liveLayout;
  string LiveFile=>Path.Combine(profileDirectory,"live-layout-v1.json");
  BroadcastLayout LiveLayout {
   get{
    if(liveLayout==null){
     try{if(File.Exists(LiveFile))liveLayout=JsonUtility.FromJson<BroadcastLayout>(File.ReadAllText(LiveFile));}catch(Exception){}
     liveLayout??=new BroadcastLayout();liveLayout.Limit();
    }
    return liveLayout;
   }
  }
  void SaveBroadcast(BroadcastLayout layout){
   if(layout==null)throw new ArgumentException("请先选择直播布局。");
   layout.Limit();
   if(layout.background==2){
    var p=layout.image;
    if(string.IsNullOrEmpty(p)||p.Length>1024||p.Length<4||p[1]!=':'||!Path.IsPathRooted(p)||
       !new[]{".png",".jpg",".jpeg"}.Contains(Path.GetExtension(p).ToLowerInvariant())||!File.Exists(p)||new FileInfo(p).Length>32*1024*1024)
     throw new ArgumentException("请选择本机的 PNG 或 JPG 图片，最大 32 MB。");
   }
   var file=LiveFile;
   File.WriteAllText(file+".tmp",JsonUtility.ToJson(layout));
   if(File.Exists(file))File.Replace(file+".tmp",file,null);else File.Move(file+".tmp",file);
   liveLayout=layout;
  }
  sealed class LiveSession {
   internal IntPtr map,data;
   internal Process child;
   internal Camera camera;
   internal RenderTexture target;
   internal byte[] pixels=new byte[BroadcastFrame.Bytes];
   internal int generation;
   internal float zoom=1,speed,lockUntil,lastTime;
   internal string shot;
   internal ArcadeSession session;
   internal bool pending;
   internal readonly List<Renderer> parts=new List<Renderer>();
   internal readonly List<int> layers=new List<int>();
  }
  LiveSession liveSession;
  bool LiveActive=>liveSession?.child!=null&&!liveSession.child.HasExited;
  string LiveMines(){
   // A direct request may supersede an idle glance or ambient pose, never a conversation, task or manual clip.
   if(arcade==null&&extensions.Find(MineId)?.enabled==true&&activity==null&&!sharingNow&&speechPlayer?.Busy!=true&&
      !ArcadeUnavailable&&
      (living?.choice.kind is "company" or "listen" or "observe")&&(mind.State is "Idle" or "Look")&&
      (!motions.ManualBusy||living.ambientClip))FinishLife("interrupted","应邀玩扫雷");
   return ToggleArcade();
  }
  string OpenBroadcast(BroadcastLayout layout){
   if(layout!=null)SaveBroadcast(layout);
   if(!SystemInfo.supportsAsyncGPUReadback)throw new InvalidOperationException("当前显卡不支持直播画面回读。");
   if(LiveActive)return "已应用到当前直播窗口。";
   CloseBroadcast();
   var s=liveSession=new LiveSession();fanSession=Guid.NewGuid().ToString("N");welcomeCount=0;welcomeAt=-1000;
   try{
    var id=Guid.NewGuid().ToString("N");
    s.map=CreateFileMappingW(new IntPtr(-1),IntPtr.Zero,4,0,BroadcastFrame.Offset+BroadcastFrame.Bytes,@"Local\So1MateLive-"+id);
    if(s.map==IntPtr.Zero)throw new IOException();
    s.data=MapViewOfFile(s.map,2,0,0,UIntPtr.Zero);
    if(s.data==IntPtr.Zero)throw new IOException();
    s.camera=new GameObject("So1Mate live portrait").AddComponent<Camera>();
    s.camera.enabled=false;
    s.target=new RenderTexture(BroadcastFrame.Side,BroadcastFrame.Side,24,RenderTextureFormat.ARGB32){antiAliasing=2};
    s.camera.CopyFrom(camera3d);s.camera.enabled=false;
    s.camera.targetTexture=s.target;s.camera.cullingMask=1<<29;
    s.camera.orthographic=true;s.camera.backgroundColor=Color.clear;s.camera.clearFlags=CameraClearFlags.SolidColor;
    s.camera.ResetProjectionMatrix();s.camera.ResetWorldToCameraMatrix();s.camera.aspect=1;
    s.child=Process.Start(new System.Diagnostics.ProcessStartInfo(ManagerPath,"--broadcast "+id+" "+Process.GetCurrentProcess().Id){UseShellExecute=false});
    desktop.BroadcastProcess=s.child.Id;
    StartCoroutine(BroadcastLoop(s));
    return "直播画面已启动，请在 OBS 中添加窗口采集。";
   }catch(Exception e){
    Debug.LogWarning("Live start: "+e.GetType().Name);CloseBroadcast();throw new InvalidOperationException("直播窗口启动失败，请检查管理程序。");
   }
  }
  void CloseBroadcast(){
   var s=liveSession;if(s==null)return;
   EndRoom();liveSession=null;desktop.BroadcastProcess=0;
   if(s.data!=IntPtr.Zero){Marshal.WriteInt32(s.data,-1);UnmapViewOfFile(s.data);}
   if(s.map!=IntPtr.Zero)ReleaseBroadcastMap(s.map);
   s.child?.Dispose();
   if(s.camera)Destroy(s.camera.gameObject);
   if(s.target)Destroy(s.target);
  }
  IEnumerator BroadcastLoop(LiveSession s){
   var end=new WaitForEndOfFrame();
   double next=0;
   while(liveSession==s){
    yield return end;
    if(liveSession!=s)yield break;
    if(!LiveActive){CloseBroadcast();yield break;}
    PumpRoom();
    double now=Time.realtimeSinceStartupAsDouble;
    if(s.pending||now<next||pet==null||avatarLoading)continue;
    next=Math.Max(next+1.0/30,now+.004);
    try{RenderBroadcast(s);}
    catch(Exception e){Debug.LogWarning("Broadcast: "+e);CloseBroadcast();}
   }
  }
  // Execute the core's lens tracks on presentation events, never on an unconfirmed move.
  void FrameStudio(LiveSession s,BroadcastFrame f){
   var a=arcade;var c=a?.cameraPlan;
   if(a!=s.session){s.lockUntil=0;s.session=a;}
   float now=Time.unscaledTime;
   bool studio=f.layout.background==0&&!f.layout.fixedCamera&&!f.layout.hideBoard;
   string shot="wide";float target=1,ease=.32f;
   if(studio&&a!=null&&c!=null){
    f.goal=a.board?.state=="won"?c.onWin:a.board?.state=="lost"?c.onLoss:c.goal;
    f.label=c.label;f.streak=a.board?.state!="playing"&&a.choice==null?"":c.streak;
    if(f.aim>=0&&a.stage.extend>.5f&&a.audience.phase==null&&a.stage.mode!="vote"){
     var tip=pet.PlayTip(Mathf.Sign(a.rect.center.x-a.x))-pet.Root.position;
     float unit=198/Mathf.Max(.1f,pet.Root.localScale.x);
     f.tipX=tip.x*unit;f.tipY=tip.y*unit;f.press=Mathf.Clamp01(a.stage.thrust);
    }
    if(a.board?.state=="lost")f.burst=Mathf.Clamp01((now-a.changed)/.6f);
    ease=c.ease;
    if(a.poll!=null)s.lockUntil=now+c.hold;
    if(arcadeImpact){
     f.depth=Mathf.Sqrt(Mathf.Clamp01(f.depth));
     shot="flight";target=c.impactZoom;ease=c.flightEase;
    }else if(now<s.lockUntil){
     shot="ballot";target=c.lockZoom;
    }else if(a.air!=null&&a.airVoice>=0&&a.air.zoom>=1&&a.air.zoom<=3.4f&&
      (a.ownsVoice||a.airCatch||a.audience.phase=="reply"||now-a.airVoice<a.air.accentAt+a.air.linger)){
     shot=a.air.segment;target=a.air.zoom;
    }else if(a.audience.phase is "read" or "beat" or "reply"){
     shot="read";target=c.readZoom;
    }else if(a.board?.state is "won" or "lost"){
     shot="settle";target=c.settleZoom;
    }else if(a.stage.readyAt>0&&a.choice?.risk>0&&!a.offered){
     shot="reach";target=c.reachZoom;
    }else{shot="board";target=c.baseZoom;}
   }else if(studio&&a!=null){target=s.zoom;shot="waiting";}
   if(!studio){s.zoom=1;s.speed=0;}
   else s.zoom=Mathf.SmoothDamp(s.zoom,target,ref s.speed,ease,24f,Mathf.Clamp(Time.unscaledTime-s.lastTime,.008f,.07f));
   s.lastTime=now;
   f.shot=shot;f.zoom=s.zoom;
   // Increase actual mesh sampling when the face fills the frame. Keep enough space for hair and gestures.
   f.optical=Mathf.Lerp(1,1.68f,Mathf.InverseLerp(1,2.88f,f.zoom));
   f.focus=Mathf.Lerp(BroadcastFrame.Foot-BroadcastFrame.Side*.5f,385,Mathf.InverseLerp(1,2.6f,f.zoom));
   // During recovery the feet travel below the nominal avatar origin.
   // Render a larger vertical margin; the compositor places the visible sole on the sill.
   if(shot=="flight"){f.optical=.85f;f.focus=213;}
   if(s.shot!=shot&&desktop.IsolatedContact)
    Debug.Log($"LENS game={arcadeNumber} rev={a?.board?.revision} frame={Time.frameCount} shot={shot} goal={f.goal} title={f.label} streak={f.streak} target={target:F2}");
   s.shot=shot;
  }
  void RenderBroadcast(LiveSession s){
   const float ppm=198;
   var root=pet.Root;
   float unit=Mathf.Max(.1f,root.localScale.x)/ppm;
   var frame=BroadcastData();FrameStudio(s,frame);
   var game=arcade;var response=game?.audience.response;
   s.camera.orthographicSize=BroadcastFrame.Side*.5f*unit/frame.optical;
   s.camera.transform.position=root.position+new Vector3(0,frame.focus*unit,-12);
   // Only avatar meshes enter this camera. Restore every layer before yielding, even for duplicate renderers.
   root.GetComponentsInChildren<Renderer>(false,s.parts);
   s.layers.Clear();
   var previous=RenderTexture.active;
   try{
    foreach(var r in s.parts){s.layers.Add(r.gameObject.layer);r.gameObject.layer=29;}
    s.camera.Render();
   }finally{
    for(int i=s.layers.Count-1;i>=0;i--)s.parts[i].gameObject.layer=s.layers[i];
    RenderTexture.active=previous;
   }
   var packet=Encoding.UTF8.GetBytes(JsonUtility.ToJson(frame));
   if(packet.Length>=BroadcastFrame.Offset-8)return;
   s.pending=true;
   AsyncGPUReadback.Request(s.target,0,TextureFormat.BGRA32,req=>{
    if(liveSession!=s)return;
    s.pending=false;
    if(req.hasError){Debug.LogWarning("Live GPU readback failed");CloseBroadcast();return;}
    req.GetData<byte>().CopyTo(s.pixels);
    // Odd sequence numbers are in progress. Skip torn frames instead of stalling Unity.
    Marshal.WriteInt32(s.data,++s.generation);
    System.Threading.Thread.MemoryBarrier();
    Marshal.WriteInt32(s.data,4,packet.Length);Marshal.Copy(packet,0,s.data+8,packet.Length);
    Marshal.Copy(s.pixels,0,s.data+BroadcastFrame.Offset,s.pixels.Length);
    System.Threading.Thread.MemoryBarrier();
    Marshal.WriteInt32(s.data,++s.generation);
    // The shared broadcast frame has been published in full. Never credit
    // a desktop-only preview when this room has a connected audience.
    if(roomPort!=null&&frame.speaker=="桌伴回应")AudienceDelivered(game,response,frame.caption);
   });
  }
  BroadcastFrame BroadcastData(){
   var f=new BroadcastFrame{layout=LiveLayout,depth=Flicking?flickSize:1,lift=Flicking?Mathf.Max(0,flickLift*flickSize):0};
   var a=arcade;var b=a?.board;
   if(b==null)return f;
   if(!f.layout.hideBoard){
    f.poll=PollNotice(a);
    if(a.poll!=null){
     f.pick=a.poll.selected?.index??-1;
     f.seconds=Mathf.Max(0,Mathf.CeilToInt(a.poll.deadline-Time.unscaledTime));
     f.first=a.poll.first;f.second=a.poll.second;
     f.votesA=a.poll.votes.Count(x=>x.text=="A");f.votesB=a.poll.votes.Count-f.votesA;
    }
    f.cells=b.cells;f.flags=a.stage.marked.ToArray();f.step=b.revision;f.state=b.state;f.last=b.last;f.round=arcadeNumber;
    f.boardRight=a.rect.center.x>a.x;
    f.aim=a.stage.extend>.46f&&b.state=="playing"?a.stage.aim:-1;
    f.status=a.error!=null?"暂时中断":a.external?"已暂停":a.audience.phase switch{
     "read"=>"正在读弹幕","beat"=>"想了一下…","reply"=>"正在回应","return"=>"回到刚才那格","check"=>"看到新弹幕",
     _=>b.state=="lost"?"踩雷了！":b.state=="won"?"全部排清！":a.stage.mode=="flag"?"确定是雷":a.stage.ponder>.55f?"再想一下…":
       a.choice==null?"正在看盘…":a.choice.reason=="opening"?"选个起点":a.choice.reason=="risk"?"要冒险了 · "+a.choice.risk+"%":"推断安全"};
   }
   if(!f.layout.hideCaptions){
    bool greeting=a.audience.cue?.mode=="welcome";
    bool read=!greeting&&(a.audience.phase is "read" or "beat");
    f.caption=read?a.audience.quote:a.audience.phase=="reply"?a.audience.cue?.text:Time.unscaledTime<a.captionUntil||a.ownsVoice?a.caption:null;
    if(a.audience.phase=="reply"&&a.audience.cue?.mode=="look"){read=true;f.caption=a.audience.quote;}
    if(!greeting&&!read&&a.audience.phase=="reply")f.aside=a.audience.quote;
    var tag=a.audience.cue?.alias;
    if(roomPort?.talking==true&&!string.IsNullOrEmpty(tag)&&tag.Length<=6&&tag.All(char.IsLetterOrDigit)){
     if(read)f.caption=tag+" · "+f.caption;
     if(!string.IsNullOrEmpty(f.aside))f.aside=tag+" · "+f.aside;
    }
    if(greeting&&a.audience.phase=="beat")f.caption=tag+" 来到直播间";
    f.speaker=read?(roomPort==null?"模拟弹幕":"观众弹幕"):"桌伴回应";
   }
   return f;
  }
 }
}
