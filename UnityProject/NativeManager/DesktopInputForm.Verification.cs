using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Forms;

internal sealed partial class DesktopInputForm {
 const string TestDraft="桌边还有一条中文草稿";

 async Task VerifyInput(string path) {
  bool restored=editor.TextLength>0;
  string proof=Path.Combine(path,restored?"native-submit.txt":"native-draft.txt");
  try {
   if(!restored) {
    int compact=Height;
    editor.Text="第一行\r\n第二行\r\n第三行";
    await Until(()=>Height>compact+D(16),"explicit lines grow");
    int three=Height;
    editor.Text=new string('鱼',150);
    await Until(()=>Height>three+D(25),"wrapped Chinese grows further");
    using(var bitmap=new Bitmap(Width,Height)){
     DrawToBitmap(bitmap,new Rectangle(0,0,Width,Height));
     bitmap.Save(Path.Combine(path,"desktop-native-long.png"),ImageFormat.Png);
    }
    editor.Text=TestDraft;
    await Until(()=>Height<=compact+D(3),"short draft shrinks");
    using(var bitmap=new Bitmap(Width,Height)) {
     DrawToBitmap(bitmap,new Rectangle(0,0,Width,Height));
     bitmap.Save(Path.Combine(path,"desktop-native-input.png"),ImageFormat.Png);
    }
    File.WriteAllText(proof,"PASS: native edit received Unicode draft, then closed as on focus loss.");
    RequestClose(false);return;
   }
   if(editor.Text!=TestDraft)throw new InvalidOperationException("Draft did not survive focus loss and reopening.");
   editor.TestComposition(true);
   editor.TestKey(Keys.Enter);
   await Task.Delay(280);
   if(editor.Text!=TestDraft||submitting)throw new InvalidOperationException("Enter submitted during composition.");
   editor.TestComposition(false);
   await Task.Delay(140);
   editor.Text="桌面长消息"+new string('鱼',6500)+"桌面消息结尾";editor.TestKey(Keys.Enter);
   await Until(()=>editor.TextLength==0,"first native Enter submit");
   editor.Text="记住：称呼=桌面验收";editor.TestKey(Keys.Shift|Keys.Enter);
   if(!editor.Text.Contains("\n"))throw new InvalidOperationException("Shift+Enter did not insert a newline.");
   editor.SelectedText="";editor.Text="记住：称呼=桌面验收";
   await Until(()=>send.Enabled,"send button ready after previous response");
   send.PerformClick();await Until(()=>editor.TextLength==0,"send button");
   File.WriteAllText(proof,"PASS: native Unicode edit, restored draft, IME composition guard, Enter, Shift+Enter and Send.");
  } catch(Exception error) {File.WriteAllText(proof,"FAIL: "+error.Message);}
  RequestClose(false);
 }

 static async Task Until(Func<bool> ready,string title) {
  for(int i=0;i<34;i++){if(ready())return;await Task.Delay(120);}
  throw new InvalidOperationException("Timed out: "+title);
 }

 internal sealed partial class ImeEditor {
  public void TestComposition(bool enter) {
   var message=Message.Create(Handle,enter?ImeStart:ImeEnd,IntPtr.Zero,IntPtr.Zero);
   WndProc(ref message);
  }
  public void TestKey(Keys key) {OnKeyDown(new KeyEventArgs(key));}
 }
}
