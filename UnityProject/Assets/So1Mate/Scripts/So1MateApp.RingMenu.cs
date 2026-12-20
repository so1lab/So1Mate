using System.Globalization;
using UnityEngine;

namespace Mori {
 public sealed partial class So1MateApp {
  static readonly Color RingInk=new Color32(43,30,22,255), RingPaper=new Color32(255,251,242,255),
   RingCoral=new Color32(255,125,97,255), RingMint=new Color32(171,229,204,255),
   RingTint=new Color32(252,237,214,255), RingBlue=new Color32(222,235,254,255),
   RingRose=new Color32(255,222,211,255), RingRust=new Color32(127,56,37,255);
  enum RingPage { Main,Actions,Extensions,Fun }
  RingPage ringPage,pressedRingPage;
  bool extensionMenu=>ringPage==RingPage.Extensions;
  bool motionMenu=>ringPage==RingPage.Actions;
  bool funMenu=>ringPage==RingPage.Fun;
  const int RingFunIndex=2,RingExitIndex=5,RingFeedIndex=6,RingFeedbackIndex=7,RingHandIndex=8,RingManualIndex=9;
  const int FunNear=0,FunEncore=1,FunProtest=2,FunSeat=3,FunRoom=4,FunMonday=5,FunBack=6;
  static readonly string[] FunNames={"凑近说","没听清","弹窗试演","坐窗边","小房间","我养你啊","返回"};
  static readonly string[] FunIcons={"\uE71E","\uEB51","\uE7BA","\uE718","\uE80F","\uEB91","\uE72B"};
  static readonly string[] MainNames={"动作库","聊天","趣味交互","专注","管理","退出","投喂","体验反馈","手势交互","使用说明"};
  static readonly string[] MainIcons={"\uE768","\uE8BD","\uE899","\uE708","\uE713","\uE8BB","\uEB51","\uE939","\uE815","\uE82D"};
  static readonly string[] ActionIcons={"\uE823","\uE76C","\uE74B","\uE8BD","\uE8BD","\uE74A",
   "\uE895","\uE896","\uE76C","\uE76B","\uE823","\uE7BA",
   "\uE708","\uE722","\uE8BD","\uE713","\uE70B","\uE8B0","\uE8D6"};
  readonly GUIContent ringCaption=new GUIContent();
  GUIStyle ringText,ringIcon;

  void InitRingStyles(){
   var iconFont=Font.CreateDynamicFontFromOSFont("Segoe MDL2 Assets",12);
   ringIcon=new GUIStyle{font=iconFont,fontSize=11,alignment=TextAnchor.MiddleCenter,normal={textColor=RingInk}};
   ringText=new GUIStyle{font=font,fontSize=11,alignment=TextAnchor.MiddleLeft,clipping=TextClipping.Clip,normal={textColor=RingInk}};
  }

  string RingLabel(int index){
   if(funMenu){
    if(index==FunSeat)return placedHigh?"回底部":perched?"下来":FunNames[index];
    return index==FunProtest&&ProtestVisible?"收起弹窗":FunNames[index];
   }
   if(extensionMenu)return ExtensionShortcutLabel(index);
   if(motionMenu)return ActionLabel(index);
   if(index>=MainNames.Length)return index==MainNames.Length&&CanStopRingMotion?"停止动作":"扩展";
   if(index==3&&Settings.focus)return "结束专注";
   return MainNames[index];
  }

  string ActionLabel(int index){
   if(index<VisibleActions)return quickActions[index].label;
   if(index==VisibleActions)return "打个盹";
   if(index==VisibleActions+1)return "查看全部";
   if(index==VisibleActions+2)return "返回";
   return "停止动作";
  }

  string RingGlyph(int index){
   if(funMenu)return index==FunProtest&&ProtestVisible?"\uE71A":FunIcons[index];
   if(extensionMenu)return index<VisibleExtensions?"\uE74C":index==VisibleExtensions?"\uE72B":"\uE76C";
   if(!motionMenu)return index<MainIcons.Length?MainIcons[index]:index==MainNames.Length&&CanStopRingMotion?"\uE71A":"\uE74C";
   if(index==VisibleActions)return "\uE708";
   if(index==VisibleActions+1)return "\uE8FD";
   if(index==VisibleActions+2)return "\uE72B";
   if(index==VisibleActions+3)return "\uE71A";
   int clip=DesktopMotions.BuiltInIndex(quickActions[index].id);
   return clip>=0&&clip<ActionIcons.Length?ActionIcons[clip]:"\uE768";
  }

  void ActivateFun(int index){
   ringPage=RingPage.Main;
   ringAnchored=false;
   if(index==FunBack)return;
   controlsVisible=false;
   if(index==FunNear)StartCloseUp(null,null);
   else if(index==FunEncore||index==FunMonday)StartEncore(index==FunMonday);
   else if(index==FunProtest)ToggleProtest();
   else if(index==FunRoom)EnterRoom();
   else if(index==FunSeat){
    if(perched||placedHigh)ReturnGround();
    else RequestPerch();
   }
  }

  void DrawRingMenu(){
   var mouse=Mouse;
   Rect hoverButton=default;
   string fullName=null;
   int count=RingCount;
   for(int i=0;i<count;i++){
    var hit=RingButton(i);
    bool hover=RingContains(hit,mouse);
    bool pressed=hover&&pressedRingButton==i&&pressedRingPage==ringPage;
    bool main=ringPage==RingPage.Main;
    bool primary=main&&i==0;
    bool chatEntry=main&&i==1;
    bool danger=main&&i==RingExitIndex||CanStopRingMotion&&(motionMenu?i==VisibleActions+3:main&&i==MainNames.Length);
    Color face=primary?RingCoral:chatEntry?RingMint:main&&(i==RingFunIndex||i==RingHandIndex)?RingBlue:RingPaper;
    if(hover)face=Color.Lerp(face,primary||chatEntry?Color.white:RingTint,primary||chatEntry?.22f:.95f);
    if(pressed)face=Color.Lerp(face,RingInk,.08f);
    Color icon=motionMenu&&i<VisibleActions?RingBlue:RingTint;
    if(funMenu)icon=i==FunNear?RingBlue:i==FunProtest||i==FunEncore||i==FunMonday?RingRose:RingMint;
    else if(primary||chatEntry||main&&i==RingFunIndex)icon=RingPaper;
    else if(danger)icon=RingRose;
    else if(main&&i>=4||motionMenu&&i>VisibleActions||extensionMenu)icon=RingMint;

    var bounds=PaintRingButton(hit,face,pressed);
    ringIcon.normal.textColor=danger?RingRust:RingInk;
    ringText.normal.textColor=danger?RingRust:RingInk;
    ringText.fontStyle=primary||chatEntry?FontStyle.Bold:FontStyle.Normal;
    var iconBounds=new Rect(bounds.x+5,bounds.y+4,16,16);
    GUI.DrawTexture(iconBounds,white,ScaleMode.StretchToFill,true,0,icon,0,7);
    GUI.Label(iconBounds,RingGlyph(i),ringIcon);
    var textBounds=new Rect(bounds.x+26,bounds.y,bounds.width-32,bounds.height);
    string label=RingLabel(i);
    string visible=FitRingLabel(label,textBounds.width);
    GUI.Label(textBounds,visible,ringText);
    if(hover&&visible!=label){fullName=label;hoverButton=hit;}
   }
   if(fullName!=null)DrawRingTooltip(fullName,hoverButton);
  }

  Rect PaintRingButton(Rect rect,Color fill,bool pressed){
   var shadow=new Rect(rect.x+1.25f,rect.y+2,rect.width,rect.height);
   float radius=rect.height*.5f;
   GUI.DrawTexture(shadow,white,ScaleMode.StretchToFill,true,0,RingInk,0,radius);
   if(pressed)rect.position+=new Vector2(.8f,1);
   GUI.DrawTexture(rect,white,ScaleMode.StretchToFill,true,0,fill,0,radius);
   GUI.DrawTexture(rect,white,ScaleMode.StretchToFill,true,0,RingInk,1,radius);
   return rect;
  }

  string FitRingLabel(string label,float width){
   ringCaption.text=label;
   if(ringText.CalcSize(ringCaption).x<=width)return label;
   var starts=StringInfo.ParseCombiningCharacters(label);
   for(int count=starts.Length-1;count>0;count--){
    ringCaption.text=label.Substring(0,starts[count])+"…";
    if(ringText.CalcSize(ringCaption).x<=width)return ringCaption.text;
   }
   return "…";
  }

  void DrawRingTooltip(string label,Rect hovered){
   const float height=22;
   ringText.fontStyle=FontStyle.Normal;ringText.normal.textColor=RingInk;
   ringCaption.text=label;
   float width=Mathf.Min(ringText.CalcSize(ringCaption).x+20,W-2*ScreenInset);
   float x=Mathf.Clamp(hovered.center.x-width*.5f,ScreenInset,W-ScreenInset-width);
   float top=room!=null?Mathf.Max(ScreenInset,hovered.yMin-height-6):RingButton(ringPage==RingPage.Main?RingFeedIndex:0).yMin-height-8;
   if(top<ScreenInset){
    float bottom=0;
    for(int i=0;i<RingCount;i++)bottom=Mathf.Max(bottom,RingButton(i).yMax);
    top=bottom+8;
   }
   PaintRingButton(new Rect(x,top,width,height),RingPaper,false);
   GUI.Label(new Rect(x+10,top,width-20,height),label,ringText);
  }
 }
}
