using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Automation;
using Mori;

// Short-lived, read-only UIA client. The parent enforces a timeout if a
// third-party provider blocks. No input injection, ValuePattern or screenshots.
internal static class GuideProbe {
 [StructLayout(LayoutKind.Sequential)] struct Pt {internal int x,y;}
 [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(Pt point);
 [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr window,uint flag);
 [DllImport("user32.dll")] static extern bool IsIconic(IntPtr window);
 [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr window);
 [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetClassName(IntPtr h,StringBuilder s,int count);
 [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr parent,IntPtr after,string cls,string name);
 [DllImport("user32.dll")] static extern bool EnumWindows(Visitor visitor,IntPtr state);
 delegate bool Visitor(IntPtr h,IntPtr state);
 static IntPtr Root(int x,int y){return GetAncestor(WindowFromPoint(new Pt{x=x,y=y}),2);}
 static bool Shell(IntPtr h){
  var s=new StringBuilder(100);GetClassName(h,s,100);
  return s.ToString()=="Progman"||s.ToString()=="WorkerW";
 }
 static IntPtr Folder(IntPtr root){
  if(!Shell(root))return IntPtr.Zero;
  var view=FindWindowEx(root,IntPtr.Zero,"SHELLDLL_DefView",null);
  return view==IntPtr.Zero?IntPtr.Zero:FindWindowEx(view,IntPtr.Zero,"SysListView32",null);
 }
 static string Role(ControlType t,bool icon){
  if(icon)return t==ControlType.ListItem?"桌面图标":null;
  if(t==ControlType.Button||t==ControlType.SplitButton)return "按钮";
  if(t==ControlType.CheckBox)return "复选框";
  if(t==ControlType.RadioButton)return "单选按钮";
  if(t==ControlType.MenuItem)return "菜单项";
  return null;
 }
 static string Caption(string text,bool icon){
  string s=(text??"").Trim();
  if(icon)return s;
  return Regex.Replace(s,@"[（(]&?[A-Za-z0-9][)）]$","").Replace("&","").Trim();
 }
 static bool SafeLabel(string label){
  return label.Length>0&&label.Length<=32&&Regex.IsMatch(label,@"^[\p{L}\p{N} ·（）()【】\-_+&×÷=…]+$")&&
   !Regex.IsMatch(label,@"\d{5}|[a-zA-Z\d_-]{19}|密码|密钥|验证码|口令|password|token|secret|api key",RegexOptions.IgnoreCase);
 }
 static bool Private(AutomationElement e){
  for(int i=0;i<5&&e!=null;i++){
   var p=e.Current;
   if(p.IsPassword||p.ControlType==ControlType.Edit)return true;
   if(p.ControlType==ControlType.Window)break;
   e=TreeWalker.ControlViewWalker.GetParent(e);
  }
  return false;
 }
 static bool Visible(AutomationElement e,IntPtr root,out System.Windows.Rect b){
  var v=e.Current;b=v.BoundingRectangle;
  if(b.IsEmpty||b.Width<5||b.Height<5||b.Width>640||b.Height>380||v.IsOffscreen||v.IsPassword)return false;
  int x=(int)(b.X+b.Width/2),y=(int)(b.Y+b.Height/2);
  if(Root(x,y)!=root)return false;
  // With a live wallpaper UIA can return a document *behind* Explorer.
  // Require a genuine hit on Explorer's icon list, not just the desktop root.
  if(Shell(root))return WindowFromPoint(new Pt{x=x,y=y})==Folder(root);
  var actual=AutomationElement.FromPoint(new System.Windows.Point(x,y));
  for(int i=0;i<4&&actual!=null;i++){
   if(Automation.Compare(e,actual))return true;
   if(actual.Current.IsPassword||actual.Current.ControlType==ControlType.Edit)return false;
   actual=TreeWalker.ControlViewWalker.GetParent(actual);
  }
  return false;
 }
 static AutomationElement Pick(ProbeRequest request,IntPtr root,bool icon,out string error){
  error="missing";
  if(icon&&String.IsNullOrEmpty(request.name)){
   var folder=Folder(root);
   if(WindowFromPoint(new Pt{x=request.x,y=request.y})!=folder)return null;
   var entries=AutomationElement.FromHandle(folder).FindAll(TreeScope.Children,new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.ListItem));
   var point=new System.Windows.Point(request.x,request.y);
   for(int i=0;i<entries.Count&&i<512;i++)
    if(entries[i].Current.BoundingRectangle.Contains(point))return entries[i];
   return null;
  }
  if(!String.IsNullOrEmpty(request.name)){
   var container=AutomationElement.FromHandle(icon?Folder(root):root);
   Condition filter=new PropertyCondition(AutomationElement.NameProperty,request.name,PropertyConditionFlags.IgnoreCase);
   if(!icon)filter=new OrCondition(
    new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.Button),
    new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.SplitButton),
    new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.CheckBox),
    new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.MenuItem),
    new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.RadioButton));
   var matches=container.FindAll(icon?TreeScope.Children:TreeScope.Descendants,filter);
   if(matches.Count>180){error="ambiguous";return null;}
   AutomationElement found=null;
   for(int i=0;i<matches.Count;i++){
    var e=matches[i];System.Windows.Rect bounds;
    if(Role(e.Current.ControlType,icon)==null||e.Current.IsPassword||
       !String.Equals(Caption(e.Current.Name,icon),request.name,StringComparison.OrdinalIgnoreCase)||
       !Visible(e,root,out bounds))continue;
    if(found!=null){error="ambiguous";return null;}
    found=e;
   }
   return found;
  }
  if(Root(request.x,request.y)!=root)return null;
  var element=AutomationElement.FromPoint(new System.Windows.Point(request.x,request.y));
  for(int i=0;i<4&&element!=null;i++){
   var v=element.Current;
   if(v.IsPassword||v.ControlType==ControlType.Edit){error="private";return null;}
   if(Role(v.ControlType,icon)!=null)return element;
   if(v.ControlType==ControlType.Window||v.ControlType==ControlType.Document)break;
   element=TreeWalker.ControlViewWalker.GetParent(element);
  }
  return null;
 }
 static void Track(ProbeRequest req,Action<ProbeReading> send){
  var root=new IntPtr(req.root);
  if(req.desktop&&req.icons&&!String.IsNullOrEmpty(req.name)){
   root=IntPtr.Zero;
   EnumWindows((h,p)=>{if(Folder(h)==IntPtr.Zero)return true;root=h;return false;},IntPtr.Zero);
  }
  if(root==IntPtr.Zero)return;
  bool icon=Shell(root);
  if(icon&&!req.icons||!icon&&!req.windows){send(new ProbeReading{status="denied"});return;}
  if(req.desktop&&!icon||icon&&Folder(root)==IntPtr.Zero)return;
  string error;var target=Pick(req,root,icon,out error);
  if(target==null){send(new ProbeReading{status=error});return;}
  if(Private(target)){send(new ProbeReading{status="private"});return;}
  var role=Role(target.Current.ControlType,icon);
  var label=Caption(target.Current.Name,icon);
  if(role==null||label.Length==0||label.Length>96||(!icon&&!SafeLabel(label))||Regex.IsMatch(label,@"[\p{C}]"))return;
  var clock=Stopwatch.StartNew();
  while(clock.ElapsedMilliseconds<45000&&IsWindowVisible(root)&&!IsIconic(root)){
   System.Windows.Rect b;
   if(!Visible(target,root,out b)||Role(target.Current.ControlType,icon)!=role||Caption(target.Current.Name,icon)!=label)return;
   send(new ProbeReading{status="ok",label=label,kind=role,icon=icon,root=root.ToInt64(),enabled=target.Current.IsEnabled,
    l=(int)b.Left,t=(int)b.Top,r=(int)b.Right,b=(int)b.Bottom});
   Thread.Sleep(160);
  }
 }
 internal static void Run(){
  var json=new JavaScriptSerializer();
  using(var output=new StreamWriter(Console.OpenStandardOutput(),new UTF8Encoding(false)){AutoFlush=true}){
   try{
    var line=Console.ReadLine();if(String.IsNullOrEmpty(line)||line.Length>2048)return;
    var req=json.Deserialize<ProbeRequest>(Encoding.UTF8.GetString(Convert.FromBase64String(line)));
    Track(req,s=>output.WriteLine(json.Serialize(s)));
   }catch(Exception){ /* inaccessible or stale UIA provider: close the stream */ }
  }
 }
}

