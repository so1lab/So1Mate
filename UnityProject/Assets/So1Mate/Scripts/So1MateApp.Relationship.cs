using System;
using System.Linq;
using System.Runtime.InteropServices;
using UnityEngine;

namespace Mori {
 public sealed partial class So1MateApp {
  RelationshipView Relation(){
   var id=memory.CurrentPersonaId;
   var value=memory.Value.relationships.Find(r=>r.personaId==id);
   if(value!=null)return value;
   value=new RelationshipView{personaId=id};memory.Value.relationships.Add(value);return value;
  }
  static string Today=>DateTime.Today.ToString("yyyy-MM-dd");
  bool HasWelcomeRule(){var r=Relation();return r.mode!=null&&r.mode.Length>0||r.quietDay==Today;}
  void SaveRelation(RelationshipView r){r.revision++;memory.Save();InvalidateModelContext();}
  string gentleEvent,gentlePersona;
  float gentleUntil;
  bool RelationChat(string text){
   string t=text.Trim().TrimEnd('。','！','!','？','?');
   var r=Relation();
   if(t is "我回来了" or "我回来啦" or "回来啦" or "回来啦～"){
    if(holdDialoguePose)ShowChatLine("回来啦，我在。","本机 · 欢迎");
    else Welcome(false);
    return true;
   }
   // This shortcut writes a persistent *personal* homecoming preference.
   // Leave third-party conversations, quotes and training feedback to Core.
   bool personal=System.Text.RegularExpressions.Regex.IsMatch(t,
    @"我(?:再|下次|每次|刚|一|又|刚刚|重新)?(?:回来|回到桌面|回到电脑前|上线|回家)|欢迎我|(?:和|跟|向|对|给)我(?:打(?:个)?招呼|挥(?:挥)?手)|(?:喊|叫)我一声");
   bool justWelcomed=conversation.LastOrDefault(x=>x.role=="assistant"&&x.personaId==memory.CurrentPersonaId)?.source=="本机 · 欢迎";
   if(!personal&&!justWelcomed&&t is not ("忘掉欢迎约定" or "忘记欢迎约定" or "以后也这样"))return false;
   if(System.Text.RegularExpressions.Regex.IsMatch(t,@"[“”「」『』""]|(?:如果|假设|转述|原话|听说|别人|他说|她说)|(?i:\bdsh\b|deepseek\s*harness)"))return false;
   bool context=personal||justWelcomed&&t.Length<=14;
   bool future=System.Text.RegularExpressions.Regex.IsMatch(t,@"以后|今后|下次(?!见(?:[吧啦，,。！!?]|$))");
   bool quiet=t.Contains("别")||t.Contains("不要")||t.Contains("不用")||t.Contains("安静");
   string reply;
   bool recent=DateTime.TryParseExact(r.lastTime,"yyyy-MM-dd HH:mm:ss",System.Globalization.CultureInfo.InvariantCulture,
    System.Globalization.DateTimeStyles.None,out var when)&&(DateTime.Now-when).TotalMinutes<10;
   if((t.Contains("刚才")||t.Contains("刚刚"))&&(t.Contains("轻一点")||t.Contains("小一点")||t.Contains("太大"))&&recent&&!string.IsNullOrEmpty(r.lastId)){
    gentleEvent=r.lastId;gentlePersona=r.personaId;gentleUntil=Time.unscaledTime+120;
    string response=Welcome(true,gentle:true);
    AddChat("assistant","我试试轻一点。"+response+" 喜欢的话可以说「以后也这样」。","本机 · 当次调整");return true;
   }
   if(t=="以后也这样"&&gentleEvent!=null&&gentleEvent==r.lastId&&gentlePersona==r.personaId&&Time.unscaledTime<=gentleUntil){
    r.mode="gentle";r.source="欢迎时轻一点";r.quietDay=null;gentleEvent=null;reply="好，以后你回来，我轻轻看你一眼。";
   }else if(t.Contains("今天")&&quiet&&context){
    r.quietDay=Today;reply="好，今天我先不主动欢迎你。";
   }else if(future&&(context||t.Contains("喊我一声"))){
    if(t.Contains("轻一点")||t.Contains("小一点"))r.mode="gentle";
    else if((t.Contains("挥手")||t.Contains("挥挥手"))&&!t.Contains("别挥")&&!t.Contains("不要挥")&&!t.Contains("不用挥"))r.mode="wave";
    else if(quiet)r.mode="quiet";
    else if(t.Contains("喊")||t.Contains("说")||t.Contains("叫我")||t.Contains("出声"))r.mode="speak";
    else return false;
    r.source=Limit(text,160);r.quietDay=null;
    reply=r.mode=="gentle"?"好，你回来时我轻轻看你一眼。":r.mode=="wave"?"好，以后你回来，我挥挥手。":r.mode=="quiet"?"记住了，以后你回来我安静陪着。":"好，以后你回来，我会喊你一声。";
   }else if(t is "忘掉欢迎约定" or "忘记欢迎约定"){
    r.mode=r.source=r.quietDay=r.lastId=r.lastReason=r.lastResult=r.lastTime=null;reply="好，欢迎约定已经清除。";
   }else return false;
   SaveRelation(r);PresentChat(reply,"本机 · 相处约定");return true;
  }

  string Welcome(bool preview,Action<string> completed=null,bool gentle=false){
   var r=Relation();var id=Guid.NewGuid().ToString("N");
   var avatar=memory.Avatar(Settings.avatarId);
   string why=r.quietDay==Today?"今天先安静":r.mode=="gentle"?"约好轻轻看一眼":r.mode=="wave"?"约好只挥手":r.mode=="quiet"?"约好安静陪伴":r.mode=="speak"?"约好出声欢迎":"角色原本的欢迎方式";
   void Record(string result,string phase){
    if(!preview&&(r.lastId==id||phase=="start")){
     r.lastId=id;r.lastTime=DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");r.lastReason=why;r.lastResult=result;r.revision++;memory.Save();
    }
    if(phase!="start")completed?.Invoke(phase);
   }
   Record("正在回应","start");
   if(r.quietDay==Today||r.mode=="quiet"){Record("遵照约定，安静陪伴","suppressed");return "按约定保持安静。";}
   if(!PresentationNow.DialogueGesture){Record("当前状态不适合欢迎，已跳过","suppressed");return "桌宠正在专注或进行其他动作，这次跳过了欢迎。";}
   var scene=SceneFor(avatar,"greeting");
   string line=string.IsNullOrWhiteSpace(scene.line)?"回来啦。":scene.line;
   var face=pet.Expressions.Find(scene.expressionId);
   if(face!=null&&GestureMemory.Permitted(face.chatMode,false))
    expressionPlayback.Show(face.id,face.binary?1:memory.CurrentPersona.expressionStrength,2.5f,false);
   if(gentle||r.mode=="gentle"){
    motions.StopAutomatic();mind.Set("Look","轻轻看你一眼",2);
    StartCoroutine(FinishWelcomePose("Look",mind.Until,Settings.avatarId,Record));return "已发起轻声回应试演。";
   }
   if(preview&&r.mode!="wave"&&Settings.connection.desktopBubble)Say(Limit(line,100),4);
   if(!preview&&r.mode!="wave")AddChat("assistant",line,"本机 · 欢迎");
   string action=r.mode=="wave"?"KayKit_Waving":scene.actionId;
   if(!string.IsNullOrEmpty(action)&&MotionApproved(avatar,action)&&GestureMemory.Permitted(memory.Action(action)?.chatMode,false)&&
      TryPlay(action,"欢迎你回来",ActionPlayback.Once,end=>Record(end=="completed"?"欢迎动作已播完":end=="failed"?"欢迎动作加载失败":"欢迎动作被中断",end)))return "已发起桌面试演。";
   // The rig's procedural wave works without an imported motion clip.
   motions.StopAutomatic();mind.Set("Wave","欢迎你回来",2.5f);
   StartCoroutine(FinishWelcomePose("Wave",mind.Until,Settings.avatarId,Record));return "已发起桌面挥手。";
  }
  System.Collections.IEnumerator FinishWelcomePose(string pose,float until,string avatar,Action<string,string> record){
   while(Time.time<until&&mind.State==pose&&mind.Until==until&&Settings.avatarId==avatar&&!dragging&&!motions.ManualBusy&&!mind.Quiet)yield return null;
   bool ended=Time.time>=until&&Settings.avatarId==avatar&&!dragging&&!mind.Quiet;
   record(ended?(pose=="Look"?"轻轻看了你一眼":"欢迎挥手已结束"):"欢迎动作被中断",ended?"completed":"interrupted");
  }
  [StructLayout(LayoutKind.Sequential)] struct LastInput {public uint size,tick;}
  [DllImport("user32.dll")] static extern bool GetLastInputInfo(ref LastInput input);
  float nextPresenceCheck;
  bool waitingForReturn;
  string waitingPersona;
  void TickReturn(){
   if(Time.unscaledTime<nextPresenceCheck)return;
   nextPresenceCheck=Time.unscaledTime+1;
   if(!overlay||Application.platform!=RuntimePlatform.WindowsPlayer||!HasWelcomeRule()||!Settings.autonomous){waitingForReturn=false;return;}
   var sample=new LastInput{size=8};
   if(!GetLastInputInfo(ref sample))return;
   uint idle=unchecked((uint)Environment.TickCount-sample.tick);
   if(desktopSession is "locked" or "suspended")return;
   if(idle>=300000){waitingForReturn=true;waitingPersona=memory.CurrentPersonaId;}
   else if(waitingForReturn){waitingForReturn=false;if(!holdDialoguePose&&!QuietCompany&&waitingPersona==memory.CurrentPersonaId)Welcome(false);}
  }
 }
}
