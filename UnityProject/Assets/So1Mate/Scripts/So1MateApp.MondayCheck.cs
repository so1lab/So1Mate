using System.Collections;
using System.IO;
using System.Linq;
using UnityEngine;

namespace Mori {
 public sealed partial class So1MateApp {
  IEnumerator CheckMonday(string path){
   yield return new WaitForSeconds(1.7f);
   mind.Autonomous=false;Settings.windows=true;
   bool passed=true;
   void Check(bool ok,string label){
    Debug.Log((ok?"OK ":"FAIL: ")+label);passed&=ok;
   }
   bool Open(){
    controlsVisible=true;
    return encore==null&&nearScene==null&&CheckRingClick(RingFunIndex)&&funMenu&&CheckRingLayout()&&CheckRingClick(FunMonday)&&encore?.monday==true;
   }
   bool audio=System.Environment.GetEnvironmentVariable("MORI_DESKTOP_CHAT_PROOF")==path;
   void SendText(string message){
    desktopEditorSession="qa-"+System.Guid.NewGuid().ToString("N");
    desktopEditing=true;desktopEditorDeadline=Time.unscaledTime+4;
    var state=DesktopEditorRequest(new ControlRequest{action="desktop_editor_send",id=desktopEditorSession,text=message});
    Check(state.submitted&&!state.open,"desktop send acknowledged");
   }
   string Input(bool first){
    if(!audio)return first?"周末过得真快，薪水还没到账就花完了。":"真的假的，往后就靠你养活我啦？";
    string file=Path.Combine(path,first?"opening":"followup","heard.txt");
    return File.Exists(file)?File.ReadAllText(file).Trim():"";
   }
   void Click(bool first){
    Check(EncoreReady&&EncoreCue==null,"no preset player line");
    if(!EncoreReady)return;
    if(!audio){SendText(Input(first));return;}
    var p=EncorePanel(false).center;
    outsideClickWasDown=false;HandleEncorePointer(p,true);
    outsideClickWasDown=true;HandleEncorePointer(p,false);outsideClickWasDown=false;
    Check(desktopEditing&&editorDictationRequested,"voice click opens the editor and waits for transcript");
   }
   desktopDraft="原来的草稿";
   var window=desktop.OpenIsolatedLedge();
   yield return new WaitForSeconds(.3f);
   if(!desktop.QueryWindow(window,out var bounds)||!TrySeatEdge(bounds,out var edge)){
    Debug.LogError("FAIL: no QA ledge");Application.Quit(1);yield break;
   }
   StartWindowSeat(window,"test",edge,W*.66f);
   yield return new WaitForSeconds(1.35f);
   if(!perched||!Open()){Debug.LogError("FAIL: Monday seated menu");Application.Quit(1);yield break;}
   Debug.Log($"Monday QA {Settings.avatarId} feet {feet} W {W} faces {encore.ponder}/{encore.idea}/{encore.wink}/{encore.puzzled}/{encore.smirk}");
   Check(Settings.avatarId=="builtin"&&encore.ponder!=null&&encore.idea!=null&&encore.wink!=null&&encore.puzzled!=null&&encore.smirk!=null,"workwear expressions");
   int prev=conversation.Count;
   Check(desktopDraft==""&&EncoreReady&&EncoreCue==null,"separate draft and no preset");
   desktopEditorSession="test-cancel";desktopEditing=true;
   DesktopEditorRequest(new ControlRequest{action="desktop_editor_close",id=desktopEditorSession,text=""});
   Check(EncoreReady&&conversation.Count==prev,"cancel stays at same turn");
   yield return new WaitForEndOfFrame();
   SaveOverlayPreview(Path.Combine(path,"opening-ui.png"),feet.x-330,feet.y-285,feet.x+100,feet.y+60);
   Click(true);
   bool second=false,jumped=false,walked=false,grin=false;
   float start=CloseNow;
   string last="";
   try{
    while(encore!=null&&CloseNow-start<51){
     if(!second&&EncoreReady&&encore.part==EncorePart.Offer){
      second=true;Check(nearScene?.zoom>.99f,"waiting for followup");
      yield return new WaitForEndOfFrame();
      SaveOverlayPreview(Path.Combine(path,"offer-ui.png"),0,0,W,800);
      Click(false);
     }
     yield return null;
     jumped|=mind.State=="Fall"&&encore?.hopping==true;
     walked|=nearScene!=null&&!nearScene.seated&&nearScene.progress>1&&nearScene.progress<3;
     grin|=encore?.part==EncorePart.Punch&&EncoreAge>GrinAt+.44f&&nearScene.zoom>.99f;
     string beat=encore?.part+" "+encore?.reply+" "+mind.State;
     if(beat!=last){Debug.Log($"Monday QA {CloseNow-start:F2} {beat}");last=beat;}
     if(!desktopEditing&&EncoreReady&&(second||encore.part==EncorePart.Work)&&CloseNow-start>3)break;
    }
   }finally{desktop.CloseIsolatedLedge();}
   Check(jumped&&walked&&grin,"jump, approach, grin");
   Check(nearScene==null&&encore==null&&camera3d.orthographic&&!perched&&Mathf.Abs(feet.y-Ground())<1,"returned to desktop");
   Check(desktopDraft=="原来的草稿","ordinary draft restored");
   var lines=conversation.Skip(prev).ToArray();
   Check(Input(true).Length>0&&Input(false).Length>0&&lines.Select(l=>l.text).SequenceEqual(new[]{
    Input(true),MondayThought,MondayPitch,MondayOffer,Input(false),MondayDoubleTake,MondayPunch}),"two actual transcripts, five fixed lines in order");
   if(!passed){Debug.LogError("FAIL: Monday voice");Application.Quit(1);yield break;}
   if(!Open()){Debug.LogError("FAIL: Monday standing menu");Application.Quit(1);yield break;}
   SendText("工姿跟不上物价啊");
   yield return new WaitForSeconds(5.51f);
   SendText("难道我从此就能躺平了");
   Debug.Log($"Monday QA second {encore?.part} queued={encore?.queued}");
   Check(encore?.queued!=null,"early followup held");
   yield return new WaitForSeconds(4.24f);
   Check(encore?.part==EncorePart.Confused&&nearScene!=null,"standing and alternate wording");
   RetreatCloseUp();yield return new WaitForSeconds(.66f);
   Check(encore==null&&nearScene==null&&camera3d.orthographic&&conversation.Last().text!=MondayPunch,"cut before punchline");
   if(Open()){
    SendText("想放假");BeginChat("凑近说：换个话题");
    Check(encore==null&&nearScene?.line=="换个话题","change topic");
    EndCloseUp(true);
   }else passed=false;
   Debug.Log(passed?"PASS: Monday":"FAIL: Monday");Application.Quit(passed?0:1);
  }
 }
}
