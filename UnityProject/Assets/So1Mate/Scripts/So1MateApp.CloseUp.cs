using System;
using System.Collections;
using System.IO;
using UnityEngine;

namespace Mori {
 public sealed partial class So1MateApp {
  // The animated camera is applied only during the desktop render pass. The character's
  // desktop coordinates, scale, window anchor and management preview never move with it.
  const float StepStart=.13f,StepSeconds=.415f,WalkEnd=StepStart+StepSeconds*4;
  const float CloseSpeechAt=2.42f,ArrivalDelay=CloseSpeechAt-1.64f;
  sealed class CloseScene {
   internal PetBody actor;
   internal float started,depart,retreat=-1,from,zoom;
   internal bool spoke,seated,automatic;
   internal float side,progress,travel,walkingX,plantedX,returnBlend,angle;
   internal float pace=1;
   internal float SpeechAt=>(seated?CloseSpeechAt-ArrivalDelay:CloseSpeechAt)/pace;
   internal int support=-1;
   internal string face;
   internal string effect=>automatic?CloseEffect:"close_up";
   internal string line;
   internal ResponseRecord turn;
  }
  CloseScene nearScene;
  Vector3 savedView;
  float savedFov;
  bool closeCameraApplied;
  GUIStyle closeCaption;
  int closeLineIndex;
  static readonly string[] CloseLines={
   "盯着屏幕这么久，也看看我嘛！","凑这么近，能看清我了吗？","嘘，借我两秒钟。","你刚刚是不是在偷懒呀？"
  };
  static float CloseEase(float a,float b,float v)=>Mathf.SmoothStep(0,1,Mathf.InverseLerp(a,b,v));
  bool TryCloseUpCommand(string prompt,string instruction){
   string line=null;
   if(prompt.StartsWith("凑近说：",StringComparison.Ordinal)||prompt.StartsWith("凑近说:",StringComparison.Ordinal)){
    line=prompt.Substring(4).Trim();
    if(line.Length>32||line.IndexOfAny(new[]{'\r','\n'})>=0){
     ShowChatLine("给我一句短的吧，32 个字以内。","本机 · 近景");return true;
    }
   }else if(instruction is not ("凑近点" or "凑近一点" or "凑近说" or "贴近屏幕" or "走到屏幕前" or "凑过来" or "凑近点说"))return false;
   if(!StartCloseUp(line,currentResponse))ShowChatLine("等我站稳、忙完手上的事再凑过来吧。","本机 · 近景");
   return true;
  }

  void DelayAutomaticCloseUp(int minutes){
   long until=DateTime.UtcNow.AddMinutes(minutes).Ticks;
   nextConversationPopupAt=Mathf.Max(nextConversationPopupAt,Time.unscaledTime+90);
   if(memory.Value.closeUpAfterUtcTicks>=until)return;
   memory.Value.closeUpAfterUtcTicks=until;
   try{memory.Save();}
   catch(Exception e) when(e is IOException or UnauthorizedAccessException){
    Debug.LogWarning("Close-up interval kept in memory: "+e.GetType().Name);
   }
  }

  bool StartCloseUp(string line,ResponseRecord turn,bool automatic=false,string face=null){
   if(automatic&&string.IsNullOrWhiteSpace(line))return false;
   if(room!=null||nearScene!=null||!overlay||avatarLoading||dragging||carrying||planOpen||TaskBusy||DesktopWaiting||
      Settings.focus||FocusEdgeHidesChat||mind.State=="Fall"||Time.time<landingUntil||
      desktopSession is "locked" or "suspended"||MaidPerformanceActive||ProtestVisible){
    if(turn==null)Say("等我站稳，退出专注后再试试。",3);
    return false;
   }
   StopContact();InterruptDesktopRest("近景");InterruptBodyChannels("close_up");
   FinishDialogueWalk(false,"close_up");
   motions.Stop("近景");requestedWalk=requestedFocusJog=false;expressionPlayback.Clear();
   SuspendDesktopEditor();controlsVisible=false;ringPage=RingPage.Main;
   ringAnchored=false;pressedRingButton=-1;entryUntil=0;desktopReplyUntil=0;speechUntil=0;
   if(string.IsNullOrWhiteSpace(line))line=CloseLines[closeLineIndex++%CloseLines.Length];
   float stay=Mathf.Clamp(1.6f+line.Length*.12f,2.7f,5.5f);
   nearScene=new CloseScene{automatic=automatic,face=face,actor=pet,side=feet.x<W*.5f?-1:1,started=CloseNow,depart=(perched?CloseSpeechAt-ArrivalDelay:CloseSpeechAt)+stay,line=line,turn=turn,seated=perched};
   if(!perched)mind.Set("Idle","正在凑近屏幕。",stay+4.2f);
   desktopEngagedUntil=Time.unscaledTime+stay+4;
   if(turn!=null&&!automatic)turn.goal="close_up";
   DelayAutomaticCloseUp(30);
   Camera.onPreCull+=ApplyCloseCamera;
   Camera.onPostRender+=RestoreCloseCamera;
   return true;
  }

  void RemoveCloseCamera(){
   if(closeCameraApplied)RestoreCloseCamera(camera3d);
   Camera.onPreCull-=ApplyCloseCamera;Camera.onPostRender-=RestoreCloseCamera;
  }
  void EndCloseUp(bool interrupted){
   var scene=nearScene;
   if(interrupted)StopSpeech();
   RemoveCloseCamera();nearScene=null;
   ClearEncore();
   if(scene==null)return;
   if(pet==scene.actor&&pet.Root!=null)pet.Root.position=World(feet);
   if(scene.automatic&&interrupted)DelayAutomaticCloseUp(120);
   if(scene.turn!=null){
    RecordTurnEffect(scene.turn,"visual",scene.effect,interrupted?"interrupted":"completed",
     scene.spoke?"已在近景显示台词。":"靠近途中已收住。");
   }
   if(!perched&&mind.State=="Idle")mind.Set("Idle","留在刚才的位置。",3);
   outsideClickWasDown=desktop.LeftButtonDown();
   desktopEngagedUntil=Time.unscaledTime+.6f;
  }
  void RetreatCloseUp(){
   var sc=nearScene;if(sc==null||sc.retreat>=0)return;
   StopSpeech();sc.retreat=CloseNow;sc.from=sc.zoom;
  }

  static float ClosePulse(float t,float start,float peak,float finish)=>
   CloseEase(start,peak,t)*(1-CloseEase(peak,finish,t));

  bool TickCloseUp(Vector2 mouse){
   var sc=nearScene;if(sc==null)return false;
   if(sc.seated&&perched)TickWindowSeat();
   if(sc.automatic&&(currentResponse!=sc.turn||holdDialoguePose||QuietCompany||mind.Quiet||
      desktopObservation?.fullscreen==true||!Settings.connection.desktopBubble||!Settings.connection.enabled||
      expressionPlayback.Manual||ProtestVisible||MaidPerformanceActive||capabilityJobs.Count!=0)||
      pet!=sc.actor||avatarLoading||Settings.focus||!overlay||(desktopEditing&&encore==null)||TaskBusy||planOpen||controlsVisible||
      dragging||desktopSession is "locked" or "suspended"||motions.Busy||sc.seated!=perched||mind.State=="Fall"){
    EndCloseUp(true);return false;
   }
   float age=CloseNow-sc.started;
   bool down=desktop.LeftButtonDown();
   bool overFace=Mathf.Abs(mouse.x-W*.5f)<Mathf.Min(W*.41f,390)&&mouse.y>72&&mouse.y<752;
   bool storyControl=encore!=null&&(EncoreHit(mouse)!=EncoreButton.None||encore.pressed!=EncoreButton.None);
   if(encore!=null&&(storyControl||desktopEditing))overFace=false;
   desktop.HitTest(sc.zoom>.7f&&overFace||storyControl);
   bool hotkey=desktop.EmergencyReturn();
   if((!desktopEditing&&(desktop.EscapeDown()||Input.GetKeyDown(KeyCode.Escape)))||(hotkey&&!hotkeyWasDown)||
      (sc.zoom>.7f&&overFace&&(down&&!outsideClickWasDown||Input.GetMouseButtonDown(1))))RetreatCloseUp();
   hotkeyWasDown=hotkey;outsideClickWasDown=down;
   bool cut=sc.retreat>=0;
   // Cancel from the pose on screen, even mid-retreat.
   float poseTime=cut?sc.retreat-sc.started:age;
   if(!cut&&sc.spoke&&speechPlayer?.Busy==true&&encore==null)sc.depart=Mathf.Max(sc.depart,poseTime+.38f);
   float back=Mathf.Max(0,poseTime-sc.depart);
   float exit=cut?CloseEase(0,.36f,CloseNow-sc.retreat):CloseEase(.08f,1.32f,back);
   if(exit>=1){EndCloseUp(cut);return false;}
   age=poseTime*sc.pace;
   float arrival=age-(sc.seated?0:ArrivalDelay);
   float voiceTime=poseTime-sc.SpeechAt;
   float release=Mathf.Max(cut?exit:0,CloseEase(0,.52f,back));
   float push=ClosePulse(back,0,.17f,.42f)*(cut?1-exit:1);
   float lean=CloseEase(.99f,1.56f,arrival)*(1-release);
   float press=ClosePulse(arrival,1.31f,1.52f,1.80f)*(1-release);
   float anticipation=ClosePulse(age,0,.14f,.33f)*(1-exit);
   float stride=0,lift=0,load=0,stepDip=0,plant=0,leftTravel=0,rightTravel=0;
   float turn=0;
   var forward=Vector3.back;
   float enter=CloseEase(.18f,1.59f,arrival);
   if(!sc.seated){
    // One clock drives boot clearance, opposite arm swing, pelvis and view. The feet
    // alternate between fixed contacts at distances 0,1,2,3,3 (in stride lengths).
    float phase=Mathf.Clamp((age-StepStart)/StepSeconds,0,4);
    int index=Mathf.Min(3,Mathf.FloorToInt(phase));
    float f=phase-index;
    float crossing=f-.27f*Mathf.Sin(f*2*Mathf.PI)/(2*Mathf.PI);
    float planted=index,landing=Mathf.Min(3,index+1);
    float swing=Mathf.Lerp(Mathf.Max(0,index-1),landing,CloseEase(.045f,.94f,f));
    float center=Mathf.Lerp(Mathf.Max(0,index-.5f),Mathf.Min(3,index+.5f),crossing);
    bool leftStep=(index%2==0)==(sc.side<0);
    float clearance=ClosePulse(f,.025f,.44f,.97f)*(index==3?.79f:1);
    leftTravel=((leftStep?swing:planted)-center)*.84f;
    rightTravel=((leftStep?planted:swing)-center)*.84f;
    float toward=Mathf.Clamp01(Mathf.Abs(feet.x/W-.5f)*4);
    sc.angle=sc.side*Mathf.Lerp(7,52,toward);
    turn=sc.angle*CloseEase(.01f,.34f,age)*(1-CloseEase(.97f,WalkEnd,age));
    forward=Quaternion.Euler(0,turn,0)*Vector3.back;
    sc.progress=index+crossing;
    sc.travel=center;
    sc.returnBlend=exit;
    plant=CloseEase(0,.135f,age)*(1-CloseEase(WalkEnd,WalkEnd+.16f,age))*(1-exit);
    stride=(leftTravel-rightTravel)/.84f;
    lift=clearance*(leftStep?1:-1);
    load=(leftStep?1:-1)*Mathf.Sin(Mathf.PI*f);
    stepDip=.047f*(1-Mathf.Sin(Mathf.PI*f))*CloseEase(0,.75f,phase)*(1-CloseEase(3.75f,4,phase));
    // Let each landing read at full length before framing the hands and face.
    float u=sc.progress*.25f;
    float initial=camera3d.orthographicSize*2;
    float fullHeight=3.34f*pet.Root.localScale.y;
    float full=Mathf.Clamp01(Mathf.Log(initial/fullHeight)/Mathf.Log(initial/CloseViewHeight(camera3d,pet.Root.localScale.y)));
    enter=Mathf.Lerp(full*u*(.59f+.41f*u),1,CloseEase(WalkEnd-.095f,CloseSpeechAt-.035f,age));
    if(back>0){
     float phaseBack=(back-.18f)/.385f;
     float envelope=CloseEase(-.32f,.26f,phaseBack)*(1-CloseEase(2.39f,3.19f,phaseBack));
     load=Mathf.Sin(phaseBack*Mathf.PI)*envelope*sc.side;
     stride=Mathf.Cos(phaseBack*Mathf.PI)*envelope*sc.side*.71f;
     lift=load*.71f;
     stepDip=Mathf.Pow(Mathf.Cos(phaseBack*Mathf.PI),4)*envelope*.031f;
     turn=-16*sc.side*ClosePulse(back,.15f,.52f,1.31f);
    }
    if(cut){stride*=1-exit;lift*=1-exit;load*=1-exit;turn*=1-exit;stepDip*=1-exit;}
   }
   sc.zoom=(cut?sc.from:enter)*(1-exit);
   if(!sc.spoke&&!cut&&voiceTime>=0){
    sc.spoke=true;
    if(encore!=null)EncoreLine(sc.line);else SpeakReply(sc.line,sc.turn);
    if(sc.turn!=null){
     if(!sc.automatic&&encore==null)AddChat("assistant",sc.line,"本机 · 近景",sc.turn,silent:true);
     RecordTurnEffect(sc.turn,"visual",sc.effect,"shown","凑近屏幕说话。");
    }
   }
   if(encore!=null&&encore.part is EncorePart.Caught or EncorePart.Whisper)
    voiceTime=EncoreAge-(encore.part==EncorePart.Caught?.49f:0);
   if(encore?.monday==true)voiceTime=MondayVoice(voiceTime);
   if(sc.spoke&&encore==null&&!speechPreview&&speechPlayer?.Busy==true)
    voiceTime=speechPlayer.Audible?speechPlayer.SpokenSeconds:0;
   float talk=sc.spoke?CloseEase(0,.12f,voiceTime)*(1-CloseEase(sc.line.Length*.13f,sc.line.Length*.13f+.28f,voiceTime)):0;
   float syllable=Mathf.Abs(Mathf.Sin(voiceTime*11)*Mathf.Cos(voiceTime*3.2f));
   float emphasis=ClosePulse(voiceTime,.14f,.39f,.72f)-.62f*ClosePulse(voiceTime,.79f,1.11f,1.51f);
   float curiosity=CloseEase(.5f,1.22f,voiceTime);
   float shift=lean*(.014f-.036f*curiosity+.006f*Mathf.Sin(voiceTime*2.7f));
   float braceA=CloseEase(.85f,1.28f,arrival)*(1-Mathf.Max(cut?exit:0,CloseEase(.11f,.51f,back)));
   float braceB=CloseEase(1.03f,1.48f,arrival)*(1-Mathf.Max(cut?exit:0,CloseEase(0,.36f,back)));
   float travel=CloseEase(.12f,.32f,age)*(1-CloseEase(.96f,1.28f,arrival))*(1-exit);
   var body=new PetBody.ScreenPose{
    footPlant=plant,leftTravel=leftTravel,rightTravel=rightTravel,forward=forward,
    step=stride,lift=lift,weightShift=shift*sc.side-load*.085f,
    knee=stepDip+anticipation*.04f+lean*.02f+press*.048f,
    lean=lean,bend=travel*5+lean*(12+1.6f*emphasis)+press*4-push*6,
    twist=-load*3+shift*62*sc.side,braceLeft=sc.side>0?braceA:braceB,braceRight=sc.side>0?braceB:braceA,
    mouth=speechPlayer?.options.speechEnabled==true?0:lean*(.07f+talk*(.16f+.46f*syllable))
   };
   float tilt=sc.side*(lean*(4.3f+6.3f*curiosity+1.1f*emphasis)-press*2.2f-anticipation*2);
   float pitch=-body.bend*.92f+press*4+lean*(3.3f*emphasis+talk*.65f*syllable)-anticipation*4;
   var pose=new ContactPose{face=sc.face,weight=lean*.52f,smile=(sc.face==null?.23f:.04f)*lean,
    blink=.89f*ClosePulse(arrival,1.30f,1.385f,1.50f)};
   pet.Root.position=World(feet);
   if(!sc.seated){
    // A real displacement for the walking pose only. Logical desktop position stays untouched.
    var axis=Quaternion.Euler(0,sc.angle*.8f,0)*Vector3.back;
    pet.Root.position+=axis*(pet.StepLength*sc.travel*(1-exit));
   }
   float gaze=(turn*.68f-lean*sc.side*(1.2f-3*curiosity))/12;
   if(encore!=null)EncoreAct(ref pose,ref body,ref gaze,ref tilt,ref pitch,lean);
   pet.Animate(Time.time,perched?"Perch":"Approach",new Vector2(gaze,.05f),turn,false,0,
    nod:pitch,perchProgress:perched?1:0,headTilt:tilt,upperBodyTurn:sc.side*(braceA-braceB)*8+shift*95*sc.side,contact:pose,screen:body);
   TickPortrait();TickExtensions();TickDisplay(mouse,true);
   return true;
  }

  static float CloseViewHeight(Camera cam,float scale)=>Mathf.Max(1.085f,1.39f/cam.aspect)*scale;

  void ApplyCloseCamera(Camera cam){
   var sc=nearScene;
   if(sc==null||cam!=camera3d||closeCameraApplied||sc.zoom<=0)return;
   float z=sc.zoom;
   var root=sc.actor.Root;
   float scale=root.localScale.y;
   float h0=cam.orthographicSize*2;
   float h1=CloseViewHeight(cam,scale);
   float height=h0*Mathf.Pow(h1/h0,z);
   if(encore?.part==EncorePart.Punch)height*=1-.07f*CloseEase(0,.67f,EncoreAge)*z;
   if(encore?.part==EncorePart.Whisper)height*=1-.062f*CloseEase(0,.8f,EncoreAge)*z;
   savedView=cam.transform.position;savedFov=cam.fieldOfView;
   // Keep the soles in view through the first steps. Move to the shoulder frame as the hands arrive.
   var anchor=root.position;
   var start=new Vector3(savedView.x,savedView.y,0);
   var aim=anchor+(start-anchor)*(height/h0);
   if(sc.seated||sc.returnBlend>0&&sc.retreat<0)aim.x=Mathf.Lerp(aim.x,anchor.x,CloseEase(.01f,.83f,z));
   else{
    // Keep the support ankle fixed on the desktop until the next foot accepts the load.
    int next=Mathf.Min(3,Mathf.FloorToInt(sc.progress));
    bool leftSupport=(next%2==0)==(sc.side>0);
    float offset=(sc.actor.ApproachAnkle(leftSupport).x-anchor.x)/height;
    float original=(World(feet).x-start.x)/h0;
    if(sc.support!=next){
     sc.plantedX=(sc.support<0?original:sc.walkingX)+offset;
     sc.support=next;
    }
    sc.walkingX=sc.plantedX-offset;
    float pan=sc.progress+CloseEase(WalkEnd,WalkEnd+.46f,(CloseNow-sc.started)*sc.pace)*.48f;
    float horizontal=Mathf.Lerp(sc.walkingX,0,CloseEase(1.69f,4.48f,pan));
    aim.x=anchor.x-height*Mathf.Lerp(horizontal,original,sc.returnBlend);
   }
   // Frame the actual sole rather than assuming equal ankle offsets for all avatars.
   float ground=Mathf.Lerp(aim.y,anchor.y+height*.466f-scale*sc.actor.SoleLift,CloseEase(0,.29f,z));
   float head=anchor.y+scale*(sc.actor.CloseFrameY(sc.seated)-.026f);
   float frame=1-CloseEase(1.46f,3.33f,height/scale);
   aim.y=sc.seated?Mathf.Lerp(aim.y,head,CloseEase(0,.87f,z)):Mathf.Lerp(ground,head,frame);
   float distance=1/Mathf.Lerp(.006f,1/(3.9f*scale),z*z*(sc.seated?1:frame));
   cam.transform.position=aim-Vector3.forward*distance;
   cam.fieldOfView=2*Mathf.Atan(height*.5f/distance)*Mathf.Rad2Deg;
   cam.orthographic=false;
   closeCameraApplied=true;
  }
  void RestoreCloseCamera(Camera cam){
   if(!closeCameraApplied||cam!=camera3d)return;
   cam.orthographic=true;cam.fieldOfView=savedFov;cam.transform.position=savedView;
   closeCameraApplied=false;
  }

  // Three small comic accents burst away from each ear on the first syllable.
  void DrawCloseAccent(float t){
   if(W<1150||t>=CloseSpeechAt+1.21f)return;
   var before=GUI.matrix;
   float burst=CloseEase(CloseSpeechAt,CloseSpeechAt+.26f,t),fade=1-CloseEase(CloseSpeechAt+.44f,CloseSpeechAt+1.21f,t);
   for(int side=-1;side<=1;side+=2){
    for(int k=-1;k<=1;k++){
     float angle=side*(k*31-12);
     var center=new Vector2(W*.5f+side*(424+25*burst-10*k*k),222+side*33+k*(42+8*burst));
     GUI.matrix=before*Matrix4x4.TRS(center,Quaternion.Euler(0,0,angle),Vector3.one);
     float r=(k==0?31:21)*burst;
     var mark=new Rect(-r,-7,r*2,14);
     GUI.DrawTexture(new Rect(mark.x-2,mark.y-2,mark.width+4,18),white,ScaleMode.StretchToFill,true,0,new Color(.07f,.25f,.56f,.74f*fade),0,9);
     GUI.DrawTexture(mark,white,ScaleMode.StretchToFill,true,0,new Color(1,1,1,fade),0,7);
     GUI.matrix=before;
    }
   }
  }

  void DrawCloseUp(){
   var sc=nearScene;
   if(!sc.spoke)return;
   float t=CloseNow-sc.started-sc.SpeechAt+CloseSpeechAt;
   float alpha=CloseEase(CloseSpeechAt,CloseSpeechAt+.22f,t)*(1-CloseEase(sc.depart-.26f,sc.depart,CloseNow-sc.started));
   if(sc.retreat>=0)alpha*=1-CloseEase(0,.1f,CloseNow-sc.retreat);
   if(encore!=null){
    if(encore.monday)alpha*=MondayCaption();
    else if(encore.part==EncorePart.Caught){
     if(encore.reply==null) return;
     alpha*=CloseEase(.49f,.67f,EncoreAge)*(1-CloseEase(1.89f,2.16f,EncoreAge));
    }else if(encore.part==EncorePart.Whisper)alpha*=CloseEase(0,.2f,EncoreAge);
   }
   if(alpha<=0)return;
   closeCaption??=new GUIStyle(text){alignment=TextAnchor.MiddleCenter,fontStyle=FontStyle.Bold,richText=false,wordWrap=true};
   closeCaption.fontSize=Mathf.Clamp(Mathf.FloorToInt((W-100)/sc.line.Length),34,48);
   var content=new GUIContent(sc.line);
   float width=Mathf.Min(W-46,closeCaption.CalcSize(content).x+16);
   float height=closeCaption.CalcHeight(content,width)+12;
   Rect box=new Rect((W-width)*.5f,771-height+(1-alpha)*16,width,height);
   if(encore?.part is EncorePart.Listen or EncorePart.Offer){
    box.y-=62;
    if(desktopEditing)box.y=Mathf.Min(box.y,DesktopInputRect(true).yMin-height-10);
   }
   var old=GUI.color;GUI.color=new Color(1,1,1,alpha);
   DrawCloseAccent(t);
   void Stroke(float r,Color color,float drop=0){
    closeCaption.normal.textColor=color;
    for(int i=0;i<16;i++){
     float a=i*Mathf.PI/8;
     GUI.Label(new Rect(box.x+Mathf.Cos(a)*r,box.y+drop+Mathf.Sin(a)*r,width,height),content,closeCaption);
    }
   }
   Stroke(6,new Color(.13f,.53f,.91f,.56f),3);
   Stroke(4,new Color(.035f,.09f,.21f));
   closeCaption.normal.textColor=Color.white;
   GUI.Label(box,content,closeCaption);
   GUI.color=old;
  }

  // Optional fixed-rate render of the Unity surface only. Never captures the desktop.
  bool recordingCloseUp;
  float CloseNow=>recordingCloseUp?Time.time:Time.unscaledTime;
  IEnumerator RenderCloseUpDemo(string path){
   int previous=Time.captureFramerate;
   var picture=new Texture2D(Screen.width,Screen.height,TextureFormat.RGB24,false);
   recordingCloseUp=true;
   Time.captureFramerate=30;
   try{
    var lift=new float[4];
    for(int frame=0;frame<240;frame++){
     if(frame==17)BeginChat("凑近说：老实写代码，很枯燥吧？");
     yield return new WaitForEndOfFrame();
     if(nearScene!=null&&!nearScene.seated&&nearScene.progress>0&&nearScene.progress<4){
      int index=Mathf.FloorToInt(nearScene.progress);
      bool left=(index%2==0)==(nearScene.side<0);
      float rise=pet.ApproachAnkle(left).y-pet.ApproachAnkle(!left).y;
      lift[index]=Mathf.Max(lift[index],rise/pet.Root.localScale.y);
     }
     picture.ReadPixels(new Rect(0,0,picture.width,picture.height),0,0,false);
     File.WriteAllBytes(Path.Combine(path,"demo-"+frame.ToString("D3")+".jpg"),picture.EncodeToJPG(95));
    }
    Debug.Log("QA close step clearance "+string.Join(" / ",Array.ConvertAll(lift,x=>x.ToString("F3"))));
    if(Array.Exists(lift,x=>x<.06f))Debug.LogError("FAIL: a walking step did not clear the floor");
   }finally{
    recordingCloseUp=false;Time.captureFramerate=previous;Destroy(picture);
   }
  }

  IEnumerator CheckCloseUp(string path){
   yield return new WaitForSeconds(1.5f);
   mind.Autonomous=false;
   if(Environment.GetEnvironmentVariable("SO1MATE_QA_WALK_LEFT")=="1")feet.x=W*.22f;
   var origin=feet;float size=pet.Root.localScale.y;
   controlsVisible=true;
   if(!CheckRingLayout()){Debug.LogError("FAIL: close menu layout");Application.Quit(1);yield break;}
   yield return new WaitForEndOfFrame();
   SaveRingPreview(Path.Combine(path,"fun-main.png"));
   if(RingLabel(RingFunIndex)!="趣味交互"||!CheckRingClick(RingFunIndex)||!funMenu||
      RingCount!=7||RingLabel(FunMonday)!="我养你啊"||RingLabel(FunEncore)!="没听清"||RingLabel(FunRoom)!="小房间"||RingLabel(FunSeat)!="坐窗边"||RingLabel(FunNear)!="凑近说"||RingLabel(FunProtest)!="弹窗试演"||!CheckRingLayout()){
    Debug.LogError("FAIL: fun submenu layout");Application.Quit(1);yield break;
   }
   yield return new WaitForEndOfFrame();
   SaveRingPreview(Path.Combine(path,"fun-options.png"));
   if(!CheckRingClick(FunBack)||!controlsVisible||ringPage!=RingPage.Main||
      !CheckRingClick(RingFunIndex)||!funMenu||!CheckRingClick(FunNear)||controlsVisible){
    Debug.LogError("FAIL: fun menu return and close-up");Application.Quit(1);yield break;
   }
   if(nearScene==null){Debug.LogError("FAIL: no close scene");Application.Quit(1);yield break;}
   var start=nearScene.started;
   Debug.Log("Close-up framing Y "+pet.CloseFrameY(false)+" at scale "+size+" from "+origin);
   foreach(var moment in new[]{.38f,.76f,1.14f,1.56f,1.91f,2.75f,3.27f,5.65f,7.5f}){
    while(Time.unscaledTime-start<moment)yield return null;
    yield return new WaitForEndOfFrame();
    SaveOverlayPreview(Path.Combine(path,"near-"+Mathf.RoundToInt(moment*100)+".png"),0,0,W,800);
   }
   bool ok=nearScene==null&&camera3d.orthographic&&feet==origin&&Mathf.Approximately(size,pet.Root.localScale.y);
   BeginChat("凑近说：老实写代码，很枯燥吧？");
   yield return new WaitForSeconds(CloseSpeechAt+.24f);
   ok&=nearScene!=null&&nearScene.spoke&&conversation[conversation.Count-1].text=="老实写代码，很枯燥吧？";
   yield return new WaitForEndOfFrame();
   SaveOverlayPreview(Path.Combine(path,"near-custom.png"),0,0,W,800);
   RetreatCloseUp();yield return new WaitForSeconds(.5f);
   ok&=nearScene==null&&camera3d.orthographic&&feet==origin;
   BeginChat("凑近点");
   yield return new WaitForSeconds(.34f);
   ok&=nearScene!=null&&!nearScene.spoke;
   RetreatCloseUp();yield return new WaitForSeconds(.5f);
   ok&=nearScene==null&&conversation[conversation.Count-1].role=="user";
   // Exercise the decision boundary independently of the live model in the isolated QA profile.
   Settings.connection.enabled=Settings.connection.desktopBubble=true;
   Settings.focus=Settings.quietHours=mind.Quiet=false;
   nextConversationPopupAt=0;memory.Value.closeUpAfterUtcTicks=0;
   Debug.Log($"Close QA prior={ok} stillActive={nearScene!=null} state={mind.State} busy={motions.Busy} fullscreen={desktopObservation?.fullscreen}");
   // An unrelated game on the foreground desktop must not determine these two test cases.
   nextDesktopObservation=float.PositiveInfinity;
   desktopObservation=new DesktopObservation{fullscreen=true,windowAvailable=true};
   ok&=!Array.Exists(OfferConversationVisuals("聊聊天",false),x=>x.id==CloseEffect);
   desktopObservation.fullscreen=false;
   string user="你有什么想告诉我的？",line="刚才那个小秘密，我会放心里的。";
   AddChat("user",user,"QA");
   var plan=PlanGestures(user);
   bool TryScene(string content)=>TryModelCloseUp(new ConversationReply{visualEffect=CloseEffect,participation="act"},
    plan,user,content,"QA model",false);
   Settings.focus=true;
   ok&=!TryScene(line);
   Settings.focus=false;
   ok&=!TryScene("")&&!TryScene(new string('字',33));
   AddChat("user",user,"QA");
   bool started=TryScene(line);
   Debug.Log("QA close offer="+string.Join(",",Array.ConvertAll(plan.visualEffects,x=>x.id))+" started="+started+" free="+CloseSpaceFree);
   ok&=started&&nearScene?.line==line&&memory.Value.closeUpAfterUtcTicks>DateTime.UtcNow.AddMinutes(29).Ticks;
   RetreatCloseUp();yield return new WaitForSecondsRealtime(.52f);
   nextConversationPopupAt=0;
   ok&=nearScene==null&&memory.Value.closeUpAfterUtcTicks>DateTime.UtcNow.AddMinutes(119).Ticks&&
    !Array.Exists(OfferConversationVisuals(user,false),x=>x.id==CloseEffect);
   if(nearScene==null&&Environment.GetEnvironmentVariable("SO1MATE_QA_CLOSE_VIDEO")=="1"){
    yield return RenderCloseUpDemo(path);
    ok&=nearScene==null&&camera3d.orthographic&&feet==origin;
   }
   // Exercise the three labels and click routes on the built-in simulated window.
   bool wasOverlay=overlay,hadWindows=Settings.windows;
   try{
    overlay=false;Settings.windows=true;
    bool SeatClick(string label){
     controlsVisible=true;
     return CheckRingClick(RingFunIndex)&&funMenu&&RingLabel(FunSeat)==label&&
      CheckRingClick(FunSeat)&&!controlsVisible&&ringPage==RingPage.Main;
    }
    bool seated=SeatClick("坐窗边")&&perched&&mind.State=="Perch";
    bool down=SeatClick("下来")&&!perched&&mind.State=="Fall";
    placedHigh=true;
    bool floor=SeatClick("回底部")&&!placedHigh&&mind.State=="Fall";
    ok&=seated&&down&&floor;
    Debug.Log($"Fun seat check: perch={seated} down={down} ground={floor}");
   }finally{overlay=wasOverlay;Settings.windows=hadWindows;}
   Debug.Log(ok?"PASS: close-up, chat and early exit":"FAIL: close-up or restoration");
   Application.Quit(ok?0:1);
  }
 }
}
