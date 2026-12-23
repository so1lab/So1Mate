using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;

internal sealed partial class ManagerForm {
 void ShowMigration(){
  var p=state.persona;
  var model=state.settings.connection;
  using(var win=new MigrationWindow(p.id,p.name,model!=null&&model.provider=="deepseek"?model.model:"deepseek-flash",
   ()=>state!=null&&state.persona!=null&&state.persona.id==p.id))win.ShowDialog(this);
 }

 // One private pipe per preview. No file paths, account settings or raw logs in management IPC.
 sealed class MigrationWindow : Form {
#pragma warning disable 0649
  public sealed class Item {
   public int id,line,entry,part,earlierEntry;
   public string kind,label,text,quote,earlierQuote,role,date,file,flag;
  }
  public sealed class Batch {public string id,at,mode;public bool local;public Item[] items;}
  public sealed class Reply {
   public string error,ticket;
   public int masked,skipped,duplicates,used,rejected,total,added,removed;
   public int? sourceBatches;
   public int? diaryEntries; // Absent on pre-diary cores.
   public bool done;
   public Item[] items,rows;
   public Batch[] sets;
  }
#pragma warning restore 0649
  readonly string ownerId,model;
  readonly Func<bool> stillActive;
  readonly JavaScriptSerializer json=new JavaScriptSerializer{MaxJsonLength=32000000,RecursionLimit=64};
  Process child;
  readonly Panel bodyPanel=new Panel{Dock=DockStyle.Fill,BackColor=Paper};
  readonly ComboBox mode=new ComboBox{DropDownStyle=ComboBoxStyle.DropDownList};
  readonly CheckBox local=new CheckBox{Text="仅本机保存，不参与模型回复",AutoSize=false};
  readonly Label status,details,hint;
  readonly TextBox evidence,editor;
  readonly DataGridView table=new DataGridView();
  readonly Button primary,all,none,previous;
  readonly string[] modes={"other","same","style"};
  readonly string[] titles={"另一只桌宠的往事","延续同一个角色","只学说话风格"};
  bool busy,writing,rendering;
  enum Step { History, Source, Review }
  Step step;
  Reply scan,preview;
  System.Collections.Generic.HashSet<int> previousSelection;
  bool explicitDiary;
  Batch latest;
  Item active;

  public MigrationWindow(string id,string name,string modelName,Func<bool> current){
   ownerId=id;stillActive=current;model=String.IsNullOrWhiteSpace(modelName)?"deepseek-flash":modelName;
   Text="记忆迁徙 · 守一桌伴";ShowInTaskbar=false;ShowIcon=false;
   StartPosition=FormStartPosition.CenterParent;FormBorderStyle=FormBorderStyle.FixedDialog;
   AutoScaleMode=AutoScaleMode.None;Font=Face(9);ForeColor=Ink;MaximizeBox=MinimizeBox=false;
   ClientSize=new Size(786,626);Controls.Add(bodyPanel);FitDialogToScreen(this,bodyPanel);
   Place(bodyPanel,TextLabel("记忆迁徙   /   "+name,14,true),20,14,475,32);
   Place(bodyPanel,TextLabel("归属方式",9,false,Muted),504,22,65,22);
   mode.Items.AddRange(titles);mode.SelectedIndex=0;
   Place(bodyPanel,mode,571,12,193,34);
   Add("选择文件",20,57,100,()=>PickFile(false));
   Add("桌宠日记",130,57,100,()=>PickFile(true));
   Add("读取文件夹",240,57,103,PickFolder);
   Add("粘贴记录",353,57,96,Paste);
   Add("本机 DSH 桌宠",459,57,141,()=>LoadSource(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),".dsh","dsh-pet","memory.json"),null));
   Add("已迁入的记录",630,57,134,()=>Run(History));
   status=Place(bodyPanel,TextLabel("",9,true,LinkInk),21,99,744,41);
   table.AllowUserToAddRows=table.AllowUserToDeleteRows=table.AllowUserToResizeRows=table.RowHeadersVisible=false;
   table.MultiSelect=false;table.SelectionMode=DataGridViewSelectionMode.FullRowSelect;
   table.BackgroundColor=RailPaper;table.BorderStyle=BorderStyle.None;table.GridColor=Line;
   table.DefaultCellStyle=new DataGridViewCellStyle{BackColor=Paper,ForeColor=Ink,SelectionBackColor=MintPaper,SelectionForeColor=Ink,Padding=new Padding(3,0,2,0)};
   table.EnableHeadersVisualStyles=false;table.ColumnHeadersDefaultCellStyle.BackColor=Tint;
   table.ColumnHeadersDefaultCellStyle.ForeColor=Ink;table.ColumnHeadersDefaultCellStyle.SelectionBackColor=Tint;
   table.ColumnHeadersHeightSizeMode=DataGridViewColumnHeadersHeightSizeMode.DisableResizing;
   table.ColumnHeadersHeight=32;table.RowTemplate.Height=31;table.CellBorderStyle=DataGridViewCellBorderStyle.SingleHorizontal;
   table.Columns.Add(new DataGridViewCheckBoxColumn{HeaderText="选入",Width=54});
   table.Columns.Add("type","发言人");table.Columns.Add("summary","内容");table.Columns.Add("note","来源");
   table.Columns[1].Width=96;table.Columns[2].AutoSizeMode=DataGridViewAutoSizeColumnMode.Fill;table.Columns[3].Width=157;
   table.Columns.Add(new DataGridViewTextBoxColumn{Name="entry",HeaderText="篇 / 段",Width=86,Visible=false});
   table.Columns[4].DisplayIndex=1;
   foreach(DataGridViewColumn col in table.Columns){col.ReadOnly=col.Index!=0;col.SortMode=DataGridViewColumnSortMode.NotSortable;}
   table.SelectionChanged+=delegate{Detail();};
   table.CurrentCellDirtyStateChanged+=delegate{if(table.IsCurrentCellDirty)table.CommitEdit(DataGridViewDataErrorContexts.Commit);};
   Place(bodyPanel,table,20,144,744,226);
   details=Place(bodyPanel,TextLabel("选择一行查看依据",9,true),21,382,742,23);
   evidence=Place(bodyPanel,new TextBox{ReadOnly=true,Multiline=true,ScrollBars=ScrollBars.Vertical,BackColor=RailPaper},20,407,744,116);
   editor=Place(bodyPanel,new TextBox{Multiline=true,ScrollBars=ScrollBars.Vertical,MaxLength=140,AccessibleName="修改待迁入的摘要"},20,469,744,54);
   editor.TextChanged+=delegate{
    if(!rendering&&active!=null&&step==Step.Review){
     active.text=editor.Text;if(table.CurrentRow!=null)table.CurrentRow.Cells[2].Value=active.text;
    }
   };
   all=Add("全选",20,537,111,()=>SelectRows(true));
   none=Add("清空选择",141,537,98,()=>SelectRows(false));
   Place(bodyPanel,local,254,538,222,29);
   previous=Add("返回原文",488,537,105,()=>Sources());
   primary=Add("整理",603,537,161,()=>Run(Proceed),true);
   hint=Place(bodyPanel,TextLabel("本机预览。请检查私人信息，只勾选有权发送给 DeepSeek 的内容。",9,false,Muted),21,580,743,36);
   mode.SelectedIndexChanged+=delegate{UpdateHint();};
   Shown+=delegate{Run(History);};
   FormClosing+=(_,e)=>{if(writing){e.Cancel=true;return;}ClosePipe();};
  }
  Button Add(string title,int x,int y,int width,Action action,bool accent=false){
   return Place(bodyPanel,ButtonFor(title,action,accent),x,y,width,33);
  }
  void ClosePipe(){
   if(child==null)return;
   try{child.StandardInput.Close();if(!child.WaitForExit(120))child.Kill();}catch{}
   child.Dispose();child=null;
  }
  async void Run(Func<Task> action){
   if(busy)return;
   busy=true;bodyPanel.Enabled=false;
   try{
    if(!stillActive())throw new InvalidOperationException("角色已切换，请重新打开记忆迁徙。");
    if(child==null){
     if(String.IsNullOrEmpty(Environment.GetEnvironmentVariable("SO1MATE_MIGRATION_HOME")))throw new InvalidOperationException("请从新版桌伴打开管理窗口。");
     var start=new ProcessStartInfo(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"So1MateCore.exe"),"--migration-v1"){
      UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardInput=true,StandardOutputEncoding=Encoding.UTF8};
     child=Process.Start(start);
    }
    await action();
   }catch(Exception ex){if(!IsDisposed)status.Text=ex.Message;}
   finally{writing=busy=false;if(!IsDisposed)bodyPanel.Enabled=true;}
  }
  async Task<Reply> Ask(object request){
   var proc=child;
   var task=Task.Run(()=>{
    var data=new UTF8Encoding(false).GetBytes(json.Serialize(request)+"\n");
    var stream=proc.StandardInput.BaseStream;stream.Write(data,0,data.Length);stream.Flush();
    string response=proc.StandardOutput.ReadLine();
    if(response==null)throw new InvalidOperationException("当前核心未响应，请检查是否支持记忆迁徙。");
    return json.Deserialize<Reply>(response);
   });
   if(!writing&&await Task.WhenAny(task,Task.Delay(95000))!=task){ClosePipe();throw new TimeoutException("整理超时，请重新选择文件。");}
   var reply=await task;
   if(IsDisposed)throw new OperationCanceledException();
   if(!String.IsNullOrEmpty(reply.error))throw new InvalidDataException(reply.error);
   return reply;
  }

  void PickFile(bool diary){
   using(var dialog=new OpenFileDialog{
    Title=diary?"选择由旧桌宠写的日记 · 请勿选个人日记或多人聊天":"选择桌宠记录 · 自动识别日记",
    Filter=diary?"桌宠日记|*.txt;*.md":"桌宠记录|*.txt;*.md;*.csv;*.json;*.jsonl;*.ndjson;*.yaml;*.yml;*.sqlite;*.sqlite3;*.db;*.zip|全部文件|*.*"})
    if(dialog.ShowDialog(this)==DialogResult.OK)LoadSource(dialog.FileName,null,diary);
  }
  void PickFolder(){
   using(var dialog=new FolderBrowserDialog{Description="选择存放记忆的文件夹，将筛选聊天与记忆相关文件。",ShowNewFolderButton=false})
    if(dialog.ShowDialog(this)==DialogResult.OK)LoadSource(dialog.SelectedPath,null);
  }
  void Paste(){
   using(var form=new Form{Text="粘贴记录 · 建议保留时间和发言人",ClientSize=new Size(562,345),StartPosition=FormStartPosition.CenterParent,BackColor=Paper,Font=Font}){
    var text=Place(form,new TextBox{Multiline=true,ScrollBars=ScrollBars.Vertical,MaxLength=200000},16,16,530,263);
    Place(form,ButtonFor("本地预览",()=>form.DialogResult=DialogResult.OK,true),425,293,120,34);
    if(form.ShowDialog(this)==DialogResult.OK)LoadSource(null,text.Text);
   }
  }
  int skippedFiles;
  void LoadSource(string path,string paste,bool diary=false){
   Run(async ()=>{
    status.Text="正在本机识别记录、整理段落并遮盖敏感信息…";
    var source=await Task.Run(()=>MigrationSource.Collect(path,paste));
    // The host only passes the selected format. Attribution, dates and grouping belong to Core.
    var files=source.files.Select(f=>new{f.name,f.body,diary}).ToArray();
    primary.Enabled=false;previous.Visible=false;
    var result=await Ask(new{owner=ownerId,op="scan",files});
    scan=result;skippedFiles=source.skipped;preview=null;previousSelection=null;explicitDiary=diary;Sources();
   });
  }
  string Attribution(){
   if(mode.SelectedIndex==2)return "只学旧桌宠的话风，不迁入日记中的经历和关系。";
   return (mode.SelectedIndex==1?"延续旧桌宠的经历。":"这些往事属于另一只桌宠。")+"旧主人不等于当前用户，旧称呼不会覆盖当前称呼。";
  }
  void UpdateHint(){
   hint.Text=step==Step.History?"先在本机预览。请检查日记中的私人信息，只选择有权发送给 DeepSeek 的内容。":
    Attribution()+"\n"+(step==Step.Source?"请先检查私人信息。确认后，勾选的片段将发给 DeepSeek 整理。":"「仅本机保存」限制后续对话引用。整理时已向 DeepSeek 发送勾选的片段。");
  }
  void Sources(){
   RenderRows(Step.Source,scan.rows);
   bool diary=scan.diaryEntries.GetValueOrDefault()>0;
   if(explicitDiary&&!diary){
    primary.Enabled=false;all.Visible=none.Visible=false;table.Columns[0].Visible=false;
    status.Text=scan.diaryEntries.HasValue?"未识别到可用的桌宠日记。请核对来源，聊天记录请改用「选择文件」。":
     "当前核心不支持日记分篇。请更新核心后重新选择日记。普通聊天仍可用「选择文件」导入。";
    return;
   }
   status.Text=String.Format("① 核对原文    {0}共 {1} 段，已遮盖 {2} 段，去重 {3} 段，跳过 {4} 项。\n",
    diary?"日记 "+scan.diaryEntries+" 篇，":"",scan.rows.Length,scan.masked,scan.duplicates,scan.skipped+skippedFiles)+
    (diary?"日记按原文顺序分篇。请核对作者和时间，手动勾选日记片段。":
     scan.diaryEntries.HasValue?"未知发言人需手动勾选。若是旧桌宠写的日记，请点「桌宠日记」重新选择。":"当前核心按普通记录解析，不支持日记分篇。请核对发言人。");
  }
  async Task History(){
   var sets=(await Ask(new{op="status",owner=ownerId})).sets;
   latest=sets.LastOrDefault();
   RenderRows(Step.History,sets.Reverse().SelectMany(x=>x.items).ToArray(),sets);
   status.Text=latest==null?"「选择文件」自动识别记录。旧桌宠写的 TXT 或 Markdown 可直接选「桌宠日记」。\n建议先选「另一只桌宠的往事」。旧主人和当前用户分开辨认。":
    String.Format("共 {0} 批。最近一次 {1} UTC，{2} 条。可撤销最近一批，保留原有记忆。",sets.Length,latest.at.TrimEnd('Z'),latest.items.Length);
  }
  static string Who(Item x){return x.role=="pet"?"旧桌宠":x.role=="user"?"旧用户":"待辨认";}
  static string Kind(Item x){
   switch(x.kind){case "growth":return "成长变化";case "episode":return "往事";case "style":return "话风";case "guess":return "推测";case "promise":return "约定";case "feeling":return "感受";case "preference":return "偏好 / 称呼";default:return Who(x);}
  }
  void RenderRows(Step page,Item[] items,Batch[] sets=null){
   rendering=true;active=null;step=page;
   if(bodyPanel.AutoScroll)bodyPanel.AutoScrollPosition=Point.Empty;
   bool history=page==Step.History,review=page==Step.Review;
   mode.Enabled=!review;editor.Visible=local.Visible=previous.Visible=review;
   UpdateHint();
   table.Height=review?195:226;
   details.Top=table.Bottom+10;
   SetFieldBounds(evidence,20,details.Bottom+4,744,review?82:116);
   primary.Text=history?"撤销最近一批":review?"确认迁入":"DeepSeek 整理";
   primary.Enabled=items.Length>0;all.Visible=none.Visible=!history;
   all.Text=review?"选推荐项":"全选";
   table.SuspendLayout();
   table.Rows.Clear();table.Columns[0].Visible=!history;
   table.Columns[4].Visible=items.Any(x=>x.entry>0);
   table.Columns[1].HeaderText=page==Step.Source?"发言人":"类型";
   table.Columns[2].HeaderText=page==Step.Source?"将要发送的原文":"摘要";
   table.Columns[3].HeaderText=history?"归属":review?"核对":"时间 · UTC";
   foreach(var x in items){
    string note=review?(String.IsNullOrEmpty(x.flag)?"有原文":x.flag):String.IsNullOrWhiteSpace(x.date)?"时间不详":x.date.Replace("T"," ").TrimEnd('Z');
    Batch b=null;
    if(history){
     b=sets.First(y=>y.items.Contains(x));int i=Array.IndexOf(modes,b.mode);
     note=i>=0?titles[i]:"往事";
    }
    bool check=review?String.IsNullOrEmpty(x.flag):previousSelection!=null?previousSelection.Contains(x.id):
     x.role!="unknown"&&x.entry==0&&!explicitDiary;
    string number=x.entry>0?x.entry+(x.part>0?" / "+x.part:""):"";
    int index=table.Rows.Add(!history&&check,Kind(x),x.text,note,number);
    var row=table.Rows[index];row.Tag=x;
    if(history)row.Cells[3].Tag=b;
    if(review&&x.flag=="重复")row.Cells[0].ReadOnly=true;
    if(review&&!String.IsNullOrEmpty(x.flag))row.DefaultCellStyle.ForeColor=Alert;
   }
   table.ResumeLayout();
   if(items.Length>0)table.CurrentCell=table.Rows[0].Cells[2];
   rendering=false;Detail();
  }
  void Detail(){
   if(rendering)return;
   var row=table.CurrentRow;
   var x=active=row==null?null:row.Tag as Item;
   rendering=true;
   var b=row==null?null:row.Cells[3].Tag as Batch;
   details.Text=x==null?"选择记录查看详细内容":Who(x)+
    (x.entry>0?"   ·   第 "+x.entry+" 篇"+(x.part>0?" 第 "+x.part+" 段":""):"")+
    (String.IsNullOrWhiteSpace(x.date)?"   ·   时间不详":"   ·   "+x.date.TrimEnd('Z')+" UTC")+
    (step==Step.Review?"   ·   下方可改摘要":"")+(b==null?"":(b.local?"   ·   仅本机":"   ·   迁入于 "+b.at))+
    (String.IsNullOrEmpty(x.label)?"":"   ·   "+x.label)+(String.IsNullOrEmpty(x.file)?"":"   ·   "+x.file);
   string proof="";
   if(x!=null){
    if(step==Step.Source)proof=x.text;
    else {
     if(step==Step.History)proof=x.text+"\n";
     if(x.earlierEntry>0&&!String.IsNullOrWhiteSpace(x.earlierQuote))
      proof+="第 "+x.earlierEntry+" 篇    "+x.earlierQuote+"\n";
     proof+=(x.entry>0?"第 "+x.entry+" 篇    ":"原文    ")+x.quote;
     if(step==Step.Review&&scan!=null&&x.line>0&&x.line<=scan.rows.Length)
      proof+="\n完整片段    "+scan.rows[x.line-1].text;
    }
   }
   evidence.Text=proof.Replace("\r\n","\n").Replace("\n","\r\n");
   editor.Text=x==null?"":x.text;rendering=false;
  }
  void SelectRows(bool yes){
   foreach(DataGridViewRow row in table.Rows){
    var x=(Item)row.Tag;row.Cells[0].Value=yes&&(step!=Step.Review||String.IsNullOrEmpty(x.flag));
   }
  }
  bool Confirm(string text){
   return MessageBox.Show(this,text,"记忆迁徙",MessageBoxButtons.OKCancel,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)==DialogResult.OK;
  }
  async Task Proceed(){
   if(step==Step.History){
    if(latest==null||!Confirm("撤销最近迁入的 "+latest.items.Length+" 条往事？原有记忆保持不变。"))return;
    writing=true;
    var removed=await Ask(new{op="undo",owner=ownerId,ticket=latest.id});
    await History();status.Text="已撤销 "+removed.removed+" 条。 "+status.Text;return;
   }
   table.EndEdit();
   var chosen=table.Rows.Cast<DataGridViewRow>().Where(r=>true.Equals(r.Cells[0].Value)).Select(r=>(Item)r.Tag).ToArray();
   if(chosen.Length==0){status.Text="请先勾选内容。";return;}
   if(step==Step.Source){
    if(!Confirm("将勾选的 "+chosen.Length+" 段原文、顺序、发言人和时间发送给 DeepSeek 官方服务（"+model+"），可能产生费用。\n\n"+Attribution()+
     (chosen.Any(x=>x.entry>0)&&mode.SelectedIndex!=2?"\n成长变化会再用选中内容比对和复核，最多增加两步。":"")+
     "\n若格式无效会重试一次。请核对姓名、账号和私人对话，自动遮盖可能有遗漏。\n确认已核对且有权发送？整理后还需确认才会迁入。"))return;
    var ids=chosen.Select(x=>x.id).ToArray();
    previousSelection=new System.Collections.Generic.HashSet<int>(ids);
    var start=await Ask(new{op="begin",owner=ownerId,ids,mode=modes[mode.SelectedIndex],model,consent=true});
    for(int i=1;;i++){
     int count=start.sourceBatches??start.total;
     status.Text=(start.total==0?"勾选的片段已迁入，正在核对。":i<=count?
      "DeepSeek 整理中   "+i+" / "+count+" 批。":i==count+1?"正在对照不同篇次，寻找变化。":"正在重新核对两篇原文，剔除牵强的关联。")+
      "关闭窗口可停止后续请求。";
     preview=await Ask(new{op="next",owner=ownerId});
     if(preview.done)break;
    }
    RenderRows(Step.Review,preview.items);
    status.Text=String.Format("② 核对摘要    {0} 条候选，去重 {1} 条，未通过校验 {2} 条。推测不用于回复。\n",preview.items.Length,preview.duplicates,preview.rejected)+
     (chosen.Any(x=>x.entry>0)?"成长变化 "+preview.items.Count(x=>x.kind=="growth")+" 条。请对照原文确认前后变化、称呼和人物归属。":"请核对原文，取消不合适的条目。");
    return;
   }
   var flagged=chosen.Count(x=>!String.IsNullOrEmpty(x.flag));
   if(!Confirm("将 "+chosen.Length+" 条记录作为「"+mode.Text+"」另存。"+Attribution()+"\n"+(local.Checked?"仅在本机查看。":"开启记忆后，相关摘要和短原文可能随对话发给当前模型。改过摘要的条目不带原文。")+
    (flagged==0?"":"\n其中有 "+flagged+" 条待核实或同主题内容，请确认已逐条核对。")+"\n不会改动现有记忆、性格和任务。"))return;
   if(!stillActive())throw new InvalidOperationException("角色已切换，请重新打开。");
   writing=true;
   var done=await Ask(new{op="commit",owner=ownerId,ticket=preview.ticket,local=local.Checked,
    edits=chosen.Select(x=>new{x.id,x.text,acknowledge=true}).ToArray()});
   await History();status.Text="成功迁入 "+done.added+" 条。 "+status.Text;
  }
 }
}
