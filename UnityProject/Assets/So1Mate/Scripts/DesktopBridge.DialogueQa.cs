using System;
using System.Runtime.InteropServices;
using UnityEngine;

namespace Mori {
 public sealed partial class DesktopBridge {
  [DllImport("user32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
  static extern IntPtr CreateWindowEx(uint ex,string className,string title,uint style,int x,int y,int width,int height,IntPtr parent,IntPtr menu,IntPtr instance,IntPtr param);
  [DllImport("user32.dll")] static extern bool DestroyWindow(IntPtr window);
  internal IntPtr TestLedgeWindow {get;private set;}

  internal bool CloseIsolatedLedge(){
   if(!isolatedDesktopInput||TestLedgeWindow==IntPtr.Zero||!DestroyWindow(TestLedgeWindow))return false;
   TestLedgeWindow=IntPtr.Zero;return true;
  }
  internal IntPtr OpenIsolatedLedge(){
   if(!isolatedDesktopInput||!Guid.TryParse(Environment.GetEnvironmentVariable("SO1PET_TEST_DESKTOP"),out var target))return IntPtr.Zero;
   if(TestLedgeWindow!=IntPtr.Zero)return TestLedgeWindow;
   var window=CreateWindowEx(0x08040000,"STATIC","So1Mate 聊天动作测试",0x00cf0000,-31000,-31000,300,170,IntPtr.Zero,IntPtr.Zero,IntPtr.Zero,IntPtr.Zero);
   if(window==IntPtr.Zero)return window;
   SetWindowPos(window,IntPtr.Zero,-31000,-31000,300,170,0x0040|0x0010|0x0004);
   try {
    if(!MoveIsolatedWindow(window,target)){DestroyWindow(window);return IntPtr.Zero;}
   } catch(COMException){DestroyWindow(window);return IntPtr.Zero;}
   var area=WorkArea;
   SetWindowPos(window,IntPtr.Zero,(int)(area.x+area.width*.28f),(int)(area.y+area.height*.50f),
    (int)(area.width*.46f),(int)(area.height*.27f),0x0040|0x0010|0x0004);
   TestLedgeWindow=window;
   return window;
  }
 }

 public sealed partial class So1MateApp {
  [Serializable] sealed class PerformanceEvidence {
   public bool seated,planning,socialGaze;public float peerX;
   public string attention,page,wave,gesture;
   public int pageNumber,pages;
   public float waistHeight,wristHeight,rightWristHeight,handSpan,headRoll,knee,feetX,feetY,headPitch,headYaw;
  }

  string DialoguePerformanceTest(string action){
   if(string.IsNullOrEmpty(Environment.GetEnvironmentVariable("MORI_TEST_PROFILE"))||
     Array.IndexOf(Environment.GetCommandLineArgs(),"--qa-gesture-speech")<0)throw new InvalidOperationException("只在隔离测试中启用。");
   if(action.StartsWith("qa_peer_",StringComparison.Ordinal)){
    var area=desktop.WorkArea;
    qaPeerTargets=action=="qa_peer_absent"?Array.Empty<Vector2>():new[]{new Vector2(area.x+area.width*(action=="qa_peer_left"?.05f:.95f),area.center.y)};
    nextPeerCheck=0;return "fixture";
   }
   if(action=="qa_interaction_state")return JsonUtility.ToJson(new InteractionView{listening=InConversation,
     posture=PhysicalNow(),canSit=FloorReady});
   if(action=="qa_scene_frame"){
    ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(Environment.GetEnvironmentVariable("MORI_TEST_PROFILE"),"scene-frame.png"));
    return "queued";
   }
   if(action=="qa_body_lift"){
    var grab=feet+new Vector2(0,-90);
    liftCheckRunning=true;BeginDrag(grab);UpdateDrag(grab+new Vector2(0,-40));return "held";
   }
   if(action=="qa_body_release"){EndDrag();liftCheckRunning=false;return "released";}
   if(action=="qa_dialogue_seat"){
    Settings.windows=true;
    var window=desktop.OpenIsolatedLedge();
    if(!desktop.QueryWindow(window,out var rect)||!TrySeatEdge(rect,out var edge))
     throw new InvalidOperationException("隔离窗口未就绪。");
    StartWindowSeat(window,"桌面一的测试窗沿",edge,edge.center.x);
    return "已坐到测试窗口。";
   }
   var rig=pet.Model.GetComponent<UniHumanoid.Humanoid>();
   var hips=rig.GetBoneTransform(HumanBodyBones.Hips);
   var wrist=rig.GetBoneTransform(HumanBodyBones.LeftHand);
   var right=rig.GetBoneTransform(HumanBodyBones.RightHand);
   var head=rig.GetBoneTransform(HumanBodyBones.Head);
   var rotation=head.localEulerAngles;
   return JsonUtility.ToJson(new PerformanceEvidence{socialGaze=SocialGaze,peerX=peerLookTarget.x,seated=perched&&pet.LooksSeated(),planning=pendingTurnCue!=null,
    attention=DialogueAttentionPhase,wave=seatedGesture is SeatedGesture.Wave or SeatedGesture.GentleWave?seatedGestureOwner?.actionResult:null,gesture=seatedGesture.ToString(),page=replyPages.Count>replyPageIndex&&replyPageIndex>=0?replyPages[replyPageIndex]:"",
    pageNumber=replyPageIndex+1,pages=replyPages.Count,waistHeight=hips.position.y,wristHeight=wrist.position.y,rightWristHeight=right.position.y,handSpan=Vector3.Distance(wrist.position,right.position),headRoll=rotation.z,
    knee=pet.KneeFlex(),feetX=feet.x,feetY=feet.y,headPitch=rotation.x,headYaw=rotation.y});
  }
 }
}
