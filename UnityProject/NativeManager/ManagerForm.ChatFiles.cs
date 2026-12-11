using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Xml;
using Mori;

internal sealed partial class ManagerForm {
 readonly List<ChatAttachment> draftFiles=new List<ChatAttachment>();
 readonly HashSet<string> textFormats=new HashSet<string>(".txt .md .csv .tsv .json .yaml .yml .xml .log .ini .cs .js .ts .py .html .css .sql .toml .srt".Split(' '),StringComparer.OrdinalIgnoreCase);
 Action composerLayout,refreshAttachments;
 bool readingFiles,sendingDraft;

 ChatAttachment ReadAttachment(string path){
  var info=new FileInfo(path);
  var file=new ChatAttachment{name=info.Name,size=info.Length};
  if(textFormats.Contains(info.Extension)){
   using(var stream=info.OpenRead())
   using(var reader=new StreamReader(stream,new UTF8Encoding(false,true),true)){
    var chars=new char[6001];
    try{
     int count=reader.ReadBlock(chars,0,chars.Length);
     if(Array.IndexOf(chars,'\0',0,count)<0){
      file.excerpt=new string(chars,0,Math.Min(count,6000));file.truncated=count>6000;
     }
    }catch(DecoderFallbackException){/* Unknown encoding: keep the file metadata. */}
   }
  }else if(info.Extension.Equals(".docx",StringComparison.OrdinalIgnoreCase)){
   using(var stream=info.OpenRead())
   using(var zip=new ZipArchive(stream,ZipArchiveMode.Read)){
    var doc=zip.GetEntry("word/document.xml");
    if(doc!=null&&doc.Length<=8*1024*1024){
     var content=new StringBuilder();
     using(var data=doc.Open())
     using(var xml=XmlReader.Create(data,new XmlReaderSettings{DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null,MaxCharactersInDocument=8*1024*1024})){
      bool inText=false;
      while(content.Length<=6000&&xml.Read()){
       if(xml.NodeType==XmlNodeType.Element)inText=xml.LocalName=="t"&&!xml.IsEmptyElement;
       if(inText&&xml.NodeType==XmlNodeType.Text)content.Append(xml.Value,0,Math.Min(xml.Value.Length,6001-content.Length));
       if(xml.NodeType==XmlNodeType.EndElement){inText=false;if(xml.LocalName=="p")content.AppendLine();}
      }
     }
     file.truncated=content.Length>6000;file.excerpt=content.ToString(0,Math.Min(6000,content.Length));
    }
   }
  }
  return file;
 }
 async Task AddChatFiles(string[] paths){
  if(readingFiles||sendingDraft)return;
  readingFiles=true;if(refreshAttachments!=null)refreshAttachments();
  var errors=new List<string>();
  try{
   foreach(var path in paths.Distinct(StringComparer.OrdinalIgnoreCase)){
    if(draftFiles.Count==8){errors.Add("每条消息最多可附 8 个文件");break;}
    try{
     var file=await Task.Run(()=>ReadAttachment(path));
     if(IsDisposed)return;
     draftFiles.Add(file);
    }catch(Exception e){
     if(!(e is IOException||e is UnauthorizedAccessException||e is InvalidDataException||e is XmlException||e is ArgumentException||e is NotSupportedException))throw;
     errors.Add(Path.GetFileName(path)+" 无法读取");
    }
   }
  }finally{readingFiles=false;if(!IsDisposed&&refreshAttachments!=null)refreshAttachments();}
  if(errors.Count>0&&!IsDisposed)SetFeedback(string.Join("、",errors),true);
 }
 void PickChatFiles(){
  using(var dialog=new OpenFileDialog{Title="添加到这条消息",Multiselect=true,Filter="所有文件 (*.*)|*.*"})
   if(dialog.ShowDialog(this)==DialogResult.OK)BeginAddFiles(dialog.FileNames);
 }
 async void BeginAddFiles(string[] paths){await AddChatFiles(paths);}
 void EnableFileDrop(Control control,bool openChat=false){
  control.AllowDrop=true;
  control.DragEnter+=(s,e)=>e.Effect=!readingFiles&&!sendingDraft&&e.Data.GetDataPresent(DataFormats.FileDrop)?DragDropEffects.Copy:DragDropEffects.None;
  control.DragDrop+=(s,e)=>{
   var files=e.Data.GetData(DataFormats.FileDrop) as string[];
   if(files!=null){if(openChat)OpenPage("聊天");BeginAddFiles(files);}
  };
  foreach(Control child in control.Controls)EnableFileDrop(child,openChat);
 }
 void ShowAttachments(Button anchor){
  var menu=new ContextMenuStrip{ShowImageMargin=false,BackColor=Paper,ForeColor=Ink};
  foreach(var item in draftFiles){
   var file=item;
   string mode=string.IsNullOrEmpty(file.excerpt)?"仅文件信息":file.truncated?"正文前 6000 字":"含正文";
   var entry=menu.Items.Add(file.name+"   ·   "+mode);
   var sub=(ToolStripMenuItem)entry;
   sub.DropDownItems.Add("移除",null,(s,e)=>{draftFiles.Remove(file);if(refreshAttachments!=null)refreshAttachments();});
  }
  menu.Closed+=(s,e)=>menu.Dispose();menu.Show(anchor,0,anchor.Height);
 }
}
