using UnityEngine;
namespace Mori {
 public sealed partial class So1MateApp {
  bool CheckPresence(){
   var p=new PresencePlayer();
   if(p.Bind(null)||p.Bind(new TurnPresence{version=99})||!p.Bind(emotionCore.Presence))return false;
   void Frame(float t,bool mic=false,bool wait=false,bool speak=false,bool block=false){
    p.Step(t,.03f,false,mic,wait,false,speak,speak,false,false,block);
   }
   p.BeginVoice(0,false);
   for(int i=0;i<20;i++){p.Meter(i*.18f,i==3?45:1,false);Frame(i*.18f,true);}
   if(p.Sequence!=1)return false;
   p.BeginVoice(4,true);Frame(4.05f,true);
   if(p.Mark!="yield")return false;
   for(int i=0;i<9;i++){p.Meter(4+i*.18f,i<5?28:0,i>0);Frame(4+i*.18f,true);}
   if(p.Mark!="pause")return false;
   p.Submit(6);Frame(6,wait:true);Frame(6.6f,wait:true);
   if(p.Mark!="consider")return false;
   p.Prepare(6.7f,"playful");Frame(6.74f,wait:true);
   if(p.Mark!="playful"||p.Smile!=0)return false;
   Frame(7,speak:true);p.Finish(7.9f,"happy");Frame(8);
   if(p.Mark!="warm")return false;
   Frame(8.2f,block:true);
   if(p.Mark!=""||p.Attention!=0||p.Smile!=0||p.Eyes!=Vector2.zero)return false;
   p.Submit(9);Frame(9,wait:true);Frame(9.2f);Frame(10);
   if(p.Mark!="")return false;
   Debug.Log("PRESENCE passed fallback,noise,barge,pause,wait,prepare,tail,quiet,cancel");
   return true;
  }
 }
}
