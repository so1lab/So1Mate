using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Mori;

internal sealed partial class ManagerForm {
 sealed partial class McpDraft {
  internal readonly List<McpServerProfile> Servers=new List<McpServerProfile>();
  internal Action RefreshServers;
  internal void LoadServers(McpServerProfile[] items){
   Servers.Clear();
   if(items==null)return;
   // Never mutate a snapshot while the user edits an unsaved connection.
   var json=new JavaScriptSerializer();
   Servers.AddRange(json.Deserialize<McpServerProfile[]>(json.Serialize(items)).Where(x=>x!=null));
  }
 }

 void BuildThirdPartyMcp(Panel card,McpDraft draft){
  var items=draft.Servers;
  var entries=LibraryList(card,"第三方服务列表",20,85,197,139,31);
  var empty=Place(card,TextLabel("尚未添加服务",9,false,Muted),35,100,156,26);
  Description(card,"本地 stdio 服务由你安装。仅添加可信来源，勾选的工具可由桌伴自主调用。",50,25);
  var count=Place(card,TextLabel("",9,true,FieldFocus),card.Width-404,20,249,22);
  count.TextAlign=ContentAlignment.TopRight;count.Anchor=AnchorStyles.Top|AnchorStyles.Right;
  var title=Place(card,TextLabel("",11,true),237,89,card.Width-265,27);
  var path=Place(card,TextLabel("",9,false,Muted),237,122,card.Width-265,43);
  title.Anchor=path.Anchor=AnchorStyles.Top|AnchorStyles.Left|AnchorStyles.Right;
  var use=Toggle(card,"启用服务",false,237,182,110);
  string selected=null;
  bool syncing=false;
  Func<McpServerProfile> current=()=>items.FirstOrDefault(x=>x.name==selected);
  Action changed=()=>{draft.RefreshServers();if(draft.Notify!=null)draft.Notify();};
  Action<bool> open=adding=>{
   var old=adding?null:current();
   if(old==null&&!adding||adding&&items.Count>=8)return;
   using(var dlg=McpEditor(old,items)){
    if(dlg.ShowDialog(this)!=DialogResult.OK||card.IsDisposed)return;
    var result=(McpServerProfile)dlg.Tag;
    if(old==null)items.Add(result);else items[items.IndexOf(old)]=result;
    selected=result.name;changed();
   }
  };
  var add=AtRight(card,"＋ 添加服务",137,10,()=>open(true),false,115);
  ((PaperButton)add).MintAction=true;
  var edit=At(card,"编辑与授权",353,179,()=>open(false),false,115);
  var remove=At(card,"移除服务",476,179,()=>{
   var old=current();if(old==null)return;
   if(MessageBox.Show(this,"从此档案移除 "+old.name+" 的授权和配置？本机程序会保留。保存连接后生效。","移除第三方服务",
     MessageBoxButtons.OKCancel,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.OK)return;
   items.Remove(old);selected=null;changed();
  },false,102);
  Action show=()=>{
   var item=current();
   use.Visible=edit.Visible=remove.Visible=item!=null;
   empty.Visible=items.Count==0;entries.Visible=items.Count!=0;
   title.Text=item==null?"把已安装的工具接给桌伴":item.name+"  ·  已授权 "+(item.tools??new McpToolProfile[0]).Count(x=>x.enabled)+" 项工具";
   path.Text=item==null?"选择服务入口，检查它提供的功能，再逐项授权。支持 .js、.mjs、.cjs 和 .exe。":item.entry;
   path.AccessibleDescription=path.Text;
   use.Checked=item!=null&&item.enabled;
   use.AccessibleName=item==null?"启用第三方服务":item.name+" · 启用服务";
  };
  draft.RefreshServers=()=>{
   if(syncing||draft.Loading||card.IsDisposed)return;
   syncing=true;
   entries.BeginUpdate();entries.Items.Clear();
   foreach(var item in items)entries.Items.Add((item.enabled?"启用  ":"停用  ")+item.name);
   entries.SelectedIndex=items.Count==0?-1:Math.Max(0,items.FindIndex(x=>x.name==selected));
   selected=entries.SelectedIndex<0?null:items[entries.SelectedIndex].name;entries.EndUpdate();
   count.Text="已添加 "+items.Count+" / 8   ·   启用工具 "+items.Where(x=>x.enabled).Sum(x=>x.tools.Count(y=>y.enabled))+" / 48";
   add.Enabled=items.Count<8;
   show();syncing=false;
  };
  entries.SelectedIndexChanged+=(_,__)=>{
   if(syncing||entries.SelectedIndex<0)return;
   selected=items[entries.SelectedIndex].name;syncing=true;show();syncing=false;
  };
  entries.DoubleClick+=(_,__)=>open(false);
  use.CheckedChanged+=(_,__)=>{
   var item=current();
   if(syncing||item==null)return;
   item.enabled=use.Checked;changed();
  };
 }

 // Keep launching and granting local programs outside the normal chat/control pipe.
 static async Task<McpServerProfile> McpCli(bool scan,object request){
  var serializer=new JavaScriptSerializer();
  var start=new ProcessStartInfo(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"So1MateCore.exe"),
   scan?"--mcp-discover-v1":"--mcp-authorize-v1"){
   CreateNoWindow=true,UseShellExecute=false,RedirectStandardInput=true,RedirectStandardOutput=true,StandardOutputEncoding=Encoding.UTF8};
  using(var proc=Process.Start(start)){
   var task=Task.Run(()=>{
    var data=new UTF8Encoding(false).GetBytes(serializer.Serialize(request)+"\n");
    var stream=proc.StandardInput.BaseStream;stream.Write(data,0,data.Length);stream.Flush();
    string response=proc.StandardOutput.ReadLine();
    if(response==null)throw new InvalidOperationException("核心未响应，请确认当前版本支持第三方 MCP。");
    return serializer.Deserialize<ControlSnapshot>(response);
   });
   try{
    if(await Task.WhenAny(task,Task.Delay(20000))!=task){
     ObserveMcpTimeout(task);
     throw new TimeoutException("等待核心超时，请检查服务能否通过 stdio 启动。");
    }
    var response=await task;
    if(response==null||!response.ok||response.mcpDiscovered==null)
     throw new InvalidOperationException(response==null||String.IsNullOrEmpty(response.notice)?"读取工具失败，请检查入口和参数。":response.notice);
    return response.mcpDiscovered;
   }finally{
    try{proc.StandardInput.Close();if(!proc.WaitForExit(200))proc.Kill();}catch(InvalidOperationException){}
   }
  }
 }

 static void ObserveMcpTimeout(Task task){
  task.ContinueWith(t=>{var ignored=t.Exception;},TaskContinuationOptions.OnlyOnFaulted);
 }

 Form McpEditor(McpServerProfile original,List<McpServerProfile> items){
  var json=new JavaScriptSerializer();
  var profile=original==null?null:json.Deserialize<McpServerProfile>(json.Serialize(original));
  var dlg=new Form{Text=profile==null?"添加第三方 MCP":"编辑第三方 MCP",StartPosition=FormStartPosition.CenterParent,ShowInTaskbar=false,
   FormBorderStyle=FormBorderStyle.FixedDialog,MinimizeBox=false,MaximizeBox=false,BackColor=Paper,ForeColor=Ink,
   Icon=AppArtwork.Window,Font=Face(10),ClientSize=new Size(702,588)};
  var body=new Panel{Dock=DockStyle.Fill,BackColor=Paper};dlg.Controls.Add(body);FitDialogToScreen(dlg,body);
  var id=Input(body,"服务标识",profile==null?"":profile.name,20,15,198);
  id.MaxLength=24;
  Place(body,TextLabel("用小写字母开头，可包含数字和下划线，最多 24 个字符。",9,false,Muted),234,42,447,26);
  var entry=Input(body,"本机服务入口  ·  JS 使用内置 Node 运行",profile==null?"":profile.entry,20,80,553);
  entry.MaxLength=1024;
  var browse=At(body,"选择文件",582,102,()=>{
   using(var picker=new OpenFileDialog{Title="选择可信的 MCP 服务入口",CheckFileExists=true,Multiselect=false,
     Filter="MCP 入口 (*.js;*.mjs;*.cjs;*.exe)|*.js;*.mjs;*.cjs;*.exe",RestoreDirectory=true}){
    if(picker.ShowDialog(dlg)==DialogResult.OK)entry.Text=picker.FileName;
   }
  },false,100);
  var args=Input(body,"启动参数  ·  JSON 字符串数组，可留空。参数会保存在本机，请勿填入密钥或密码。",
    profile==null?"[]":json.Serialize(profile.args??new string[0]),20,145,662);
  args.MaxLength=65535;
  var consent=Toggle(body,"我信任该程序及其启动参数，同意运行并读取工具清单",false,20,216,488);
  Place(body,TextLabel("扫描就会以当前 Windows 账户运行程序。第三方程序能自行访问文件和网络，不受内置工具权限限制。",9,false,Alert),21,253,665,36);
  Place(body,new Panel{BackColor=Line},20,289,662,1);
  var summary=Place(body,TextLabel("",10.5f,true),20,304,327,27);
  Place(body,TextLabel("搜索工具",9,true,Muted),355,307,68,24);
  var search=Place(body,new TextBox{AccessibleName="搜索工具",Font=Face(9),MaxLength=96,ForeColor=Ink},422,299,260,30);
  var tools=Place(body,new CheckedListBox{AccessibleName="工具授权",Font=Face(10),CheckOnClick=true,IntegralHeight=false,
    HorizontalScrollbar=true,BorderStyle=BorderStyle.None,ForeColor=Ink},20,338,321,126);
  var description=Place(body,new TextBox{AccessibleName="工具说明",Font=Face(9),ForeColor=Muted,Multiline=true,
    ReadOnly=true,ScrollBars=ScrollBars.Vertical,TabStop=false},355,338,327,126);
  var status=Place(body,TextLabel("",9,false,Muted),21,477,661,43);
  var use=Toggle(body,"保存后启用此服务",original==null||original.enabled,20,533,214);
  var cancel=At(body,"取消",440,531,()=>dlg.Close(),false,93);
  dlg.CancelButton=cancel;
  bool busy=false,loading=false;
  McpToolProfile[] visible=new McpToolProfile[0];
  Button scan=null,accept=null;
  Action<string,bool> note=(line,error)=>{status.Text=line;status.ForeColor=error?Alert:Muted;};
  Action refresh=()=>{
   if(dlg.IsDisposed)return;
   int chosen=profile==null?0:profile.tools.Count(x=>x.enabled);
   id.Enabled=entry.Enabled=browse.Enabled=args.Enabled=tools.Enabled=use.Enabled=consent.Enabled=!busy;
   search.Enabled=!busy&&profile!=null;
   scan.Enabled=!busy&&consent.Checked;
   scan.Text=profile==null?"扫描工具":"重新扫描";
   accept.Enabled=!busy&&profile!=null&&chosen>0&&chosen<=24;
   summary.Text="已选 "+chosen+" / 24   ·   共 "+(profile==null?0:profile.tools.Length)+" 个工具";
  };
  Action populate=()=>{
   loading=true;tools.BeginUpdate();tools.Items.Clear();description.Text="扫描后在左侧勾选工具，授权桌伴在对话中自行调用。";
   var query=search.Text.Trim();
   visible=profile==null?new McpToolProfile[0]:profile.tools.Where(t=>Matches(t.name,query)||Matches(t.description,query)).ToArray();
   foreach(var tool in visible)tools.Items.Add(tool.name,tool.enabled);
   if(profile!=null&&visible.Length==0)description.Text="没有匹配的工具。清空搜索框可恢复完整清单。";
   if(tools.Items.Count>0)tools.SelectedIndex=0;
   tools.EndUpdate();loading=false;refresh();
  };
  tools.SelectedIndexChanged+=(_,__)=>{
   int i=tools.SelectedIndex;
   if(profile!=null&&i>=0&&i<visible.Length)
    description.Text=visible[i].name+Environment.NewLine+(String.IsNullOrEmpty(visible[i].description)?"服务未提供说明。":visible[i].description);
  };
  tools.ItemCheck+=(_,e)=>{
   if(loading)return;
   if(e.NewValue==CheckState.Checked&&profile.tools.Count(x=>x.enabled)>=24){
    e.NewValue=CheckState.Unchecked;note("每个服务最多授权 24 项工具，请先取消其他勾选。",true);
   }else note("仅勾选的工具可由桌伴自行调用。调用时工具参数与结果可能发送给对话模型。",false);
   visible[e.Index].enabled=e.NewValue==CheckState.Checked;
   refresh();
  };
  search.TextChanged+=(_,__)=>populate();
  EventHandler invalidate=(_,__)=>{profile=null;consent.Checked=false;search.Clear();populate();note("入口或参数变更后，请重新扫描并确认工具授权。",false);};
  id.TextChanged+=invalidate;entry.TextChanged+=invalidate;args.TextChanged+=invalidate;
  consent.CheckedChanged+=(_,__)=>refresh();
  scan=At(body,"扫描工具",542,213,async ()=>{
   if(!consent.Checked||busy)return;
   try{
    var name=id.Text.Trim();
    if(!Regex.IsMatch(name,@"\A[a-z][a-z0-9_]{0,23}\z")||name.Contains("__")||new[]{"browser","files","slides"}.Contains(name)){
     note("不能使用连续下划线或内置名称 browser、files 或 slides。",true);id.Focus();return;
    }
    if(items.Any(x=>x!=original&&x.name==name)){note("该服务标识已存在，请换一个。",true);id.Focus();return;}
    var file=entry.Text.Trim();
    if(!Regex.IsMatch(file,@"\A[A-Za-z]:[\\/].+\.(?:js|mjs|cjs|exe)\z",RegexOptions.IgnoreCase)){
     note("请选择本机 .js、.mjs、.cjs 或 .exe 入口，使用绝对路径。",true);entry.Focus();return;
    }
    object[] provided;
    try{provided=String.IsNullOrWhiteSpace(args.Text)?new object[0]:json.DeserializeObject(args.Text) as object[];}
    catch(ArgumentException){provided=null;}
    catch(InvalidOperationException){provided=null;}
    if(provided==null||provided.Length>32||provided.Any(x=>!(x is string)||((string)x).Length>1024)){
     note("参数应为 JSON 字符串数组，例如 [\"--stdio\"]。最多 32 项，每项最多 1024 字符。",true);args.Focus();return;
    }
    busy=true;profile=null;search.Clear();populate();note("正在启动本地服务，等待工具清单…",false);
    var found=await McpCli(true,new{name,entry=file,args=provided,consent=true});
    if(dlg.IsDisposed)return;
    profile=found;
    foreach(var tool in profile.tools)tool.enabled=false;
    populate();note(tools.Items.Count==0?"服务没有返回可用的工具。":"请查看说明并勾选要授权的工具。重新扫描后需要重新勾选。",tools.Items.Count==0);
   }catch(Exception ex){if(!dlg.IsDisposed)note(ex.Message,true);}
   finally{busy=false;if(!dlg.IsDisposed){consent.Checked=false;refresh();}}
  },false,140);
  accept=At(body,"确认授权",542,531,async ()=>{
   if(busy||profile==null||!profile.tools.Any(x=>x.enabled))return;
   try{
    busy=true;refresh();note("正在确认所选工具…",false);
    profile.enabled=true;
    var result=await McpCli(false,new{profile,consent=true});
    if(dlg.IsDisposed)return;
    result.enabled=use.Checked;
    dlg.Tag=result;dlg.DialogResult=DialogResult.OK;dlg.Close();
   }catch(Exception ex){if(!dlg.IsDisposed)note(ex.Message,true);}
   finally{busy=false;refresh();}
  },true,140);
  note("确认授权后，回到连接设置点「保存连接与服务」生效。",false);populate();
  return dlg;
 }
}
