using System;
using System.Collections;
using System.IO;
using System.Linq;
using UnityEngine;

namespace Mori {
 public sealed partial class So1MateApp {
  // Run twice with the same fresh QA profile. The second player tests actual startup restore.
  IEnumerator CheckConversationPersistence(string isolated){
   yield return new WaitForSecondsRealtime(1.5f);
   try {
    string root=Path.GetFullPath(isolated).TrimEnd(Path.DirectorySeparatorChar,Path.AltDirectorySeparatorChar)+Path.DirectorySeparatorChar;
    if(!desktop.IsolatedContact||!desktop.HasStartupVirtualDesktop||Settings.connection.enabled||
       !Path.GetFullPath(profileDirectory).StartsWith(root,StringComparison.OrdinalIgnoreCase))
     throw new InvalidOperationException("Needs an isolated offline player");
    mind.Autonomous=false;
    void Check(bool ok,string test){
     if(!ok)throw new InvalidOperationException(test);
     Debug.Log("HISTORY PASS "+test);
    }
    void Save(bool enabled)=>HandleControl(new ControlRequest{action="chat_history_setting",flag=enabled});
    void Say(string text)=>AddChat("user",text,"QA",silent:true);
    bool Absent()=>!File.Exists(ConversationPath)&&!File.Exists(ConversationPath+".tmp");
    bool OnlyC()=>ReadResidentHistory<ConversationFile>(ConversationPath)?.lines is {Count:1} lines&&lines[0].text=="QA-C";
    string marker=Path.Combine(root,"history-restart.qa");
    if(File.Exists(marker)){
     Check(Settings.saveLocalConversation&&OnlyC()&&conversation.Count==1&&conversation[0].text=="QA-C","restart restored C only");
    }else{
     Check(Absent()&&Settings.saveLocalConversation&&conversation.Count==0,"fresh profile");
     for(int i=0;i<ConversationLineLimit+5;i++)AddChat("notice","QA-trim-"+i,"QA",silent:true);
     FlushResidentHistory();
     Check(ReadResidentHistory<ConversationFile>(ConversationPath)?.lines.Count==ConversationLineLimit,"bounded history");
     Save(false);
     Check(Absent(),"removed previous saved history");
     Say("QA-hidden");
     Save(true);
     chatHistoryDirty=true;
     FlushResidentHistory();
     Check(Absent(),"late flush did not re-create an empty file");
     Say("QA-visible");
     FlushResidentHistory();
     Check(ReadResidentHistory<ConversationFile>(ConversationPath)?.lines.Single().text=="QA-visible","trimming keeps privacy boundary");
     HandleControl(new ControlRequest{action="chat_new"});
     Check(Absent()&&conversation.Count==0,"reset clears saved and live transcripts");
     Say("QA-A");
     FlushResidentHistory();
     var a=currentResponse;
     File.Copy(ConversationPath,ConversationPath+".tmp");
     Save(false);
     Check(Absent(),"deleted A and temporary file");
     Say("QA-B");
     var b=currentResponse;
     FlushResidentHistory();
     Check(Absent(),"B stays in memory");
     Save(true);
     Say("QA-C");
     AddChat("assistant","QA-late-B","QA",b,silent:true);
     MarkInterruption(a,"QA-late-A");
     FlushResidentHistory();
     Check(conversation.Select(x=>x.text).SequenceEqual(new[]{"QA-A","QA-B","QA-C","QA-late-B"}),"live context retained");
     Check(OnlyC()&&!File.ReadAllText(ConversationPath).Contains("QA-late"),"C only after delayed reply and receipt");
     File.WriteAllText(marker,"ready");
    }
    Application.Quit(0);
   }catch(Exception ex){
    Debug.LogError("HISTORY FAIL "+ex);
    Application.Quit(1);
   }
  }
 }
}
