using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;
using Mori;

internal sealed partial class ManagerForm {
 // One native RichEdit document per visit. The host revision also covers receipts,
 // so only changes to the projected, visible text should touch that document.
 sealed class ChatTranscript:RichTextBox {
  const int WmSetRedraw=0xB, WmVScroll=0x115, SbBottom=7;
  const int EmSetScrollPos=0x400+222;
  [DllImport("user32.dll",EntryPoint="SendMessageW")]
  static extern IntPtr MessageTo(IntPtr window,int message,IntPtr w,IntPtr l);
  [DllImport("user32.dll",EntryPoint="SendMessageW")]
  static extern IntPtr ScrollPoint(IntPtr window,int message,IntPtr w,ref Point point);
  struct Row {
   public string heading,body;
   public bool user;
   public int Length {get{return heading.Length+body.Length;}}
   public bool Same(Row other){return user==other.user&&heading==other.heading&&body==other.body;}
  }
  Row[] displayed;
  int revision;
  string speaker;

  static string ResearchDetails(ChatLine line){
   var r=line.response==null?null:line.response.research;
   if(line.role!="assistant"||r==null||r.version!=1)return "";
   if(r.state=="cancelled")return "\n  已结束这次学习";
   string text="\n  资料核对 · 搜索 "+r.searches+" 次 · 读到 "+r.pages+" 页正文";
   if(!string.IsNullOrEmpty(r.lessonEvent))text="\n  "+r.lessonEvent;
   if(r.routine!=null&&r.routine.version==1)text+=" · "+r.routine.name+" · "+(r.routine.paused?"已暂停":r.routine.stage=="ready"?"可自主使用":"练习中");
   if(r.saved)text+=" · 已存入当前角色知识库";
   if(!string.IsNullOrEmpty(r.coaching))text+="\n  用户补充  "+r.coaching;
   if(!string.IsNullOrEmpty(r.reason))text+=" · "+r.reason;
   if(!string.IsNullOrEmpty(r.method))text+="\n  练习笔记  "+r.method;
   if(r.sources!=null)foreach(var item in r.sources)if(item!=null)
    text+="\n  "+item.title+"\n  "+item.url+"\n  「"+item.quote+"」";
   return text;
  }
  static Row[] Project(List<ChatLine> lines,string name){
   var rows=new Row[lines==null?0:lines.Count];
   for(int i=0;i<rows.Length;i++){
    var line=lines[i];
    bool user=line.role=="user";
    rows[i]=new Row{user=user,heading="  "+(user?"你":line.role=="notice"?"状态":name)+"   "+line.time+
     (user?"":"   "+line.source)+"\n",
     body="  "+(line.text??"").Replace("\r\n","\n").Replace('\r','\n').Replace("\n","\n  ")+ResearchDetails(line)+"\n\n"};
   }
   return rows;
  }

  static void ColorEntry(StringBuilder rtf,Color color){
   rtf.Append(@"\red").Append(color.R).Append(@"\green").Append(color.G).Append(@"\blue").Append(color.B).Append(';');
  }
  // Only literal text enters the RTF stream, including model output and file names.
  static void Literal(StringBuilder rtf,string text){
   foreach(char c in text){
    if(c=='\n')rtf.Append(@"\par ");
    else if(c=='\t')rtf.Append(@"\tab ");
    else if(c=='\\'||c=='{'||c=='}')rtf.Append('\\').Append(c);
    else if(c>126)rtf.Append(@"\u").Append(unchecked((short)c)).Append('?');
    else rtf.Append(c<' '?' ':c);
   }
  }
  string FormatRows(Row[] rows,int start){
   var rtf=new StringBuilder(@"{\rtf1\ansi\deff0\uc1{\fonttbl{\f0 Microsoft YaHei UI;}}{\colortbl ;");
   ColorEntry(rtf,Ink);ColorEntry(rtf,Muted);ColorEntry(rtf,LinkInk);
   rtf.Append(@"}\f0\fs").Append((int)Math.Round(Font.SizeInPoints*2));
   if(rows.Length==0){
    rtf.Append(@"\cf2 ");Literal(rtf,"\n  想聊点什么？也可以附上文件，让我帮你看看。\n");
   }
   for(int i=start;i<rows.Length;i++){
    rtf.Append(rows[i].user?@"\cf3 " : @"\cf2 ");Literal(rtf,rows[i].heading);
    rtf.Append(@"\cf1 ");Literal(rtf,rows[i].body);
   }
   return rtf.Append('}').ToString();
  }

  // Reply options and permission prompts can change the viewport without a
  // new chat revision. Keep the tail pinned only if it was visible beforehand.
  bool pinAfterLayout;
  protected override void SetBoundsCore(int x,int y,int width,int height,BoundsSpecified specified){
   bool pin=displayed!=null&&IsHandleCreated&&(width!=Width||height!=Height)&&SelectionLength==0&&AtBottom();
   base.SetBoundsCore(x,y,width,height,specified);
   if(!pin||pinAfterLayout||!IsHandleCreated)return;
   // RichEdit updates its native scroll range only after the dock layout settles.
   pinAfterLayout=true;
   BeginInvoke(new Action(()=>{
    pinAfterLayout=false;
    if(!IsDisposed&&IsHandleCreated&&SelectionLength==0){
     Select(TextLength,0);ScrollToCaret();
     MessageTo(Handle,WmVScroll,new IntPtr(SbBottom),IntPtr.Zero);
    }
   }));
  }

  bool AtBottom(){
   // Test the last line in client pixels. Native scroll thumbs are scaled
   // to 16 bits in very long documents and cannot reliably report distance.
   return TextLength==0||GetPositionFromCharIndex(TextLength-1).Y<=ClientSize.Height;
  }
  // The host keeps a bounded history. Match the retained suffix even when adding
  // one line evicts an older one and the total count stays exactly the same.
  int Retained(Row[] next){
   if(displayed==null||next.Length==0)return 0;
   for(int count=Math.Min(next.Length,displayed.Length);count>0;count--){
    int i=0;
    while(i<count&&displayed[displayed.Length-count+i].Same(next[i]))i++;
    if(i==count)return count;
   }
   return 0;
  }

  public void Sync(ControlSnapshot snapshot){
   string name=snapshot.settings.name;
   if(displayed!=null&&revision==snapshot.chatRevision&&speaker==name)return;
   var next=Project(snapshot.conversation,name);
   int keep=Retained(next);
   if(displayed==null||keep!=displayed.Length||keep!=next.Length)ApplyRows(next,keep);
   displayed=next;revision=snapshot.chatRevision;speaker=name;
  }

  void ApplyRows(Row[] next,int keep){
   bool reset=keep==0;
   bool follow=reset||SelectionLength==0&&AtBottom();
   int start=SelectionStart,end=start+SelectionLength,removed=0;
   if(!reset)for(int i=0;i<displayed.Length-keep;i++)removed+=displayed[i].Length;
   var scroll=Point.Empty;
   // Measure from the first retained character, not the scroll thumb. This
   // also compensates for wrapped lines removed by the host history limit.
   if(!follow)scroll.Y=Math.Max(0,-GetPositionFromCharIndex(removed).Y);
   string content=next.Length>keep||reset?FormatRows(next,keep):null;
   var hwnd=Handle;
   MessageTo(hwnd,WmSetRedraw,IntPtr.Zero,IntPtr.Zero);
   try{
    if(reset){SelectAll();SelectedRtf=content;}
    else{
     if(removed>0){Select(0,removed);SelectedRtf=@"{\rtf1\ansi }";}
     if(content!=null){Select(TextLength,0);SelectedRtf=content;}
    }
    ClearUndo();
    if(follow)Select(TextLength,0);
    else Select(Math.Max(0,start-removed),Math.Max(0,end-Math.Max(start,removed)));
   }finally{
    MessageTo(hwnd,WmSetRedraw,new IntPtr(1),IntPtr.Zero);
    if(follow)MessageTo(hwnd,WmVScroll,new IntPtr(SbBottom),IntPtr.Zero);
    else ScrollPoint(hwnd,EmSetScrollPos,IntPtr.Zero,ref scroll);
    Invalidate();
   }
  }
 }
}

