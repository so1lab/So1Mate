using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using UnityEngine;

namespace Mori {
 public sealed partial class So1MateApp {
  [Serializable] sealed class MediaReading {
   public string playback,title,artist,audio,output;
  }
  sealed class MediaProbe {
   public Process process;
   public volatile string line;
   public long received;
  }
  sealed class FolderReader {
   public FileSystemWatcher watcher;
   public int changes,failed;
  }

  MediaProbe mediaProbe;
  MediaReading mediaReading;
  float nextMediaStart;
  string lastMediaLine;
  FolderReader folderReader;
  int folderWatchChanges;
  string folderWatchStatus="stopped",folderWatchChangedAt;

  bool MusicSwayAllowed=>(!LifeEnabled||living?.choice.kind=="listen")&&Settings.senseMusic&&desktopObservation?.playback=="playing"&&mind.Autonomous&&
   mind.State=="Idle"&&!QuietCompany&&!DesktopObservationQuiet&&PresentationNow.AutomaticReaction&&
   !desktopExpanded&&!DesktopEngaged&&!perched&&Time.time>=dialogueNodUntil;

  void StartMediaProbe(float now){
   nextMediaStart=now+12;
   var path=ApplicationAsset("So1Mate-windows-media.ps1");
   if(!File.Exists(path))return;
   var probe=new MediaProbe();
   var shell=Path.Combine(Environment.SystemDirectory,"WindowsPowerShell/v1.0/powershell.exe");
   try{
    // Execute the bundled, local script without relying on the user's PowerShell profile.
    var encoded=Convert.ToBase64String(Encoding.Unicode.GetBytes("& {\n"+File.ReadAllText(path)+"\n}"+(Settings.senseMusic?"":" -SkipMusic")+(Settings.senseAudio?"":" -SkipAudio")));
    probe.process=new Process{StartInfo=new ProcessStartInfo(shell,"-NoLogo -NoProfile -NonInteractive -EncodedCommand "+encoded){
     UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,StandardOutputEncoding=Encoding.UTF8}};
    probe.process.OutputDataReceived+=(_,output)=>{
     if(string.IsNullOrEmpty(output.Data)||output.Data.Length>4096)return;
     probe.line=output.Data;Interlocked.Exchange(ref probe.received,Stopwatch.GetTimestamp());
    };
    probe.received=Stopwatch.GetTimestamp();
    probe.process.Start();probe.process.BeginOutputReadLine();
    mediaProbe=probe;
   }catch(Exception error)when(error is IOException or InvalidOperationException or System.ComponentModel.Win32Exception){
    probe.process?.Dispose();
   }
  }

  void StopMediaProbe(){
   var probe=mediaProbe;mediaProbe=null;mediaReading=null;lastMediaLine=null;
   if(probe?.process==null)return;
   try{if(!probe.process.HasExited)probe.process.Kill();}
   catch(Exception error)when(error is InvalidOperationException or System.ComponentModel.Win32Exception){}
   finally{probe.process.Dispose();}
  }

  void ConfigureFolderWatch(bool enabled){
   if(!enabled){StopFolderWatch();return;}
   if(folderReader!=null)return;
   var path=capabilityJournal?.Folder.path;
   if(string.IsNullOrEmpty(path)||!Directory.Exists(path))throw new InvalidOperationException("请先授权一个可用的本地文件夹。");
   var reader=new FolderReader();
   try{
    reader.watcher=new FileSystemWatcher(path){
     IncludeSubdirectories=false,NotifyFilter=NotifyFilters.FileName|NotifyFilters.DirectoryName|NotifyFilters.LastWrite};
    reader.watcher.Created+=(_,__)=>Interlocked.Increment(ref reader.changes);
    reader.watcher.Deleted+=(_,__)=>Interlocked.Increment(ref reader.changes);
    reader.watcher.Renamed+=(_,__)=>Interlocked.Increment(ref reader.changes);
    reader.watcher.Changed+=(_,__)=>Interlocked.Increment(ref reader.changes);
    reader.watcher.Error+=(_,__)=>Interlocked.Exchange(ref reader.failed,1);
    reader.watcher.EnableRaisingEvents=true;folderReader=reader;
    folderWatchChanges=0;folderWatchChangedAt=null;folderWatchStatus="watching";
   }catch(Exception error)when(error is ArgumentException or IOException or UnauthorizedAccessException){
    reader.watcher?.Dispose();
    throw new InvalidOperationException("这个文件夹暂时无法监听。");
   }
  }

  void StopFolderWatch(){
   folderReader?.watcher.Dispose();folderReader=null;folderWatchStatus="stopped";
   folderWatchChanges=0;folderWatchChangedAt=null;
  }

  void TickDesktopSources(DesktopObservation observation,float now){
   if(Settings.senseMusic||Settings.senseAudio){
    if(mediaProbe!=null&&(mediaProbe.process.HasExited||
       (Stopwatch.GetTimestamp()-Interlocked.Read(ref mediaProbe.received))/(double)Stopwatch.Frequency>15))StopMediaProbe();
    if(mediaProbe==null&&now>=nextMediaStart)StartMediaProbe(now);
    string line=mediaProbe?.line;
    if(line!=null&&line!=lastMediaLine){
     lastMediaLine=line;
     try{mediaReading=JsonUtility.FromJson<MediaReading>(line);}catch(ArgumentException){mediaReading=null;}
    }
    if(Settings.senseMusic){
     observation.playback=mediaReading?.playback??(mediaProbe==null?"unavailable":"starting");
     observation.track=mediaReading?.title;observation.artist=mediaReading?.artist;
    }
    if(Settings.senseAudio){
     observation.audio=mediaReading?.audio??(mediaProbe==null?"unavailable":"starting");
     observation.audioOutput=mediaReading?.output;
    }
   }
   if(folderReader!=null){
    if(Volatile.Read(ref folderReader.failed)!=0||!Directory.Exists(capabilityJournal.Folder.path)){
     StopFolderWatch();folderWatchStatus="interrupted";
    }else{
     int changes=Interlocked.Exchange(ref folderReader.changes,0);
     if(changes>0){folderWatchChanges+=changes;folderWatchChangedAt=observation.observedUtc;}
    }
   }
   observation.folderWatching=folderReader!=null;
   observation.folderChanges=folderWatchChanges;
  }

  bool TryDesktopSourceAnswer(string command,out string reply){
   reply=null;
   switch(command){
    case "现在在听什么":case "正在播放什么":case "这首歌叫什么":
     var observed=desktopObservation;
     reply=!Settings.senseMusic?"请先在「能力」打开音乐感知。":observed?.playback=="none"?"Windows 当前没有媒体会话。":
      string.IsNullOrWhiteSpace(observed?.track)?"当前媒体会话没有提供曲名。":
      "Windows 媒体会话显示《"+observed.track+"》"+(string.IsNullOrWhiteSpace(observed.artist)?"":"，"+observed.artist)+"。";
     return true;
    case "现在的音频设备":case "现在从哪里出声":
     reply=!Settings.senseAudio?"请先在「能力」打开音频设备感知。":
      string.IsNullOrWhiteSpace(desktopObservation?.audioOutput)?"当前没有取得默认音频输出设备。":"默认音频输出是 "+desktopObservation.audioOutput+"。";
     return true;
    default:return false;
   }
  }
 }
}
