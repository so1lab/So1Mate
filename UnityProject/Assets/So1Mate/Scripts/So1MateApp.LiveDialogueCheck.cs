using System;
using System.Collections;
using System.IO;
using System.Linq;
using UnityEngine;

namespace Mori {
 public sealed partial class So1MateApp {
  bool liveDialogueCheck;
  ConversationReply liveModelReply;

  IEnumerator CheckLiveDialogue(){
   var input=Environment.GetEnvironmentVariable("SO1PET_LIVE_PROMPTS");
   if(string.IsNullOrEmpty(Environment.GetEnvironmentVariable("MORI_TEST_PROFILE"))||!File.Exists(input)){
    Debug.LogError("Live dialogue QA requires a separate profile and prompt file.");Application.Quit(1);yield break;
   }
   var prompts=File.ReadAllLines(input).Where(line=>!string.IsNullOrWhiteSpace(line)).ToArray();
   if(prompts.Length<2||prompts.Length>16){Application.Quit(1);yield break;}
   yield return new WaitForSecondsRealtime(2);
   Settings.quietHours=false;Settings.focus=false;mind.Quiet=false;mind.Autonomous=false;
   var config=ModelEndpoint.Normalize(new ModelProfile{enabled=true,includeMemory=true,desktopBubble=true});
   SaveModelProfile(config,null);
   if(!hasApiKey){Debug.LogError("DeepSeek credential unavailable.");Application.Quit(1);yield break;}
   StoreUserPreference(null,"称呼","阿栗",memory.CurrentPersonaId);
   liveDialogueCheck=true;
   foreach(var prompt in prompts){
    liveModelReply=null;
    if(prompt=="@choose-first"){
     var hud=GetChatHud();
     if(hud.question==null||hud.firstChoice.width<=0||Snapshot(true,"").question?.id!=hud.question.id){
      Debug.LogError("Live options missing from desktop or manager.");Application.Quit(1);yield break;
     }
     Debug.Log("LIVE CHOICES "+string.Join(" / ",hud.question.options));
     HandleDesktopChatEvent(hud,new Event{type=EventType.MouseDown,button=0,mousePosition=hud.firstChoice.center});
     HandleDesktopChatEvent(hud,new Event{type=EventType.MouseUp,button=0,mousePosition=hud.firstChoice.center});
    }else HandleControl(new ControlRequest{action="chat",text=prompt});
    float end=Time.realtimeSinceStartup+55;
    while(liveModelReply==null&&Time.realtimeSinceStartup<end&&modelStatusLive.pending)yield return null;
    if(liveModelReply==null&&CanRetryChat){
     Debug.LogWarning("LIVE retry: "+modelStatusLive.detail);RetryModelChat();
     end=Time.realtimeSinceStartup+55;
     while(liveModelReply==null&&modelStatusLive.pending&&Time.realtimeSinceStartup<end)yield return null;
    }
    if(liveModelReply==null||modelStatusLive.outputTokens<1){
     Debug.LogError("Live model turn failed: "+modelStatusLive.phase+" "+modelStatusLive.detail);Application.Quit(1);yield break;
    }
    yield return new WaitForEndOfFrame();
    // A gesture with a label may publish its line on the following animation frame.
    float spokenDeadline=Time.realtimeSinceStartup+2.5f;
    while(conversation.Last().role=="user"&&Time.realtimeSinceStartup<spokenDeadline)yield return null;
    var selected=liveModelReply;
    if(nearScene?.automatic==true){
     var scene=nearScene;
     while(nearScene==scene&&!scene.spoke&&Time.realtimeSinceStartup<end)yield return null;
     if(!scene.spoke||conversation.Last().text!=scene.line||scene.turn!=currentResponse||
        conversation.Count(row=>row.role=="assistant"&&row.response==scene.turn)!=1){
      Debug.LogError("FAIL: automatic close-up delivery");Application.Quit(1);yield break;
     }
     yield return new WaitForSecondsRealtime(.56f);
     yield return new WaitForEndOfFrame();
     SaveOverlayPreview(Path.Combine(Environment.GetEnvironmentVariable("MORI_TEST_PROFILE"),"spoken.png"),0,0,W,800);
     Debug.Log("PASS: single generated close-up; face="+scene.face);
    }
    if(prompt=="@choose-first"&&pendingQuestion!=null){
     Debug.LogError("A model option immediately opened another choice.");Application.Quit(1);yield break;
    }
    Debug.Log("LIVE "+JsonUtility.ToJson(new LiveObservation{
     user=prompt,hasChoices=pendingQuestion!=null,text=conversation.Last().text,requestedFace=selected.expression,requestedMotion=selected.actionId,
     requestedVisual=selected.visualEffect,activeVisual=currentResponse?.effects?.LastOrDefault(effect=>effect.channel=="visual"&&effect.state=="shown")?.target,
     visualReceipt=currentResponse?.effects?.LastOrDefault(effect=>effect.channel=="visual")?.state,bodyRequest=selected.bodyRequest,
     activeFace=expressionPlayback.ActiveId,activeMotion=motions.ManualBusy&&motions.Playback!=null?lastChatMotion:null,
     company=selected.company,quiet=QuietCompany,history=session.History.Count,input=modelStatusLive.inputTokens,output=modelStatusLive.outputTokens,
     corrections=session.History.LastOrDefault(m=>m.role=="user")?.userCorrections?.Length??0,
     superseded=session.History.Count(m=>m.superseded),memorySuggested=memorySuggestion!=null,
     bubbleMatches=(nearScene?.line??desktopReply)==conversation.Last().text}));
    if(nearScene?.automatic==true){
     while(nearScene!=null)yield return null;
     if(currentResponse.effects?.Any(effect=>effect.target==CloseEffect&&effect.state=="completed")!=true||
        OfferConversationVisuals("聊聊天",false).Any(x=>x.id==CloseEffect)){
      Debug.LogError("FAIL: close-up receipt or cooldown");Application.Quit(1);yield break;
     }
    }else if(Environment.GetEnvironmentVariable("SO1MATE_QA_POPUPS")=="1"&&
       currentResponse?.effects?.Any(effect=>effect.channel=="visual"&&effect.state=="shown")==true){
     yield return new WaitForSecondsRealtime(3.35f);
     bool hips=pet.LooksLikeHandsOnHips();
     if(!ProtestVisible||protestCards.Count!=36||
        selected.visualEffect==ProtestEffect&&(!hips||complaintFace==null||expressionPlayback.ActiveId!=complaintFace)){
      Debug.LogError($"FAIL: visual={selected.visualEffect} cards={protestCards.Count} hips={hips} face={expressionPlayback.ActiveId}");
      Application.Quit(1);yield break;
     }
     Debug.Log($"PASS: {selected.visualEffect} with {protestCards.Count} windows, hips={hips}, face={expressionPlayback.ActiveId}");
     yield return new WaitForSecondsRealtime(2.75f);
    }else yield return new WaitForSecondsRealtime(6);
   }
   Application.Quit();
  }

  [Serializable] sealed class LiveObservation {
   public string user,text,requestedFace,requestedMotion,requestedVisual,activeVisual,visualReceipt,bodyRequest,activeFace,activeMotion,company;
   public int history,input,output,corrections,superseded;
   public bool quiet,bubbleMatches,memorySuggested,hasChoices;
  }
 }
}
