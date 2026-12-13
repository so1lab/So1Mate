using System.Collections;
using System.IO;
using UnityEngine;
namespace Mori {
 public sealed partial class So1MateApp {
  bool roomRecording;
  IEnumerator RecordVisit(string path){
   roomRecording=true;
   int fps=Time.captureFramerate;
   Time.captureFramerate=24;
   int width=2*Mathf.FloorToInt(Mathf.Min(W,676)*Scale*.5f),height=2*Mathf.FloorToInt(594*Scale*.5f);
   int x=Mathf.Clamp(Mathf.RoundToInt(RoomCenter*Scale)-width/2,0,Screen.width-width);
   int y=Mathf.Clamp(Screen.height-Mathf.RoundToInt((RoomBottom+7)*Scale),0,Screen.height-height);
   var picture=new Texture2D(width,height,TextureFormat.RGB24,false);
   try{
    for(int i=0;roomRecording&&i<1080;i++){
     yield return new WaitForEndOfFrame();
     picture.ReadPixels(new Rect(x,y,width,height),0,0,false);
     File.WriteAllBytes(Path.Combine(path,"visit-"+i.ToString("D3")+".jpg"),picture.EncodeToJPG(95));
    }
   }finally{Destroy(picture);Time.captureFramerate=fps;}
  }
  IEnumerator CheckRoom(string path){
   yield return new WaitForSeconds(1.7f);
   mind.Autonomous=false;Settings.autonomous=true;
   var size=pet.Root.localScale;var start=feet;
   bool ok=Settings.avatarId=="builtin";
   bool Open(){
    controlsVisible=true;
    return CheckRingClick(RingFunIndex)&&funMenu&&CheckRingLayout()&&CheckRingClick(FunRoom)&&room!=null;
   }
   if(!Open()){Debug.LogError("FAIL: room menu");Application.Quit(1);yield break;}
   Debug.Log("QA room avatar="+Settings.avatarId+" origin="+feet+" scale="+size);
   room.night=false;
   if(System.Environment.GetEnvironmentVariable("SO1MATE_ROOM_VIDEO")=="1")StartCoroutine(RecordVisit(path));
   void Shot(string name){
    if(room!=null)Debug.Log($"QA room frame {name} position={room.pos} target={room.target} settled={!room.pending} ok={ok}");
    SaveOverlayPreview(Path.Combine(path,name+".png"),RoomCenter-321,RoomBottom-566,RoomCenter+321,RoomBottom);
   }
   void Click(RoomHit target,Vector2 p){
    var h=RoomPick(p);
    Debug.Log("QA room "+target+" at "+p+" picked "+h);
    ok&=h==target;
    RoomPointer(p,true,false);RoomPointer(p,false,true);
   }
   Vector2 Spot(float x,float y,float z)=>RoomPoint(room.house.Root.TransformPoint(x,y,z));
   IEnumerator PassageDone(Passage expected){
    var trip=room?.trip;
    if(trip==null||trip.kind!=expected){ok=false;Debug.LogError("FAIL: wrong passage "+expected);yield break;}
    float until=Time.time+10,max=0;
    bool gripped=false,opened=false;
    while(room?.trip==trip&&Time.time<until){
     yield return new WaitForEndOfFrame();
     if(room==null)break;
     max=Mathf.Max(max,room.house.Opening);
     if(!gripped&&trip.usedHand){gripped=true;Shot(expected+"-grip");}
     if(!opened&&room.house.Opening>76){opened=true;Shot(expected+"-open");}
    }
    bool good=room?.trip!=trip&&trip.crossed&&max>76&&trip.usedHand&&trip.gripGap<.085f;
    ok&=good;
    Debug.Log($"QA passage {expected}: angle={max:F1} hand gap={trip.gripGap:F3} crossed={trip.crossed} ok={good}");
   }
   yield return PassageDone(Passage.Enter);
   yield return new WaitForSeconds(.62f);yield return new WaitForEndOfFrame();
   Shot("room");
   ok&=!room.pending;
   Click(RoomHit.Fish,Spot(3.15f,1.53f,-2.25f));
   yield return new WaitForSeconds(1.72f);yield return new WaitForEndOfFrame();
   Shot("tank");ok&=room.target==RoomHit.Fish&&!room.pending;
   Click(RoomHit.Computer,Spot(2.05f,1.95f,2.15f));
   yield return new WaitForSeconds(2.3f);yield return new WaitForEndOfFrame();
   Shot("laptop");ok&=room.target==RoomHit.Computer&&!room.pending;
   Click(RoomHit.Bed,Spot(-2.55f,1.16f,0));
   Click(RoomHit.Lamp,RoomButton(RoomHit.Lamp).center);
   yield return new WaitForSeconds(4.8f);yield return new WaitForEndOfFrame();
   Shot("nap");ok&=room.target==RoomHit.Bed&&room.logged&&room.night&&pet.LooksSeated();
   Debug.Log("QA room nap="+pet.LooksSeated()+" state="+room.last);
   Click(RoomHit.Pet,RoomPoint(pet.HeadWorld));
   yield return new WaitForSeconds(.78f);yield return new WaitForEndOfFrame();
   Shot("wave");ok&=pet.LooksSeated()&&room.waveUntil>Time.time;
   Click(RoomHit.Door,RoomButton(RoomHit.Door).center);
   yield return PassageDone(Passage.Fold);
   yield return new WaitForSeconds(.62f);yield return new WaitForEndOfFrame();
   SaveOverlayPreview(Path.Combine(path,"door.png"),DoorCenter-110,RoomBottom-214,DoorCenter+110,RoomBottom);
   ok&=room.folded;
   Click(RoomHit.Door,new Vector2(DoorCenter,RoomBottom-100));
   yield return PassageDone(Passage.Open);
   yield return new WaitForSeconds(.6f);
   ok&=!room.folded;
   Settings.autonomous=false;room.next=0;
   yield return new WaitForSeconds(.3f);
   ok&=room.target==RoomHit.Rug&&room.next==0;
   room.night=false;
   Settings.autonomous=true;
   yield return new WaitForSeconds(3.15f);yield return new WaitForEndOfFrame();
   ok&=room.target==RoomHit.Fish&&!room.pending;
   Shot("auto");
   Click(RoomHit.Leave,RoomButton(RoomHit.Leave).center);
   yield return PassageDone(Passage.Exit);
   yield return new WaitForSeconds(.38f);roomRecording=false;
   ok&=room==null&&pet.Root.localScale==size&&feet==start;
   if(!Open()){Debug.LogError("FAIL: second room");Application.Quit(1);yield break;}
   yield return PassageDone(Passage.Enter);
   yield return new WaitForSeconds(.2f);
   var grip=RoomPoint(pet.HeadWorld);
   ok&=RoomPick(grip)==RoomHit.Pet;
   liftCheckRunning=true;RoomPointer(grip,true,false);RoomPointer(grip+new Vector2(-40,-32),true,true);
   ok&=room==null&&dragging&&moved&&pet.Root.localScale==size;
   yield return new WaitForSeconds(.62f);yield return new WaitForEndOfFrame();
   Shot("lift");ok&=pet.HasHangingPose();
   Debug.Log("QA room lift="+pet.HasHangingPose()+" state="+mind.State);
   liftCheckRunning=false;if(dragging)EndDrag(true);
   yield return new WaitForSeconds(1.5f);
   ok&=!dragging&&room==null&&mind.State!="Fall";
   // Verify compact door -> desktop, edge placement and instant cancellation.
   feet.x=95;
   if(Open()){
    yield return PassageDone(Passage.Enter);
    RoomSelect(RoomHit.Door);
    yield return PassageDone(Passage.Fold);
    Click(RoomHit.Leave,RoomButton(RoomHit.Leave).center);
    yield return PassageDone(Passage.ExitDoor);
    ok&=room==null&&pet.Root.localScale==size&&Mathf.Abs(feet.x-95)<.1f;
   }else ok=false;
   if(Open()){
    yield return new WaitForSeconds(.74f);
    LeaveRoom();
    ok&=room==null&&pet.Root.localScale==size;
   }else ok=false;
   roomRecording=false;
   Debug.Log(ok?"PASS: room and release":"FAIL: room");
   Application.Quit(ok?0:1);
  }
 }
}