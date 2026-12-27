using System;
using System.IO;
using System.Linq;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace Mori {
 public sealed partial class So1MateApp : MonoBehaviour {
  int pressedRingButton=-1;
  DesktopMotions motions;bool requestedWalk,requestedFocusJog;
  float travelStart;
  float TravelPace(float speed,float distance,bool jog){
   if(!requestedWalk&&!requestedFocusJog||WaitingForGait)return 0;
   // Never block navigation on an optional clip loading or being absent.
   float launch=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.04f,.27f,Time.time-travelStart));
   float settle=Mathf.SmoothStep(jog?.16f:.3f,1,Mathf.Clamp01(distance/(jog?36:19)));
   return speed*launch*settle*travelRate;
  }
  readonly ExpressionPlayback expressionPlayback=new ExpressionPlayback();
  Camera camera3d;PetBody pet;BehaviorMind mind;DesktopBridge desktop;DemoFiles files;
  Transform windowSurface;
  Vector2 feet=new Vector2(635,575),goal,dragOffset,grabMouse,lastDragMouse,dragFollowVelocity;float velocity,dragSway,liftStarted,dir=1,scanAt,speechUntil;
  bool dragging,moved,placedHigh,overlay,outsideClickWasDown=false,controlsVisible=false,hotkeyWasDown=false,perched,taskRunning,planOpen,carrying,cancelRequested;
  string speech="你好，我是"+StockAvatar.Name+"。\n想和你一起，把桌面变得有趣一点。",command="",taskLabel="还没有任务",lastAction="等待你的第一个指令";
  List<DemoFiles.Move> plan=new List<DemoFiles.Move>();readonly List<string> events=new List<string>();
  Rect perch;string perchName="演示窗口";float perchFraction=.5f;IntPtr perchedWindow;
  Texture2D rounded,white;Font font;GUIStyle text,small,title,button,input;bool stylesReady;
  Color ink=new Color(.10f,.20f,.18f),muted=new Color(.44f,.51f,.47f),green=new Color(.17f,.40f,.31f),line=new Color(.84f,.88f,.82f),cream=new Color(.95f,.96f,.91f),orange=new Color(.89f,.43f,.23f);
  float Scale {get{return Screen.height/800f;}}float W {get{return Screen.width/Scale;}}
  Vector2 Mouse {get{Vector2 p=desktop.Cursor();return new Vector2(p.x/Scale,(Screen.height-p.y)/Scale);}}
  bool TaskBusy {get{return taskRunning||planOpen;}}
  [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)] static void Boot(){if(FindFirstObjectByType<So1MateApp>()==null)new GameObject("So1Mate / Application").AddComponent<So1MateApp>();}
  static bool IsMotionTrial=>Array.IndexOf(Environment.GetCommandLineArgs(),"--motion-trial")>=0;
  void Start(){
   if(IsMotionTrial){enabled=false;MotionTrial.Run();return;}
   string[] args=Environment.GetCommandLineArgs();
   if(!SelectProfileScope(args))return;
   if(args.Contains("--qa-profile-root"))Debug.Log("PLAYER version="+Application.version);
   if(!args.Any(a=>a.StartsWith("--qa-",StringComparison.Ordinal))&&Application.platform==RuntimePlatform.WindowsPlayer&&!ClaimDesktopInstance())return;
   if(!OpenVault(args))return;
   Application.runInBackground=true;
   camera3d=new GameObject("Portrait camera").AddComponent<Camera>();camera3d.transform.position=new Vector3(0,0,-12);camera3d.orthographic=true;camera3d.clearFlags=CameraClearFlags.SolidColor;camera3d.backgroundColor=Color.clear;camera3d.allowHDR=false;camera3d.allowMSAA=true;
   portraitLight=new GameObject("Portrait soft light").AddComponent<Light>();portraitLight.type=LightType.Directional;portraitLight.intensity=AvatarProfile.DefaultLight;portraitLight.transform.rotation=Quaternion.Euler(25,-25,0);RenderSettings.ambientLight=new Color(.35f,.38f,.43f);
   pet=new PetBody(expressionPlayback);motions=new DesktopMotions(pet.Root,pet.Model,pet.Tail,expressionPlayback,pet.Fit);
   var surface=GameObject.CreatePrimitive(PrimitiveType.Cube);surface.name="Simulated window / stage only";windowSurface=surface.transform;surface.GetComponent<Renderer>().sharedMaterial=PetBody.MakeMaterial(new Color(.88f,.91f,.85f));Destroy(surface.GetComponent<Collider>());surface.SetActive(false);
   desktop=new DesktopBridge();desktop.Initialize();
   string isolatedTest=args.Contains("--qa-gesture-speech")?Environment.GetEnvironmentVariable("MORI_TEST_PROFILE"):null;
   if(!string.IsNullOrEmpty(isolatedTest)){
    if(!Guid.TryParse(Environment.GetEnvironmentVariable("SO1PET_TEST_DESKTOP"),out var desktopId)||
     !desktop.PlacePlayerOnVirtualDesktop(desktopId,isolatedTest:true)){enabled=false;Application.Quit(2);return;}
    management=new ManagementPipe();
    File.WriteAllText(Path.Combine(isolatedTest,"management-pipe.txt"),management.Name);
   }else{
    int desktopTarget=Array.IndexOf(args,"--virtual-desktop");
    if(desktopTarget>=0&&(desktopTarget+1>=args.Length||
      !Guid.TryParse(args[desktopTarget+1],out var target)||!desktop.PlacePlayerOnVirtualDesktop(target))){
     Debug.LogError("Could not open So1Mate on the requested virtual desktop.");
     enabled=false;Application.Quit(2);return;
    }
   }
   mind=new BehaviorMind();mind.Changed=OnState;mind.Set("Idle","刚刚醒来，先熟悉这里。",2);
   InitializeManagement(args);
   if(!string.IsNullOrEmpty(isolatedTest)&&args.Contains("--qa-work-film"))StartCoroutine(WorkFilm(isolatedTest));
   InitializeSpeech(args,vaultHome!=null||profileScope.Channel=="agent-preview"?startupScope:isolatedTest);
   if(args.Contains("--qa-palm-wake")&&!string.IsNullOrEmpty(isolatedTest))StartCoroutine(CheckPalmWake());
   if(args.Contains("--qa-flick-film")&&!string.IsNullOrEmpty(isolatedTest))StartCoroutine(FilmFlick(isolatedTest));
   emotionCore=new CoreClient(WorkerCall.CorePath,Path.Combine(profileDirectory,"Life-v2"));
   emotionCore.OnAffect=ReceiveFeeling;
   ApplyDisplaySettings();
   InitializeExtensions();
   if(!CommitVault())return;
   StartDesktopTray();
   files=new DemoFiles(Path.Combine(startupScope,"DemoFiles"));files.Seed();goal=feet;speechUntil=0;
   AddEvent("启动 · 本地行为引擎就绪");AddEvent("文件工具 · 仅限自建演示目录");
   StartCoroutine(EnterDesktop());
   if(args.Contains("--qa-agent-link")&&!string.IsNullOrEmpty(isolatedTest))StartCoroutine(CheckAgentBridge(isolatedTest));
   if(args.Contains("--qa-show-live")&&!string.IsNullOrEmpty(isolatedTest))StartCoroutine(CheckShow(isolatedTest));
   if(args.Contains("--qa-arcade")&&!string.IsNullOrEmpty(isolatedTest))StartCoroutine(CheckArcade(isolatedTest));
   if(args.Contains("--qa-playful-film")&&!string.IsNullOrEmpty(isolatedTest))StartCoroutine(FilmPlayful(isolatedTest));
   if(args.Contains("--qa-next-film")&&!string.IsNullOrEmpty(isolatedTest))StartCoroutine(FilmNext(isolatedTest));
   if(args.Contains("--qa-eight-film")&&!string.IsNullOrEmpty(isolatedTest))StartCoroutine(FilmEight(isolatedTest));
   if(args.Contains("--qa-gait-film")&&!string.IsNullOrEmpty(isolatedTest))StartCoroutine(FilmGait(isolatedTest));
   if(args.Contains("--qa-motion-pack")&&!string.IsNullOrEmpty(isolatedTest))StartCoroutine(VerifyMotionPack(isolatedTest));
   if(args.Contains("--qa-history-only")&&!string.IsNullOrEmpty(isolatedTest))StartCoroutine(CheckConversationPersistence(isolatedTest));
   if(args.Contains("--qa-daily-film")&&!string.IsNullOrEmpty(isolatedTest))StartCoroutine(FilmDaily(isolatedTest));
   if(args.Contains("--qa-room")&&!string.IsNullOrEmpty(isolatedTest))StartCoroutine(CheckRoom(isolatedTest));
   if(args.Contains("--qa-persona-vision")&&!string.IsNullOrEmpty(isolatedTest)){
    visionFixture=()=>new[]{VisionProbe.Fixture(true,"LX217"),VisionProbe.Fixture(false,"RY937")};
    Debug.Log("PERSONA QA synthetic vision ready");
   }else if(args.Contains("--qa-vision")&&!string.IsNullOrEmpty(isolatedTest))StartCoroutine(CheckScreenVision());
   if(args.Contains("--qa-variety")&&!string.IsNullOrEmpty(isolatedTest))StartCoroutine(CheckVariety());
   if(args.Contains("--qa-conversation-window")&&!string.IsNullOrEmpty(isolatedTest))StartCoroutine(CheckInvitationWindow());
   if(args.Contains("--qa-performance")&&!string.IsNullOrEmpty(isolatedTest))StartCoroutine(CheckStage(isolatedTest));
   if(args.Contains("--qa-monday")&&!string.IsNullOrEmpty(isolatedTest))StartCoroutine(CheckMonday(isolatedTest));
   if(args.Contains("--qa-encore")&&!string.IsNullOrEmpty(isolatedTest))StartCoroutine(CheckEncore(isolatedTest));
   if(args.Contains("--qa-close-up")&&!string.IsNullOrEmpty(isolatedTest))StartCoroutine(CheckCloseUp(isolatedTest));
   if(Array.IndexOf(args,"--qa-live-dialogue")>=0)StartCoroutine(CheckLiveDialogue());
   if(Array.IndexOf(args,"--qa-mail-lift")>=0)StartCoroutine(CheckMailLift());
   if(Array.IndexOf(args,"--qa-company")>=0)StartCoroutine(CheckCompany());
   if(Array.IndexOf(args,"--qa-motions")>=0)StartCoroutine(CheckMotions());if(Array.IndexOf(args,"--qa-lift")>=0)StartCoroutine(CheckLift());if(Array.IndexOf(args,"--qa-ring")>=0)StartCoroutine(CaptureRing());if(Array.IndexOf(args,"--capture-demo")>=0)StartCoroutine(CaptureDemo());if(Array.IndexOf(args,"--qa-demo")>=0)StartCoroutine(QaDemo());
   if(Array.IndexOf(args,"--qa-window-seat")>=0)StartCoroutine(CheckWindowSeat());
   if(args.Contains("--qa-activity")&&!string.IsNullOrEmpty(isolatedTest))StartCoroutine(CheckActivityLoop());
   if(args.Contains("--qa-topics")&&!string.IsNullOrEmpty(isolatedTest))StartCoroutine(CheckTopics());
   if(args.Contains("--qa-reflection")&&!string.IsNullOrEmpty(isolatedTest))StartCoroutine(CheckReflection());
   if(args.Contains("--qa-inquiry")&&!string.IsNullOrEmpty(isolatedTest))StartCoroutine(CheckInquiry());
   if(args.Contains("--qa-attention")&&!string.IsNullOrEmpty(isolatedTest))StartCoroutine(CheckAttention());
   if(args.Contains("--qa-wish")&&!string.IsNullOrEmpty(isolatedTest))StartCoroutine(CheckWish());
   if(args.Contains("--qa-diary")&&!string.IsNullOrEmpty(isolatedTest))StartCoroutine(CheckDiary(args.Contains("--diary-restart")));
   if(args.Contains("--qa-ideas")&&!string.IsNullOrEmpty(isolatedTest))StartCoroutine(CheckIdeas());
   if(args.Contains("--qa-bond")&&!string.IsNullOrEmpty(isolatedTest))StartCoroutine(CheckBond(args.Contains("--restart-bond")));
   if(args.Contains("--qa-mood")&&!string.IsNullOrEmpty(isolatedTest))StartCoroutine(CheckAffect());
   if(args.Contains("--qa-contact")&&!string.IsNullOrEmpty(isolatedTest))StartCoroutine(CheckContact());
   if(args.Contains("--qa-sharing")&&!string.IsNullOrEmpty(isolatedTest))StartCoroutine(CheckSharing());
   if(args.Contains("--qa-goals")&&!string.IsNullOrEmpty(isolatedTest))StartCoroutine(CheckGoals());
   if(args.Contains("--qa-growth")&&!string.IsNullOrEmpty(isolatedTest))StartCoroutine(CheckGrowth());
   if(args.Contains("--qa-render-check")&&!string.IsNullOrEmpty(isolatedTest))StartCoroutine(CheckRendering(isolatedTest));
   if(args.Contains("--qa-look-check")&&!string.IsNullOrEmpty(isolatedTest))StartCoroutine(CheckDesktopLook(isolatedTest));
   if(args.Contains("--qa-idle-stance")&&!string.IsNullOrEmpty(isolatedTest))StartCoroutine(CheckStandingIdle(isolatedTest));
   if(args.Contains("--qa-life-live")&&!string.IsNullOrEmpty(isolatedTest))StartCoroutine(CheckLiveLife());
   if(args.Contains("--qa-activity-live")&&!string.IsNullOrEmpty(isolatedTest))StartCoroutine(CheckLiveActivity());
   if(Array.IndexOf(args,"--qa-upgrade")>=0)StartCoroutine(CheckUpgrade());
   if(Array.IndexOf(args,"--qa-model")>=0)StartCoroutine(CheckModel());
   if(Array.IndexOf(args,"--qa-bundled-models")>=0)StartCoroutine(CheckBundledModels());
   if(Array.IndexOf(args,"--qa-choice")>=0)StartCoroutine(CheckChoice());
   if(Array.IndexOf(args,"--qa-protest")>=0)StartCoroutine(CheckProtest());
   if(Array.IndexOf(args,"--qa-maid-protest")>=0)StartCoroutine(CheckMaidProtest());
   if(Array.IndexOf(args,"--qa-maid-deferred")>=0)StartCoroutine(CheckDeferredMaidProtest());
   if(Array.IndexOf(args,"--qa-silent-peer")>=0)StartCoroutine(CheckSilentPeer());
   if(Array.IndexOf(args,"--qa-desktop-chat")>=0)StartCoroutine(CheckDesktopChat());
   if(Array.IndexOf(args,"--qa-tails")>=0)StartCoroutine(CheckTails());
   if(Array.IndexOf(args,"--qa-dance")>=0)StartCoroutine(CheckDance());
   if(Array.IndexOf(args,"--qa-focus-edge")>=0)StartCoroutine(CheckFocusEdge());
   if(Array.IndexOf(args,"--qa-desktop-rest")>=0)StartCoroutine(CheckDesktopRest());
   if(Array.IndexOf(args,"--qa-rest-sequences")>=0)StartCoroutine(CheckRestSequences());
   if(Array.IndexOf(args,"--qa-motion-loops")>=0)StartCoroutine(CheckMotionLoops());
   if(Array.IndexOf(args,"--qa-expressions")>=0)StartCoroutine(CheckExpressions());
   if(meetAuto)StartCoroutine(FirstHello());
   else if(Array.IndexOf(args,"--manage")>=0)OpenManagement();
  }
  IEnumerator CheckMotions(){
   yield return new WaitForSeconds(2);
   mind.Autonomous=false;
   controlsVisible=true;ringPage=RingPage.Actions;
   string path=Environment.GetEnvironmentVariable("MORI_CAPTURE");
   if(!string.IsNullOrEmpty(path))ScreenCapture.CaptureScreenshot(path);
   yield return new WaitForSeconds(1);
   controlsVisible=false;
   for(int i=0;i<DesktopMotions.Labels.Length;i++){
    motions.Play(i,message=>Debug.LogError(message),Environment.GetEnvironmentVariable("MORI_AUDIT"));
    if(!string.IsNullOrEmpty(path)){
     yield return new WaitForSeconds(.5f);
     ScreenCapture.CaptureScreenshot(Path.Combine(Path.GetDirectoryName(path),$"motion-material-{i}.png"));
    }
    float deadline=Time.time+12;
    while(motions.Busy&&Time.time<deadline)yield return null;
    if(motions.Busy){Debug.LogError("Motion did not end: "+i);Application.Quit(1);yield break;}
   }
   mind.Set("Walk","验证默认散步。",10);
   goal=feet+new Vector2(feet.x>W*.5f?-150:150,0);
   float startX=feet.x;
   yield return new WaitForSeconds(.9f);
   if(!motions.Walking||Mathf.Abs(feet.x-startX)<10){
    Debug.LogError("Autonomous walk did not move with its clip.");Application.Quit(1);yield break;
   }
   mind.Set("Idle","验证停步。",5);
   yield return null;
   yield return null;
   if(motions.Busy){Debug.LogError("Autonomous clip did not stop.");Application.Quit(1);yield break;}
   if(!motions.Blending){Debug.LogError("Walk stopped without its pose transition.");Application.Quit(1);yield break;}
   yield return new WaitForSeconds(.35f);
   if(motions.Blending){Debug.LogError("Pose transition did not settle.");Application.Quit(1);yield break;}
   Debug.Log("Motion library, autonomous walk and pose transition checks passed.");
   Application.Quit();
  }
  bool liftCheckRunning;
  // Optional isolated regression trace. Sample the rendered frame after the
  // spring job as well as the world-space tip. Never record other windows.
  IEnumerator InspectLiftTail(string folder){
   var tail=pet.Tail;
   int width=Mathf.Min(Screen.width,Mathf.CeilToInt(300*Scale));
   int height=Mathf.Min(Screen.height,Mathf.CeilToInt(428*Scale));
   int left=Mathf.Clamp((int)(feet.x*Scale)-width/2,0,Screen.width-width);
   int lower=Mathf.Clamp((int)((800-Ground()-8)*Scale),0,Screen.height-height);
   var texture=new Texture2D(width,height,TextureFormat.RGBA32,false);
   string frames=Path.Combine(folder,"frames");
   Directory.CreateDirectory(frames);
   float start=Time.time,next=start;
   var lines=new List<string>{"time,phase,x,y,z,drop,pivotY"};
   // Track the full fork: tip height alone cannot see roll around the tail.
   var all=tail.Pivot.GetComponentsInChildren<Transform>(true);
   Transform FindBone(string name)=>Array.Find(all,b=>b.name==name);
   var l=FindBone("Fluke.L.tip");var r=FindBone("Fluke.R.tip");
   var a=FindBone("Tail.L");var b=FindBone("Tail.R");
   var finLog=new List<string>{"time,phase,held,axisStep,rollStep,span,left,right,sx,sy,sz,dt"};
   Vector3 lastSpan=Vector3.zero, lastAxis=Vector3.zero;
   float heldFor=0,worst=0,rotation=0,minFinDrop=float.PositiveInfinity;
   int samples=0;
   int count=0;
   while(Time.time<start+9){
    yield return new WaitForEndOfFrame();
    var v=tail.Tip.position-tail.Pivot.position;
    lines.Add(FormattableString.Invariant($"{Time.time-start:F4},{mind.State},{v.x:F4},{v.y:F4},{v.z:F4},{-v.normalized.y:F3},{tail.Pivot.localRotation.y:F4}"));
    if(l!=null&&r!=null&&a!=null&&b!=null){
     heldFor=dragging?heldFor+Time.deltaTime:0;
     var axis=v.normalized;
     var span=Vector3.ProjectOnPlane(r.position-l.position,axis);
     var transported=lastAxis==Vector3.zero?Vector3.zero:Quaternion.FromToRotation(lastAxis,axis)*lastSpan;
     float roll=lastAxis==Vector3.zero?0:Vector3.SignedAngle(transported,span,axis);
     float widthRatio=span.magnitude/Mathf.Max(tail.WorldReach,.0001f);
     finLog.Add(FormattableString.Invariant($"{Time.time-start:F4},{mind.State},{heldFor:F4},{Vector3.Angle(axis,lastAxis):F2},{roll:F2},{widthRatio:F3},{Quaternion.Angle(a.localRotation,Quaternion.identity):F2},{Quaternion.Angle(b.localRotation,Quaternion.identity):F2},{span.x:F3},{span.y:F3},{span.z:F3},{Time.deltaTime:F4}"));
     if(heldFor>.55f){
      samples++;rotation+=Mathf.Abs(roll);
      float drop=(a.position.y+b.position.y-l.position.y-r.position.y)*.5f;
      minFinDrop=Mathf.Min(minFinDrop,drop/Mathf.Max(tail.WorldReach,.0001f));
     }
     if(Time.time-start>.45f)worst=Mathf.Max(worst,Mathf.Abs(roll));
     lastAxis=axis;lastSpan=span;
    }
    if(Time.time>=next){
     texture.ReadPixels(new Rect(left,lower,width,height),0,0,false);
     File.WriteAllBytes(Path.Combine(frames,Mathf.RoundToInt((Time.time-start)*1000).ToString("D5")+".png"),texture.EncodeToPNG());
     next=Mathf.Max(Time.time,next)+1f/30;count++;
    }
    if(!dragging&&count>1&&mind.State=="Idle"&&Time.time-start>5.8f)break;
   }
   Destroy(texture);
   File.WriteAllLines(Path.Combine(folder,"positions.csv"),lines);
   if(samples>0){
    File.WriteAllLines(Path.Combine(folder,"fins.csv"),finLog);
    Debug.Log($"LIFT FIN samples={samples} maxRollStep={worst:F2} totalAbsRoll={rotation:F1}");
    Debug.Log($"LIFT FIN minimum drop below fork in tail lengths={minFinDrop:F3}");
    if(Settings.avatarId=="builtin"&&minFinDrop<=0){Debug.LogError("Raised fluke during carry.");Application.Quit(1);yield break;}
    if(worst>40){Debug.LogError("Tail fork rolled abruptly during pickup, drag or landing.");Application.Quit(1);yield break;}
   }
  }
  IEnumerator CheckLift(){
   liftCheckRunning=true;
   yield return new WaitForSeconds(2);
   mind.Autonomous=false;
   string testModel=Environment.GetEnvironmentVariable("MORI_SEAT_TEST_AVATAR");
   if(!string.IsNullOrEmpty(testModel)&&!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("MORI_TEST_PROFILE"))){
    ImportAvatar(testModel);
    float until=Time.time+20;
    while(avatarLoading&&Time.time<until)yield return null;
    if(Settings.avatarId=="builtin"||avatarLoading){Debug.LogError("Test avatar did not load.");Application.Quit(1);yield break;}
    mind.Autonomous=false;
   }
   var trace=Environment.GetEnvironmentVariable("SO1MATE_LIFT_TRACE");
   Coroutine recording=null;
   if(!string.IsNullOrEmpty(trace)&&pet.Tail!=null&&!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("MORI_TEST_PROFILE"))){
    yield return new WaitForSeconds(2.25f);
    recording=StartCoroutine(InspectLiftTail(trace));
    yield return new WaitForSeconds(.45f);
   }
   float ground=Ground();
   Vector2 grab=feet+new Vector2(0,-112);
   BeginDrag(grab);
   UpdateDrag(grab+new Vector2(2,0));
   if(moved){Debug.LogError("A small click was treated as a drag.");Application.Quit(1);yield break;}
   var target=grab+new Vector2(-30,-185);
   for(int i=1;i<=15;i++){
    UpdateDrag(Vector2.Lerp(grab,target,i/15f));
    yield return null;
   }
   float settleBy=Time.time+.65f;
   while(Time.time<settleBy){UpdateDrag(target);yield return null;}
   if(recording!=null){
    float from=Time.time;int high=0;
    while(Time.time-from<1.35f){
     float phase=Mathf.Clamp01((Time.time-from)/.94f);
     float dx=Mathf.Sin(phase*Mathf.PI*2)*Mathf.Sin(phase*Mathf.PI)*48;
     if(Environment.GetEnvironmentVariable("SO1MATE_LIFT_FAST_QA")=="1")
      dx=Mathf.Sin(phase*Mathf.PI*6)*Mathf.Sin(phase*Mathf.PI)*92;
     UpdateDrag(target+new Vector2(dx,0));
     yield return new WaitForEndOfFrame();
     if(pet.Tail.Tip.position.y>=pet.Tail.Pivot.position.y)high++;
    }
    Debug.Log("Lift tail raised frames: "+high);
    if(high>0){Debug.LogError("Tail flipped while carried.");Application.Quit(1);yield break;}
   }
   if((BackGripOnScreen()-target).sqrMagnitude>9){
    Debug.LogError("The upper back did not align with the grab point.");Application.Quit(1);yield break;
   }
   if(!pet.HasHangingPose()){
    Debug.LogError("The pet did not hang face down with its head, limbs and tail hanging.");Application.Quit(1);yield break;
   }
   string capture=Environment.GetEnvironmentVariable("MORI_CAPTURE");
   if(!string.IsNullOrEmpty(capture))ScreenCapture.CaptureScreenshot(capture);
   yield return new WaitForEndOfFrame();
   float releasedAt=feet.y;
   EndDrag();
   if(mind.State!="Fall"){Debug.LogError("Release did not begin a fall.");Application.Quit(1);yield break;}
   yield return new WaitForSeconds(.09f);
   if(feet.y<=releasedAt||mind.State!="Fall"){
    Debug.LogError("Release did not visibly descend before contact.");Application.Quit(1);yield break;
   }
   float deadline=Time.time+2;
   while(mind.State=="Fall"&&Time.time<deadline)yield return null;
   if(placedHigh||Mathf.Abs(feet.y-ground)>1||mind.State!="Idle"){
    Debug.LogError("The pet did not land back on the desktop.");Application.Quit(1);yield break;
   }
   float peakBend=pet.KneeFlex();
   for(float end=Time.time+.29f;Time.time<end;){
    yield return null;
    peakBend=Mathf.Max(peakBend,pet.KneeFlex());
   }
   if(recording!=null)yield return recording;
   if(peakBend<32){Debug.LogError("Landing lacked visible knee compression.");Application.Quit(1);yield break;}
   for(float end=Time.realtimeSinceStartup+4;lastCoreReaction!=gripId&&Time.realtimeSinceStartup<end;)yield return null;
   if(gripId==null||lastCoreReaction!=gripId){Debug.LogError("FAIL: missing core landing response");Application.Quit(1);yield break;}
   Debug.Log("PASS: independent core landing response");
   Debug.Log("Upper-back grip, hanging pose and tail, release fall and visible knee compression passed.");

   Application.Quit();
  }
  IEnumerator CaptureRing(){
   yield return new WaitForSeconds(3);
   string path=Environment.GetEnvironmentVariable("MORI_CAPTURE");
   if(string.IsNullOrEmpty(path))yield break;
   controlsVisible=true;speechUntil=0;mind.Autonomous=false;
   if(!CheckRingLayout()){Application.Quit(1);yield break;}
   yield return new WaitForSeconds(.5f);
   ScreenCapture.CaptureScreenshot(path);
   yield return new WaitForEndOfFrame();
   SaveRingPreview(Path.Combine(Path.GetDirectoryName(path),"menu-preview.png"));
   Vector2 actionButton=RingButton(0).center;
   UpdateRingAnchor(actionButton);
   var savedFeet=feet;
   var pinnedButton=RingButton(0);
   feet+=new Vector2(39,-23);
   if(!ringAnchored||RingButton(0)!=pinnedButton){Debug.LogError("Hovered button moved with the pet.");Application.Quit(1);yield break;}
   bool captured=NearRingButton(actionButton)&&PressRing(actionButton);
   bool openedWhileHeld=motionMenu;
   UpdateRingAnchor(Vector2.zero);
   if(RingButton(0)!=pinnedButton){Debug.LogError("Pressed button moved before release.");Application.Quit(1);yield break;}
   ReleaseRing(Vector2.zero);
   bool openedOutside=motionMenu;
   if(ringAnchored||RingButton(0)==pinnedButton){Debug.LogError("Released button did not follow the pet again.");Application.Quit(1);yield break;}
   feet=savedFeet;
   bool pressedAgain=PressRing(actionButton);
   ReleaseRing(actionButton);
   if(!captured||openedWhileHeld||openedOutside||!pressedAgain||!motionMenu){
    Debug.LogError("Action menu click-release check failed.");
    Application.Quit(1);
    yield break;
   }
   Debug.Log("Action menu navigation check passed.");
   if(!CheckRingLayout()){Application.Quit(1);yield break;}
   yield return new WaitForSeconds(.5f);
   ScreenCapture.CaptureScreenshot(Path.Combine(Path.GetDirectoryName(path),"menu-actions.png"));
   yield return new WaitForEndOfFrame();
   SaveRingPreview(Path.Combine(Path.GetDirectoryName(path),"menu-actions-preview.png"));
   if(RingLabel(VisibleActions+1)!="查看全部"||RingLabel(VisibleActions+2)!="返回"){
    Debug.LogError("Action menu is missing the library or back shortcuts.");Application.Quit(1);yield break;
   }
   Debug.Log("Action ring shows a short list and a full-library shortcut.");
   ActivateRingButton(VisibleActions+1);
   if(actionLibraryRequest==0||managementProcess==null){
    Debug.LogError("View all did not open the management action library.");Application.Quit(1);yield break;
   }
   controlsVisible=true;ringPage=RingPage.Main;ringAnchored=false;
   if(RingCount!=MainNames.Length+(HasRingExtensions?1:0)||RingLabel(3)!="专注"||RingLabel(RingExitIndex)!="退出"){
    Debug.LogError("The idle ring has the wrong main options.");Application.Quit(1);yield break;
   }
   ActivateRingButton(3);
   controlsVisible=true;
   if(!Settings.focus||RingLabel(3)!="结束专注"){
    Debug.LogError("The focus action did not toggle.");Application.Quit(1);yield break;
   }
   ActivateRingButton(3);
   if(Settings.focus){Debug.LogError("Focus did not end.");Application.Quit(1);yield break;}
   Debug.Log("Compact ring, focus toggle and full library route passed.");
   controlsVisible=true;OpenQuickActions();
   yield return new WaitForEndOfFrame();
   feet.x=90;
   yield return new WaitForSeconds(.5f);
   ScreenCapture.CaptureScreenshot(Path.Combine(Path.GetDirectoryName(path),"menu-edge.png"));
   yield return new WaitForEndOfFrame();
   if(extensionShortcuts.Length>0){
    ringPage=RingPage.Main;ringAnchored=false;
    var extensionButton=RingButton(RingCount-1).center;
    if(!PressRing(extensionButton)||extensionMenu){Debug.LogError("Extension button opened before release.");Application.Quit(1);yield break;}
    ReleaseRing(extensionButton);
    if(!extensionMenu||!CheckRingLayout()){Debug.LogError("Extension menu did not open.");Application.Quit(1);yield break;}
    yield return new WaitForEndOfFrame();
    SaveRingPreview(Path.Combine(Path.GetDirectoryName(path),"menu-extensions-preview.png"));
    var shortcut=RingButton(0).center;
    if(!PressRing(shortcut)){Debug.LogError("Extension shortcut was not hit.");Application.Quit(1);yield break;}
    ReleaseRing(shortcut);
    if(controlsVisible||!extensionLog.Any(item=>item.topic=="桌面快捷入口")){
     Debug.LogError("Extension shortcut did not issue a receipt.");Application.Quit(1);yield break;
    }
    Debug.Log("Extension shortcut click-release and receipt check passed.");
   }
   controlsVisible=true;ringPage=RingPage.Main;ringAnchored=false;
   if(RingLabel(RingManualIndex)!="使用说明"||!CheckRingClick(RingManualIndex)||manualProcess==null||controlsVisible){
    Debug.LogError("Manual shortcut failed.");Application.Quit(1);yield break;
   }
   yield return new WaitForSecondsRealtime(.9f);
   if(manualProcess.HasExited){Debug.LogError("Manual exited early.");Application.Quit(1);yield break;}
   Debug.Log("Manual shortcut passed.");manualProcess.CloseMainWindow();
   controlsVisible=true;ringPage=RingPage.Main;ringAnchored=false;
   if(RingLabel(RingHandIndex)!="手势交互"||!CheckRingClick(RingHandIndex)||handPageRequest==0||controlsVisible){
    Debug.LogError("Gesture shortcut failed.");Application.Quit(1);yield break;
   }
   Debug.Log("Gesture shortcut passed.");
   yield return new WaitForSecondsRealtime(1);
   controlsVisible=true;ringPage=RingPage.Main;ringAnchored=false;
   var exitButton=RingButton(RingExitIndex).center;
   if(!PressRing(exitButton)||RingLabel(RingExitIndex)!="退出"){
    Debug.LogError("Exit could not be clicked.");Application.Quit(1);yield break;
   }
   yield return null;
   Debug.Log("Releasing the exit button.");
   ReleaseRing(exitButton);
   yield return new WaitForSecondsRealtime(2);
   Debug.LogError("The exit button did not quit.");Application.Quit(1);
  }
  bool CheckRingClick(int index){
   var point=RingButton(index).center;
   var page=ringPage;
   if(!PressRing(point)||pressedRingButton!=index||ringPage!=page)return false;
   ReleaseRing(point);
   return pressedRingButton<0;
  }

  bool CheckRingLayout(){
   var previous=feet;
   var points=new[]{new Vector2(20,55),new Vector2(W-20,55),new Vector2(W*.5f,400),
    new Vector2(20,790),new Vector2(W-20,790)};
   try {
    ringAnchored=false;
    foreach(var point in points){
     feet=point;
     for(int i=0;i<RingCount;i++){
      Rect button=RingButton(i);
      bool clipped=button.xMin<ScreenInset-.01f||button.yMin<ScreenInset-.01f||
       button.xMax>W-ScreenInset+.01f||button.yMax>800-ScreenInset+.01f;
      bool overlaps=Enumerable.Range(0,i).Any(previousIndex=>RingButton(previousIndex).Overlaps(button));
      if(clipped||overlaps||!NearRingButton(button.center)||!PressRing(button.center)||pressedRingButton!=i){
       Debug.LogError("Ring menu placement or hit test failed at "+point+" for button "+i+".");
       return false;
      }
      ReleaseRing(Vector2.zero);
     }
    }
    Debug.Log("Ring menu edge placement and hit targets check passed.");
    return true;
   } finally {feet=previous;pressedRingButton=-1;ringAnchored=false;}
  }
  void SaveRingPreview(string path){
   float left=feet.x-42,right=feet.x+42;
   float top=feet.y-285*pet.Root.localScale.x,bottom=feet.y;
   for(int i=0;i<RingCount;i++){
    var button=RingButton(i);
    left=Mathf.Min(left,button.xMin);right=Mathf.Max(right,button.xMax);
    top=Mathf.Min(top,button.yMin);bottom=Mathf.Max(bottom,button.yMax);
   }
   SaveOverlayPreview(path,left,top,right,bottom);
  }
  void SaveOverlayPreview(string path,float left,float top,float right,float bottom){
   int x=Mathf.Max(0,Mathf.FloorToInt((left-12)*Scale)),y=Mathf.Max(0,Mathf.FloorToInt(Screen.height-(bottom+12)*Scale));
   int width=Mathf.Min(Screen.width-x,Mathf.CeilToInt((right+12)*Scale)-x);
   int height=Mathf.Min(Screen.height-y,Mathf.CeilToInt(Screen.height-(top-12)*Scale)-y);
   var picture=new Texture2D(width,height,TextureFormat.RGB24,false);
   try {picture.ReadPixels(new Rect(x,y,width,height),0,0);picture.Apply();File.WriteAllBytes(path,picture.EncodeToPNG());}
   finally {Destroy(picture);}
  }
  IEnumerator CaptureDemo(){yield return new WaitForSeconds(3);string path=Environment.GetEnvironmentVariable("MORI_CAPTURE");if(!string.IsNullOrEmpty(path))ScreenCapture.CaptureScreenshot(path);}
  IEnumerator QaDemo(){
   string output=Environment.GetEnvironmentVariable("MORI_QA");if(string.IsNullOrEmpty(output))yield break;
   Directory.CreateDirectory(output);mind.Autonomous=false;
   yield return new WaitForSeconds(2);mind.Set("Wave","运行验证：回应招呼。",4);Say("嗨，我是"+StockAvatar.Name+"。",4);
   yield return new WaitForSeconds(1);ScreenCapture.CaptureScreenshot(Path.Combine(output,"wave.png"));
   yield return new WaitForSeconds(2);RequestPerch();
   yield return new WaitForSeconds(1);ScreenCapture.CaptureScreenshot(Path.Combine(output,"perch.png"));
   yield return new WaitForSeconds(1);ReturnGround();
   yield return new WaitForSeconds(2);files.Undo();MakePlan();
   yield return new WaitForSeconds(1);ScreenCapture.CaptureScreenshot(Path.Combine(output,"plan.png"));
   yield return new WaitForSeconds(1);StartTask();
   float deadline=Time.time+45;while(taskRunning&&Time.time<deadline)yield return null;
   if(taskRunning){Cancel();File.WriteAllText(Path.Combine(output,"runtime-result.txt"),"FAIL: task timeout");yield break;}
   int movedCount=files.Completed.Count;
   ScreenCapture.CaptureScreenshot(Path.Combine(output,"complete.png"));yield return new WaitForSeconds(1);
   int restored=files.Undo();
   File.WriteAllText(Path.Combine(output,"runtime-result.txt"),"Animated file task: "+movedCount+" moved, "+restored+" restored.\n"+(movedCount==3&&restored==3?"PASS":"FAIL"));
   mind.Set("Idle","验证已完成，等待你的指令。",30);taskLabel="验证完成 · 3 份文件已还原";lastAction="文件移动与撤销已实测";feet=new Vector2(635,575);
  }
  void OnState(string state,string why){AddEvent(BehaviorMind.Label(state)+" · "+why);if(state=="Walk"){goal=new Vector2(overlay?UnityEngine.Random.Range(150,W-160):UnityEngine.Random.Range(455,795),Ground());} }
  void AddEvent(string e){events.Insert(0,DateTime.Now.ToString("HH:mm")+"  "+e);if(events.Count>20)events.RemoveAt(events.Count-1);}
  void Say(string message,float seconds=5){if(!pagedDesktopReply)pagedReply=null;speech=message;speechUntil=Time.time+seconds;}
  float Ground(){return overlay?DesktopGround:575;}
  Vector3 World(Vector2 p){return camera3d.ScreenToWorldPoint(new Vector3(p.x*Scale,Screen.height-p.y*Scale,12));}
  Rect PetRect(){return new Rect(feet.x-88,feet.y-290,176,294);}
  void Update(){
   pet?.ResetMirrorLengths();
   if(pet==null&&handPipe!=null)StopHands();
   if(pet==null)return;CheckDesktopActivation();TickSpeech();SampleGuide();SampleExternal();ReadManagementRequests();ReadProbe();emotionCore?.Pump();PrepareChatPipe();TickInbox();ConnectorTick();TickResidentHistory();TickDesktopObservation();motions.Tick();TickReturn();motions.PrepareFrame();if(!controlsVisible){ringPage=RingPage.Main;pressedRingButton=-1;}float walkStartX=feet.x;camera3d.orthographicSize=Screen.height/(2*95f*Scale);
   windowSurface.gameObject.SetActive(perched&&!overlay);windowSurface.position=World(new Vector2(625,556))+new Vector3(0,0,1);windowSurface.localScale=new Vector3(430/95f,112/95f,.02f);
   Vector2 mouse=Mouse;
   TickHands();
   TickFlick();TickArcade();
   SmoothHandHint();
   pet.daily=null;
   if(TickRoom(mouse)||TickEncore(mouse)||TickCloseUp(mouse)){EndDaily("interrupted");return;}
   TickFocusEdge(eightPointer??mouse);
   UpdateRingAnchor(mouse);
   RaycastHit petHit;bool overPet=activeDesktopRest!=null&&motions.Playback!=null?HitDesktopRestBody(mouse):Physics.Raycast(camera3d.ScreenPointToRay(new Vector3(mouse.x*Scale,Screen.height-mouse.y*Scale,0)),out petHit,100)&&petHit.transform.IsChildOf(pet.Root);bool ui=UIHit(mouse);
   if(FocusEdgeOwnsPointer)overPet=false;
   desktop.HitTest(FocusEdgeClickable(mouse)||overPet||ui||(dragging&&!handGrip)||pressedRingButton>=0||desktopDown!=DesktopChatButton.None||NearRingButton(mouse));
   bool hotkey=desktop.EmergencyReturn();if(hotkey&&!hotkeyWasDown){if(Settings.focus&&FocusEdgeHidesChat)SetFocus(false);else{SuspendDesktopEditor();controlsVisible=!controlsVisible;}}hotkeyWasDown=hotkey;
   if(Input.GetMouseButtonDown(1)&&overPet){SuspendDesktopEditor();controlsVisible=!controlsVisible;speechUntil=0;}
   bool down=desktop.LeftButtonDown();
   bool focusPress=down&&!outsideClickWasDown&&TryPressFocusEdge(mouse);
   if(down&&!outsideClickWasDown&&controlsVisible&&!ui&&!overPet)controlsVisible=false;
   if(down&&!outsideClickWasDown&&desktopExpanded&&!ui&&!overPet)desktopExpanded=false;
   outsideClickWasDown=down;
   if(Input.GetKeyDown(KeyCode.Escape)){if(ProtestVisible)ToggleProtest();else if(desktopExpanded)desktopExpanded=false;else if(TaskBusy)Cancel();else if(controlsVisible)controlsVisible=false;else{motions.Stop("Esc");if(mind.State=="Walk")mind.Set("Idle","停下脚步。",4);}}
   if(Settings.windows&&Time.time>scanAt){desktop.RefreshTarget();scanAt=Time.time+.25f;}
   if(!handGrip&&!focusPress&&Input.GetMouseButtonDown(0)&&overPet&&!ui)BeginDrag(mouse);
   if(dragging&&!handGrip&&!liftCheckRunning){
    if(down)UpdateDrag(mouse);
    else EndDrag();
   }
   TickWindowSeat();
   TickFall();
   CheckFollowCancellation();
   TickGuide();
   TickDialogueWalk();
   if(taskRunning&&!dragging&&Time.time>=landingUntil&&mind.State!="Fall"&&mind.State!="Deliver")mind.Set("Deliver","继续刚才尚未完成的搬运。",1000);
   if((!DailyTurning&&mind.State=="Walk"&&!QuestionPinned&&(dialogueWalk!=null||PresentationNow.AmbientMovement))||
      (mind.State=="Deliver"&&!motions.ManualBusy&&!controlsVisible&&!dragging&&!perched&&!placedHigh)){
    float pace=gaitCheckJog||GuideJog||dialogueWalk?.option.id==PeerMove?150:taskRunning?135:54*pet.Fit.Travel;
    if(mind.State=="Walk"&&(requestedWalk||requestedFocusJog||!motions.ManualBusy))
     pace=TravelPace(pace,Vector2.Distance(feet,goal),pace>100);
    dir=goal.x>=feet.x?1:-1;feet=Vector2.MoveTowards(feet,goal,pace*Time.deltaTime);
    if(mind.State=="Walk"&&dialogueWalk?.option.id!=PeerMove&&Vector2.Distance(feet,goal)<2){
     if(dialogueWalk!=null)FinishDialogueWalk(true);
     else{mind.Set("Idle","这里不错，停一会儿。",5);OnDesktopWalkArrived();}
    }
   }
   TickManagement(mouse);
   TickDesktopChat(mouse);
   UpdateDialoguePerformance();
   TickStage();
   TickDesktopRest();
   var lifeMouse=qaAttentionOffset.HasValue?feet+qaAttentionOffset.Value:goalCheckNear?feet+new Vector2(-145,-180):mouse;
   PointerClose=Vector2.Distance(lifeMouse,new Vector2(feet.x,feet.y-180))<190;
   if(!Flicking&&arcade==null){
    SenseSettled();Think(PointerClose);
    PumpCoordinator();TickActivity();TickLife();
   }
   if(arcade==null)TickSocialPeer();
   TickComplaintPose();
   if(arcade==null)DailyUpdate(mouse);
   var lookingAt=SocialGaze?peerLookTarget:desktopEditing?new Vector2(feet.x,feet.y-185):expressionPlayback.Manual?new Vector2(feet.x,feet.y-170):
    Time.time<pointAtUntil&&CanPerform?iconPoint:handGrip?handTip:lifeMouse;
   pet.Root.position=Flicking?FlickWorld():World(feet-Vector2.up*SeatFootClearance());Vector2 gaze=new Vector2(Mathf.Clamp((lookingAt.x-feet.x)/260,-1,1),Mathf.Clamp((feet.y-170-lookingAt.y)/220,-1,1));
   SendMirrorGuide();
   AttentionGaze(ref gaze);
   LifeGaze(ref gaze);
   FingerAttention(ref gaze);
   TaskGaze(ref gaze);
   var contact=ContactFrame(ref gaze);
   ApplyFeeling(ref contact);
   bool maidBeat=MaidPerformanceActive;
   bool complaint=ComplaintPoseActive;
   if(maidBeat)gaze=MaidStageGaze;
   else if(complaint)gaze=Vector2.zero;
   else if(TryDesktopScanGaze(out var scanGaze,out float scanWeight))gaze=Vector2.Lerp(gaze,scanGaze,scanWeight);
   if(guidance?.reached==true)gaze=new Vector2(Mathf.Clamp((iconPoint.x-feet.x)/130,-1,1),Mathf.Clamp((feet.y-145-iconPoint.y)/180,-1,1));
   bool peerJog=(gaitCheckJog&&dialogueWalk!=null)||dialogueWalk?.option.id==PeerMove||GuideJog;
   bool focusJog=FocusEdgeWalking||peerJog||FlickJog;
   bool walking=!DailyTurning&&!focusJog&&mind.State=="Walk"&&(dialogueWalk!=null||PresentationNow.AmbientMovement);
   DriveTravel(walking,focusJog);
   UpdateWork(walking||focusJog||motions.ManualBusy||motions.Walking||maidBeat||complaint||arcade!=null);
   float speed=FlickJog?148*flickPace*flickRate:Mathf.Abs(feet.x-walkStartX)/Mathf.Max(.0001f,Time.deltaTime);
   if(motions.Walking){
    motions.UpdateWalkSpeed(speed,focusJog?128:54);
    pet.Root.rotation=Quaternion.Slerp(pet.Root.rotation,Quaternion.Euler(0,-dir*(focusJog?67:64)-motions.TravelFacing,0),1-Mathf.Exp(-Time.deltaTime*8));
   }else if(!motions.ManualBusy){
    string pose=DailyTurning||WaitingForGait?"Idle":focusJog?"Run":placedHigh&&mind.State=="Idle"?"Hover":mind.State;
    bool watchCard=!dragging&&mind.State!="Fall"&&(memory.Value.task?.phase=="checking"||Time.time<watchReportUntil);
    float nod=watchCard&&Time.time<watchNodUntil?12*Mathf.Sin(Mathf.PI*(watchNodUntil-Time.time)/.48f):0;
    float perchProgress=perched?Mathf.Clamp01((Time.time-seatStarted)/seatDuration):0;
    float fallClearance=mind.State=="Fall"?Mathf.Max(0,Ground()-feet.y):-1;
    float bowWeight=0;
    if(!watchCard&&Time.time<dialogueNodUntil&&CanNod){
     if(dialogueBow){
      var t=1.54f-(dialogueNodUntil-Time.time);
      bowWeight=CloseEase(.04f,.6f,t)*(1-CloseEase(.86f,1.52f,t));
      nod=8*CloseEase(0,.42f,t)*(1-CloseEase(.91f,1.48f,t));
      gaze=Vector2.Lerp(gaze,new Vector2(0,-.52f),bowWeight);
     }else nod=7*Mathf.Sin(Mathf.PI*(dialogueNodUntil-Time.time)/.62f);
     if(nod>.1f&&dialogueNodOwner?.actionResult=="loading")SetGestureReceipt(dialogueNodOwner,"started");
    }else if(!watchCard&&MusicSwayAllowed){nod=2f*Mathf.Sin(Time.time*2.2f);if(living?.choice.kind=="listen")living.rendered=true;}
    (float left,float right) hands=maidBeat?
     (maidTiltDirection<0?(MaidHandsOnHips,MaidSecondHandOnHip):(MaidSecondHandOnHip,MaidHandsOnHips)):
     complaint?(PopupWaistWeight,PopupWaistWeight):(contact.arms,contact.arms);
    var stagedArms=SeatedGestureFrame();
    var stagedBody=new PetBody.ScreenPose{bend=20*bowWeight};
    if(Flicking&&!FlickJog)FlickPose(ref stagedBody,ref contact,ref nod);
    if(Flicking)gaze=FlickGaze();
    bool stageReady=stage!=null&&!watchCard&&!carrying&&!maidBeat&&!complaint;
    bool clipFace=stageReady&&LayeredClip(stage);
    if(stageReady&&!clipFace)ComposeStage(ref gaze,ref nod,ref contact,ref stagedArms,ref stagedBody);
    ShapeAttention(ref gaze,ref stagedBody,ref contact);
    if(PresenceEnabled&&!watchCard&&!carrying&&!maidBeat&&!complaint)
     ComposePresence(ref gaze,ref nod,ref contact,ref stagedBody);
    DailyStyle(ref gaze,ref nod,ref contact,ref stagedBody);
    if(clipFace)ComposeStage(ref gaze,ref nod,ref contact,ref stagedArms,ref stagedBody);
    ComposeImitation(ref stagedBody,carrying||watchCard||maidBeat||complaint);
    if(!Flicking&&arcade!=null&&(!arcade.external||AudienceEditorOpen))StageArcade(ref gaze,ref nod,ref contact,ref stagedBody);
    WorkPosture(ref gaze,ref nod,ref stagedBody,ref contact);
    pet.Animate(Time.time,pose,gaze,dir,carrying||watchCard,speed,dragSway,watchCard,nod,perchProgress,fallClearance,
     FocusTuckWeight,focusEdgeSide,FocusRecoverMotion,stagedArms,maidBeat||complaint||stage!=null?0:dialogueAttention,
     maidBeat?30:dailyId==9?33:dailyId==2?24:12,maidBeat?MaidHeadTilt:complaint?9:contact.lean,hands,maidBeat?-gaze.x*6:0,contact,stagedBody,
     standing:workPose.amount>0?default:arcade!=null?new PetBody.StandingFrame{pockets=stagedBody.playSide!=0}:QuietStance(pose,watchCard,Vector2.ClampMagnitude(new Vector2((lifeMouse.x-feet.x)/190,(feet.y-170-lifeMouse.y)/155),1)));
    if(workPose.amount>0)pet.WorkIK(workPose,workDesk);
    if(!maidBeat&&!complaint&&!watchCard&&!carrying)StampAttention(gaze);
   }else if(!carrying&&!maidBeat&&!complaint)ComposeMotionAccent();
   if(dialogueNodOwner!=null&&Time.time>=dialogueNodUntil){
    SetGestureReceipt(dialogueNodOwner,dialogueNodOwner.actionResult=="started"?"completed":"skipped");
    dialogueNodOwner=null;
   }
   TickPortrait();
   TickExtensions();
   TickContactShadow();
   TickDisplay(mouse,overPet||ui);
  }
  void BeginDrag(Vector2 mouse){
   EndFlick(false);
   StopContact();contactNear=false;
   TrackActivity();
   pressPeer=SocialGaze?stablePeer:null;
   layoutQuestionId=null;pinUntil=0;
   SuspendDesktopEditor();
   dragging=true;moved=false;dragSway=0;dragFollowVelocity=Vector2.zero;
   grabMouse=lastDragMouse=mouse;
   dragOffset=feet-mouse;
  }

  void UpdateDrag(Vector2 mouse){
   if(!moved){
    if((mouse-grabMouse).sqrMagnitude<16)return;
    gripId=Guid.NewGuid().ToString("N");
    contactOrigin=feet;
    liftedFrom=activity?.kind??(mind.State=="Sleep"?"nap":perched?"window":living?.choice.kind);
    OpenEpisode(gripId);
    OnDailyLift();
    PauseOnPickup(gripId);
    InterruptDesktopRest("拖起角色");
    InterruptBodyChannels("lifted");
    EndGuide("lifted");
    FinishDialogueWalk(false,"lifted");
    motions.Stop("拖起角色");
    pointAtUntil=0;expressionPlayback.Clear();
    moved=true;ClearSeat();placedHigh=false;liftStarted=Time.time;
    SenseLift();mind.Set("Dragged","被揪住后背啦。",1000);
   }
   float sway=Mathf.Clamp((mouse.x-lastDragMouse.x)/Mathf.Max(Time.deltaTime,.001f)/360f,-1,1);
   dragSway=Mathf.Lerp(dragSway,sway,1-Mathf.Exp(-Time.deltaTime*12));
   lastDragMouse=mouse;
   // Measure against the currently rendered root, not the next drag position.
   Vector3 root= camera3d.WorldToScreenPoint(pet.Root.position);
   var rootScreen=new Vector2(root.x/Scale,(Screen.height-root.y)/Scale);
   var backOffset=rootScreen-BackGripOnScreen();
   float gripWeight=Mathf.SmoothStep(0,1,Mathf.Clamp01((Time.time-liftStarted)/.18f));
   var position=mouse+Vector2.Lerp(dragOffset,backOffset,gripWeight);
   var bounded=new Vector2(Mathf.Clamp(position.x,90,W-90),Mathf.Clamp(position.y,165,Ground()));
   // The grip catches up quickly, with enough lag to suggest weight.
   feet=Vector2.SmoothDamp(feet,bounded,ref dragFollowVelocity,.047f,Mathf.Infinity,Time.deltaTime);
  }

  Vector2 BackGripOnScreen(){
   Vector3 p=camera3d.WorldToScreenPoint(pet.BackGripWorld);
   return new Vector2(p.x/Scale,(Screen.height-p.y)/Scale);
  }

  const float RingHeight=24, RingGap=7, ScreenInset=9;
  string pressedRingLabel;
  const int ActionsPerPage=6;
  readonly List<string> recentRingActions=new List<string>();
  ActionProfile[] quickActions=Array.Empty<ActionProfile>();
  static readonly string[] DefaultRingActions={"Idle_Loop","Walk_Loop","KayKit_Waving","KayKit_Jump_Full_Short","Dance_Loop"};
  bool CanStopRingMotion=>motions.ManualBusy;
  bool HasRingExtensions=>extensionShortcuts.Length>0;
  int VisibleActions=>quickActions.Length;
  int RingCount=>funMenu?FunNames.Length:extensionMenu?VisibleExtensions+(ExtensionPages>1?2:1):
   motionMenu?VisibleActions+3+(CanStopRingMotion?1:0):MainNames.Length+(CanStopRingMotion?1:0)+(HasRingExtensions?1:0);
  bool ringAnchored;
  Vector2 ringAnchor;
  float ringAnchorScale,ringAnchorWidth;

  void OpenQuickActions(){
   var restActions=new[]{GroundRestAction("sit")?.id,GroundRestAction("lie")?.id};
   quickActions=recentRingActions.Take(2).Concat(restActions).Concat(recentRingActions).Concat(DefaultRingActions)
    .Where(id=>!string.IsNullOrEmpty(id)).Distinct()
    .Select(memory.Action).Where(action=>action!=null).Take(5).ToArray();
   ringPage=RingPage.Actions;ringAnchored=false;
  }

  void RememberQuickAction(string id){
   recentRingActions.Remove(id);recentRingActions.Insert(0,id);
   if(recentRingActions.Count>5)recentRingActions.RemoveAt(5);
  }
  Rect RingButton(int index){
   int rows=funMenu?RingCount:(RingCount+1)/2;
   // Fixed rows on either side. Optional commands fill the remaining left slots.
   if(ringPage==RingPage.Main){
    index=index switch {
     RingFeedIndex=>0, 0=>1, 1=>2, 3=>3,
     RingFeedbackIndex=>rows, RingFunIndex=>rows+1, RingHandIndex=>rows+2, 4=>rows+3, RingExitIndex=>rows+4,
     RingManualIndex=>4,
     _=>index==MainNames.Length?5:rows+5
    };
   }
   int column=index/rows;
   int row=index%rows;
   float stack=rows*RingHeight+(rows-1)*RingGap;
   var center=ringAnchored?ringAnchor:feet;
   float scale=ringAnchored?ringAnchorScale:pet.Root.localScale.x;
   float top=Mathf.Clamp(center.y-Mathf.Max(47,142*scale)-stack/2,ScreenInset,800-ScreenInset-stack);
   float width=Mathf.Min(ringPage==RingPage.Main?80:91,(W-2*ScreenInset-RingGap)/2);
   float outerRow=Mathf.Abs(row-(rows-1)*.5f);
   float clearance=Mathf.Max(42,23+57*scale)-outerRow*3;
   float left=center.x-clearance-width;
   float right=center.x+clearance;
   // Use the same edge decision for every row so columns never cross one another.
   float widestClearance=Mathf.Max(42,23+57*scale);
   if(funMenu){
    // One short vertical group. All rows choose the same side, including at screen edges.
    float x=center.x+widestClearance+width<=W-ScreenInset?right:left;
    return new Rect(Mathf.Clamp(x,ScreenInset,W-ScreenInset-width),top+row*(RingHeight+RingGap),width,RingHeight);
   }
   if(center.x-widestClearance-width<ScreenInset||center.x+widestClearance+width>W-ScreenInset){
    float start=center.x<W*.5f?center.x+clearance:left-width-RingGap;
    left=Mathf.Clamp(start,ScreenInset,W-ScreenInset-2*width-RingGap);
    right=left+width+RingGap;
   }
   return new Rect(column==0?left:right,top+row*(RingHeight+RingGap),width,RingHeight);
  }

  void UpdateRingAnchor(Vector2 point){
   if(!controlsVisible||planOpen||dragging){ringAnchored=false;return;}
   if(ringAnchored&&Mathf.Abs(W-ringAnchorWidth)>.1f){ringAnchored=false;pressedRingButton=-1;}
   if(pressedRingButton>=0)return;
   if(NearRingButton(point))HoldRingAnchor();
   else ringAnchored=false;
  }

  void HoldRingAnchor(){
   if(ringAnchored)return;
   ringAnchor=feet;ringAnchorScale=pet.Root.localScale.x;ringAnchorWidth=W;ringAnchored=true;
  }

  static bool RingContains(Rect rect,Vector2 point){
   if(!rect.Contains(point))return false;
   float radius=Mathf.Min(rect.width,rect.height)*.5f;
   float x=Mathf.Clamp(point.x,rect.xMin+radius,rect.xMax-radius);
   return (point-new Vector2(x,rect.center.y)).sqrMagnitude<=radius*radius;
  }

  bool NearRingButton(Vector2 point){
   if(!controlsVisible||planOpen)return false;
   const float buffer=6;
   for(int i=0;i<RingCount;i++){
    var button=RingButton(i);
    var approach=new Rect(button.x-buffer,button.y-buffer,button.width+2*buffer,button.height+2*buffer);
    if(RingContains(approach,point))return true;
   }
   return false;
  }

  bool PressRing(Vector2 point){
   if(!controlsVisible||planOpen)return false;
   for(int i=0;i<RingCount;i++){
    if(!RingContains(RingButton(i),point))continue;
    HoldRingAnchor();
    pressedRingButton=i;pressedRingLabel=RingLabel(i);
    pressedRingPage=ringPage;
    return true;
   }
   return false;
  }

  void ReleaseRing(Vector2 point){
   int selected=pressedRingButton;
   pressedRingButton=-1;
   if(selected>=0&&selected<RingCount&&controlsVisible&&!planOpen&&pressedRingPage==ringPage
      &&pressedRingLabel==RingLabel(selected)&&RingContains(RingButton(selected),point))ActivateRingButton(selected);
   UpdateRingAnchor(point);
  }

  bool UIHit(Vector2 point){
   if(arcade!=null&&arcade.rect.Contains(point))return true;
   if(planOpen)return true;
   if(controlsVisible)for(int i=0;i<RingCount;i++)if(RingContains(RingButton(i),point))return true;
   return DesktopChatHit(point);
  }
  IEnumerator EnterDesktop(){
   yield return null;
   if(desktop.HasStartupVirtualDesktop){
    var area=desktop.WorkArea;
    Screen.SetResolution((int)area.width,(int)area.height,FullScreenMode.Windowed);
    for(int i=0;i<4;i++)yield return null;
   }
   desktop.SetOverlay(true);
   overlay=desktop.Overlay;
   yield return null;
   feet=new Vector2(W*.78f,Ground());goal=feet;controlsVisible=false;
   Debug.Log("Desktop overlay active: "+overlay+"; surface "+Screen.width+"x"+Screen.height);
  }
  void MakePlan(){
   if(!Settings.demoFiles){Say("请先在「管理 · 能力」开启文件能力。");return;}
   if(TaskBusy){Say("已经有一个文件任务了。");return;}
   try{files.Seed();plan=files.Plan();if(plan.Count==0){Say("示例文件已经整理好了，可以点「撤销」让它们回到原处。");return;}
    planOpen=true;mind.Set("Plan","先列出真实文件移动清单，等你开始。",1000);taskLabel="等待开始 · "+plan.Count+" 份示例文件";
   }catch(Exception e){ReportError(e);}
  }
  void StartTask(){if(!planOpen)return;InterruptDesktopRest("开始桌面任务");planOpen=false;taskRunning=true;cancelRequested=false;perched=false;placedHigh=false;feet.y=Ground();StartCoroutine(Deliver());}
  IEnumerator Deliver(){
   int done=0;bool failed=false;AddEvent("工具计划 · Inbox → Organized");
   foreach(var item in plan){
    if(cancelRequested)break;taskLabel="正在搬运 "+(done+1)+" / "+plan.Count;
    goal=new Vector2(overlay?W*.48f:480,Ground());mind.Set("Deliver","先到收件区拿文件。",1000);
    while(Vector2.Distance(feet,goal)>2&&!cancelRequested)yield return null;if(cancelRequested)break;
    carrying=true;Say(Path.GetFileName(item.source)+"\n我来放到整理区。",3);
    goal=new Vector2(overlay?W*.72f:790,Ground());
    while(Vector2.Distance(feet,goal)>2&&!cancelRequested)yield return null;if(cancelRequested)break;
    try{files.Execute(item);done++;AddEvent("已验证 · "+Path.GetFileName(item.source));lastAction="已移动并校验 "+done+" 份文件";}catch(Exception e){ReportError(e);failed=true;}
    carrying=false;if(failed)break;yield return new WaitForSeconds(.3f);
   }
   carrying=false;taskRunning=false;
   taskLabel=(cancelRequested?"已停止":failed?"有一步未完成":"整理完成")+" · 已验证 "+done+" 份";
   mind.Set(!cancelRequested&&!failed&&done>0?"Celebrate":"Idle",taskLabel,4);
   lastAction=taskLabel;memory.Record("演示整理",taskLabel);AddChat("assistant",taskLabel,"本机 · 文件回执");
   if(!cancelRequested&&!failed)QueueReaction("任务完成");
   Say(cancelRequested?"已停下。完成的移动仍可撤销。":failed?taskLabel:"实际文件已整理 "+done+" 份。\n你可以打开文件夹检查。",6);
  }
  void Cancel(){cancelRequested=true;if(planOpen){planOpen=false;taskLabel="计划已取消";mind.Set("Idle","取消了尚未执行的计划。",4);}AddEvent("用户中断 · 停止后续步骤");}
  void Undo(){if(!Settings.demoFiles){Say("请先开启文件能力。");return;}if(TaskBusy){Say("请先停止当前任务。");return;}try{int n=files.Undo();taskLabel="已撤销 "+n+" 次移动";lastAction=taskLabel;Say(n>0?"文件回到原来的位置了。":"没有可撤销的移动；已修改或冲突的文件会保留原样。");AddEvent(taskLabel);}catch(Exception e){ReportError(e);}}
  void ReportError(Exception e){Say("这一步没有完成："+e.Message,8);AddEvent("工具失败 · "+e.Message);lastAction="失败："+e.Message;}
  void Submit(){string c=command.Trim();command="";GUI.FocusControl(null);if(c.Length==0)return;
   if(c.Contains("停止")||c.Contains("取消")){Cancel();return;}
   if(TaskBusy){Say("手上还有任务；你可以说「停止」。");return;}
   if(c.Contains("整理")||c.Contains("文件")){MakePlan();return;}
   if(c.Contains("撤销")){Undo();return;}
   if(c.Contains("窗")||c.Contains("坐")){RequestPerch();return;}
   if(c.Contains("下来")||c.Contains("回来")){ReturnGround();return;}
   if(c.Contains("睡")||c.Contains("休息")){mind.Set("Sleep","你让我休息一会儿。",18);Say("好，我就在这里歇一会儿。",4);return;}
   if(c.Contains("安静")){mind.Quiet=true;mind.Set("Idle","遵守你的安静偏好。",10);Say("好，我安静陪着你。",4);return;}
   if(c.Contains("挥手")||c.Contains("你好")||c.Contains("招呼")){mind.Set("Wave","回应你的招呼。",4);Say("嗨，很高兴见到你。",4);return;}
   Say("这是本地指令 Demo，还没有接大模型。\n试试：挥手 / 睡觉 / 窗口 / 整理文件 / 撤销。",7);
  }
  void OnApplicationQuit(){
   if(!fanWrites.IsCompleted)fanWrites.Wait(1800);
   CloseBroadcast();CloseArcade();RemoveFlickCamera();DisposeContactShadow();
   StopHands();
   if(taskSequence!=null)CancelRecovery(taskSequence);
   WorkerCall.DisposeModelPipe();
   speechPlayer?.Dispose();
   guidance?.follow?.Dispose();pendingLocalFollow=null;
   StopProbe();
   room?.house.Dispose();
   RemoveCloseCamera();
   CancelShare();
   StopMediaProbe();StopFolderWatch();
   emotionCore?.Dispose();
   if(memory==null)return;
   CancelModelRequest(false);FlushResidentHistory();StopConnectors();extensionPipe?.Dispose();management?.Dispose();
   if(manualProcess!=null&&!manualProcess.HasExited)manualProcess.CloseMainWindow();
   manualProcess?.Dispose();
   if(feedProcess!=null&&!feedProcess.HasExited)feedProcess.CloseMainWindow();
   feedProcess?.Dispose();managementProcess?.Dispose();desktopInputProcess?.Dispose();StopResidentEntry();PlayerPrefs.Save();vaultSession?.Dispose();
  }

  void InitStyles(){
   if(stylesReady)return;stylesReady=true;
   font=Font.CreateDynamicFontFromOSFont(new[]{"Microsoft YaHei UI","Microsoft YaHei","Segoe UI"},18);
   InitRingStyles();
   white=Texture2D.whiteTexture;rounded=new Texture2D(64,64,TextureFormat.RGBA32,false);
   for(int y=0;y<64;y++)for(int x=0;x<64;x++){float dx=Mathf.Max(14-x,x-49),dy=Mathf.Max(14-y,y-49);float dist=Mathf.Sqrt(Mathf.Max(0,dx)*Mathf.Max(0,dx)+Mathf.Max(0,dy)*Mathf.Max(0,dy));rounded.SetPixel(x,y,new Color(1,1,1,Mathf.Clamp01(14-dist)));}rounded.Apply();
   text=new GUIStyle{font=font,fontSize=15,normal={textColor=ink},wordWrap=true};small=new GUIStyle(text){fontSize=12};title=new GUIStyle(text){fontSize=28,fontStyle=FontStyle.Bold};
   button=new GUIStyle(text){alignment=TextAnchor.MiddleCenter,fontSize=14};input=new GUIStyle(text){padding=new RectOffset(14,10,12,8),normal={background=rounded,textColor=ink},focused={background=rounded,textColor=ink},fontSize=14};
  }
  void Box(Rect r,Color c){GUI.DrawTexture(r,white,ScaleMode.StretchToFill,true,0,c,0,Mathf.Min(14,r.height*.45f));}
  void Rule(float x,float y,float w){GUI.color=line;GUI.DrawTexture(new Rect(x,y,w,1),white);GUI.color=Color.white;}
  void Label(Rect r,string s,int size=15,Color? color=null,bool bold=false){var st=new GUIStyle(text){fontSize=size,fontStyle=bold?FontStyle.Bold:FontStyle.Normal};st.normal.textColor=color??ink;GUI.Label(r,s,st);}
  bool Button(Rect r,string s,bool filled=false){bool hover=r.Contains(Event.current.mousePosition);Box(r,filled?(hover?green*.9f:green):(hover?new Color(.84f,.91f,.84f):new Color(.91f,.94f,.88f)));var st=new GUIStyle(button);st.normal.textColor=filled?Color.white:ink;return GUI.Button(r,s,st);}
  void Pill(Rect r,string s,Color bg,Color fg){Box(r,bg);Label(new Rect(r.x+10,r.y+5,r.width-20,r.height-5),s,11,fg,true);}
  void Meter(float x,float y,string name,float value){Label(new Rect(x,y,110,22),name,12,muted);Label(new Rect(x+174,y,42,22),Mathf.RoundToInt(value*100)+"%",12,ink);Box(new Rect(x,y+24,210,5),line);Box(new Rect(x,y+24,210*Mathf.Clamp01(value),5),green);}
  void OnGUI(){
   if(mind==null)return;InitStyles();GUI.matrix=Matrix4x4.Scale(new Vector3(Scale,Scale,1));
   if(room!=null){if(Event.current.type==EventType.Repaint)DrawRoom();GUI.matrix=Matrix4x4.identity;return;}
   if(nearScene!=null||encore!=null){
    if(Event.current.type==EventType.Repaint){
     if(nearScene!=null)DrawCloseUp();
     if(encore!=null)DrawEncore();
    }
    GUI.matrix=Matrix4x4.identity;return;
   }
   if(Event.current.type==EventType.Repaint){DrawDesktopScan();DrawFocusEdge();DrawProtest();DrawHandHint();}
   if(arcade!=null)DrawArcade();
   if(controlsVisible){
    Event e=Event.current;
    if(e.button==0&&e.type==EventType.MouseDown&&PressRing(e.mousePosition))e.Use();
    else if(e.button==0&&e.type==EventType.MouseUp&&pressedRingButton>=0){ReleaseRing(e.mousePosition);e.Use();}
    if(controlsVisible&&e.type==EventType.Repaint)DrawRingMenu();
   }
   DrawPatchPreview();DrawIconNudge();if(arcade==null||arcade.external&&!AudienceEditorOpen&&!controlsVisible){if(DesktopChatAvailable)DrawDesktopChat();else DrawSpeech();}if(planOpen)DrawPlan();
   if(Event.current.type==EventType.KeyDown&&Event.current.keyCode==KeyCode.Return&&GUI.GetNameOfFocusedControl()=="command"){Submit();Event.current.Use();}
   GUI.matrix=Matrix4x4.identity;
  }
  void ActivateRingButton(int index){
   if(funMenu){ActivateFun(index);return;}
   if(extensionMenu){ActivateExtensionShortcut(index);return;}
   if(motionMenu){
    int count=VisibleActions;
    if(index==count+2){ringPage=RingPage.Main;ringAnchored=false;return;}
    if(index==count+1){OpenManagement(showActions:true);return;}
    controlsVisible=false;
    if(index==count+3){if(CanStopRingMotion)motions.Stop("停止动作");return;}
    if(TaskBusy||dragging||perched||mind.State=="Fall"){Say("先回到地面并结束手上的任务。");return;}
    if(index==count){
     var rest=GroundRestAction("lie");
     if(rest!=null){if(!PlayDesktopRest(rest))Say("先回到桌面底部再躺一会儿。");}
     else{motions.Stop("打个盹");mind.Set("Sleep","休息一会儿。",18);}
     return;
    }
    if(index>=0&&index<count&&!PlayLibraryMotion(quickActions[index].id))Say("这里空间不够，先回到桌面底部吧。");
    return;
   }
   if(index==0){OpenQuickActions();return;}
   if(index==RingFunIndex){ringPage=RingPage.Fun;ringAnchored=false;return;}
   if(index>=MainNames.Length){
    if(index==MainNames.Length&&CanStopRingMotion){controlsVisible=false;motions.Stop("停止动作");}
    else if(HasRingExtensions){extensionPage=0;ringPage=RingPage.Extensions;ringAnchored=false;}
    return;
   }
   controlsVisible=false;
   switch(index){
    case 1:OpenDesktopEditor();break;
    case 3:SetFocus(!Settings.focus);break;
    case 4:OpenManagement();break; case RingHandIndex:OpenManagement(showHand:true);break;
    case RingFeedIndex:OpenFeed();break;
    case RingManualIndex:OpenManual();break;
    case RingFeedbackIndex:
     controlsVisible=false;
     Application.OpenURL("https://so1lab.com/#feedback");
     break;
    case RingExitIndex:HandleControl(new ControlRequest{action="desktop_quit"});break;
   }
  }
  void DrawSpeech(){
   if(Time.time>speechUntil||planOpen||controlsVisible)return;
   int count=Mathf.Min(4,Mathf.Max(1,speech.Length/15+speech.Split('\n').Length));
   float width=speech.Length<13?124:202,height=17+count*16;
   float x=Mathf.Clamp(feet.x-width/2,12,W-width-12);
   float y=Mathf.Max(14,feet.y-82-pet.Root.localScale.x*275-height);
   var r=new Rect(x,y,width,height);
   Box(r,new Color(.075f,.115f,.19f,.96f));
   GUI.DrawTexture(r,white,ScaleMode.StretchToFill,true,0,new Color(.42f,.55f,.74f,.76f),1,12);
   Label(new Rect(x+10,y+7,width-20,height-10),speech,12,new Color(.92f,.96f,1));
  }
  void DrawPlan(){
   GUI.color=new Color(.08f,.15f,.12f,.42f);GUI.DrawTexture(new Rect(0,0,W,800),white);GUI.color=Color.white;
   float x=(W-590)/2;Box(new Rect(x,190,590,425),Color.white);
   Pill(new Rect(x+28,213,150,27),"真实文件 · 执行前预览",cream,green);
   Label(new Rect(x+28,260,535,40),"把这几份便签，放回整理区",24,ink,true);
   Label(new Rect(x+28,306,535,45),"只移动应用创建的 Demo 文件。不会覆盖同名文件。\n每一步完成后校验内容，保留可撤销的记录。",13,muted);
   for(int i=0;i<plan.Count&&i<3;i++){Box(new Rect(x+28,365+i*43,534,35),cream);Label(new Rect(x+40,373+i*43,510,25),Path.GetFileName(plan[i].source)+"     Inbox  →  Organized",13,ink);}
   if(Button(new Rect(x+28,543,140,42),"暂时不用"))Cancel();
   if(Button(new Rect(x+180,543,140,42),"打开演示目录"))Application.OpenURL(new Uri(files.Root).AbsoluteUri);
   if(Button(new Rect(x+333,543,229,42),"开始整理  →",true))StartTask();
  }
 }
}





