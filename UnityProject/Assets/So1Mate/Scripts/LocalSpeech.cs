using System;
using System.Collections.Concurrent;
using System.IO;
using System.Text;
using UnityEngine;
using Process=System.Diagnostics.Process;

namespace Mori {
 // A single local worker per player. One cancellable generation for all clauses of a displayed line.
 internal sealed class LocalSpeech : IDisposable {
  [Serializable] internal class Options { public bool speechEnabled;public string speechSpeaker="Spark";public int speechVolume=65;public string speechResidency="smart"; }
  [Serializable] class Request { public int seq,anchor,packetFrames;public string speaker,text,style,pace,focus;public bool prepare,locate,ackDraft; }
  [Serializable] class Response { public string kind,pcm;public int seq,workerMs,decodeMs,probeMs; }
  // One silent, short-lived candidate. No AudioSource or receipt until Speak adopts it.
  sealed class Draft {
   internal string text,speaker,style,pace;
   internal int seq;
   internal SpeechBeat segment;
   internal float expires;
   internal readonly System.Collections.Generic.List<float[]> chunks=new System.Collections.Generic.List<float[]>();
   internal int samples;
   // A following clause may fill its own silent PCM clip. No source,
   // current cursor, visemes or receipts are bound before adoption.
   internal AudioClip reserved;
   internal bool join;
   internal void DropClip(){
    if(reserved!=null)UnityEngine.Object.Destroy(reserved);
    reserved=null;
   }
   internal bool complete,voiced,accepted;
   internal bool Matches(string line,string voice,string mood,string speed)=>
    text==line&&speaker==voice&&style==mood&&pace==speed&&Time.realtimeSinceStartup<expires;
  }
  Draft draft;
  bool attachFocus;
  string lateFocus;
  // Keep only the newest request (including Stop) while the worker is loading
  // or blocked. Never let a full pipe stall Unity's update or shutdown.
  sealed class InputWriter {
   readonly StreamWriter input;
   readonly object gate=new object();
   string pending;
   bool accepting,writing,closed;
   internal volatile bool Failed;
   internal InputWriter(StreamWriter input){this.input=input;}
   internal void Enable(){lock(gate){accepting=true;Schedule();}}
   internal void Submit(string line){
    lock(gate){
     if(closed)return;
     pending=line;Schedule();
    }
   }
   void Schedule(){
    if(closed||!accepting||writing||pending==null)return;
    writing=System.Threading.ThreadPool.QueueUserWorkItem(Drain);
    if(!writing)Failed=true;
   }
   void Drain(object unused){
    while(true){
     string line;
     lock(gate){
      if(closed)break;
      line=pending;pending=null;
      if(line==null){writing=false;return;}
     }
     try{input.WriteLine(line);input.Flush();}
     catch(Exception){Failed=true;break;}
    }
    ClosePipe();
   }
   void ClosePipe(){try{input.Close();}catch(Exception){}}
   internal void Close(){
    lock(gate){closed=true;pending=null;if(writing)return;}
    ClosePipe();
   }
  }
  ConcurrentQueue<string> inbox;
  InputWriter writer;
  readonly AudioSource source;
  readonly SpeechMouth mouth;
  readonly SpeechMouth.Profile voices;
  readonly float[] buffer=new float[SpeechMouth.Rate*46];
  readonly string root,script;
  Process worker;
  int generation,written,onset,anchorSample;
  int reliablePairs,packetFrames,packets,fastFrames,quickPairs;
  float lastSupplyAt;
  internal int LastWorkerMs{get;private set;}
  internal int LastPacketFrames{get;private set;}
  // A code is 80 ms of speech. Keep 100 ms for low water plus
  // scheduling margin. A slow sample drops the short-packet tier immediately.
  internal static int FastTier(float seconds,int frames,int stable){
   if(seconds<.02f||frames<5||frames>8)return 0;
   float perCode=seconds/frames;
   if(stable>=2&&perCode<=.050f)return 5;
   return perCode<=.054f?6:0;
  }
  internal static int StartSamples(int frames,bool resuming,bool measured){
   if(!resuming&&measured&&frames is 5 or 6)return SpeechMouth.Rate*frames*8/100;
   return SpeechMouth.Rate/2;
  }
  internal static int StreamSize(int fast,int pairs,int misses,float age){
   if(misses!=0||age>15)return 8;
   return fast is 5 or 6?fast:PacketSize(pairs,0);
  }
  float sentAt,firstPacket,lastPairGap,pairAt,packetGuard,firstDecode;
  const float LowWater=.10f;
  // At 12.5 codes/s seven frames yield 560 ms. Leave the same 100 ms
  // low-water mark and an extra margin for frame/IPC jitter. One late pair
  // removes the qualification; after starvation stay conservative.
  internal static int PacketSize(int pairs,int underruns)=>pairs>=2&&underruns==0?7:8;
  internal static int PairQuality(int good,float gap,int frames=7,float decode=0){
   // Normalize the qualification sample, not the audio. An eight-code
   // packet takes longer to decode. Leave margin for its fixed overhead.
   // When both the first decode and the real delivery gap are available,
   // require both to fit with 50 ms to spare. Older workers need 80 ms.
   float observed=Mathf.Max(decode,gap);
   float overhead=decode>0 ? .015f : .025f;
   float predicted=frames==8 ? observed*(7f/8f)+overhead : observed;
   float limit=decode>0 ? .41f : .38f;
   return gap>=.02f&&predicted<=limit?Math.Min(good+1,2):0;
  }
  // At 12.5 codes/s an 8-frame packet lasts 640ms. Playback already
  // pauses with 100ms left, so a 610ms decoder would repeatedly stall.
  // Forecast the next delivery from this packet's cost (excluding setup)
  // and only recent, non-batched observations from the same worker.
  internal static float PacketGuard(int frames,float first,float prior,float decode=0){
   float span=frames*.08f;
   // Frame 1 through PCM conversion excludes time spent waiting for an old
   // draft, prompt prefill and transport. Only the decoder repeats per packet.
   // Keep the conservative estimate below for legacy or partial packets.
   if(decode>0&&decode<=first+.025f){
    float supply=Mathf.Max(decode,Mathf.Min(prior,decode+.03f));
    // The second chunk can take substantially longer than an isolated
    // first decode on the small tiers. Ramp in a modest reserve near
    // two thirds utilization. Already prepared time counts towards it.
    float jitter=frames<7?Mathf.Clamp01((decode/span-.60f)/.07f)*.16f:0;
    return Mathf.Clamp(Mathf.Max(jitter,supply+LowWater+.05f-span+3*Mathf.Max(0,supply-span)),0,.26f);
   }
   if(first<=span+.07f)return 0;
   if(prior>0&&prior<span-LowWater&&first<=span+.12f)return 0;
   float predicted=Mathf.Min(first-.16f,first*.8f);
   if(prior>0)predicted=Mathf.Max(predicted,Mathf.Min(first-.09f,prior));
   // Cover frame jitter and up to three more packets of accumulated
   // deficit. Never wait for an entire new packet just to begin speaking.
   return Mathf.Clamp(predicted+LowWater+.04f-span+3*Mathf.Max(0,predicted-span),0,.26f);
  }
  internal static float BufferWait(float guard,float age,bool recovering,int samples,bool sealedClip){
   if(sealedClip||samples>=SpeechMouth.Rate*.8f)return 0;
   // A recovery already has the unplayed end of the previous packet.
   // Refill with a little headroom rather than stuttering every packet.
   if(recovering)guard=Mathf.Max(.16f,guard);
   return Mathf.Max(0,guard-Mathf.Max(0,age));
  }
  internal static bool FullPacket(int frames,string pcm){
   // Mono 16-bit PCM, base64. The final flush is often much shorter
   // than a complete packet and cannot predict sustained throughput.
   return pcm!=null&&pcm.Length>=((frames*(SpeechMouth.Rate*8/100)*2+2)/3)*4;
  }
  void ObserveChunk(float now,Response packet){
   if(++packets==1){
    firstPacket=now;
    LastWorkerMs=packet.workerMs;
    LastPacketFrames=packetFrames;
    firstDecode=packet.decodeMs>0&&packet.decodeMs<=packet.workerMs&&FullPacket(packetFrames,packet.pcm)
      ?packet.decodeMs*.001f:0;
    packetGuard=PacketGuard(packetFrames,now-sentAt,now-pairAt<15?lastPairGap:0,firstDecode);
    // Leave extra headroom on slow decoders. Buffered drafts and fully
    // synthesized utterances still start immediately via BufferWait.
    if(packetFrames<7&&(firstDecode<=0||firstDecode>packetFrames*.054f)){
     fastFrames=quickPairs=0;
    }
    if(firstDecode+LowWater>=packetFrames*.08f-(packetFrames<7?.025f:.075f))
     packetGuard=Mathf.Max(packetGuard,Underruns>0?.18f:.12f);
    Trace($"packet {packetFrames} first {(now-sentAt)*1000:F0}ms worker={packet.workerMs}ms decode={packet.decodeMs}ms guard={packetGuard*1000:F0}ms");
   }else if(packets==2){
    if(!FullPacket(packetFrames,packet.pcm))return;
    float gap=now-firstPacket;
    // Drafts can be delivered together after a stall. Such observations
    // do not establish that the GPU can sustain a smaller buffer.
    if(gap>=.02f&&firstDecode>0){
     var cost=Mathf.Max(gap,firstDecode);
     quickPairs=cost<=packetFrames*.050f?Math.Min(2,quickPairs+1):0;
     fastFrames=FastTier(cost,packetFrames,quickPairs);
     // On a cold GPU the first decode includes clock ramp. Only admit
     // six codes when the next measured gap confirms sustainable output.
     if(fastFrames==0&&firstDecode<=packetFrames*.059f&&gap<=packetFrames*.054f)
      fastFrames=6;
     lastSupplyAt=now;
    }else fastFrames=quickPairs=0;
    reliablePairs=PairQuality(reliablePairs,now-firstPacket,packetFrames,firstDecode);
    if(now-firstPacket>=.02f){lastPairGap=now-firstPacket;pairAt=now;}
    Trace($"packet {packetFrames} next {(now-firstPacket)*1000:F0}ms");
   }
  }
  int lastCursor;
  // Only read synchronously by the speech-ended callback. The cursor may
  // already be past the written PCM after a Unity frame hitch.
  internal float QuietAtEnd {get;private set;}
  internal static float PlayedQuiet(float[] pcm,int count,int cursor){
   if(pcm==null||count<=0||count>pcm.Length||cursor<count)return 0;
   int rate=SpeechMouth.Rate;
   int i=count,stop=Math.Max(0,count-rate/4);
   // Never remove samples or search across an interior consonant.
   while(i>stop&&Mathf.Abs(pcm[i-1])<=.001f)i--;
   return Math.Min(.5f,(cursor-i)/(float)rate);
  }
  float progressAt;
  bool started;
  internal Action<string,int,int> Ended;
  bool anchorPending;
  int focusSample=-1,focusFloor=-1;
  internal bool OnDemand=>options.speechResidency=="eco";
  internal static bool ReleaseIdle(string mode,bool enabled,float idle,bool pressure){
   if(!enabled||mode=="eco")return idle>=30;
   if(mode=="resident")return false;
   return idle>=900||(pressure&&idle>=30);
  }
  // A trailing pause can be identified before speech recognition has the
  // next word. This bound must never authorise playback or count as alignment.
  internal bool TimingAvailable { get; private set; }
  internal bool NeedsPauseContext=>!complete&&written<SpeechMouth.Rate*.82f;
  internal float FocusFloorSeconds=>focusFloor<0||onset<0?-1:Mathf.Max(0,focusFloor-onset)/(float)SpeechMouth.Rate;
  internal float FocusSeconds=>focusSample<0||onset<0?-1:Mathf.Max(0,focusSample-onset)/(float)SpeechMouth.Rate;
  internal string Style{get;private set;}
  internal float SpokenSeconds=>onset<0?0:Mathf.Max(0,Math.Min(Cursor,written)-onset)/(float)SpeechMouth.Rate;
  internal bool Audible=>Playing&&onset>=0&&Cursor>=onset;
  internal bool CueReady=>Audible&&!anchorPending&&(anchorSample<0||Cursor>=anchorSample);
  internal float Remaining=>complete?Math.Max(0,written-Cursor)/(float)SpeechMouth.Rate:float.PositiveInfinity;
  bool complete,paused;
  float lastPacket,idleSince,loadingSince,requestedAt;
  // Each milestone has its own budget. A queued preview must not expire while the model loads.
  internal const float StartupLimit=300f;
  float phaseSince,retryAt,exitSeenAt;
  string startupPhase;
  bool warmed;
  int transientFailures;
  internal bool RetryDue=>Error!=null&&retryAt>0&&Time.realtimeSinceStartup>=retryAt;
  internal void AllowRetry(){transientFailures=0;retryAt=0;}
  internal static bool Expired(string phase,float elapsed,float total){
   float budget=phase=="model"?240f:phase=="alignment"?60f:phase=="priming"?90f:180f;
   return elapsed>budget||total>StartupLimit;
  }
  void Trace(string milestone){
   Debug.Log($"Local speech {milestone} at {Time.realtimeSinceStartup-loadingSince:F1}s");
  }
  void Advance(string next,float now){
   startupPhase=next;phaseSince=now;Trace(next);
  }
  internal bool Loading=>worker!=null&&!Ready;
  internal string Phase=>Loading?startupPhase:paused?"buffering":
   Busy?(Playing?"playing":!warmed&&written==0?"warmup":"synthesis"):Ready?"ready":options.speechEnabled?"standby":"off";
  internal int Elapsed=>Loading||Busy?Mathf.Max(0,(int)(Time.realtimeSinceStartup-(Loading?loadingSince:requestedAt))):0;
  float[] reference;
  internal Options options=new Options();
  internal bool Ready{get;private set;}
  internal bool Busy{get;private set;}
  internal AudioSource Audio=>source;
  internal bool Playing=>source.isPlaying;
  internal int Cursor=>source.clip!=null?source.timeSamples:0;
  internal int Underruns{get;private set;}
  internal int PreparationHits{get;private set;}
  internal string Error{get;private set;}
  internal static bool Designed(string name)=>name is "Spark" or "Mochi" or "Soda" or "So1Fish";
  internal static string ResolveSpeaker(string name)=>name is "Vivian" or "Serena"||Designed(name)?name:"Spark";
  string Speaker=>ResolveSpeaker(options.speechSpeaker);
  string Weights=>Path.Combine(root,Designed(Speaker)?"Base":"model");
  internal bool Installed=>File.Exists(script)&&File.Exists(Python)&&File.Exists(Path.Combine(Weights,"model.safetensors"))&&
   File.Exists(Path.Combine(Weights,"speech_tokenizer","model.safetensors"))&&
   (!Designed(Speaker)||File.Exists(Path.Combine(Path.GetDirectoryName(script),"Voices",Speaker+".wav")));
  string Python=>Path.Combine(root,"env","Scripts","python.exe");

  internal LocalSpeech(GameObject host,SpeechMouth mouth,string root,string script,SpeechMouth.Profile voices){
   this.mouth=mouth;this.root=root;this.script=script;this.voices=voices;
   if(UnityEngine.Object.FindFirstObjectByType<AudioListener>()==null)host.AddComponent<AudioListener>();
   var voice=new GameObject("Local character voice");voice.transform.SetParent(host.transform,false);
   source=voice.AddComponent<AudioSource>();
   source.playOnAwake=false;source.spatialBlend=0;source.bypassEffects=false;
  }
  internal void Wake(bool preheat=false){
   if(worker!=null)return;
   if(!Installed){Error="未安装本地 Qwen3-TTS 语音包。";return;}
   Error=null;Ready=warmed=false;retryAt=0;exitSeenAt=-1;loadingSince=Time.realtimeSinceStartup;
   reliablePairs=fastFrames=quickPairs=LastWorkerMs=LastPacketFrames=0;lastPairGap=packetGuard=lastSupplyAt=0;
   Advance("starting",loadingSince);
   try{
    int hostPid;
    using(var host=Process.GetCurrentProcess())hostPid=host.Id;
    var start=new System.Diagnostics.ProcessStartInfo(Python,"-I -B -u \""+script+"\" \""+root+"\""+(Designed(Speaker)?" designed":" custom")+" "+(preheat?Speaker:"-")+" "+hostPid){
     UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,RedirectStandardOutput=true,
     RedirectStandardError=true,StandardOutputEncoding=Encoding.UTF8,WorkingDirectory=root
    };
    var cache=Path.Combine(root,"cache");Directory.CreateDirectory(cache);
    foreach(var name in new[]{"TEMP","TMP","HF_HOME","TORCH_HOME","NUMBA_CACHE_DIR","MPLCONFIGDIR","XDG_CACHE_HOME"})
     start.EnvironmentVariables[name]=cache;
    // Contain native thread pools in the local speech worker only.
    // CUDA still synthesizes audio. Keep explicit operator overrides.
    foreach(var variable in new[]{"OMP_NUM_THREADS","MKL_NUM_THREADS","OPENBLAS_NUM_THREADS"})
     if(string.IsNullOrEmpty(start.EnvironmentVariables[variable]))start.EnvironmentVariables[variable]="1";
    if(string.IsNullOrEmpty(start.EnvironmentVariables["OMP_WAIT_POLICY"]))start.EnvironmentVariables["OMP_WAIT_POLICY"]="PASSIVE";
    start.EnvironmentVariables["PYTHONIOENCODING"]="utf-8";
    // Strip inherited credentials and diagnostic paths from the offline inference process.
    foreach(string key in new System.Collections.ArrayList(start.EnvironmentVariables.Keys)){
     if(key.IndexOf("TOKEN",StringComparison.OrdinalIgnoreCase)>=0||key.IndexOf("API_KEY",StringComparison.OrdinalIgnoreCase)>=0||
        key.IndexOf("SECRET",StringComparison.OrdinalIgnoreCase)>=0||key.StartsWith("SO1MATE_")||key.StartsWith("MORI_"))
      start.EnvironmentVariables.Remove(key);
    }
    var proc=new Process{StartInfo=start};
    // Capture this process's queue. A late callback cannot enter a replacement worker.
    var messages=inbox=new ConcurrentQueue<string>();
    proc.OutputDataReceived+=(sender,e)=>{if(e.Data==null||e.Data.StartsWith("{"))messages.Enqueue(e.Data);};
    proc.ErrorDataReceived+=(sender,e)=>{}; // do not copy Python traces or dialogue into the player log
    worker=proc;proc.Start();writer=new InputWriter(proc.StandardInput);
    proc.BeginOutputReadLine();proc.BeginErrorReadLine();
    idleSince=lastPacket=Time.realtimeSinceStartup;
   }catch(Exception){Fail();}
  }
  void Write(string text,string style=null,string pace=null,int anchor=0,string focus=null,bool prepare=false){
   packets=0;sentAt=Time.realtimeSinceStartup;packetFrames=StreamSize(fastFrames,reliablePairs,Underruns,sentAt-lastSupplyAt);
   Send(new Request{seq=++generation,text=text,speaker=Speaker,style=style,pace=pace,anchor=anchor,focus=focus,prepare=prepare,ackDraft=prepare,packetFrames=packetFrames});
  }
  void Send(Request req){
   // ASCII escapes also work on Windows processes whose stdin uses the local code page.
   var line=JsonUtility.ToJson(req);
   var ascii=new StringBuilder();
   foreach(var c in line){if(c>127)ascii.Append("\\u").Append(((int)c).ToString("x4"));else ascii.Append(c);}
   writer.Submit(ascii.ToString());
  }
  internal bool Prepare(string text,string style,string pace){
   // Never launch an idle engine or displace a preview, playback or its buffering.
   return !Busy&&PrepareDraft(text,style,pace,null);
  }
  // The caller has released the current word locator. Only lend the worker
  // to a following segment when the current audio can finish entirely locally.
  internal bool PrepareNext(SpeechBeat next,bool sealedLead=false){
   if(next==null||!Ready||draft!=null||Busy&&(!started||!complete||(!Audible&&!sealedLead)||
      paused||anchorPending||attachFocus||Remaining<=0))return false;
   bool prepared=PrepareDraft(next.text?.Trim(),next.style,next.pace,next);
   if(prepared&&Busy)Trace($"next segment preparing with {Remaining:F3}s left");
   return prepared;
  }
  bool PrepareDraft(string text,string style,string pace,SpeechBeat segment){
   if(worker==null||Error!=null||writer.Failed)return false;
   if(!options.speechEnabled||options.speechVolume<=0||string.IsNullOrWhiteSpace(text)||text.Length>140){
    CancelPreparation();return false;
   }
   if(draft!=null&&draft.seq==generation&&draft.segment==segment&&draft.Matches(text,Speaker,style,pace))return true;
   draft?.DropClip();
   draft=new Draft{text=text,speaker=Speaker,style=style,pace=pace,segment=segment,expires=Time.realtimeSinceStartup+30f};
   try{Write(text,style,pace,prepare:true);draft.seq=generation;return true;}
   catch(Exception){CancelPreparation();return false;}
  }
  // A later segment must be revealed by the same score. Matching text alone
  // cannot adopt it. Speak still rechecks its voice, wording, pace and expiry.
  internal void RevealSegment(SpeechBeat segment,Action speak,bool joined=false){
   if(draft!=null){
    if(segment!=null&&draft.segment==segment){draft.segment=null;draft.join=joined&&!segment.pinned;}
    else CancelPreparation();
   }
   try{speak();}
   finally{CancelPreparation();} // skipped, muted or rejected before Speak
  }
  internal void CancelPreparation(){
   if(draft==null)return;
   draft.DropClip();draft=null;
   if(worker!=null)try{Write("");}catch(Exception){}
  }
  internal void Speak(string text,string style="neutral",string pace=null,int anchor=0,string focus=null){
   if(Busy)Stop();
   Wake();if(worker==null){CancelPreparation();return;}
   reference=voices?.For(Speaker);
   if(reference==null||reference.Length!=5*SpeechMouth.Features){Fail();return;}
   var candidate=draft;draft=null;
   Busy=true;requestedAt=lastPacket=Time.realtimeSinceStartup;
   Style=style;focusFloor=focusSample=onset=anchorSample=-1;anchorPending=anchor>0;
   try{
    // Anchors can change phrasing and the instruction before the cue.
    if(anchor==0&&candidate!=null&&candidate.segment==null&&candidate.seq==generation&&candidate.Matches(text,Speaker,style,pace)){
     Trace(candidate.complete?"prepared audio hit":"prepared stream adopted");
     attachFocus=true;lateFocus=focus;
     if(candidate.accepted)SendFocus();
     bool reserved=candidate.reserved!=null;
     if(reserved){source.clip=candidate.reserved;candidate.reserved=null;}
     foreach(var pcm in candidate.chunks)Append(pcm,reserved);
     complete=candidate.complete;
     PreparationHits++;
     // Speak was authorized and the new text has now been exposed. Arm an
     // eligible prepared clause on this frame rather than waiting for Update
     // again. A stalled render no longer adds an entire frame to the silence.
     if(candidate.join&&onset>=0&&written>0&&!Playing){
      source.volume=Mathf.Clamp01(options.speechVolume*.01f);
      if(StartBuffered(Time.realtimeSinceStartup,written))Trace("joined on reveal");
     }
    }else Write(text,style,pace,anchor,focus);
   }catch(Exception){Fail();}
   finally{candidate?.DropClip();}
  }
  void ResetAudio(string state){
   if(Busy){
    int total=complete&&onset>=0?written-onset:0;
    int played=started&&onset>=0?Math.Max(0,Math.Min(written,Math.Max(lastCursor,Cursor))-onset):0;
    QuietAtEnd=state=="completed"&&started&&complete?PlayedQuiet(buffer,written,Cursor):0;
    Busy=false;
    try{Ended?.Invoke(state,played,total);}
    catch(Exception e){Debug.LogWarning("Speech receipt: "+e.GetType().Name);}
   }
   QuietAtEnd=0;
   source.Stop();
   if(source.clip!=null){var clip=source.clip;source.clip=null;UnityEngine.Object.Destroy(clip);}
   mouth.Clear();focusFloor=focusSample=onset=-1;lastCursor=written=0;started=paused=complete=attachFocus=false;lateFocus=null;
   idleSince=Time.realtimeSinceStartup;
  }
  internal void Stop(){
   CancelPreparation();
   if(!Busy)return;
   ResetAudio("interrupted");
   if(worker!=null)try{Write("");}catch(Exception){Fail();}
  }
  float[] Decode(string data,int offset){
   var bytes=Convert.FromBase64String(data);
   int count=bytes.Length/2;
   if(count<=0||bytes.Length%2!=0||offset+count>buffer.Length)throw new InvalidDataException();
   var pcm=new float[count];
   for(int i=0;i<count;i++)pcm[i]=BitConverter.ToInt16(bytes,2*i)/32768f;
   return pcm;
  }
  void Cache(Response packet){
   if(packet.kind=="draft_ready"){draft.accepted=true;return;}
   if(packet.kind=="end"&&draft.voiced){draft.complete=true;return;}
   if(packet.kind!="chunk"||draft.complete){CancelPreparation();return;}
   try{
    var pcm=Decode(packet.pcm,draft.samples);
    if(draft.segment!=null){
     draft.reserved??=AudioClip.Create("Prepared clause",buffer.Length,1,SpeechMouth.Rate,false);
     if(!draft.reserved.SetData(pcm,draft.samples))throw new InvalidOperationException();
    }
    draft.voiced=draft.voiced||Array.Exists(pcm,x=>Mathf.Abs(x)>.012f);
    draft.chunks.Add(pcm);draft.samples+=pcm.Length;
   }catch(Exception){CancelPreparation();}
  }
  // The worker must have taken the draft out of both coalescing queues
  // before a locate-only control can safely follow that same sequence.
  void SendFocus(){
   if(!attachFocus)return;
   if(!string.IsNullOrEmpty(lateFocus))Send(new Request{seq=generation,text="",locate=true,focus=lateFocus});
   attachFocus=false;lateFocus=null;
  }
  void Append(float[] pcm,bool reserved=false){
   // Ignore lead-in silence for the first gesture. Keep the unmodified PCM for lip analysis.
   if(onset<0){
    int first=Array.FindIndex(pcm,x=>Mathf.Abs(x)>.012f);
    if(first>=0)onset=written+first;
   }
   if(written==0){
    Trace($"first audio after request {Time.realtimeSinceStartup-requestedAt:F3}s");
    warmed=true;AllowRetry();
    SendFocus(); // Compatibility with workers without the draft acknowledgement.
   }
   if(source.clip==null)source.clip=AudioClip.Create("Local speech",buffer.Length,1,SpeechMouth.Rate,false);
   if(!reserved&&!source.clip.SetData(pcm,written))throw new InvalidOperationException();
   Array.Copy(pcm,0,buffer,written,pcm.Length);written+=pcm.Length;
  }
  // Seek over digital padding only on the initial start. Keep every sample in
  // the original clock so uLipSync, ASR anchors and receipts agree. Preserve
  // a soft attack and the usual streaming reserve even on an incomplete clip.
  internal static int LeadPadding(float[] pcm,int available,int spokenOnset,bool sealedClip){
   const int rate=SpeechMouth.Rate;
   int keep=rate*80/1000,limit=Math.Min(available,spokenOnset);
   if(limit<=keep)return 0;
   int first=0;
   while(first<limit&&Mathf.Abs(pcm[first])<=.0005f)first++;
   int skip=Math.Min(first-keep,rate*280/1000);
   // A first 8-code packet can be only just long enough for the following
   // decode under GPU load. Do not spend that reserve on a shorter lead.
   if(!sealedClip)skip=Math.Min(skip,available-rate*640/1000);
   return skip>=rate/50?skip:0;
  }
  // Only digital lead-in guaranteed to survive LeadPadding may contribute
  // to a conversational breath. Do not delete, fade, or concatenate audio.
  internal static float SafeLead(float[] pcm){
   if(pcm==null)return 0;
   int i=0,limit=Math.Min(pcm.Length,SpeechMouth.Rate*80/1000);
   while(i<limit&&Mathf.Abs(pcm[i])<=.0005f)i++;
   return i/(float)SpeechMouth.Rate;
  }
  internal float PreparedLead(SpeechBeat next){
   if(next==null||next.pinned||draft==null||draft.segment!=next||draft.seq!=generation||
      !draft.voiced||draft.chunks.Count==0||!draft.Matches(next.text?.Trim(),Speaker,next.style,next.pace))return 0;
   return SafeLead(draft.chunks[0]);
  }
  // Both adoption and normal playback must observe the same buffer reserve.
  bool StartBuffered(float now,int left){
   if(started&&!paused||Playing||!complete&&left<StartSamples(packetFrames,paused,firstDecode>0))return false;
   float age=now-(paused?lastPacket:firstPacket);
   if(BufferWait(packetGuard,age,paused,left,complete)>0)return false;
   if(!complete&&(paused||packetGuard>0))
    Trace($"stream reserve {(paused?"resume":"start")} age={age*1000:F0}ms buffered={left*1000f/SpeechMouth.Rate:F0}ms");
   if(paused)source.UnPause();
   else{
    int skip=LeadPadding(buffer,written,onset,complete);
    if(skip>0){source.timeSamples=skip;Trace($"lead padding {skip} samples");}
    source.Play();
   }
   started=true;paused=false;progressAt=now;
   return true;
  }
  internal void Tick(){
   if(worker==null)return;
   try{
    float now=Time.realtimeSinceStartup;
    if(draft!=null&&(now>=draft.expires||!options.speechEnabled||options.speechVolume<=0||draft.speaker!=Speaker))
     CancelPreparation();
    int available=written;
    while(inbox.TryDequeue(out string line)){
     if(line==null){Fail("语音进程已退出或连接中断，请重新试听。",true);return;}
     var r=JsonUtility.FromJson<Response>(line);
     if(r.kind=="loading"){Advance("model",now);continue;}
     if(r.kind=="alignment"){writer.Enable();Advance("alignment",now);continue;}
     if(r.kind=="timing"){TimingAvailable=true;continue;}
     if(r.kind=="priming"){Advance("priming",now);continue;}
     if(r.kind=="primed"){
      warmed=true;
      fastFrames=FastTier(r.probeMs*.001f,6,0);
      lastSupplyAt=now;
      Trace($"primed probe={r.probeMs}ms tier={fastFrames}");continue;
     }
     if(r.kind=="pressure"){
      if(Ready&&!Busy&&ReleaseIdle(options.speechResidency,options.speechEnabled,now-idleSince,true)){
       Trace("release under pressure");Dispose();return;
      }
      continue;
     }
     if(r.kind=="ready"){writer.Enable();Ready=true;idleSince=requestedAt=lastPacket=now;Trace("ready");continue;}
     if(r.kind=="offline"||r.kind=="oom"||r.kind=="no_cuda"){
      Fail(r.kind=="oom"?"显存不足，请释放显存后重新试听。":r.kind=="no_cuda"?"CUDA 不可用，请检查 NVIDIA 显卡和驱动。":"语音引擎启动失败，请检查语音包后重试。");return;
     }
     if(r.seq!=generation)continue;
     if(r.kind=="chunk")ObserveChunk(Time.realtimeSinceStartup,r);
     // A sealed current clip may still be playing. Draft packets, including
     // their end/error events, never touch that clip's cursor, lips or receipt.
     if(draft!=null){if(r.seq==draft.seq)Cache(r);continue;}
     if(!Busy)continue;
     if(r.kind=="draft_ready"){SendFocus();continue;}
     if(r.kind=="draft_oom"){Fail("显存不足，请释放显存后重新试听。");return;}
     if(r.kind=="end"){complete=true;anchorPending=false;continue;}
     if(r.kind=="focus_floor"){
      if(int.TryParse(r.pcm,out int bound)&&bound>focusFloor&&bound<written)focusFloor=bound;
      continue;
     }
     if(r.kind=="focus"){
      if(focusSample<0&&int.TryParse(r.pcm,out int sample)&&sample>=0&&sample<written)focusSample=sample;
      continue;
     }
     if(r.kind=="anchor"){anchorSample=written;anchorPending=false;continue;}
     if(r.kind!="chunk"){Fail();return;}
     Append(Decode(r.pcm,written));
     lastPacket=now;
    }
    if(worker.HasExited||writer.Failed){
     // Let the async stdout reader deliver a final typed failure before EOF.
     if(exitSeenAt<0)exitSeenAt=now;
     if(now-exitSeenAt>1f)Fail("语音进程已退出或连接中断，请重新试听。",true);
     return;
    }
    if(Loading){
     if(Expired(startupPhase,now-phaseSince,now-loadingSince)){
      string step=startupPhase=="model"?"语音模型加载":startupPhase=="alignment"?"语音定位初始化":startupPhase=="priming"?"语音预热":"语音引擎启动";
      Fail(step+"超时，可稍后重新试听。",true);
     }
     return;
    }
    if(!Busy){if(ReleaseIdle(options.speechResidency,options.speechEnabled,now-idleSince,false))Dispose();return;}
    if(!complete&&now-lastPacket>(warmed?25f:90f)){
     Fail(warmed?"语音合成超时，请重新试听。":"首次语音预热超时，请重新试听。",true);return;
    }
    if(complete&&onset<0){Fail("语音合成未产生可播放的声音，请重新试听。");return;}
    // A long frame can run past the last decoded sample into the empty
    // portion of the clip. Resume from that boundary, preserving late PCM.
    if(started&&written>available&&Cursor>available){
     source.timeSamples=available;if(!paused)Underruns++;
    }
    int left=written-Cursor;
    source.volume=Mathf.Clamp01(options.speechVolume*.01f);
    if(started&&complete&&left<=0){ResetAudio("completed");return;}
    if(started&&!paused){
     if(Cursor>lastCursor){lastCursor=Math.Min(written,Cursor);progressAt=now;}
     if((!Playing&&lastCursor>0)||now-progressAt>25f){
      Fail("语音播放中断，请检查音频设备后重新试听。",true);return;
     }
    }
    // Count silent draft time towards the guard. It does not move the
    // sample clock, audio anchor, receipt, or time of the first lip pose.
    if((!started||paused)&&StartBuffered(now,left))left=written-Cursor;
    if(Playing&&!complete&&left<SpeechMouth.Rate*LowWater){
     source.Pause();paused=true;Underruns++;
    }
    if(Playing)mouth.Sample(buffer,Cursor,written,reference);
    else mouth.Clear();
   }catch(Exception e){Debug.LogWarning("Speech transport: "+e.GetType().Name);Fail();}
  }
  void Fail(string reason=null,bool transient=false){
   bool starting=!Ready;
   string phase=Phase;
   Shutdown("failed");Error=reason??(starting?"语音引擎启动失败，请检查语音包。":"语音合成失败，请重新试听。");
   // Retry once on a future reply only. Never speak a stale line or loop on a broken installation.
   retryAt=transient&&transientFailures++==0?Time.realtimeSinceStartup+15f:0;
   Trace($"failure [{phase}] {Error}");
  }
  public void Dispose()=>Shutdown("interrupted");
  void Shutdown(string state){
   draft?.DropClip();draft=null;
   ResetAudio(state);Ready=warmed=TimingAvailable=false;Error=null;
   var old=worker;worker=null;
   if(old!=null){
    try{if(!old.HasExited)old.Kill();}catch(Exception){}
    writer?.Close();writer=null;
    old.Dispose();
   }
   inbox=null;
  }
 }
}
