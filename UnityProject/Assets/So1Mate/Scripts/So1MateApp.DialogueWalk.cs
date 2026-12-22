using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEngine;

namespace Mori {
 public sealed partial class So1MateApp {
  const string MoveCloser="move.closer", MoveAway="move.away", MoveLeft="move.left", MoveRight="move.right", MoveIcon="move.icon";
  const float DialogueStep=82, DialogueGap=65;
  static readonly Regex ExplicitTravel=new Regex(@"^(?:(?:请|你能|你|帮我|能不能|可以|能否|麻烦你)\s*)*(?<step>靠近一点|凑近一点|过来一点|往后退一点|退开一点|退后一点|(?:往|向)左走(?:一点|两步)?|(?:往|向)右走(?:一点|两步)?|走一下|走两步|走几步|走一走)(?:给我看看|给我看)?[吧啦吗]?$");
  static readonly Regex IconTravel=new Regex(@"^(?:请\s*)?(?:帮我\s*)?(?:走到|走去|走向|去)(?:桌面(?:上)?(?:的)?)?\s*(?<name>[^，,。！？?]{1,80}?)\s*(?:图标)(?:旁边|下方|那里)?[吧啦]?$");
  static readonly Regex StayPut=new Regex("别走|不要走|不用走|别动|不要动|不许动|别乱跑|别移动|不要移动|不用移动|别靠近|不要靠近|别过来|别退|不要退|别往|不要往|站在原地|留在原地|原地就好|只说话");
  static readonly Regex TravelExplanation=new Regex(@"^(?:请问\s*)?(?:为什么|怎么才能|如何设置|怎样设置|能不能解释)");
  static readonly Regex ApproachRequest=new Regex("凑近|靠近|过来(?:一点|这边)|往我这边|朝我这边|离我(?:更)?近一点|走到我这边");
  static readonly Regex RetreatRequest=new Regex("后退|退后|退开|离我(?:更)?远一点|往后(?:挪|走|退)|往离我远|向后(?:挪|走|退)|退(?:一|两)步");
  static readonly Regex LeftRequest=new Regex("(?:往|向|朝)左(?:边|侧)?(?:走|挪|移)");
  static readonly Regex RightRequest=new Regex("(?:往|向|朝)右(?:边|侧)?(?:走|挪|移)");
  static readonly Regex GeneralWalkRequest=new Regex("走一下|走两步|走几步|走一走");
  static readonly Regex IconRequest=new Regex("走到|走向|走去|去.{0,30}图标");

  [Serializable] sealed class DialogueWalkOption {
   public string id,label,description;
   internal float target;
   internal DesktopIcon icon;
  }

  sealed class DialogueWalk {
   public DialogueWalkOption option;
   public ResponseRecord response;
   public float from,deadline;
  }

  DialogueWalk dialogueWalk;
  float holdDialogueTravelUntil;

  bool CanDialogueWalk(bool preparing=false)=>overlay&&CanStyleBody&&!placedHigh&&!DesktopObservationQuiet&&
   (!desktopEditing||preparing||string.IsNullOrWhiteSpace(desktopDraft))&&!DesktopWaiting&&!QuestionPinned&&Mathf.Abs(feet.y-Ground())<3&&
   MotionApproved(memory.Avatar(Settings.avatarId),DesktopMotions.BuiltInId(1));

  List<DialogueWalkOption> PlanDialogueWalks(string prompt,bool still) {
   var options=new List<DialogueWalkOption>();
   if(!still&&!StayPut.IsMatch(prompt)&&PeerReferent!=null&&CanTravelToActor)options.Add(new DialogueWalkOption{id=PeerMove,label="去同伴身边",description="仅在用户请求靠近对话里的同伴时使用，执行时重新定位可见角色。"});
   if(still||StayPut.IsMatch(prompt)||TravelExplanation.IsMatch(prompt)||!CanDialogueWalk(true))return options;
   var pointer=Mouse;
   if(ApproachRequest.IsMatch(prompt))AddStep(MoveCloser,"朝鼠标方向靠近一点","只在用户叫桌宠靠近时使用。",pointer.x,true);
   if(RetreatRequest.IsMatch(prompt))AddStep(MoveAway,"离鼠标远一点","只在用户叫桌宠退开时使用。",pointer.x,true);
   if(LeftRequest.IsMatch(prompt))AddStep(MoveLeft,"向左走一点","只在用户叫桌宠向左走时使用。",pointer.x,true);
   if(RightRequest.IsMatch(prompt))AddStep(MoveRight,"向右走一点","只在用户叫桌宠向右走时使用。",pointer.x,true);
   if(GeneralWalkRequest.IsMatch(prompt)&&!ApproachRequest.IsMatch(prompt)&&!RetreatRequest.IsMatch(prompt)&&
      !LeftRequest.IsMatch(prompt)&&!RightRequest.IsMatch(prompt)&&!IconRequest.IsMatch(prompt))
    AddStep(feet.x<W*.5f?MoveRight:MoveLeft,"沿桌面走两步","只在用户明确让桌宠走几步且未指定方向时使用。",pointer.x,true);
   var namedIcons=Settings.icons&&IconRequest.IsMatch(prompt)?desktopIcons.Where(icon=>icon.name.Length>=2&&prompt.IndexOf(icon.name,StringComparison.OrdinalIgnoreCase)>=0).ToArray():Array.Empty<DesktopIcon>();
   if(namedIcons.Length==1)AddStep(MoveIcon,"沿桌面底部走到「"+Limit(namedIcons[0].name,36)+"」下方","仅在用户想让你走向这个图标时使用。只移动桌宠。",0,true,namedIcons[0]);
   return options;

   void AddStep(string id,string label,string detail,float anchor,bool shorten,DesktopIcon icon=null){
    if(TryWalkTarget(id,anchor,icon,shorten,out float x))
     options.Add(new DialogueWalkOption{id=id,label=label,description=detail,target=x,icon=icon});
   }
  }

  bool TryWalkTarget(string id,float pointerX,DesktopIcon icon,bool shorten,out float x){
   float left=DesktopEdgeInset,right=W-DesktopEdgeInset;
   x=feet.x;
   if(right<=left)return false;
   float distance=pointerX-feet.x,delta=0;
   switch(id){
    case MoveCloser:
     delta=Mathf.Sign(distance)*Mathf.Min(DialogueStep,Mathf.Max(0,Mathf.Abs(distance)-DialogueGap));break;
    case MoveAway:
     float direction=Mathf.Abs(distance)<12?(feet.x<W*.5f?1:-1):-Mathf.Sign(distance);
     delta=direction*DialogueStep;break;
    case MoveLeft:delta=-DialogueStep;break;
    case MoveRight:delta=DialogueStep;break;
    case MoveIcon:
     if(icon==null||!Settings.icons)return false;
     var pos=desktop.ToOverlay(icon.x,icon.y)/Scale;
     if(pos.x<5||pos.x>W-5||pos.y<0||pos.y>Ground())return false;
     delta=pos.x-feet.x;
     if(shorten&&Mathf.Abs(delta)>300)return false;
     break;
    default:return false;
   }
   x=Mathf.Clamp(feet.x+delta,left,right);
   return Mathf.Abs(x-feet.x)>=10;
  }

  bool StartDialogueWalk(DialogueWalkOption option,ResponseRecord response){
   if(option==null||!CanDialogueWalk()){
    SetDialogueWalkReceipt(response,option?.id,"skipped",feet.x,feet.x);return false;
   }
   float x=Mathf.Clamp(option.target,DesktopEdgeInset,W-DesktopEdgeInset);
   if(Mathf.Abs(x-feet.x)<10){SetDialogueWalkReceipt(response,option.id,"skipped",feet.x,feet.x);return false;}
   var trip=new DialogueWalk{option=option,response=response,from=feet.x,
    deadline=Time.unscaledTime+Mathf.Abs(x-feet.x)/54+3};
   response.moveTargetX=x;dialogueWalk=trip;
   groundSitScheduledAt=float.PositiveInfinity;
   mind.Set("Walk","正在配合对话走动。",Mathf.Abs(x-feet.x)/54+4);
   goal=new Vector2(x,Ground());
   if(Mathf.Abs(x-feet.x)>72&&option.id!=PeerMove&&option.id!=GuideMove)StartDaily(10,null,null,x-feet.x);
   SetDialogueWalkReceipt(response,option.id,"started",trip.from,feet.x);
   return true;
  }

  void SetDialogueWalkReceipt(ResponseRecord response,string id,string result,float from,float to){
   if(response==null||string.IsNullOrEmpty(id))return;
   if(id==PeerMove&&result is ("arrived" or "interrupted" or "skipped"))
    Delegation.End(response.delegation,result,response.movementReason,result=="arrived");
   RecordTurnEffect(response,"movement",id,result,response.movementReason);
   response.commitment=id;response.commitmentState=result;
   response.movement=id;response.movementResult=result;response.moveFromX=from;response.moveToX=to;
   chatHistoryDirty=Settings.saveLocalConversation;chatRevision++;
  }

  void TickDialogueWalk(){
   var trip=dialogueWalk;
   if(dragging&&!moved)return;
   if(trip?.option.id==PeerMove){if(Time.unscaledTime>=trip.deadline){FinishDialogueWalk(false,"timed_out");return;}if(!CanTravelToActor||mind.State!="Walk")FinishDialogueWalk(false,"body_unavailable");return;}
   if(trip!=null&&(mind.State!="Walk"||!CanDialogueWalk()||Time.unscaledTime>=trip.deadline||
      trip.option.icon!=null&&!Settings.icons))FinishDialogueWalk(false);
  }

  void FinishDialogueWalk(bool arrived,string reason=null){
   var trip=dialogueWalk;
   if(trip==null)return;
   arrived=arrived&&(trip.option.id==PeerMove?Vector2.Distance(feet,new Vector2(trip.response.moveTargetX,trip.response.moveTargetY))<=6:Mathf.Abs(feet.x-trip.option.target)<3);
   if(trip.option.id==PeerMove){trip.response.moveToY=feet.y;placedHigh=Mathf.Abs(Ground()-feet.y)>5;}
   trip.response.movementReason=arrived?null:reason;
   dialogueWalk=null;
   if(!arrived&&trip.option.id==GuideMove&&reason!="next_step")EndGuide(reason??"interrupted");
   if(mind.State=="Walk")mind.Set("Idle",arrived?"走到了，停一会儿。":"停下脚步。",4);
   SetDialogueWalkReceipt(trip.response,trip.option.id,arrived?"arrived":"interrupted",trip.from,feet.x);
   if(arrived&&trip.option.id!=GuideMove&&trip.option.icon==null&&!placedHigh&&SafeDaily)StartDaily(11,null,null,dir);
   if(arrived&&trip.option.icon!=null){
    iconPoint=desktop.ToOverlay(trip.option.icon.x,trip.option.icon.y)/Scale;pointAtUntil=Time.time+4;
   }
  }

  void StopDialogueTravelForTurn(string prompt){
   bool glance=mind.State=="Walk"&&motions.Walking&&SafeDaily&&!QuietCompany&&!TaskBusy&&
    !FocusEdgeWalking&&!StayPut.IsMatch(prompt)&&!ExplicitTravel.IsMatch(prompt)&&!DialogueInterruption.IsStop(prompt);
   if(dialogueWalk!=null)FinishDialogueWalk(false);
   if(glance){
    if(mind.State=="Walk")mind.Set("Idle","停步听你说。",3);
    StartDaily(22,null,null,dir);
   }
   if(StayPut.IsMatch(prompt)){
    holdDialogueTravelUntil=Time.unscaledTime+8;
    if(mind.State=="Walk")mind.Set("Idle","按你的意思，停在原地。",8);
   }else holdDialogueTravelUntil=0;
  }

  bool TryDialogueWalkCommand(string prompt){
   string text=prompt.Trim().TrimEnd('。','！','!','？','?');
   var iconCommand=IconTravel.Match(text);
   if(iconCommand.Success){
    string name=iconCommand.Groups["name"].Value.Trim(' ','「','」','《','》','“','”','"');
    if(!Settings.icons)PresentChat("先在「能力与扩展」打开桌面图标感知，我才能找到那个图标。","本机 · 桌面移动");
    else if(!CanDialogueWalk()||iconScanning)PresentChat("我现在走不开。等我站稳再试一次吧。","本机 · 桌面移动");
    else StartCoroutine(WalkToDesktopIcon(name,currentResponse));
    return true;
   }
   var match=ExplicitTravel.Match(text);
   if(!match.Success)return false;
   string step=match.Groups["step"].Value;
   string id=step.Contains("左")?MoveLeft:step.Contains("右")?MoveRight:step.Contains("退")?MoveAway:step.StartsWith("走",StringComparison.Ordinal)?(feet.x<W*.5f?MoveRight:MoveLeft):MoveCloser;
   if(!TryWalkTarget(id,Mouse.x,null,false,out float x)){
    SetDialogueWalkReceipt(currentResponse,id,"skipped",feet.x,feet.x);
    PresentChat(id==MoveCloser?"我已经在附近了。":"这边没有足够空间再迈一步。","本机 · 桌面移动");
   }else{
    bool started=StartDialogueWalk(new DialogueWalkOption{id=id,target=x},currentResponse);
    PresentChat(started?"好，我挪过去一点。":"我现在走不开。等我站稳再试一次吧。","本机 · 桌面移动");
   }
   return true;
  }

  IEnumerator WalkToDesktopIcon(string name,ResponseRecord response){
   iconScanning=true;
   var read=ReadDesktopIconInventory();
   while(!read.IsCompleted)yield return null;
   iconScanning=false;
   if(currentResponse!=response||response.personaId!=memory.CurrentPersonaId)yield break;
   if(read.Status!=System.Threading.Tasks.TaskStatus.RanToCompletion){
    _=read.Exception;
    PresentChat("我没能读取桌面图标。","本机 · 桌面移动");yield break;
   }
   UpdateDesktopIconInventory(read.Result);
   var matches=desktopIcons.Where(icon=>string.Equals(icon.name,name,StringComparison.OrdinalIgnoreCase)).ToArray();
   if(matches.Length!=1){
    PresentChat(matches.Length==0?"我没找到「"+name+"」这个桌面图标。":"我读到了多个同名图标，暂时无法确定要走向哪一个。","本机 · 桌面移动");yield break;
   }
   var icon=matches[0];
   bool target=TryWalkTarget(MoveIcon,0,icon,false,out float x);
   if(!target){
    SetDialogueWalkReceipt(response,MoveIcon,"skipped",feet.x,feet.x);
    PresentChat("我在这里就能看向它。","本机 · 桌面移动");yield break;
   }
   bool started=StartDialogueWalk(new DialogueWalkOption{id=MoveIcon,target=x,icon=icon},response);
   PresentChat(started?"我沿着底部走到「"+Limit(icon.name,36)+"」下方。":"我现在走不开。","本机 · 桌面移动");
  }
 }
}

