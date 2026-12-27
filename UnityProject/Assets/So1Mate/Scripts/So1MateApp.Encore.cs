using System;
using System.Text.RegularExpressions;
using UnityEngine;

namespace Mori {
 public sealed partial class So1MateApp {
  // An opt-in local scene. The desktop editor, voice transcription and manager chat
  // all submit via BeginChat; unrelated requests fall through to the regular session.
  enum EncorePart { Call, Praise, Repeat, Listen, Caught, Whisper, Work, Muse, Pitch, Offer, Confused, Punch }
  enum EncoreButton { None, Cue, Write, Dismiss }
  sealed class EncoreScene {
   internal PetBody actor;
   internal string persona,name,reply,smirk,shy,surprise,queued;
   internal EncorePart part;
   internal float since,available,deadline;
   internal bool seated,monday,hopping;
   internal string ponder,idea,wink,puzzled,priorDraft;
   internal string title=>monday?MondayTitle:EncoreTitle;
   internal EncoreButton pressed;
   internal ResponseRecord owner;
  }
  EncoreScene encore;
  const string EncoreTitle="小剧场 · 没听清",EncoreQuestion="太远了，刚刚没听清，再说一遍～";
  const float ConfessAt=2.66f;
  float EncoreAge=>CloseNow-encore.since;
  bool EncoreReady=>encore!=null&&(encore.part<=EncorePart.Listen||encore.part is EncorePart.Work or EncorePart.Offer)&&CloseNow>=encore.available&&nearScene?.retreat is not >=0;
  string EncoreCue=>encore.part switch {
   EncorePart.Call=>encore.name+"。",EncorePart.Praise=>"你今天还挺可爱的。",
   EncorePart.Repeat=>"我说你挺可爱的。",EncorePart.Listen=>"你明明就听见了吧？",_=>null
  };
  void StartEncore(bool monday=false){
   string title=monday?MondayTitle:EncoreTitle;
   if(encore!=null||room!=null||nearScene!=null||!overlay||avatarLoading||dragging||carrying||TaskBusy||DesktopWaiting||
      Settings.focus||FocusEdgeHidesChat||mind.State=="Fall"||Time.time<landingUntil||
      desktopSession is "locked" or "suspended"||MaidPerformanceActive||ProtestVisible||pendingQuestion!=null){
    Say("等我站稳、忙完手上的事再试吧。",3);return;
   }
   StopContact();CancelShare();EndActivity(title);FinishLife("interrupted","开始小剧场");
   InterruptDesktopRest(title);InterruptBodyChannels("encore");FinishDialogueWalk(false,"encore");
   motions.Stop(title);requestedWalk=requestedFocusJog=false;expressionPlayback.Clear();
   SuspendDesktopEditor();controlsVisible=ringAnchored=false;ringPage=RingPage.Main;
   pressedRingButton=-1;entryUntil=desktopReplyUntil=speechUntil=0;
   var name=memory.CurrentPersona.name?.Trim();
   // Keep the existing scene timing and expression IDs for other avatars.
   // For the reviewed fish use a distinct approved pose for each beat.
   string Face(string id,string fallback,string reviewed=null)=>
    (pet.Expressions.ReviewedFish?pet.Expressions.Find(pet.Expressions.SceneFace(reviewed))?.id:null)??
    pet.Expressions.Find(id)?.id??pet.Expressions.Find(fallback)?.id;
   encore=new EncoreScene{actor=pet,persona=memory.CurrentPersonaId,seated=perched,name=string.IsNullOrEmpty(name)?"大肥鱼":name,
    since=CloseNow,available=CloseNow,deadline=CloseNow+90,
    monday=monday,part=monday?EncorePart.Work:EncorePart.Call,
    ponder=Face("custom:think","blend:ponder-up"),idea=Face("blend:lightbulb","preset:surprised","custom:满眼期待"),
    wink=Face("blend:knowing-wink","preset:happy","preset:blinkRight"),puzzled=Face("preset:surprised","blend:hesitant"),
    smirk=Face("custom:Taffy smiles","preset:happy","custom:嘴硬忍笑"),shy=Face("blend:shy-smile","preset:happy","custom:ClosedSmile"),
    surprise=Face("custom:surprise","preset:surprised")};
   if(monday){
    encore.priorDraft=desktopDraft;desktopDraft="";desktopEditorSession=null;
   }
   if(!perched)mind.Set("Idle","小剧场，等你接话。",90);
   outsideClickWasDown=desktop.LeftButtonDown();
  }
  void ClearEncore(){
   if(encore==null)return;
   if(encore.monday){desktopDraft=encore.priorDraft;desktopEditorSession=null;}
   encore=null;
   SuspendDesktopEditor();
   outsideClickWasDown=desktop.LeftButtonDown();
   desktopEngagedUntil=Time.unscaledTime+.6f;
   if(!perched&&mind.State=="Idle")mind.Set("Idle","回到桌面。",3);
  }
  void CancelEncore(){
   if(encore==null)return;
   if(nearScene!=null)EndCloseUp(true);
   else ClearEncore();
  }
  static string EncoreText(string s)=>Regex.Replace(s??"", @"[\s\p{P}～~]+","");
  bool IsEncoreCue(string prompt){
   var e=encore;
   string p=EncoreText(prompt);
   if(p.Length==0||DialogueInterruption.IsStop(prompt))return false;
   if(p==EncoreText(EncoreCue))return true;
   if(p.Length>26)return false;
   return e.part switch{
    EncorePart.Call=>Regex.IsMatch(p,@"^(?:喂|嗨|嘿|在吗)?(?:"+Regex.Escape(EncoreText(e.name))+@"|大肥鱼|小肥鱼)(?:啊|呀|在吗|过来一下)?$"),
    EncorePart.Praise or EncorePart.Repeat=>Regex.IsMatch(p,@"^(?:我说|我是说|我说的是|我刚才说|我刚说|我夸)?(?:你|大肥鱼|小肥鱼)?(?:今天|怎么|也|还|真的|长得|看起来|这么|那么|太|很|真|好|挺|有点|特别|超级|这么的|可真)*可爱(?:的|啊|呀|了|啦|吧|呢|哦|嘛|哎|诶|耶)*$"),
    EncorePart.Listen=>Regex.IsMatch(p,@"^(?:你|明明|刚才|刚刚|早就|不是|就|其实|都|已经|肯定|绝对|是不是|又|我看|早|别装了|你看)*(?:听见|听到|听清楚|听清)(?:了|吧|吗|呀|啊|对吧|嘛|对不对|的|还装)*$")||
     p is "别装了" or "少装了" or "你装的吧" or "你故意的吧",
    _=>false
   };
  }
  void EncoreLine(string text){
   var e=encore;
   e.reply=text;
   AddChat("assistant",text,e.title,e.owner,silent:true);
   SpeakReply(text,e.owner);
  }
  bool TryEncoreAnswer(string prompt,bool sceneLine=false){
   var e=encore;
   if(e==null)return false;
   if(EncoreText(prompt) is "退出剧情" or "结束剧情" or "退出小剧场" or "结束表演"){
    CancelEncore();return true;
   }
   if(e.monday){
    if(!sceneLine||DialogueInterruption.IsStop(prompt))return false;
    if(!MondayInputOpen||EncoreText(prompt).Length==0)return true;
    desktopEditorSession=null;
   }else if(!IsEncoreCue(prompt))return false;
   if(!EncoreReady){
    if(nearScene?.retreat>=0)return false;
    // Keep one early reply, without cutting off the current animation or echoing a double send.
    if(e.queued==null)e.queued=prompt;
    SuspendDesktopEditor();
    return true;
   }
   SuspendDesktopEditor();
   AddChat("user",prompt,e.title,silent:true);
   e.owner=currentResponse;e.owner.goal="encore";
   e.pressed=EncoreButton.None;e.since=CloseNow;e.deadline=CloseNow+90;e.reply=null;
   if(e.monday){MondayAnswer(e);return true;}
   switch(e.part){
    case EncorePart.Call:
     e.part=EncorePart.Praise;e.available=CloseNow+1.06f;break;
    case EncorePart.Praise:
     e.part=EncorePart.Repeat;e.available=CloseNow+1.62f;break;
    case EncorePart.Repeat:
     if(!StartCloseUp(EncoreQuestion,e.owner)){
      ClearEncore();ShowChatLine("等我站稳再来吧。",EncoreTitle);return true;
     }
     e.owner.goal="encore";e.part=EncorePart.Listen;
     RecordTurnEffect(e.owner,"visual","close_up","started","为小剧场走近屏幕。");
     e.available=CloseNow+nearScene.SpeechAt+1.76f;
     e.deadline=e.available+45;
     nearScene.depart=nearScene.SpeechAt+47;
     break;
    case EncorePart.Listen:
     e.part=EncorePart.Caught;e.available=float.PositiveInfinity;
     nearScene.depart=CloseNow-nearScene.started+ConfessAt+2.94f;
     break;
   }
   return true;
  }

  bool HandleEncorePointer(Vector2 mouse,bool down){
   var e=encore;
   var hit=EncoreHit(mouse);
   if(down&&!outsideClickWasDown)e.pressed=hit;
   if(!down&&outsideClickWasDown){
    var pick=e.pressed;e.pressed=EncoreButton.None;
    if(hit==pick&&pick!=EncoreButton.None){
     outsideClickWasDown=false;
     if(pick==EncoreButton.Dismiss){
      if(nearScene!=null)RetreatCloseUp();else ClearEncore();
      return true;
     }
     if(pick==EncoreButton.Cue){
      if(e.monday)OpenDesktopEditor(startDictation:true);
      else BeginChat(EncoreCue);
     }
     if(pick==EncoreButton.Write)OpenDesktopEditor();
     if(encore==null||nearScene!=null)return true;
    }
   }
   return false;
  }
  bool TickEncore(Vector2 mouse){
   var e=encore;if(e==null)return false;
   if(desktopEditing&&(Time.unscaledTime>desktopEditorDeadline||desktopInputProcess?.HasExited==true))desktopEditing=false;
   if(perched&&nearScene==null)TickWindowSeat();
   if(pet!=e.actor||memory.CurrentPersonaId!=e.persona||avatarLoading||Settings.focus||!overlay||TaskBusy||
      controlsVisible||dragging||desktopSession is "locked" or "suspended"||motions.Busy||expressionPlayback.Manual||
      perched!=e.seated||mind.State=="Fall"&&!e.hopping||DesktopWaiting||MaidPerformanceActive||ProtestVisible){
    CancelEncore();return false;
   }
   bool close=nearScene!=null;
   if(close&&nearScene.retreat>=0)return false;
   if(e.monday&&desktopEditing&&MondayInputOpen){
    // Allow time to finish dictation and correct the transcript even near the timeout.
    e.deadline=Mathf.Max(e.deadline,CloseNow+12);
    if(close)nearScene.depart=Mathf.Max(nearScene.depart,e.deadline-nearScene.started+.5f);
   }
   if(e.queued!=null&&EncoreReady&&e.reply!=null){
    string queued=e.queued;e.queued=null;
    TryEncoreAnswer(queued,e.monday);
    if(encore==null||nearScene!=null)return false;
   }
   bool down=desktop.LeftButtonDown();
   var hit=EncoreHit(mouse);
   if(HandleEncorePointer(mouse,down))return false;
   float age=EncoreAge;
   if(CloseNow>=e.deadline&&!desktopEditing){
    if(close)RetreatCloseUp();else ClearEncore();
    return false;
   }
   if(close){
    if(e.monday){TickMondayClose(e,age);return false;}
    if(e.part==EncorePart.Caught&&age>=ConfessAt){
     e.part=EncorePart.Whisper;e.since=CloseNow;e.reply=null;age=0;
    }
    if(e.part is EncorePart.Caught or EncorePart.Whisper){
     float delay=e.part==EncorePart.Caught?.49f:0;
     if(e.reply==null&&age>=delay){
      nearScene.line=e.part==EncorePart.Caught?"嘿嘿，被发现了。":"但是我还想听。";
      EncoreLine(nearScene.line);
     }
    }
    return false;
   }
   bool menu=desktop.EmergencyReturn();
   if((!desktopEditing&&(desktop.EscapeDown()||Input.GetKeyDown(KeyCode.Escape)))||menu&&!hotkeyWasDown||Input.GetMouseButtonDown(1)){
    ClearEncore();return false;
   }
   hotkeyWasDown=menu;outsideClickWasDown=down;
   desktop.HitTest(hit!=EncoreButton.None||e.pressed!=EncoreButton.None);
   if(e.monday){
    MondayPrelude(e,age);
    if(nearScene!=null||encore==null)return false;
   }else{
    bool greet=e.part==EncorePart.Praise,shy=e.part==EncorePart.Repeat;
    if(e.reply==null&&(greet&&age>=.33f||shy&&age>=.69f))EncoreLine(greet?"嗯？":"啊？你说什么？");
    float turn=greet?CloseEase(0,.41f,age):shy?1:0;
    float dip=shy?ClosePulse(age,.04f,.48f,1.12f):0;
    float surprise=shy?ClosePulse(age,0,.18f,.4f):0;
    var face=new ContactPose{blink=dip*.58f,smile=dip*.35f,face=surprise>0?e.surprise:shy?e.shy:null,
     weight=surprise>0?surprise*.64f:dip*.68f};
    pet.Root.position=World(feet);
    float side=feet.x>W*.5f?-1:1;
    pet.Animate(Time.time,perched?"Perch":"Idle",new Vector2(side*(.85f-turn*1.04f+dip*.53f),-.44f*dip),1,false,0,
     nod:dip*10-turn*3,perchProgress:perched?1:0,headTilt:side*(shy?12*CloseEase(.59f,1.26f,age):6*turn),
     upperBodyTurn:side*(1-turn)*9,contact:face);
   }
   TickPortrait();TickExtensions();TickDisplay(mouse,true);
   return true;
  }

  // Keep both hands braced. The pause, evasive glance and second lean share the same camera.
  void EncoreAct(ref ContactPose pose,ref PetBody.ScreenPose body,ref float gaze,ref float tilt,ref float pitch,float lean){
   var e=encore;float age=EncoreAge;
   if(e.monday){MondayAct(e,age,ref pose,ref body,ref gaze,ref tilt,ref pitch,lean);return;}
   if(e.part==EncorePart.Listen){
    float wait=CloseEase(nearScene.SpeechAt+1.4f,nearScene.SpeechAt+2.27f,age);
    gaze+=lean*wait*.14f*Mathf.Sin(age*1.35f);
    tilt+=lean*wait*1.6f*Mathf.Sin(age*1.9f);
    pose.smile+=lean*.1f;
    return;
   }
   bool caught=e.part==EncorePart.Caught;
   float look=caught?ClosePulse(age,0,.42f,1.29f):0;
   float smirk=caught?CloseEase(.32f,.69f,age)*(1-CloseEase(1.54f,2.3f,age)):0;
   float closer=caught?0:CloseEase(0,.75f,age);
   float change=caught?CloseEase(0,.69f,age):1;
   float tinyLaugh=smirk*Mathf.Sin(age*14);
   pose.face=caught?e.smirk:e.shy;
   pose.weight=lean*(caught?.89f*smirk:.52f*ClosePulse(age,.07f,.57f,1.58f));
   pose.smile=lean*(caught?.19f:.31f);
   pose.blink=lean*(caught?ClosePulse(age,.02f,.13f,.26f):ClosePulse(age,.03f,.16f,.31f)*.82f);
   gaze=Mathf.Lerp(gaze,nearScene.side*look*.88f,change*lean);
   tilt=Mathf.Lerp(tilt,nearScene.side*(-4.4f+closer*9+tinyLaugh*1.1f),change*lean);
   pitch+=lean*(look*5+tinyLaugh*1.22f-closer*2.1f);
   body.bend+=lean*(tinyLaugh*.9f+closer*1.65f);
  }

  Rect EncorePanel(bool reply){
   bool close=nearScene!=null;
   float size=Mathf.Min(W-20,encore.monday?(close?266:212):close?408:282);
   if(close)return new Rect((W-size)/2,728,size,48);
   float clear=40+pet.Root.localScale.x*70;
   float x=feet.x>W*.5f?feet.x-clear-size:feet.x+clear;
   float top=Mathf.Clamp(feet.y-205*pet.Root.localScale.x-7,10,700);
   if(Mathf.Abs(x+size/2-feet.x)<size*.5f+40||x<8||x+size>W-8){
    x=feet.x-size/2;top=Mathf.Max(10,feet.y-286*pet.Root.localScale.y-98);
   }
   return new Rect(Mathf.Clamp(x,9,W-size-9),top+(reply?0:43),size,reply?33:32);
  }
  EncoreButton EncoreHit(Vector2 p){
   if(!EncoreReady||desktopEditing)return EncoreButton.None;
   var r=EncorePanel(false);
   if(!r.Contains(p))return EncoreButton.None;
   if(p.x>=r.xMax-36)return EncoreButton.Dismiss;
   if(p.x>=r.xMax-77)return EncoreButton.Write;
   return EncoreButton.Cue;
  }
  GUIStyle encoreLabel;
  void DrawEncore(){
   var e=encore;
   encoreLabel??=new GUIStyle(text){alignment=TextAnchor.MiddleCenter,richText=false,wordWrap=false,clipping=TextClipping.Clip};
   void Caption(Rect box,string value,int px,bool bold=false){
    encoreLabel.fontSize=px;encoreLabel.fontStyle=bold?FontStyle.Bold:FontStyle.Normal;
    encoreLabel.normal.textColor=RingInk;
    GUI.Label(box,value,encoreLabel);
   }
   if(e.part==EncorePart.Muse)DrawMondaySpark();
   if(nearScene==null&&e.reply!=null&&(!e.monday||EncoreAge<1.53f)){
    var r=EncorePanel(true);r.width=46+e.reply.Length*17;
    if(feet.x>W*.5f)r.x+=EncorePanel(true).width-r.width;
    if(desktopEditing){
     var edit=DesktopInputRect(true);
     if(edit.Overlaps(r))r.y=Mathf.Max(6,edit.yMin-r.height-10);
    }
    PaintRingButton(r,RingPaper,false);
    Caption(r,e.reply,16,true);
   }
   if(!EncoreReady||desktopEditing||e.queued!=null)return;
   var panel=EncorePanel(false);var over=EncoreHit(Mouse);
   var cue=new Rect(panel.x,panel.y,panel.width-82,panel.height);
   cue=PaintRingButton(cue,over==EncoreButton.Cue?new Color32(153,230,202,255):RingMint,e.pressed==EncoreButton.Cue);
   float badge=nearScene!=null?30:22;
   var mark=new Rect(cue.x+5,cue.center.y-badge/2,badge,badge);
   GUI.DrawTexture(mark,white,ScaleMode.StretchToFill,true,0,RingPaper,0,badge/2);
   if(e.monday){
    ringIcon.normal.textColor=RingInk;
    GUI.Label(mark,"\uE720",ringIcon);
   }else Caption(mark,"我",nearScene!=null?16:12,true);
   var words=new Rect(mark.xMax+4,cue.y,cue.xMax-mark.xMax-12,cue.height);
   var line=new GUIContent(e.monday?"语音接话":EncoreCue);
   encoreLabel.fontSize=nearScene!=null?20:14;
   encoreLabel.fontStyle=FontStyle.Bold;
   while(encoreLabel.fontSize>9&&encoreLabel.CalcSize(line).x+4>words.width)encoreLabel.fontSize--;
   Caption(words,line.text,encoreLabel.fontSize,true);
   var write=new Rect(panel.xMax-76,panel.y,39,panel.height);
   var dismiss=new Rect(panel.xMax-31,panel.y+(panel.height-31)/2,31,31);
   ringIcon.normal.textColor=RingInk;
   GUI.Label(PaintRingButton(write,over==EncoreButton.Write?RingMint:RingBlue,e.pressed==EncoreButton.Write),"\uE70F",ringIcon);
   GUI.Label(PaintRingButton(dismiss,over==EncoreButton.Dismiss?RingRose:RingPaper,e.pressed==EncoreButton.Dismiss),"\uE711",ringIcon);
  }
 }
}
