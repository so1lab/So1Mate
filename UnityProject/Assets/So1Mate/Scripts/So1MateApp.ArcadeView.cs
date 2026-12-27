using System;
using System.Linq;
using UnityEngine;
namespace Mori {
 public sealed partial class So1MateApp {
  static Color ArcadeColor(int c)=>new Color32((byte)(c>>16),(byte)(c>>8),(byte)c,255);
  void DrawArcade(){
   var original=GUI.matrix;
   try{GUI.matrix=original*Matrix4x4.Scale(new Vector3(BoardScale,BoardScale,1));DrawArcadeBoard();}
   finally{GUI.matrix=original;}
  }
  void DrawArcadeBoard(){
   var a=arcade;
   var b=a.board;
   var r=new Rect(a.rect.x/BoardScale,a.rect.y/BoardScale,338,444);
   Rect R(float x,float y,float w,float h)=>new Rect(r.x+x,r.y+y,w,h);
   void Tile(Rect box,int rgb,float radius=8,float width=0)=>GUI.DrawTexture(box,white,ScaleMode.StretchToFill,true,0,ArcadeColor(rgb),width,radius);
   void T(Rect box,string s,int sz,int rgb,bool bold=true,TextAnchor align=TextAnchor.MiddleCenter){
    var st=new GUIStyle(text){fontSize=sz,alignment=align,fontStyle=bold?FontStyle.Bold:FontStyle.Normal,richText=false,wordWrap=false,clipping=TextClipping.Clip};
    st.normal.textColor=ArcadeColor(rgb);GUI.Label(box,s,st);
   }
   const int navy=0x20364A,paper=0xFFFAF0,teal=0x147466,salmon=0xEF6048;
   var ev=Event.current;
   bool final=a.ended&&!arcadeImpact&&!a.ownsVoice;
   if(ev.type==EventType.MouseDown&&ev.button==0&&a.rect.Contains(Mouse)){
    if(R(289,9,39,40).Contains(Mouse/BoardScale))CloseArcade();
    else if(final&&R(216,391,105,44).Contains(Mouse/BoardScale)){CloseArcade();ToggleArcade();}
    else if(R(216,391,105,44).Contains(Mouse/BoardScale)&&a.audience.phase==null)OpenCommentEditor(a);
    ev.Use();return;
   }
   if(ev.type!=EventType.Repaint)return;
   float now=Time.unscaledTime;
   bool lost=b?.state=="lost",won=b?.state=="won";
   Tile(R(3,5,338,444),navy,21);Tile(r,paper,21);Tile(r,navy,21,2);
   Tile(R(18,17,26,26),navy,8);
   for(int k=0;k<4;k++)Tile(R(23+9*(k%2),22+9*(k/2),7,7),k==2?0xFF9069:0x8FE1C4,2);
   T(R(51,9,54,41),"扫雷",20,navy);
   T(R(107,11,81,39),"第 "+arcadeNumber+" 局",14,0x69787C,false);
   Tile(R(214,16,69,27),0xF3EBDD,13);
   T(R(214,15,69,27),"雷区  5",13,navy);
   T(R(289,8,39,40),"×",23,navy,false);
   Tile(R(18,55,302,23),0xF1E9D9,9);
   int n=b?.cells.Count(char.IsDigit)??0;
   if(n>0)Tile(R(18,55,302*n/20f,23),won?0x76DAB3:0xA5E5D1,9);
   T(R(18,54,302,23),"已翻开   "+n+" / 20",13,navy);
   var d=a.choice;
   var flags=a.stage.marked;
   Tile(R(17,88,304,304),0xE6DFD2,14);
   for(int i=0;i<25;i++){
    int x=21+(i%5)*60,y=92+(i/5)*60;
    char c=b==null?'?':b.cells[i];
    bool target=a.stage.aim==i&&a.stage.extend>.46f&&!won&&!lost;
    bool flag=c=='?'&&(won||flags?.Contains(i)==true);
    bool mine=c=='!'||c=='*';
    bool highlight=i==b?.last&&!mine;
    var box=R(x,y,56,54);
    int fill=target?0xFFCB63:c=='!'?salmon:mine?0xFFCEB9:flag?0xFFEDC5:c=='?'?0x366682:highlight?0xCBF2DB:0xFFFDF7;
    Tile(R(x,y+2,56,54),c=='?'&&!flag?navy:0xD1C7B3);
    Tile(box,fill);
    if(a.poll!=null&&(a.poll.first==i||a.poll.second==i)){
     bool first=a.poll.first==i;Tile(box,first?0x9AE9D8:0xFFCB63);T(box,first?"A":"B",24,navy);
    }else if(flag){
     Tile(R(x+21,y+13,3,28),navy,1);Tile(R(x+16,y+40,20,3),navy,1);
     Tile(R(x+24,y+14,15,13),salmon,2);
    }else if(target){
     float p=2*Mathf.Sin(now*10);
     Tile(R(x+15-p,y+14-p,26+p*2,26+p*2),navy,17,2);
     Tile(R(x+24,y+23,8,8),navy,5);
    }else if(mine){
     int color=c=='!'?paper:navy;
     Tile(R(x+26,y+10,4,33),color,2);Tile(R(x+12,y+25,32,4),color,2);
     Tile(R(x+16,y+15,24,24),color,13);Tile(R(x+21,y+19,6,6),fill,3);
    }else if(c>'0'&&c<='8')T(box,c.ToString(),25,c=='1'?0x2465B0:c=='2'?teal:c=='3'?0xD74D34:0x8553B4);
   }
   if(b?.state=="playing")DrawArcadeAim(a);
   var stream=a.audience;
   string note=AudienceEditorOpen?"本地弹幕 · 最多32字":a.external?"已暂停":stream.phase switch{
    "read"=>"正在读弹幕","beat"=>"想了一下…","reply"=>"正在回应","return"=>"回到刚才那格","check"=>"看到新弹幕",_=>null};
   string status=a.error??note??(lost?"踩雷了！":won?"全部排清！":a.stage.mode=="flag"?"确定是雷":a.stage.ponder>.55f?"再想一下…":d==null?"正在看盘"+new string('·',1+(int)(now*3)%3):
    d.reason=="opening"?"选个起点":d.reason=="risk"?"要冒险了 · "+d.risk+"%":"推断安全");
   T(R(21,395,a.error!=null?298:200,42),PollNotice(a)??status,16,lost?0xC03928:teal,true,TextAnchor.MiddleLeft);
   if(final){Tile(R(216,400,104,31),navy,14);T(R(216,399,104,31),"再来一局",14,paper);}
   else if(a.error==null&&b?.state=="playing"&&DesktopChatAvailable){
    Tile(R(216,398,104,33),stream.phase!=null?0xF2EAD9:0xCCEFE3,14);
    T(R(216,398,104,33),stream.phase!=null?"第 "+(b.revision+1)+" 步":roomPort!=null?"已接入":AudienceEditorOpen?"输入中":"发弹幕",14,navy);
   }
   else if(a.error==null)T(R(214,396,100,40),b?.state=="playing"?"第 "+(b.revision+1)+" 步":(b?.revision??0)+" 步",14,navy,false,TextAnchor.MiddleRight);
   if(lost&&now-a.changed<.77f){
    float t=(now-a.changed)/.77f;
    float cx=r.x+49+b.last%5*60,cy=r.y+119+b.last/5*60;
    DrawBurst(cx,cy,t);
    for(int k=0;k<14;k++){
     float ang=k*2.4f,dist=(1-(1-t)*(1-t))*(k%2==0?101:70);
     float p=13*(1-t);
     Tile(new Rect(cx+Mathf.Cos(ang)*dist-p/2,cy+Mathf.Sin(ang)*dist+32*t*t-p/2,p,p),k%2==0?salmon:0xFFC344,p/2);
    }
   }
   bool audienceSpeaking=stream.phase is "read" or "reply" or "beat";
   string caption=audienceSpeaking?(stream.phase=="reply"?stream.cue.text:stream.quote):a.caption;
   if(stream.phase=="reply"&&stream.cue?.mode=="look")caption=stream.quote;
   if(!string.IsNullOrEmpty(caption)&&(audienceSpeaking||now<a.captionUntil||a.ownsVoice)){
    int fs=22;
    float cw=Mathf.Clamp(caption.Length*fs+42,148,390);
    if(lost&&arcadeImpact&&flickPhase!=FlickPhase.Return)return;
    float x=Mathf.Clamp(a.x/BoardScale-cw/2,6,W/BoardScale-cw-6);
    if(audienceSpeaking){
     bool read=stream.phase!="reply"||stream.cue?.mode=="look";
     float y=r.y-7,hh=caption.Length>16?102:76;
     Tile(new Rect(x+2,y+3,cw,hh),navy,18);
     Tile(new Rect(x,y,cw,hh),read?0xE0F6F1:paper,18);Tile(new Rect(x,y,cw,hh),navy,18,2);
     T(new Rect(x+14,y+6,cw-28,22),read?(roomPort==null?"模拟弹幕":"观众弹幕"):"桌伴回应",14,teal,true,TextAnchor.MiddleLeft);
     var say=new GUIStyle(text){fontSize=fs,alignment=TextAnchor.MiddleCenter,richText=false,wordWrap=true};
     say.normal.textColor=ArcadeColor(navy);
     GUI.Label(new Rect(x+10,y+26,cw-20,hh-32),caption,say);
     if(!read&&roomPort==null)AudienceDelivered(a,stream.response,caption);
     return;
    }
    var balloon=new Rect(x,r.y-4,cw,72);
    Tile(new Rect(x+2,r.y-1,cw,72),navy,17);Tile(balloon,paper,17);Tile(balloon,navy,17,2);
    var st=new GUIStyle(text){fontSize=fs,alignment=TextAnchor.MiddleCenter,richText=false,wordWrap=true};
    st.normal.textColor=ArcadeColor(navy);
    GUI.Label(new Rect(x+12,r.y,cw-24,64),a.caption,st);
   }
  }
 }
}
