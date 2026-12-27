using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace Mori {
 public sealed partial class So1MateApp {
  const float ProtestDuration=6f, ProtestStagger=.067f;
  static readonly string[] ProtestLines={
   "哦？","刚才那句，我听见了。","乖有什么了不起。","谁说我在意了。",
   "本人正在认真生气。","行，那我今天放假。","这个位置是我先坐的。","你倒是回头看看呀。",
   "我只是不想让位。","……给我也留个位。","刚才那句撤回一下。","让我先酸一会儿。",
   "这事我得想想。","好，她乖。然后呢？","我就站这儿。","不用哄，我自己会好。",
   "你刚才还在看我。","等等，我有意见。","我也会乖三秒。","我哪里不乖了？",
   "请给我一个发言机会。","同桌可以，换座不行。","哼，你接着说。",
   "那我呢？","我申请重新比较。","你刚才犹豫了。","等一下，我有补充。",
   "谁先来的，谁先说。","夸她可以，捎上我。","我就问最后一句。","我有在听。",
   "留我一个座，谢谢。","我可没走远。","我还没有说完。","刚才那句算你说错。",
   "我也在这儿呢。"
  };
  static readonly Vector2[] ProtestClusters={
   new Vector2(.20f,.23f),new Vector2(.72f,.18f),new Vector2(.79f,.59f),
   new Vector2(.31f,.64f),new Vector2(.50f,.38f)
  };
  static readonly string[] MaidProtestLines={
   "等等。","桌面扫描完成。","怎么还有一只我？","还是女仆版？！",
   "你个宅男。","这就是你的桌面配置？","情报确认：她有围裙。","情报确认：我没有围裙。",
   "我穿的是工装！","你什么时候请的女仆？","这里是桌面还是女仆咖啡厅？","菜单呢？",
   "莫非还有隐藏角色？","你选了她的皮肤？","有两只鱼还不够吗？","别偷看她的围裙。",
   "好，她可爱，我听见了。","我哪里不够可爱？","等等，我再扫描一遍。","查无此事，才怪。",
   "是不是该给我也换衣服？","今天谁来值班？","同桌可以，换座不行。","我只是在确认编制。",
   "又一个二次元现场。","你要不要反省一下？","好吧，我也有点想试穿。","我没吃醋。",
   "我只是说一下。","我说完了……","你看我一下。","也别忘了我。",
   "我可以坐这里吗？","看完她就看我。","……给我留个位。","这里还有我呢。"
  };
  static readonly Color ProtestFrame=new Color32(84,108,131,255),ProtestHeader=new Color32(31,44,59,255),
   ProtestBody=new Color32(236,244,249,255),ProtestAccent=new Color32(83,188,231,255),
   ProtestHot=new Color32(255,116,109,255),ProtestInk=new Color32(23,37,53,255);
  readonly List<Rect> protestCards=new List<Rect>();
  string[] activeProtestLines=ProtestLines;
  GUIStyle protestText;
  float protestStart=float.NegativeInfinity;
  bool ProtestVisible=>Time.unscaledTime-protestStart<ProtestDuration;
  enum MaidBeat { None, Glance, Return, Pout, Popup }
  MaidBeat maidBeat;
  ResponseRecord maidPerformanceOwner;
  int maidAvatarRevision;
  Vector2 maidPeerGaze;
  float maidTiltDirection,maidBeatStarted;
  string maidFace;
  const float MaidLookTime=.80f,MaidReturnTime=.48f;
  bool MaidPerformanceActive=>maidPerformanceOwner!=null&&maidBeat!=MaidBeat.None&&CanPlayMaidBeat(maidPerformanceOwner);
  float MaidBeatAge=>Time.unscaledTime-maidBeatStarted;
  float MaidLookWeight=>maidBeat==MaidBeat.Glance?Mathf.SmoothStep(0,1,MaidBeatAge/.48f):
   maidBeat==MaidBeat.Return?1-Mathf.SmoothStep(0,1,MaidBeatAge/MaidReturnTime):0;
  Vector2 MaidStageGaze=>maidPeerGaze*MaidLookWeight;
  float MaidHeadTilt=>maidBeat==MaidBeat.Glance||maidBeat==MaidBeat.Return?-maidTiltDirection*4*MaidLookWeight:
   maidBeat==MaidBeat.Pout?maidTiltDirection*6*Mathf.SmoothStep(0,1,MaidBeatAge/.32f):
   maidBeat==MaidBeat.Popup?maidTiltDirection*Mathf.Lerp(6,2,Mathf.SmoothStep(0,1,MaidBeatAge/.9f)):0;
  float MaidHandsOnHips=>maidBeat==MaidBeat.Popup&&ProtestVisible?MaidWaistWeight(0):0;
  float MaidSecondHandOnHip=>maidBeat==MaidBeat.Popup&&ProtestVisible?MaidWaistWeight(.17f):0;
  float MaidWaistWeight(float delay)=>Mathf.SmoothStep(0,1,(MaidBeatAge-delay)/.68f)*
   (1-Mathf.SmoothStep(0,1,(MaidBeatAge-(ProtestDuration-.65f))/.65f));
  float PopupWaistWeight=>
   Mathf.SmoothStep(0,1,Mathf.Clamp01((Time.unscaledTime-protestStart)/.26f))*
   Mathf.Clamp01((ProtestDuration-Time.unscaledTime+protestStart)/.42f);

  string ShowProtestExpression(float duration,bool gentle=false){
   var choices=pet.Expressions.SimpleFish?(gentle?new[]{"custom:半眼吐槽","custom:dislike","preset:sad"}:new[]{"custom:压眉生气","preset:angry"}):gentle?new[]{"blend:worried-pout","custom:dislike","preset:sad"}:
    new[]{"blend:jealous-pout","custom:dislike","blend:worried-pout","preset:angry"};
   foreach(string id in choices){
    var face=pet.Expressions.Find(id);
    if(face==null||!GestureMemory.Permitted(face.chatMode,false))continue;
    if(gentle&&face.binary)continue;
    expressionPlayback.Show(face.id,gentle?(id=="custom:dislike"?.48f:.64f):1f,duration,false,
     gentle?.36f:0,gentle?.67f:0);
    return face.id;
   }
   return null;
  }

  const string MaidProtestEffect="maid_protest";
  const string MaidReactionSource="本机 · 女仆桌宠观察";
  string MaidUnavailableReason(ResponseRecord owner){
   if(currentResponse!=owner)return "已有更新的对话";
   if(owner.personaId!=memory.CurrentPersonaId||maidAvatarRevision!=gestureAvatarRevision)return "角色或外观已切换";
   if(!Settings.windows)return "窗口感知已关闭";
   if(holdDialoguePose)return "用户要求保持不动";
   if(Settings.focus)return "当前是专注模式";
   if(QuietCompany)return "当前是安静陪伴模式";
   return null;
  }

  string MaidWaitingReason(){
   if(dragging||carrying)return "角色正被提起";
   if(mind.State=="Fall"||Time.time<landingUntil)return "角色正在落地";
   if(motions.LoopingPreview)return "动作库正在循环播放，等待当前一轮收尾";
   if(motions.ManualBusy)return "正在播放动作";
   if(motions.Blending)return "动作正在过渡回待机";
   if(dialogueWalk!=null)return "角色还在移动";
   if(avatarLoading||expressionPlayback.Manual||controlsVisible||TaskBusy)return "角色正在切换外观、预览表情或处理交互";
   if(perched&&Time.time<seatStarted+seatDuration)return "角色正在窗沿坐稳";
   return null;
  }

  bool CanPlayMaidBeat(ResponseRecord owner)=>MaidUnavailableReason(owner)==null&&MaidWaitingReason()==null;

  void RecordMaidReaction(ResponseRecord owner,string state,string reason,string channel="visual"){
   RecordTurnEffect(owner,channel,MaidProtestEffect,state,reason);
   if(Settings.saveLocalConversation)chatHistoryDirty=true;
   chatRevision++;
   Debug.Log($"Maid reaction [{owner.id}]: {state} · {reason}");
  }

  void ClearMaidPose(){
   if(!expressionPlayback.Manual&&maidFace!=null&&expressionPlayback.ActiveId==maidFace)expressionPlayback.Clear();
   maidBeat=MaidBeat.None;maidFace=null;
  }

  void CancelMaidPerformance(string reason=null){
   if(maidPerformanceOwner==null)return;
   if(reason!=null&&maidBeat!=MaidBeat.Popup)RecordMaidReaction(maidPerformanceOwner,"cancelled",reason);
   ClearMaidPose();
   maidPerformanceOwner=null;
  }

  bool TryFindMaid(string peerId,out Vector2 position){
   var windows=SocialWindows();
   position=windows?.Length==1?windows[0]:default;
   if(windows?.Length!=1)return false;
   var peer=ReadSingleDshPeer();
   return peer?.id==peerId&&peer.appearance==ReviewedMaidAppearance;
  }

  IEnumerator PlayMaidReaction(ResponseRecord owner,string peerId,string summary){
   maidAvatarRevision=gestureAvatarRevision;
   maidPerformanceOwner=owner;
   if(mind.State=="Walk"&&dialogueWalk==null)motions.StopAutomatic();
   var waits=new List<string>();
   float deadline=Time.unscaledTime+60f,readySince=-1;
   try{
    while(maidPerformanceOwner==owner){
     string unavailable=MaidUnavailableReason(owner);
     if(unavailable!=null){
      RecordMaidReaction(owner,"skipped",unavailable);
      if(currentResponse==owner&&owner.personaId==memory.CurrentPersonaId){
       AddChat("assistant","看见女仆大肥鱼了。"+summary,MaidReactionSource);
      }
      yield break;
     }
     if(Time.unscaledTime>=deadline){
      RecordMaidReaction(owner,"timed_out","等了 60 秒还没有演出机会："+string.Join("；",waits));
      AddChat("assistant","刚才扫到女仆大肥鱼了，这次就先不弹窗啦。",MaidReactionSource);
      yield break;
     }
     string waiting=MaidWaitingReason();
     if(waiting!=null){
      ClearMaidPose();readySince=-1;
      if(!waits.Contains(waiting)){
       waits.Add(waiting);
       RecordMaidReaction(owner,"waiting",string.Join("；",waits),"wait");
      }
      if(motions.LoopingPreview)
       motions.FinishPreviewAfterCycle(()=>maidPerformanceOwner==owner&&MaidUnavailableReason(owner)==null);
      yield return null;
      continue;
     }
     if(waits.Count>0){
      if(readySince<0)readySince=Time.unscaledTime;
      if(Time.unscaledTime-readySince<.24f){yield return null;continue;}
     }
     if(!TryFindMaid(peerId,out var window)){
      RecordMaidReaction(owner,"skipped","演出前复查时，未能确认同一只女仆大肥鱼仍在当前桌面");
      AddChat("assistant","刚才看见女仆大肥鱼了，现在没再确认到她。",MaidReactionSource);
      yield break;
     }
     var target=desktop.ToOverlay(Mathf.RoundToInt(window.x),Mathf.RoundToInt(window.y))/Scale;
     var offset=target-(feet-new Vector2(0,170));
     maidTiltDirection=Mathf.Sign(offset.x);
     maidPeerGaze=new Vector2(Mathf.Clamp(offset.x/145,-1,1),Mathf.Clamp(-offset.y/240,-.70f,.70f));
     StartMaidBeat(MaidBeat.Glance);
     yield return WaitForMaidBeat(owner,MaidLookTime);
     if(!CanPlayMaidBeat(owner))continue;
     StartMaidBeat(MaidBeat.Return);
     yield return WaitForMaidBeat(owner,MaidReturnTime);
     if(!CanPlayMaidBeat(owner))continue;
     maidFace=ShowProtestExpression(ProtestDuration+.6f,true);
     if(maidFace!=null)RecordTurnEffect(owner,"expression",maidFace,"started","转回来后露出小小的不满。");
     StartMaidBeat(MaidBeat.Pout);
     yield return WaitForMaidBeat(owner,.52f);
     if(!CanPlayMaidBeat(owner))continue;
     if(!TryFindMaid(peerId,out _)){
      RecordMaidReaction(owner,"skipped","弹窗前复查时，未能确认同一只女仆大肥鱼仍在当前桌面");
      AddChat("assistant","刚才看见女仆大肥鱼了，现在没再确认到她。",MaidReactionSource);
      yield break;
     }
     StartMaidBeat(MaidBeat.Popup);
     AddChat("assistant","咦，怎么还有只女仆大肥鱼？你要开女仆咖啡厅啊？",MaidReactionSource);
     StartProtest(MaidProtestLines);
     if(waits.Count>0)RecordMaidReaction(owner,"completed","已站稳。等待原因："+string.Join("；",waits),"wait");
     if(ProtestVisible)RecordMaidReaction(owner,"succeeded",$"侧头、撇嘴、叉腰，已显示 {protestCards.Count} 张吐槽弹窗。");
     else RecordMaidReaction(owner,"skipped","屏幕可用空间不足");
     yield return WaitForMaidBeat(owner,ProtestDuration);
     yield break;
    }
   }finally{
    if(maidPerformanceOwner==owner){
     if(maidBeat==MaidBeat.Popup&&!ProtestVisible){maidPerformanceOwner=null;maidBeat=MaidBeat.None;maidFace=null;}
     else CancelMaidPerformance();
    }
   }
  }

  void StartMaidBeat(MaidBeat beat){maidBeat=beat;maidBeatStarted=Time.unscaledTime;}

  IEnumerator WaitForMaidBeat(ResponseRecord owner,float seconds){
   float until=Time.unscaledTime+seconds;
   while(maidPerformanceOwner==owner&&CanPlayMaidBeat(owner)&&Time.unscaledTime<until)yield return null;
  }

  void ToggleProtest(){
   if(ProtestVisible){protestStart=float.NegativeInfinity;ClearComplaintPose();return;}
   StartProtest(ProtestLines);
  }

  void StartProtest(string[] lines){
   activeProtestLines=lines;
   protestCards.Clear();
   var petBounds=PetRect();
   if(W<190)return;
   var random=new System.Random();
   float heroWidth=Mathf.Min(226,W-60);
   var hero=new Rect((W-heroWidth)*.5f,346,heroWidth,83);
   if(hero.Overlaps(petBounds))hero.y=180;
   if(hero.Overlaps(petBounds))hero.y=50;

   // Alternate clusters as the cards arrive so one corner doesn't fill before the rest.
   for(int i=0;i<activeProtestLines.Length-1;i++){
    var anchor=ProtestClusters[i%ProtestClusters.Length];
    for(int attempt=0;attempt<150;attempt++){
     float spread=attempt>=90?2.2f:attempt>=45?1.65f:1f;
     float width=Mathf.Min((attempt>=90?104:114)+random.Next(46),W*.46f);
     float height=49+random.Next(19);
     float x=anchor.x*W+((float)random.NextDouble()-.5f)*Mathf.Min(W*.45f,420)*spread;
     float y=anchor.y*800+((float)random.NextDouble()-.5f)*305*spread;
     var card=new Rect(Mathf.Clamp(x-width*.5f,18,W-width-18),Mathf.Clamp(y-height*.5f,36,741-height),width,height);
     if(card.Overlaps(petBounds)||card.Overlaps(hero)||protestCards.Exists(other=>CrowdsProtestCard(card,other)))continue;
     protestCards.Add(card);
     break;
    }
   }
   if(!hero.Overlaps(petBounds))protestCards.Add(hero);
   if(protestCards.Count>0)protestStart=Time.unscaledTime;
  }

  static bool CrowdsProtestCard(Rect a,Rect b) {
   float width=Mathf.Min(a.xMax,b.xMax)-Mathf.Max(a.xMin,b.xMin);
   float height=Mathf.Min(a.yMax,b.yMax)-Mathf.Max(a.yMin,b.yMin);
   return width>0&&height>0&&width*height>Mathf.Min(a.width*a.height,b.width*b.height)*.12f;
  }

  void DrawProtest(){
   if(!ProtestVisible)return;
   if(protestText==null)protestText=new GUIStyle(text){alignment=TextAnchor.MiddleLeft,clipping=TextClipping.Clip};
   float elapsed=Time.unscaledTime-protestStart;
   var petBounds=PetRect();
   var previous=GUI.color;
   for(int i=0;i<protestCards.Count;i++){
    var card=protestCards[i];
    float delay=i*ProtestStagger+(i/5)*.055f;
    float appear=Mathf.Clamp01((elapsed-delay)/.18f);
    float disappear=Mathf.Clamp01((ProtestDuration-elapsed)/.38f);
    if(appear<=0)continue;
    bool final=i==protestCards.Count-1;
    card.y+=9*(1-appear)-5*(1-disappear);
    if(card.Overlaps(petBounds))continue;
    GUI.color=new Color(previous.r,previous.g,previous.b,previous.a*appear*disappear);
    var accent=final?ProtestHot:ProtestAccent;
    ProtestFill(new Rect(card.x+4,card.y+5,card.width,card.height),new Color(0,0,0,.4f));
    ProtestFill(card,ProtestFrame);
    ProtestFill(new Rect(card.x+1,card.y+1,card.width-2,card.height-2),ProtestBody);
    ProtestFill(new Rect(card.x+1,card.y+1,card.width-2,22),ProtestHeader);
    ProtestFill(new Rect(card.x+1,card.y+22,card.width-2,2),accent);
    ProtestFill(new Rect(card.x+8,card.y+8,6,6),accent);
    protestText.fontStyle=FontStyle.Normal;
    protestText.fontSize=9;
    protestText.normal.textColor=Color.white;
    GUI.Label(new Rect(card.x+21,card.y+1,card.width-26,21),final?"SO1MATE  /  最后说明":$"SO1MATE  /  {i+1:00}",protestText);
    string line=final?activeProtestLines[activeProtestLines.Length-1]:activeProtestLines[i];
    protestText.fontSize=Mathf.Min(final?19:14,Mathf.FloorToInt((card.width-20)/line.Length));
    protestText.fontStyle=final?FontStyle.Bold:FontStyle.Normal;
    protestText.normal.textColor=ProtestInk;
    GUI.Label(new Rect(card.x+10,card.y+24,card.width-20,card.height-25),line,protestText);
   }
   GUI.color=previous;
  }

  void ProtestFill(Rect rect,Color color)=>GUI.DrawTexture(rect,white,ScaleMode.StretchToFill,true,0,color,0,0);

  IEnumerator CheckProtest(){
   yield return new WaitForSecondsRealtime(2);
   string path=System.Environment.GetEnvironmentVariable("MORI_CAPTURE");
   if(string.IsNullOrEmpty(path)){Application.Quit(1);yield break;}
   Directory.CreateDirectory(Path.GetDirectoryName(path));
   mind.Autonomous=false;
   controlsVisible=true;
   if(!CheckRingClick(RingFunIndex)||!funMenu||!CheckRingClick(FunProtest)||!ProtestVisible){
    Debug.LogError("FAIL: fun menu protest shortcut");Application.Quit(1);yield break;
   }
   controlsVisible=true;
   if(!CheckRingClick(RingFunIndex)||RingLabel(FunProtest)!="收起弹窗"||!CheckRingClick(FunProtest)||ProtestVisible){
    Debug.LogError("FAIL: fun menu hide protest");Application.Quit(1);yield break;
   }
   controlsVisible=true;
   if(!CheckRingClick(RingFunIndex)||!funMenu){Application.Quit(1);yield break;}
   var button=RingButton(FunProtest).center;
   if(!PressRing(button)){Debug.LogError("FAIL: protest button was not clickable");Application.Quit(1);yield break;}
   ReleaseRing(button);
   int expected=W>=1100?ProtestLines.Length:Mathf.Min(24,Mathf.FloorToInt(W/40));
   if(!ProtestVisible||protestCards.Count<expected||protestCards.Exists(card=>card.Overlaps(PetRect())||UIHit(card.center))){
    Debug.LogError("FAIL: protest cards missing, obscured the pet or captured input");Application.Quit(1);yield break;
   }
   yield return new WaitForSecondsRealtime(3.3f);
   ScreenCapture.CaptureScreenshot(path);
   yield return new WaitForSecondsRealtime(ProtestDuration);
   if(ProtestVisible||!File.Exists(path)){Debug.LogError("FAIL: protest did not expire or screenshot missing");Application.Quit(1);yield break;}
   Debug.Log($"PASS: {protestCards.Count} protest windows, input passthrough, character clearance and timeout");
   Application.Quit();
  }

  IEnumerator CheckDeferredMaidProtest(){
   yield return new WaitForSecondsRealtime(3);
   Settings.focus=false;Settings.windows=true;mind.Autonomous=false;
   const string prompt="大肥鱼 你看看桌面上都有什么";
   TurnEffect Effect(ResponseRecord turn,string channel)=>turn.effects?.Find(x=>x.channel==channel&&x.target==MaidProtestEffect);
   void Fail(string detail){Debug.LogError("FAIL: "+detail);Application.Quit(1);}
   if(!TryFindMaid("main",out _)){Fail("2D maid not found on Desktop 1");yield break;}
   BeginChat(prompt);
   var preview=currentResponse;
   motions.Play(4,_=>{},loopPreview:true);
   float until=Time.unscaledTime+8;
   while(motions.Playback==null&&Time.unscaledTime<until)yield return null;
   if(!motions.LoopingPreview||motions.Playback==null){Fail("action preview unavailable");yield break;}
   until=Time.unscaledTime+30;
   while(!ProtestVisible&&Time.unscaledTime<until)yield return null;
   if(!ProtestVisible||motions.ManualBusy||motions.Blending||Effect(preview,"visual")?.state!="succeeded"||
      Effect(preview,"wait")?.detail?.Contains("循环播放")!=true){
    Fail("loop did not finish before the maid reaction");yield break;
   }
   Debug.Log($"PASS: ended current action cycle and showed {protestCards.Count} cards");
   BeginChat("先别闹");
   liftCheckRunning=true;
   var grip=feet+new Vector2(0,-112);
   BeginDrag(grip);
   UpdateDrag(grip+new Vector2(-30,-185));
   BeginChat(prompt);
   var lift=currentResponse;
   yield return new WaitForSecondsRealtime(1.45f);
   if(!dragging||ProtestVisible||Effect(lift,"wait")?.detail?.Contains("提起")!=true){
    Fail("reaction did not wait for release");yield break;
   }
   EndDrag(interrupted:true);liftCheckRunning=false;
   until=Time.unscaledTime+12;
   while(!ProtestVisible&&Time.unscaledTime<until)yield return null;
   if(!ProtestVisible||dragging||mind.State=="Fall"||Time.time<landingUntil||Effect(lift,"visual")?.state!="succeeded"||
      Effect(lift,"wait")?.detail?.Contains("落地")!=true){
    Fail("reaction did not wait for landing");yield break;
   }
   Debug.Log($"PASS: held, landed and showed {protestCards.Count} cards");
   yield return new WaitForSecondsRealtime(3.3f);
   string capture=System.Environment.GetEnvironmentVariable("MORI_CAPTURE");
   if(!string.IsNullOrEmpty(capture))ScreenCapture.CaptureScreenshot(capture);
   yield return new WaitForEndOfFrame();
   BeginChat("先别闹");
   holdDialoguePose=true;
   BeginChat(prompt);
   var quiet=currentResponse;
   until=Time.unscaledTime+8;
   while(Effect(quiet,"visual")==null&&Time.unscaledTime<until)yield return null;
   if(ProtestVisible||Effect(quiet,"visual")?.state!="skipped"||Effect(quiet,"visual")?.detail?.Contains("保持不动")!=true){
    Fail("explicit stillness did not leave a skip reason");yield break;
   }
   Debug.Log("PASS: kept still and recorded skip reason");
   Application.Quit();
  }

  IEnumerator CheckMaidProtest(){
   yield return new WaitForSecondsRealtime(2);
   string path=System.Environment.GetEnvironmentVariable("MORI_CAPTURE");
   if(string.IsNullOrEmpty(path)){Application.Quit(1);yield break;}
   Directory.CreateDirectory(Path.GetDirectoryName(path));
   Settings.focus=false;Settings.windows=true;Settings.icons=false;Settings.connection.desktopBubble=true;mind.Autonomous=false;
   const string prompt="你看看桌面上还有什么";
   BeginChat(prompt);
   if(desktopLayoutOwner==null||!float.IsPositiveInfinity(desktopScanEnd)){
    Debug.LogError("FAIL: desktop inventory question did not activate scan");Application.Quit(1);yield break;
   }
   yield return new WaitForSecondsRealtime(.45f);
   ScreenCapture.CaptureScreenshot(Path.Combine(Path.GetDirectoryName(path),"blue-scan.png"));
   float until=Time.unscaledTime+3;
   while(maidBeat!=MaidBeat.Glance&&Time.unscaledTime<until)yield return null;
   if(maidBeat!=MaidBeat.Glance||ProtestVisible||Mathf.Abs(maidPeerGaze.x)<.25f){
    Debug.LogError("FAIL: peer glance was not staged before popups");Application.Quit(1);yield break;
   }
   yield return new WaitForSecondsRealtime(.58f);
   var glanced=pet.HeadLocalRotation;
   ScreenCapture.CaptureScreenshot(Path.Combine(Path.GetDirectoryName(path),"maid-glance.png"));
   while(maidBeat!=MaidBeat.Pout&&Time.unscaledTime<until)yield return null;
   if(maidBeat!=MaidBeat.Pout||ProtestVisible||maidFace==null||expressionPlayback.ActiveId!=maidFace||
      Quaternion.Angle(glanced,pet.HeadLocalRotation)<15){
    Debug.LogError("FAIL: head did not turn back or visible expression was missing before popups");
    Application.Quit(1);yield break;
   }
   float poutAt=Time.unscaledTime;
   yield return new WaitForSecondsRealtime(.20f);
   ScreenCapture.CaptureScreenshot(Path.Combine(Path.GetDirectoryName(path),"maid-pout.png"));
   while(!ProtestVisible&&Time.unscaledTime<until)yield return null;
   if(!ProtestVisible||Time.unscaledTime-poutAt<.45f||activeProtestLines!=MaidProtestLines||
      desktopReply?.Contains("女仆大肥鱼")!=true){
    Debug.LogError("FAIL: no verified maid reaction; observation="+observedCompanions);
    Application.Quit(1);yield break;
   }
   yield return new WaitForSecondsRealtime(3.3f);
   ScreenCapture.CaptureScreenshot(path);
   yield return new WaitForEndOfFrame();
   if(!pet.LooksLikeHandsOnHips()||maidFace==null||expressionPlayback.ActiveId!=maidFace){
    Debug.LogError($"FAIL: hands={pet.LooksLikeHandsOnHips()} pose={MaidHandsOnHips} beat={maidBeat} face={maidFace} actual={expressionPlayback.ActiveId}");
    yield return new WaitForSecondsRealtime(.2f);
    Application.Quit(1);yield break;
   }
   yield return new WaitForSecondsRealtime(1.75f);
   if(!pet.LooksLikeHandsOnHips()||expressionPlayback.ActiveId!=maidFace){
    Debug.LogError("FAIL: pose or expression ended too early");Application.Quit(1);yield break;
   }
   BeginChat("先别闹");
   if(ProtestVisible){Debug.LogError("FAIL: stop request did not dismiss windows");Application.Quit(1);yield break;}
   qaPeerTargets=System.Array.Empty<Vector2>();
   BeginChat(prompt);
   yield return new WaitForSecondsRealtime(1.5f);
   if(ProtestVisible||observedCompanions!="当前桌面没发现 2D 大肥鱼的窗口。"){
    Debug.LogError("FAIL: empty desktop was misidentified");Application.Quit(1);yield break;
   }
   Debug.Log($"PASS: real maid window, stronger glance, pout, half-second pause, hips and expression held over five seconds, {protestCards.Count} windows and stop");
   Application.Quit();
  }

  IEnumerator CheckSilentPeer(){
   yield return new WaitForSecondsRealtime(2);
   Settings.focus=false;Settings.windows=true;Settings.autonomous=true;Settings.connection.desktopBubble=true;
   mind.Autonomous=false;
   int initial=conversation.Count;
   float until=Time.unscaledTime+9;
   while(stablePeer!="main"&&Time.unscaledTime<until)yield return null;
   if(stablePeer!="main"||conversation.Count!=initial||ProtestVisible){
    Debug.LogError("FAIL: initial peer presence was not silent");Application.Quit(1);yield break;
   }
   qaPeerTargets=System.Array.Empty<Vector2>();
   until=Time.unscaledTime+12;
   while(departedPeer!="main"&&Time.unscaledTime<until)yield return null;
   qaPeerTargets=null;
   until=Time.unscaledTime+9;
   while(stablePeer!="main"&&Time.unscaledTime<until)yield return null;
   if(stablePeer!="main"||conversation.Count!=initial||ProtestVisible){
    Debug.LogError("FAIL: returning peer was not silent");Application.Quit(1);yield break;
   }
   Debug.Log("PASS: automatic discovery and return did not create a chat turn");
   BeginChat("大肥鱼 你看看桌面上都有什么");
   until=Time.unscaledTime+10;
   while(!ProtestVisible&&Time.unscaledTime<until)yield return null;
   var expected=GetChatHud();
   if(!ProtestVisible||expected.body?.Contains("女仆大肥鱼")!=true||conversation.Count!=initial+2){
    Debug.LogError("FAIL: requested scan did not produce exactly one reply");Application.Quit(1);yield break;
   }
   float expires=desktopReplyUntil;
   while(Time.unscaledTime<expires+1){
    TickDesktopChat(expected.panel.center);
    yield return null;
   }
   if(!string.IsNullOrEmpty(GetChatHud().body)||ProtestVisible||conversation.Count!=initial+2){
    Debug.LogError("FAIL: requested scan reply stayed visible or repeated");Application.Quit(1);yield break;
   }
   Debug.Log("PASS: requested scan replied once and the bubble expired despite hover");
   Application.Quit();
  }
 }
}
