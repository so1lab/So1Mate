using System;
using System.IO;
using System.Linq;
using System.Collections;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;

namespace Mori {
 // Attached to the isolated QA player's Unity audio mix. Does not capture the microphone or desktop.
 internal sealed class SpeechCheckTap:MonoBehaviour {
  internal float[] pcm;
  internal volatile int count;
  void OnAudioFilterRead(float[] samples,int channels){
   if(pcm==null)return;
   int at=count;
   for(int i=0;i<samples.Length&&at<pcm.Length;i+=channels)pcm[at++]=samples[i];
   count=at;
   // Preserve the QA mix in the recording without playing it on another desktop.
   System.Array.Clear(samples,0,samples.Length);
  }
 }
 public sealed partial class So1MateApp {
  #if UNITY_EDITOR
  public static void CalibrateVoicePack(){
   var folder=Environment.GetEnvironmentVariable("SO1MATE_CALIBRATION_DIR");
   if(string.IsNullOrWhiteSpace(folder))throw new ArgumentException("Missing calibration directory");
   CalibrateSpeech(folder);
  }
  #endif
  static SpeechMouth.Profile CalibrateSpeech(string path){
   float[] Profile(string speaker){
    float[] result=new float[60];
    for(int vowel=0;vowel<5;vowel++){
     byte[] bytes=File.ReadAllBytes(Path.Combine(path,speaker+vowel+".wav"));
     float[] samples=new float[(bytes.Length-44)/2];
     for(int j=0;j<samples.Length;j++)samples[j]=BitConverter.ToInt16(bytes,44+j*2)/32768f;
     var means=new float[12];var coeff=new float[12];var scores=new float[5];
     int frames=0;
     for(int j=600;j<Math.Min(samples.Length-600,55000);j+=720){
      if(SpeechMouth.Analyze(samples,j,samples.Length,result,scores,coeff)<.045f||coeff.Any(x=>!float.IsFinite(x)))continue;
      for(int k=0;k<12;k++)means[k]+=coeff[k];frames++;
     }
     if(frames<2)throw new InvalidDataException("No calibration frames for "+speaker+vowel);
     for(int k=0;k<12;k++)result[12*vowel+k]=means[k]/frames;
    }
    return result;
   }
   var data=new SpeechMouth.Profile{Vivian=Profile("Vivian"),Serena=Profile("Serena")};
   if(File.Exists(Path.Combine(path,"Spark0.wav"))){
    data.Spark=Profile("Spark");data.Mochi=Profile("Mochi");data.Soda=Profile("Soda");
   }
   if(File.Exists(Path.Combine(path,"So1Fish0.wav")))data.So1Fish=Profile("So1Fish");
   File.WriteAllText(Path.Combine(path,"SpeechProfiles.json"),JsonUtility.ToJson(data));
   return data;
  }

  // QA only. Reuse large frame buffers so long captures don't generate
  // 60+ MB of managed garbage per second on the audio/render timeline.
  // Keep the frame and its TSV row together in one bounded FIFO.
  sealed class SpeechFrameWriter : IDisposable {
   readonly BlockingCollection<(int number,byte[] pixels,string row)> queue=
    new BlockingCollection<(int number,byte[] pixels,string row)>(64);
   readonly Task writer;
   readonly ConcurrentQueue<byte[]> recycled=new ConcurrentQueue<byte[]>();
   internal byte[] Snapshot(Texture2D texture){
    var raw=texture.GetRawTextureData<byte>();
    if(!recycled.TryDequeue(out var dst)||dst.Length!=raw.Length)dst=new byte[raw.Length];
    raw.CopyTo(dst);
    return dst;
   }
   internal SpeechFrameWriter(string directory,StreamWriter records,bool compress=false){
    writer=Task.Factory.StartNew(()=>{
     foreach(var frame in queue.GetConsumingEnumerable()){
      if(frame.pixels!=null){
       if(compress){
        using var file=File.Create(Path.Combine(directory,frame.number+".deflate"));
        using var data=new System.IO.Compression.DeflateStream(file,System.IO.Compression.CompressionLevel.Fastest);
        data.Write(frame.pixels,0,frame.pixels.Length);
       }else File.WriteAllBytes(Path.Combine(directory,frame.number+".rgba"),frame.pixels);
       recycled.Enqueue(frame.pixels);
      }
      records.WriteLine(frame.row);
     }
    },System.Threading.CancellationToken.None,TaskCreationOptions.LongRunning,TaskScheduler.Default);
   }
   internal void Add(int number,byte[] pixels,string row){
    // Backpressure rather than dropping a frame. Poll the worker on saturation
    // so a disk error cannot leave the producer blocked on a full queue.
    while(true){
     if(writer.IsCompleted)writer.GetAwaiter().GetResult();
     if(queue.TryAdd((number,pixels,row),20))return;
    }
   }
   public void Dispose(){
    queue.CompleteAdding();
    try{writer.GetAwaiter().GetResult();}
    finally{queue.Dispose();writer.Dispose();}
   }
  }

  IEnumerator FilmSpokenChat(string root){
   if(string.IsNullOrEmpty(root))yield break;
   var path=Environment.GetEnvironmentVariable("SO1PET_LIVE_PROMPTS");
   if(!File.Exists(path)){Debug.LogError("FILM missing prompt file");Application.Quit(2);yield break;}
   string[] prompts=File.ReadAllLines(path).Where(x=>!string.IsNullOrWhiteSpace(x)).Take(8).ToArray();
   var v=speechPlayer;
   yield return new WaitForSecondsRealtime(2);
   Settings.quietHours=false;Settings.focus=false;mind.Quiet=false;mind.Autonomous=false;
   Settings.allowFullscreenActivity=true;
   bool sentences=Environment.GetEnvironmentVariable("SO1MATE_QA_SENTENCES")=="1";
   var config=ModelEndpoint.Normalize(new ModelProfile{enabled=true,includeMemory=true,desktopBubble=true,
     agentRuntime=sentences?"dsh":"builtin",disableWeb=sentences});
   SaveModelProfile(config,null);
   if(!hasApiKey||config.provider!="deepseek"||!v.options.speechEnabled){
    Debug.LogError("FILM credential or voice unavailable");Application.Quit(1);yield break;
   }
   float deadline=Time.realtimeSinceStartup+LocalSpeech.StartupLimit+5;
   while((!v.Ready||avatarLoading||!emotionCore.Ready)&&v.Error==null&&Time.realtimeSinceStartup<deadline)yield return null;
   if(!v.Ready||!emotionCore.Ready||avatarLoading){Debug.LogError("FILM startup failed "+v.Error);Application.Quit(1);yield break;}
   int hz=AudioSettings.outputSampleRate;
   Debug.Log($"FILM ready {modelStatus} {config.model} {v.options.speechSpeaker} {hz} perf={emotionCore.PerformanceV2}");
   liveDialogueCheck=true;
   bool presenceTest=Environment.GetEnvironmentVariable("SO1MATE_QA_PRESENCE")=="1";
   string traceFolder=Environment.GetEnvironmentVariable("SO1MATE_QA_LISTEN");
   if(presenceTest&&!CheckPresence()){Debug.LogError("PRESENCE contract failed");Application.Quit(1);yield break;}
   var rig=pet.Model.GetComponent<Animator>();
   var eye=rig.GetBoneTransform(HumanBodyBones.LeftEye);
   var head=rig.GetBoneTransform(HumanBodyBones.Head);
   Quaternion BaseEye()=>eye==null?Quaternion.identity:Quaternion.Inverse(head.rotation)*eye.rotation;
   var neutral=BaseEye();
   // End-of-frame measurements must follow the displayed skeleton. During a
   // VRMA clip the regular PetBody eye can be entirely inactive. Both rigs
   // use the same avatar and bind axes. Remove parent/head rotation and
   // report actual angular displacement (right and up positive), in degrees.
   var baseRig=pet.Model.GetComponent<UniVRM10.Vrm10Instance>();
   var leftRest=baseRig.Humanoid.LeftEye?.localRotation;
   var rightRest=baseRig.Humanoid.RightEye?.localRotation;
   static Vector2 EyeAngles(Transform bone,Quaternion? rest,Transform origin){
    if(bone==null||bone.parent==null||!rest.HasValue||origin==null)return new Vector2(float.NaN,float.NaN);
    var basis=Quaternion.Inverse(origin.rotation)*bone.parent.rotation;
    var ray=basis*bone.localRotation*Quaternion.Inverse(rest.Value)*Quaternion.Inverse(basis)*Vector3.forward;
    return Mathf.Rad2Deg*new Vector2(Mathf.Atan2(-ray.x,ray.z),Mathf.Asin(Mathf.Clamp(ray.y,-1,1)));
   }
   // Latency checks still capture the actual PCM, mouth and gesture timeline.
   // Do not block audio delivery on raw video backpressure unless filming.
   bool timingOnly=Environment.GetEnvironmentVariable("SO1MATE_QA_TIMING_ONLY")=="1";
   if(timingOnly)Debug.Log("FILM timing only: PCM and frame telemetry, no RGBA");
   var dir=Directory.CreateDirectory(Path.Combine(root,"Frames")).FullName;
   var tap=UnityEngine.Object.FindFirstObjectByType<AudioListener>().gameObject.AddComponent<SpeechCheckTap>();
   tap.pcm=new float[hz*420];
   int shot=0,round=0;
   // Only installed by the isolated film harness. Capture every accepted
   // draft, including discarded prebuffers. Do not serialize the text,
   // callbacks or untrusted log lines, and never block the mixer thread.
   var stamps=new List<string>(160){"round\tevent\tsample\tmonoMs\tutc\tframe"};
   var timer=System.Diagnostics.Stopwatch.StartNew();
   bool notedReply=false,notedPlay=false,notedOnset=false;
   void Stamp(string label){
    stamps.Add(FormattableString.Invariant($"{round}\t{label}\t{tap.count}\t{timer.Elapsed.TotalMilliseconds:F3}\t{DateTime.UtcNow:O}\t{Time.frameCount}"));
   }
   void NoteReply(){
    if(notedReply||liveModelReply==null)return;
    notedReply=true;Stamp("reply");
   }
   void SpeechLog(string message,string stack,LogType level){
    if(round==0||level!=LogType.Log||string.IsNullOrEmpty(message))return;
    if(message.StartsWith("FILM silent prepare at ",StringComparison.Ordinal))Stamp("draft");
    else if(message.StartsWith("QA visual: offered=",StringComparison.Ordinal))NoteReply();
    else if(message.StartsWith("FILM start part=",StringComparison.Ordinal)){NoteReply();Stamp("speak");}
    else if(message.StartsWith("Local speech prepared audio hit",StringComparison.Ordinal))Stamp("reuse_audio");
    else if(message.StartsWith("Local speech prepared stream adopted",StringComparison.Ordinal))Stamp("reuse_stream");
    else if(message.StartsWith("Local speech first audio after request",StringComparison.Ordinal))Stamp("buffer");
   }
   string bargeRound=Environment.GetEnvironmentVariable("SO1MATE_QA_BARGE_ROUND");
   bool later=Environment.GetEnvironmentVariable("SO1MATE_QA_AFTER_LEAD")=="1";
   float next=0;
   Texture2D frame=null;
   int length=0;
   Application.logMessageReceived+=SpeechLog;
   try{
    using var records=new StreamWriter(Path.Combine(root,"frames.tsv")){AutoFlush=true};
    records.WriteLine("frame\tsample\tround\twidth\theight\tmodel\tbusy\tplaying\tstyle\tcursor\tmouth\tface\taction\tmotion\tbeat\tgesture\tstageTime\tpose\tgaze\teyeX\teyeY\theadX\theadY\tspoken\tfocus\taligned\teyeDelay\tbodyDelay\tquote\tattention\tpreparing\treused\tpart\tpulse\tpresence\tmark\ttilt\tlean\tblink\tsmile\tapplied\tlistenerLook\tlistenerGain\tlistenerFace\tvisibleFace\tvisibleFaceWeight\teyeRig\tgazeActive\tgazeMode\tlookYaw\tlookPitch\tleftXDeg\tleftYDeg\trightXDeg\trightYDeg\tblinkWeight\tbinaryFace");
    using var frames=new SpeechFrameWriter(dir,records);
    foreach(string prompt in prompts){
     round++;liveModelReply=null;notedReply=notedPlay=notedOnset=false;
     if(Environment.GetEnvironmentVariable("SO1MATE_QA_TOUCH")=="1")yield return TouchScene(round);
     if(Environment.GetEnvironmentVariable("SO1MATE_QA_STORY")=="1")yield return StoryScene(round);
     if(Environment.GetEnvironmentVariable("SO1MATE_QA_DRIVE")=="1")yield return DriveScene(round);
     if(Environment.GetEnvironmentVariable("SO1MATE_QA_P7")=="1")yield return CoordinatorScene(round,root);
     string[] trace=string.IsNullOrEmpty(traceFolder)?null:File.ReadAllLines(Path.Combine(traceFolder,round+".tsv"));
     bool listeningCheck=trace!=null||presenceTest&&round<=2;
     int startSample=tap.count,priorUnderruns=v.Underruns;
     int meterStep=0,events=presence.Sequence;
     bool seen=false;
     float nextMeter=Time.unscaledTime;
     var input=new ControlRequest{action="desktop_editor_draft",id="qa-activity",voiceCapturing=true,voiceStartedTicks=DateTime.UtcNow.Ticks};
     if(listeningCheck){
      desktopEditing=true;desktopEditorSession=input.id;desktopEditorDeadline=nextMeter+4;
     }
     int reused=v.PreparationHits;
     Debug.Log($"FILM request {round} at {tap.count}");
     if(!listeningCheck){Stamp("submit");HandleControl(new ControlRequest{action="chat",text=prompt});}
     bool barge=false;
     int first=0;
     float since=Time.realtimeSinceStartup,done=0;
     while(Time.realtimeSinceStartup-since<95&&tap.count<tap.pcm.Length-hz){
      yield return new WaitForEndOfFrame();
      float now=Time.realtimeSinceStartup;
      if(listeningCheck&&Time.unscaledTime>=nextMeter){
       // Optional QA trace of 64ms ASR blocks at real-time playback speed.
       // No full text enters the chat path until the final submit event.
       if(events!=presence.Sequence){
        events=presence.Sequence;
        if(presence.Mark==(round==1?"pause":"follow")&&presence.Phase=="listening"&&Time.frameCount-presenceFrame<=1)seen=true;
        Debug.Log($"PRESENCE mic={round} {presence.Mark} time={now-since:F2} attention={dialogueAttention:F2} can={CanNod} phase={presence.Phase} applied={Time.frameCount-presenceFrame<=1}");
       }
       int block=(tap.count-startSample)/(hz*64/1000);
       if(trace!=null&&block<trace.Length){
        var packet=trace[Math.Max(0,block)].Split('\t');
        input.voiceEnergy=int.Parse(packet[0]);
        input.voicePreview=packet.Length>1?packet[1]:"";
        input.voicePhrase=input.voicePreview.Length>0;
        DesktopEditorRequest(input);nextMeter=Time.unscaledTime+.18f;
       }else if(trace==null&&meterStep<14){
        input.voiceEnergy=meterStep<(round==1?5:10)?32:1;input.voicePhrase=meterStep>0;
        DesktopEditorRequest(input);meterStep++;nextMeter=Time.unscaledTime+.18f;
       }else{
        if(trace==null&&!seen)Debug.LogError($"PRESENCE missed mic={round}");
        input.voiceCapturing=false;DesktopEditorRequest(input);
        listeningCheck=false;since=now;
        Debug.Log($"PRESENCE submit {round} sample={tap.count}");
        Stamp("submit");
        if(trace!=null){
         var sent=DesktopEditorRequest(new ControlRequest{action="desktop_editor_send",id=input.id,text=prompt,voiceCommitTicks=input.voiceStartedTicks});
         if(!sent.submitted)Debug.LogError("HEARING submission failed");
        }
        desktopEditing=false;desktopEditorSession=null;
        if(trace==null)HandleControl(new ControlRequest{action="chat",text=prompt});
       }
      }
      NoteReply();
      if(!notedPlay&&v.Playing){notedPlay=true;Stamp("playing");}
      if(!notedOnset&&v.Audible){notedOnset=true;Stamp("player_onset");}
      if(liveModelReply!=null&&first==0)first=tap.count;
      if(!barge&&bargeRound==round.ToString()&&(later?
        stage?.clock.index==0&&currentResponse?.speech?.completed==1&&!v.Busy:
        v.SpokenSeconds>.94f)){
       barge=true;
       var signal=new ControlRequest{action="desktop_editor_draft",id="qa-voice",voiceCapturing=true,voiceStartedTicks=DateTime.UtcNow.Ticks};
       desktopEditing=true;desktopEditorSession=signal.id;ObserveVoice(signal);
       Debug.Log("FILM barge voice_start stopped="+(!v.Busy&&!expressionPlayback.Mouth.Active));
       signal.voiceCapturing=false;ObserveVoice(signal);desktopEditing=false;desktopEditorSession=null;
      }
      if(!listeningCheck&&!modelStatusLive.pending&&liveModelReply==null&&now-since>3)break;
      if(first>0&&!v.Busy&&stage==null&&pendingTurnCue==null&&nearScene==null&&
       conversation.LastOrDefault()?.role=="assistant"&&!modelStatusLive.pending&&
       currentResponse?.actionResult is not ("loading" or "started" or "queued")){
       if(done==0)done=now;
       if(now-done>1.12f)break;
      }else done=0;
      if(now<next)continue;
      next=Mathf.Max(now,next)+.032f;
      int pos=tap.count;
      bool full=nearScene!=null||Mathf.Abs(feet.x/W-.78f)>.10f;
      int w=full?Math.Min(1280,Screen.width):Math.Min(1040,Screen.width);
      int h=full?Math.Max(1,Mathf.RoundToInt(Screen.height*(float)w/Screen.width)):Math.Min(508,Screen.height);
      if(!timingOnly){
      if(frame==null||frame.width!=w||frame.height!=h){
       if(frame!=null)Destroy(frame);
       frame=new Texture2D(w,h,TextureFormat.RGBA32,false);
      }
      if(full&&w<Screen.width){
       // Scale the final composited frame on the GPU. ReadPixels keeps the
       // same bottom-up RGBA layout as the unscaled desktop crop.
       var saved=RenderTexture.active;
       RenderTexture screen=null,scaled=null;
       try{
        screen=RenderTexture.GetTemporary(Screen.width,Screen.height,0,RenderTextureFormat.ARGB32);
        scaled=RenderTexture.GetTemporary(w,h,0,RenderTextureFormat.ARGB32);
        screen.filterMode=FilterMode.Bilinear;
        ScreenCapture.CaptureScreenshotIntoRenderTexture(screen);
        Graphics.Blit(screen,scaled);
        RenderTexture.active=scaled;
        frame.ReadPixels(new Rect(0,0,w,h),0,0,false);
       }finally{
        RenderTexture.active=saved;
        if(scaled!=null)RenderTexture.ReleaseTemporary(scaled);
        if(screen!=null)RenderTexture.ReleaseTemporary(screen);
       }
      }else frame.ReadPixels(new Rect(Screen.width-w,0,w,h),0,0,false);
      }
      ++shot;
      var renderedModel=motions.MotionFace??pet.Expressions;
      var mouth=renderedModel.ActualSpeech().Sum();
      var renderedId=expressionPlayback.ActiveId??stage?.channels.Find(e=>e.channel=="expression"&&e.state=="started")?.variantId;
      float visibleWeight=renderedModel.RenderedFaceWeight(renderedId);
      string visibleFace=visibleWeight>=.05f?renderedId:null;
      var r=currentResponse;
      var direction=head.rotation*BaseEye()*Quaternion.Inverse(neutral)*Quaternion.Inverse(head.rotation)*Vector3.back;
      var headAim=motions.MotionHeadAim??pet.HeadLocalRotation*Vector3.back;
      var visibleRig=motions.VisibleHumanoid;
      var vrm=visibleRig.GetComponent<UniVRM10.Vrm10Instance>();
      var look=vrm.Runtime.LookAt;
      var left=EyeAngles(visibleRig.LeftEye,leftRest,look.LookAtOriginTransform);
      var right=EyeAngles(visibleRig.RightEye,rightRest,look.LookAtOriginTransform);
      float blinkWeight=0;
      foreach(var pair in vrm.Runtime.Expression.ActualWeights)
       if(pair.Key.IsBlink)blinkWeight=Mathf.Max(blinkWeight,pair.Value);
      string gazeActive=stage?.channels.Find(e=>e.channel=="gaze"&&e.state=="started")?.target;
      bool binaryFace=visibleFace!=null&&renderedModel.Find(visibleFace)?.binary==true;
      var angular=FormattableString.Invariant($"\t{(motions.MotionFace!=null?"clip":"body")}\t{gazeActive}\t{stage?.clock.Speech?.gazeMode}\t{look.Yaw:F3}\t{look.Pitch:F3}\t{left.x:F3}\t{left.y:F3}\t{right.x:F3}\t{right.y:F3}\t{blinkWeight:F3}\t{binaryFace}");
      frames.Add(shot,timingOnly?null:frames.Snapshot(frame),FormattableString.Invariant($"{shot}\t{pos}\t{round}\t{w}\t{h}\t{first}\t{v.Busy}\t{v.Playing}\t{(v.Busy?v.Style:"")}\t{v.Cursor}\t{mouth:F3}\t{expressionPlayback.ActiveId??r?.expression}\t{r?.actionResult}\t{r?.action}\t{stage?.playing?.id}\t{stage?.playing?.gesture}\t{stage?.age:F3}\t{mind.State}\t{stage?.playing?.gaze}\t{direction.x:F4}\t{direction.y:F4}\t{headAim.x:F4}\t{headAim.y:F4}\t{v.SpokenSeconds:F3}\t{v.FocusSeconds:F3}\t{stage?.aligned}\t{stage?.lookDelay:F3}\t{stage?.gestureDelay:F3}\t{stage?.playing?.focusQuote}\t{dialogueAttention:F3}\t{preparingTurn!=null}\t{v.PreparationHits-reused}\t{stage?.clock.Part.id}\t{waitingPose}\t{presence.Phase}\t{presence.Mark}\t{presence.Tilt:F2}\t{presence.Lean:F2}\t{presence.Blink:F2}\t{presence.Smile:F2}\t{presenceFrame==Time.frameCount}\t{presence.Look}\t{presence.LookStrength:F3}\t{(presence.LookStrength>.015f?listenFace:null)}\t{visibleFace}\t{visibleWeight:F3}{angular}"));
     }
     Debug.Log($"FILM reuse {round} count={v.PreparationHits-reused}");
     var reply=conversation.LastOrDefault();
     Debug.Log($"FILM result {round} source={reply?.source} history={session.History.Count} input={modelStatusLive.inputTokens} output={modelStatusLive.outputTokens} gaps={v.Underruns-priorUnderruns} voiceError={v.Error} text={reply?.text}");
     if(first==0||reply?.role!="assistant"||modelStatusLive.outputTokens<1||v.Error!=null||v.Busy||stage!=null){
      Debug.LogWarning("FILM incomplete "+modelStatusLive.phase+" "+modelStatusLive.detail);break;
     }
     File.WriteAllText(Path.Combine(root,round+"-plan.json"),JsonUtility.ToJson(liveModelReply,true));
     var speechPlan=DirectiveFor(currentResponse);
     if(speechPlan!=null)File.WriteAllText(Path.Combine(root,round+"-voice.json"),JsonUtility.ToJson(speechPlan,true));
     File.WriteAllText(Path.Combine(root,round+"-receipt.json"),JsonUtility.ToJson(currentResponse,true));
     File.WriteAllText(Path.Combine(root,round+"-reply.txt"),reply.text);
     if(Environment.GetEnvironmentVariable("SO1MATE_QA_GROWTH")=="1"){
      float until=Time.realtimeSinceStartup+18;
      while((valuesCancel!=null||styleCancel!=null)&&Time.realtimeSinceStartup<until)yield return null;
      File.WriteAllText(Path.Combine(root,round+"-growth.json"),styleBook?.growth??"{}");
      Debug.Log($"GROWTH round={round} state={styleBook?.growth?.Length??0} pending={valuesCancel!=null} learn={ChatBond&&!Bond.paused} assess={liveModelReply?.assessValues}");
     }
    }
    length=tap.count; // Do not add the disk flush wait to the audio capture.
   }finally{
    Application.logMessageReceived-=SpeechLog;
    if(frame!=null)Destroy(frame);
    File.WriteAllLines(Path.Combine(root,"speech-stages.tsv"),stamps);
   }
   using(var output=new BinaryWriter(File.Create(Path.Combine(root,"mix-"+hz+".pcm")))){
    for(int i=0;i<length;i++)output.Write((short)(Mathf.Clamp(tap.pcm[i],-1,1)*32767));
   }
   Debug.Log($"FILM done {shot} frames {length} samples");
   Application.Quit();
  }

  IEnumerator CheckSpeechOutput(string path){
   var v=speechPlayer;
   bool designed=LocalSpeech.Designed(v.options.speechSpeaker);
   float end=Time.realtimeSinceStartup+LocalSpeech.StartupLimit+5;
   yield return new WaitForSecondsRealtime(2);
   mind.Autonomous=false;
   while(!v.Ready&&v.Error==null&&Time.realtimeSinceStartup<end)yield return null;
   Debug.Log("Speech QA ready="+v.Ready+" model="+modelStatus+" device="+AudioSettings.outputSampleRate);
   if(!v.Ready){Application.Quit(2);yield break;}
   var tap=UnityEngine.Object.FindFirstObjectByType<AudioListener>().gameObject.AddComponent<SpeechCheckTap>();
   Debug.Log($"Speech QA listener={tap.name}, gain={AudioListener.volume}, paused={AudioListener.pause}");
   var video=new List<string>();
   var frameDir=Directory.CreateDirectory(Path.Combine(path,"Frames")).FullName;
   float lastShot=-1;
   float[] level=new float[512];float peak=0;
   int hz=AudioSettings.outputSampleRate;
   tap.pcm=new float[hz*55];
   var records=new List<string>{"test,seconds,dsp,output,cursor,rms,aa,ih,ou,ee,oh"};
   bool ok=true;
   bool stageTest=Environment.GetCommandLineArgs().Contains("--qa-speech-stage");
   if(stageTest){
    Settings.quietHours=false;Settings.focus=false;mind.Quiet=false;Settings.windows=true;
    Settings.connection.desktopBubble=true;nextDesktopObservation=float.PositiveInfinity;
    qaPeerTargets=Array.Empty<Vector2>();peerLookUntil=0;
   }
   for(int test=stageTest?5:0;test<(stageTest?10:5);test++){
    float start=Time.realtimeSinceStartup;
    if(test==0)ReloadSpeech(true);
    if(test==1){
     v.options.speechSpeaker=designed?"Mochi":"Serena";
     expressionPlayback.Show(pet.Expressions.SceneFace("blend:jealous-pout"),1,5,false);
     AddChat("assistant","她是挺可爱的。你刚刚已经夸过一遍啦。","QA");
    }
    if(test==2){
     v.options.speechSpeaker=designed?"Soda":"Vivian";expressionPlayback.Clear();
     ok&=StartCloseUp("你不上班，我拿什么补仓啊？",null);
    }
    if(test==3)AddChat("assistant","等一下，我刚刚还想跟你说一件事呢。","QA");
    if(test==4){
     if(designed)v.options.speechSpeaker="Spark";
     ok&=PlayLibraryMotion("KayKit_Waving");
     AddChat("assistant","嘿，看这里！我在跟你打招呼呀。","QA");
    }
    var seen=new HashSet<string>();
    bool timing=true;
    if(stageTest){
     const string prompt="我是不是冷落你了？";
     AddChat("user",prompt,"QA");
     if(test==6){
      DeliverModelLine("你先听我说完。现在可以点头啦。","QA",DialogueNod,null,PlanGestures("第二句点头"),null,false,requestedSentence:2);
     }else{
      string a=test==5?"哼，你刚才只顾着看她。":"嗯，让我想一想。",
       b=test==5?"那就罚你，陪我再聊五分钟！":"没关系，我陪你慢慢来。";
      var reply=new ConversationReply{participation="act",text=a+b,performance=new PerformanceDraft{
       version=2,intent=test==5?"tease":"share",pace=test==5?"normal":"gentle",
       segments=new[]{new TurnSegment{id="a",text=a},new TurnSegment{id="b",text=b}},
       beats=new[]{
        new PerformanceBeat{id="one",segment="a",when="on_show",gesture="tilt",tone=test==5?"pout":"thinking",gaze="aside"},
        new PerformanceBeat{id="two",segment="b",when="on_show",gesture="nod",tone=test==5?"mischievous":"gentle",gaze="user"},
        new PerformanceBeat{id="last",segment="b",when="after_read",pause="half",gesture="blink"}
       }}};
      if(test==9)v.options.speechEnabled=false;
      bool accepted=TryStage(reply,PlanGestures(prompt),reply.text,"QA");
      Debug.Log($"Speech QA stage {test} accepted={accepted} free={StageFree}");ok&=accepted;
     }
    }
    int played=0,opened=0,inMotion=0;bool stopped=false;
    float first=-1;int shot=0;
    while(Time.realtimeSinceStartup-start<40){
     yield return new WaitForEndOfFrame();
     var a=(motions.MotionFace??pet.Expressions).ActualSpeech();
     if(v.Playing){
      v.Audio.GetOutputData(level,0);peak=Math.Max(peak,level.Max());
     }
     if(stageTest){
      string beat=stage?.playing?.id;
      if(test==6&&currentResponse.actionResult is "completed" or "started")beat="anchor";
      if(beat!=null&&seen.Add(beat)){
       Debug.Log($"Speech QA beat={beat} t={Time.realtimeSinceStartup-start:F3} style={v.Style} heard={v.SpokenSeconds:F3} busy={v.Busy} face={currentResponse.expression}");
       bool silent=beat=="last"||test==9||test==8&&beat=="two";
       timing&=silent?!v.Busy:v.Audible&&(beat=="anchor"?v.CueReady:stage.playing.tone==v.Style&&v.SpokenSeconds<.23f);
      }
      if(test==9&&v.Busy||test==8&&stopped&&v.Busy)timing=false;
     }
     if((stageTest?test is 5 or 6 or 7:test==2)&&Time.realtimeSinceStartup-lastShot>=.032f){
      lastShot=Time.realtimeSinceStartup;
      video.Add(tap.count.ToString());
      int h=Screen.height&~1,w=Screen.width&~1;
      var frame=new Texture2D(w,h,TextureFormat.RGB24,false);
      try{
       frame.ReadPixels(new Rect((Screen.width-w)/2,0,w,h),0,0,false);
       File.WriteAllBytes(Path.Combine(frameDir,video.Count+".jpg"),frame.EncodeToJPG(87));
      }finally{Destroy(frame);}
     }
     float t=Time.realtimeSinceStartup-start;
     records.Add(FormattableString.Invariant($"{test},{t:F4},{AudioSettings.dspTime:F5},{tap.count},{v.Cursor},{expressionPlayback.Mouth.Rms:F4},{a[0]:F4},{a[1]:F4},{a[2]:F4},{a[3]:F4},{a[4]:F4}"));
     if(v.Playing){
      if(first<0)first=t;
      played++;if(a.Sum()>.08f){opened++;if(motions.MotionFace!=null)inMotion++;}
      if(test==2&&shot<2&&v.Cursor>shot*12000&&a.Sum()>.16f)
       SaveOverlayPreview(Path.Combine(path,"near"+(shot++)+".png"),W*.28f,0,W*.72f,Screen.height/Scale);
      if(test==8&&v.Cursor>12000&&!stopped){
       StopSpeech(true);stopped=!v.Busy&&!expressionPlayback.Mouth.Active;
      }
      if(test==3&&v.Cursor>13000){
       var voice=new ControlRequest{action="desktop_editor_draft",id="qa-voice",voiceCapturing=true,voiceStartedTicks=DateTime.UtcNow.Ticks};
       desktopEditing=true;desktopEditorSession=voice.id;ObserveVoice(voice);
       stopped=ListeningNow&&!v.Playing&&!v.Busy&&!expressionPlayback.Mouth.Active;
       voice.voiceCapturing=false;ObserveVoice(voice);desktopEditing=false;desktopEditorSession=null;
      }
     }
     if(!v.Busy&&nearScene==null&&stage==null)break;
    }
    if(stageTest){
     bool beats=test==6?seen.Contains("anchor"):seen.SetEquals(new[]{"one","two","last"});
     ok&=beats&&timing&&stage==null&&(test!=8||stopped);
     Debug.Log($"Speech QA timing={timing} allBeats={beats} test={test} effects={currentResponse.expression} action={currentResponse.actionResult}");
    }
    ok&=(test==9?played==0:played>3&&opened>2)&&!v.Busy&&v.Error==null&&(test!=3||stopped)&&(test!=4||inMotion>3);
    Debug.Log($"Speech QA test={test} first={first:F3} frames={played} open={opened} motion={inMotion} voice={v.options.speechSpeaker} stopped={stopped} gaps={v.Underruns} error={v.Error}");
    yield return new WaitForSecondsRealtime(.6f);
   }
   File.WriteAllLines(Path.Combine(path,"speech.csv"),records);
   int length=tap.count;
   using(var file=new BinaryWriter(File.Create(Path.Combine(path,"source-"+hz+".pcm"))))
    for(int i=0;i<length;i++)file.Write((short)(Mathf.Clamp(tap.pcm[i],-1,1)*32767));
   File.WriteAllLines(Path.Combine(path,"frames.txt"),video);
   Debug.Log($"Speech QA output source={peak:F3} listener={tap.pcm.Max():F3}");
   ok&=length>hz&&tap.pcm.Max()>.002f&&v.Underruns==0&&!v.Playing;
   Debug.Log("Speech QA "+(ok?"PASS":"FAIL")+" samples="+length);
   Application.Quit(ok?0:1);
  }
 }
}
