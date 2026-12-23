using UnityEngine;

namespace Mori {
 public sealed partial class So1MateApp {
  // Kept outside the ordinary chat/permission question pipeline. No approval method here.
  Rect agentBounds;
  float agentPin;
  string agentPressed;
  int agentIndex;
  void FillAgentPanel(ref ChatHud hud){
   var job=agentQuestion;
   float u=ChatUnit;
   var target=BesideHead(hud.input,318,50+Mathf.Max(24,EstimateLines(job.prompt,276,14)*19)+33*job.options.Length);
   if(agentBounds.width==0||agentBounds.size!=target.size)agentBounds=target;
   var hit=agentBounds;hit.xMin-=10*u;hit.xMax+=10*u;hit.yMin-=10*u;hit.yMax+=10*u;
   if(hit.Contains(Mouse)||agentPressed!=null)agentPin=Time.unscaledTime+.4f;
   if(!QuestionPinned&&Vector2.Distance(agentBounds.center,target.center)>15*u)agentBounds=target;
   hud.agent=job;hud.panel=agentBounds;
  }
  Rect AgentButton(ChatHud hud,int i){
   var b=hud.panel;float u=ChatUnit;
   if(i<0)return new Rect(b.xMax-57*u,b.y+5*u,47*u,22*u);
   return new Rect(b.x+10*u,b.yMax-(9+33*(hud.agent.options.Length-i))*u,b.width-20*u,28*u);
  }
  bool HandleAgentPanel(ChatHud hud,Event ev){
   if(ev.type!=EventType.MouseDown&&ev.type!=EventType.MouseUp)return false;
   int hit=-2;
   if(hud.agent!=null){
    for(int i=-1;i<hud.agent.options.Length;i++)if(AgentButton(hud,i).Contains(ev.mousePosition)){hit=i;break;}
   }
   if(ev.type==EventType.MouseDown){
    agentPressed=null;
    if(hit==-2)return false;
    desktopDown=DesktopChatButton.None;agentIndex=hit;agentPressed=hud.agent.receipt.id;
   }else{
    if(agentPressed==null)return false;
    var job=hud.agent;
    if(hit==agentIndex&&job!=null&&agentQuestion==job&&agentPressed==job.receipt.id&&job.Pending&&AgentWindow&&
       Time.realtimeSinceStartup<job.expires&&Time.realtimeSinceStartup-job.heartbeat<15&&
       job.avatar==Settings.avatarId&&job.persona==memory.CurrentPersonaId){
     job.answer=hit;
     if(hit<0)FinishAgentNotice(job,"dismissed","已跳过","本次没有选择。");
     else FinishAgentNotice(job,"answered","已选择","等待 DSH 读取选择。");
    }
    agentPressed=null;
   }
   ev.Use();return true;
  }
  void DrawAgentPanel(ChatHud hud){
   var b=hud.panel;float u=ChatUnit;
   DrawSpeechShell(b);
   DrawChatText(new Rect(b.x+12*u,b.y+5*u,b.width-75*u,22*u),"DSH  ·  只回复选项，不授予权限",11,ChatAccent,true,TextAnchor.MiddleLeft);
   DrawChatButton(AgentButton(hud,-1),"跳过");
   var prompt=ChatStyle(14,ChatText,false,TextAnchor.MiddleLeft,true);
   prompt.richText=false;
   GUI.Label(new Rect(b.x+12*u,b.y+29*u,b.width-24*u,AgentButton(hud,0).y-b.y-31*u),hud.agent.prompt,prompt);
   for(int i=0;i<hud.agent.options.Length;i++){
    var rect=AgentButton(hud,i);
    GUI.DrawTexture(rect,white,ScaleMode.StretchToFill,true,0,rect.Contains(Mouse)?RingMint:new Color(.91f,.95f,.90f,1),0,7*u);
    var style=ChatStyle(hud.agent.options[i].Length>20?11:13,ChatText,false,TextAnchor.MiddleCenter,false);
    style.richText=false;
    GUI.Label(rect,hud.agent.options[i],style);
   }
  }
 }
}
