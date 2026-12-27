using System;
using System.Collections;
using System.Linq;
using System.Runtime.InteropServices;
using UnityEngine;
namespace Mori {
 public sealed partial class So1MateApp {
  Func<ScreenFrame[]> visionFixture;
  static class VisionProbe {
   [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
   [DllImport("gdi32.dll")] static extern IntPtr CreateBitmap(int w,int h,uint planes,uint bits,IntPtr data);
   [DllImport("gdi32.dll")] static extern IntPtr CreateSolidBrush(uint color);
   [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc,IntPtr obj);
   [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
   [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr obj);
   [DllImport("gdi32.dll")] static extern bool Rectangle(IntPtr dc,int l,int t,int r,int b);
   [DllImport("gdi32.dll")] static extern bool Ellipse(IntPtr dc,int l,int t,int r,int b);
   [DllImport("gdi32.dll",CharSet=CharSet.Unicode)] static extern IntPtr CreateFontW(int h,int w,int a,int b,int weight,uint i,uint u,uint s,uint ch,uint op,uint cp,uint q,uint pitch,string name);
   [DllImport("gdi32.dll",CharSet=CharSet.Unicode)] static extern bool TextOutW(IntPtr dc,int x,int y,string text,int length);
   // Generated entirely in a memory DC. The real desktop is never a source for model test data.
   internal static ScreenFrame Fixture(bool primary,string label){
    var dc=CreateCompatibleDC(IntPtr.Zero);
    var bmp=CreateBitmap(1920,1080,1,32,IntPtr.Zero);
    var brush=CreateSolidBrush(primary?0x0000FFu:0xFF0000u);
    var font=CreateFontW(72,0,0,0,700,0,0,0,1,0,0,4,0,"Arial");
    try{
     if(SelectObject(dc,bmp)==IntPtr.Zero||!Rectangle(dc,0,0,1920,1080))throw new InvalidOperationException();
     SelectObject(dc,brush);SelectObject(dc,font);
     if(primary)Ellipse(dc,4,4,235,235);else Rectangle(dc,4,4,235,235);
     TextOutW(dc,1570,992,label,label.Length);
     return new ScreenFrame{width=1920,height=1080,left=primary?0:-1920,primary=primary,jpeg=DesktopPixels.ReadRect(dc,0,0,1920,1080)};
    }finally{DeleteDC(dc);DeleteObject(bmp);DeleteObject(brush);DeleteObject(font);}
   }
  }

  IEnumerator WaitVisionRoute(string prompt){
   BeginChat(prompt);
   float until=Time.realtimeSinceStartup+65;
   while(modelStatusLive.pending&&Time.realtimeSinceStartup<until)yield return null;
  }
  IEnumerator CheckScreenVision(){
   bool ok=true;
   void Check(bool pass,string name){ok&=pass;Debug.Log("VISION "+(pass?"PASS ":"FAIL ")+name);}
   yield return new WaitForSecondsRealtime(3);
   for(int i=0;i<150&&avatarLoading;i++)yield return new WaitForSecondsRealtime(.1f);
   mind.Autonomous=false;Settings.focus=false;Settings.quietHours=false;
   SaveModelProfile(new ModelProfile{enabled=true,includeMemory=true,desktopBubble=true},null);
   Check(Settings.avatarId!="builtin"&&!avatarLoading,"avatar "+memory.Value.avatars.First(a=>a.id==Settings.avatarId).name);
   string prompt="你看看桌面上的两条鱼 都是什么穿搭呀";
   Check(WantsScreen(prompt)&&WantsScreen("我屏幕上有什么？")&&WantsScreen("看看副屏上的报错"),"visual requests");
   Check(!WantsScreen("先别看我的屏幕")&&!WantsScreen("看一下桌面有几个图标")&&!WantsScreen("今天过得怎么样")&&!WantsScreen("整理我的桌面"),"nonvisual routing");
   Check(WantsDesktopLayout("看看我桌面整洁不")&&SceneQuestion("帮我看看桌面上有什么"),"preserve desktop inventory");
   Check(!WantsDesktopLayout("改好之后给我看看，放在桌面")&&!WantsScreen("给我看看，放在桌面上"),"destination not observation");
   var monitors=VisionMonitors();
   if(desktop.VisibleOnUserDesktop()){
    try{
     var local=DesktopPixels.Read(monitors);
     Check(local.Length==monitors.Length&&local.All(f=>f.jpeg.StartsWith("/9j/")),"local only "+string.Join(" ",local.Select(f=>f.width+"x"+f.height)));
     foreach(var f in local)f.jpeg=null;
    }catch(Exception ex){Check(false,"capture "+ex.Message);}
   }else Debug.Log("VISION SKIP real desktop inactive");
   string a="LX"+Guid.NewGuid().ToString("N").Substring(0,4).ToUpperInvariant();
   string b="RY"+Guid.NewGuid().ToString("N").Substring(0,4).ToUpperInvariant();
   int reads=0;
   visionFixture=()=>{reads++;return new[]{VisionProbe.Fixture(true,a),VisionProbe.Fixture(false,b)};};
   Check(hasApiKey,"configured");
   SetCapability("screen_vision",false);yield return WaitVisionRoute(prompt);
   Check(pendingQuestion==null&&reads==0,"disabled");
   SetCapability("screen_vision",true);yield return WaitVisionRoute(prompt);
   Check(visionConsent!=null&&reads==0,"consent before pixels");
   if(visionConsent==null){Application.Quit(1);yield break;}
   AnswerQuestion(pendingQuestion.id,"second");
   Check(reads==0&&!modelStatusLive.pending&&visionConsent==null,"cancel");
   yield return WaitVisionRoute(prompt);
   if(visionConsent==null){Check(false,"expiry consent missing");Application.Quit(1);yield break;}
   visionConsent.expires=-1;AnswerQuestion(pendingQuestion.id,"first");
   Check(reads==0&&!modelStatusLive.pending,"expired");
   yield return WaitVisionRoute(prompt);
   if(visionConsent==null){Check(false,"layout consent missing");Application.Quit(1);yield break;}
   visionConsent.layout="stale";AnswerQuestion(pendingQuestion.id,"first");
   Check(reads==0&&!modelStatusLive.pending,"screen layout changed");
   yield return WaitVisionRoute(prompt);
   if(visionConsent==null){Check(false,"revocation consent missing");Application.Quit(1);yield break;}
   AnswerQuestion(pendingQuestion.id,"first");SetCapability("screen_vision",false);
   yield return new WaitForSecondsRealtime(.35f);
   Check(reads==0&&!modelStatusLive.pending,"revoke before capture");
   SetCapability("screen_vision",true);
   yield return WaitVisionRoute("看屏，分别告诉我两块显示器左上角是什么颜色的什么形状，右下角展签编号各是什么？请原样读出编号。");
   if(visionConsent==null){Check(false,"fixture consent missing");Application.Quit(1);yield break;}
   AnswerQuestion(pendingQuestion.id,"first");
   for(int i=0;i<650&&modelStatusLive.pending;i++)yield return new WaitForSecondsRealtime(.1f);
   var result=conversation.Last().text;
   Debug.Log("VISION fixture "+a+" "+b+" response "+result+" usage "+modelStatusLive.inputTokens);
   Check(reads==1&&result.Contains(a)&&result.Contains(b)&&result.Contains("红")&&result.Contains("蓝")&&result.Contains("圆")&&(result.Contains("方")||result.Contains("矩形")),"two complete images");
   Check(session.History.All(m=>m.content.Length<2000&&!m.content.Contains("base64"))&&currentResponse.effects.Any(e=>e.target==VisionLookup&&e.state=="succeeded"),"receipt / text only history");
   Debug.Log("VISION DONE "+ok);Application.Quit(ok?0:1);
  }
 }
}
