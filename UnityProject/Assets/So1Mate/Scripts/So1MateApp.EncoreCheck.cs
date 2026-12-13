using System.Collections;
using System.IO;
using System.Linq;
using UnityEngine;

namespace Mori {
 public sealed partial class So1MateApp {
  IEnumerator CheckEncore(string path){
   yield return new WaitForSeconds(1.7f);
   mind.Autonomous=false;
   var start=feet;
   bool passed=true;
   void AssertScene(bool ok,string label){
    Debug.Log((ok?"OK ":"FAIL: ")+label);passed&=ok;
   }
   bool Open(){
    controlsVisible=true;
    return CheckRingClick(RingFunIndex)&&funMenu&&CheckRingLayout()&&CheckRingClick(FunEncore)&&encore!=null;
   }
   if(!Open()){Debug.LogError("FAIL: encore menu");Application.Quit(1);yield break;}
   Debug.Log($"Encore QA {Settings.avatarId} faces={encore.smirk}/{encore.shy}/{encore.surprise}");
   int previous=conversation.Count;
   bool recorded=System.Environment.GetEnvironmentVariable("SO1MATE_QA_ENCORE_VIDEO")=="1";
   int fps=Time.captureFramerate;
   Texture2D picture=null;
   if(recorded){
    recordingCloseUp=true;
    Time.captureFramerate=24;
    encore.available=encore.since=CloseNow;
    picture=new Texture2D(Screen.width,Screen.height,TextureFormat.RGB24,false);
   }
   void SelectCue(){
    AssertScene(EncoreReady,"cue available "+encore?.part);
    if(!EncoreReady)return;
    var p=EncorePanel(false).center;
    outsideClickWasDown=false;HandleEncorePointer(p,true);
    outsideClickWasDown=true;HandleEncorePointer(p,false);
    outsideClickWasDown=false;
   }
   float begin=CloseNow;
   int frame=0,next=0,shot=0;
   float[] times={1.18f,3.42f,6.5f,12.71f};
   float[] moments={.65f,2.95f,4.12f,5.83f,8.1f,9.92f,11.54f,13.1f,13.58f,14.14f,15.1f,16.09f,17.76f,20.1f};
   try{
    while(CloseNow-begin<20.5f&&frame<6000){
     float t=CloseNow-begin;
     if(next<times.Length&&t>=times[next]){
      if(next==2)AssertScene(nearScene==null,"first compliment stays on desktop");
      if(next==3)AssertScene(nearScene!=null&&nearScene.spoke&&nearScene.retreat<0&&nearScene.zoom>.98f,"waiting at screen");
      SelectCue();next++;
     }
     yield return new WaitForEndOfFrame();
     if(shot<moments.Length&&t>=moments[shot]){
      if(shot<4)SaveOverlayPreview(Path.Combine(path,"before-"+shot+".png"),feet.x-428,feet.y-295,feet.x+110,feet.y);
      else SaveOverlayPreview(Path.Combine(path,"close-"+shot+".png"),0,0,W,800);
      shot++;
     }
     if(recorded){
      picture.ReadPixels(new Rect(0,0,picture.width,picture.height),0,0,false);
      File.WriteAllBytes(Path.Combine(path,"encore-"+frame.ToString("D3")+".jpg"),picture.EncodeToJPG(94));
     }
     frame++;
    }
   }finally{Time.captureFramerate=fps;recordingCloseUp=false;if(picture!=null)Destroy(picture);}
   var lines=conversation.Skip(previous).ToArray();
   AssertScene(lines.Length==9&&lines.Count(l=>l.role=="user")==4&&
    lines.Where(l=>l.role=="assistant").Select(l=>l.text).SequenceEqual(new[]{"嗯？","啊？你说什么？",EncoreQuestion,"嘿嘿，被发现了。","但是我还想听。"}),"four user lines and five ordered replies");
   AssertScene(nearScene==null&&encore==null&&camera3d.orthographic&&feet==start,"camera and desktop restored");
   if(!Open()){Debug.LogError("FAIL: encore restart");Application.Quit(1);yield break;}
   BeginChat("大肥鱼呀");
   yield return new WaitForSeconds(1.3f);
   BeginChat("你真的很可爱诶");
   yield return new WaitForSeconds(1.85f);
   BeginChat("我是说你今天很可爱");
   yield return new WaitForSeconds(7.1f);
   AssertScene(nearScene!=null&&EncoreReady&&encore?.part==EncorePart.Listen,"waiting past original exit time");
   desktopEditorSession="encore-test";desktopEditing=true;desktopEditorDeadline=Time.unscaledTime+4;
   DesktopEditorRequest(new ControlRequest{action="desktop_editor_send",id=desktopEditorSession,text="你刚刚明明就听到了呀"});
   AssertScene(nearScene!=null&&encore?.part==EncorePart.Caught&&!desktopEditing,"desktop editor accepts followup without dismissing");
   RetreatCloseUp();
   yield return new WaitForSeconds(.65f);
   AssertScene(encore==null&&nearScene==null&&camera3d.orthographic&&conversation.Last().role=="user","interrupt suppresses finale");
   if(Open()){
    BeginChat("凑近说：今天很开心");
    AssertScene(encore==null&&nearScene?.line=="今天很开心","off script routes normally");
    EndCloseUp(true);
   }else passed=false;
   if(Open()){
    BeginChat("大肥鱼");
    BeginChat("你今天挺可爱的");
    AssertScene(encore?.queued!=null&&nearScene==null,"early line waits for reply");
    yield return new WaitForSeconds(2.03f);
    AssertScene(encore?.part==EncorePart.Repeat&&encore.reply=="啊？你说什么？"&&nearScene==null,"early line delivered once");
    encore.deadline=CloseNow-.1f;
    yield return null;yield return null;
    AssertScene(encore==null&&nearScene==null&&feet==start,"idle scene closes");
   }else passed=false;
   Debug.Log(passed?"PASS: encore":"FAIL: encore checks");Application.Quit(passed?0:1);
  }
 }
}