using System;
using UnityEngine;

namespace Mori {
 public sealed partial class So1MateApp {
  PetQuestion pendingQuestion;
  ChatAttachment[] questionFiles;
  bool modelQuestion;
  string editorQuestionId,pressedQuestionId,layoutQuestionId,questionBody;
  Rect questionBounds;
  Vector2 anchorFeet;
  float pinUntil;
  bool QuestionPinned=>pendingQuestion!=null&&Time.unscaledTime<pinUntil||agentQuestion!=null&&Time.unscaledTime<agentPin;

  void ClearQuestion(){
   ResetMeetGrant();
   DismissStudyFile();
   DismissSkill();DismissDraft();
   DismissDelegation();
   excerptConsent=null;
   visionConsent=null;
   dialogueGeneration++;coreQuestion=false;
   pendingQuestion=null;questionFiles=null;modelQuestion=false;layoutQuestionId=null;questionBody=null;pinUntil=0;
  }
  void AskQuestion(string prompt,string[] options,ChatAttachment[] files=null,bool fromModel=false,string fullReply=null,bool permission=false,string noticeSource=null){
   ClearQuestion();
   pendingQuestion=new PetQuestion{id=Guid.NewGuid().ToString("N"),prompt=prompt,options=options};
   questionBody=string.IsNullOrWhiteSpace(fullReply)?prompt:fullReply.Trim();
   if(!questionBody.EndsWith(prompt,StringComparison.Ordinal))questionBody+="\n\n"+prompt;
   pagedReply=null;
   if(desktopEditing&&editorQuestionId==null)editorQuestionId=pendingQuestion.id;
   questionFiles=files;modelQuestion=fromModel;desktopExpanded=false;
   AddChat(permission?"notice":"assistant",fullReply??prompt,noticeSource??(permission?(options[0]!="仅这次发送"?"视觉指认 · 等你授权":"全屏视觉 · 等你授权"):"等你选择"));
  }
  void AnswerQuestion(string id,string option,string written=null){
   var q=pendingQuestion;
   if(q==null||id!=q.id)throw new InvalidOperationException("这道问题已经结束。");
   string answer=option=="first"?q.options[0]:option=="second"?q.options[1]:option=="write"?written?.Trim():null;
   if(string.IsNullOrWhiteSpace(answer))throw new ArgumentException("请选择一项，或写下自己的回答。");
   InterruptMotionPreviewForChat();
   if(meetGrant!=null){AnswerMeetGrant(option);return;}
   if(studyFileConsent!=null){AnswerStudyFile(option,answer);return;}
   if(excerptConsent!=null){AnswerExcerpt(option);return;}
   if(visionConsent!=null){AnswerVision(option,answer);return;}
   if(skillPreview!=null){AnswerSkill(option);return;}
   if(draftPreview!=null){AnswerDraft(option,answer);return;}
   if(delegateOffer!=null){AnswerDelegation(option,answer);return;}
   bool fromCore=coreQuestion;
   var files=questionFiles;bool fromModel=modelQuestion;
   ClearQuestion();AddChat("user",answer,"你的回答");
   if(files!=null){RespondToFiles(answer,files);return;}
   if(fromCore){CoreDialogue("answer",q.id,option,answer,q.prompt);return;}
   ContinueWrittenAnswer(q.prompt,answer,fromModel&&option!="write");
  }
  void ContinueWrittenAnswer(string question,string answer,bool afterChoice=false){
   var config=Settings.connection;
   if(ChatBackendAvailable)BeginModelRequest("刚才的问题："+question+"\n用户回答："+answer,false,afterChoice);
   else PresentChat("收到，你说的是「"+Limit(answer,50)+"」。","本机");
  }

  Rect BesideHead(Rect input,float width,float height){
   var head=DesktopHead();
   float clearance=Mathf.Max(60*ChatUnit,Mathf.Abs(feet.y-head.y)*.56f);
   return DesktopChatLayout.Reply(head,input,W,800,ChatUnit,width,height,clearance);
  }
  void FillQuestion(ref ChatHud hud){
   var q=pendingQuestion;float u=ChatUnit;
   hud.body=questionBody??q.prompt;
   float height=47+MeasureReplyBody(ref hud,300,false,14);
   var target=BesideHead(hud.input,300,height);
   bool fresh=layoutQuestionId!=q.id||questionBounds.size!=target.size;
   if(fresh){
    layoutQuestionId=q.id;questionBounds=target;anchorFeet=feet;pinUntil=0;
   }else{
    var nearby=questionBounds;nearby.xMin-=10*u;nearby.xMax+=10*u;nearby.yMin-=10*u;nearby.yMax+=10*u;
    if(nearby.Contains(Mouse)||desktopDown>=DesktopChatButton.FirstChoice)pinUntil=Time.unscaledTime+.35f;
    if(!QuestionPinned&&(Vector2.Distance(feet,anchorFeet)>8*u||Mathf.Abs(questionBounds.y-target.y)>22*u)){
     questionBounds=target;anchorFeet=feet;
    }
   }
   hud.question=q;hud.panel=questionBounds;
   PlaceReplyBody(ref hud,8);
   float w=(hud.panel.width-32*u)/3,y=hud.panel.yMax-37*u,x=hud.panel.x+10*u;
   hud.firstChoice=new Rect(x,y,w,28*u);hud.secondChoice=new Rect(x+w+6*u,y,w,28*u);
   hud.ownChoice=new Rect(x+2*(w+6*u),y,w,28*u);
  }
  void DrawSpeechShell(Rect b){
   float u=ChatUnit;var head=DesktopHead();
   bool left=head.x<b.center.x;
   float edge=left?b.xMin:b.xMax;
   float y=Mathf.Clamp(head.y,b.y+18*u,b.yMax-18*u);
   var shadow=b;shadow.y+=2*u;
   GUI.DrawTexture(shadow,white,ScaleMode.StretchToFill,true,0,new Color(.23f,.19f,.15f,.16f),0,14*u);
   var tail=new Rect(edge-5*u,y-5*u,10*u,10*u);
   var matrix=GUI.matrix;GUIUtility.RotateAroundPivot(45,tail.center);
   GUI.DrawTexture(tail,white,ScaleMode.StretchToFill,true,0,ChatSurface,0,1);GUI.matrix=matrix;
   GUI.DrawTexture(b,white,ScaleMode.StretchToFill,true,0,ChatSurface,0,14*u);
  }
  void DrawQuestion(ChatHud hud){
   DrawSpeechShell(hud.panel);
   DrawReplyPage(hud);
   DrawChoice(hud.firstChoice,hud.question.options[0]);DrawChoice(hud.secondChoice,hud.question.options[1]);DrawChoice(hud.ownChoice,"自己说");
  }
  void DrawChoice(Rect rect,string label){
   GUI.DrawTexture(rect,white,ScaleMode.StretchToFill,true,0,rect.Contains(Mouse)?RingMint:new Color(.93f,.95f,.86f,1),0,7*ChatUnit);
   DrawChatText(rect,label.Length>12?label.Substring(0,11)+"…":label,label.Length>6?10:12,RingInk,false,TextAnchor.MiddleCenter,true);
  }
 }
}
