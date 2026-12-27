using System;
using System.Collections;
using System.IO;
using System.Linq;
using UnityEngine;

namespace Mori {
 public sealed partial class So1MateApp {
  IEnumerator CheckCatalogBeats(string path,Action<bool,string> check){
   PerformanceDraft Script(string id,string cue,string face)=>new PerformanceDraft{
    version=2,intent="tease",
    segments=new[]{new TurnSegment{id="a",text="让我想一想。"},new TurnSegment{id="b",text="这就有点酸了。"}},
    beats=new[]{
     new PerformanceBeat{id="think",segment="a",when="on_show",gaze="up",tone="thinking"},
     new PerformanceBeat{id="accent",segment="b",when="on_show",gesture="clip",cue=cue,tone="pout",expression=face,actionId=id}
    }
   };
   var changed=Script(null,"sour",null);
   const string revised="让我想一想。还是算了。";
   check(BeatClock.Reconcile(changed,revised)&&changed.beats.Length==1&&changed.beats[0].id=="think"&&
    string.Concat(changed.segments.Select(s=>s.text))==revised,"keep complete prefix only");
   var edited=Script(null,"sour",null);
   edited.segments[0].text="借你10块。";
   check(!BeatClock.Reconcile(edited,"借你100块。这就有点酸了。")&&
     !BeatClock.Reconcile(edited,"不借你10块。这就有点酸了。"),"never move beats across changed amounts or negation");
   var wrong=Script(null,"sour",null);wrong.beats[1].gesture="run";
   check(BeatClock.Reconcile(wrong,"让我想一想。这就有点酸了。")&&wrong.beats[1].gesture==null&&wrong.beats[1].tone=="pout","bad gesture preserves valid face");
   var catalog=PlanGestures("今天聊点什么？");
   var options=OfferMotions(catalog);
   Debug.Log($"PERF choices {options.Length}, ready {catalog.actions.Count}, assets {memory.Value.actions.Count}");
   if(options.Length>0){
    var first=options.First();
    var want=new DialogueArc{gesture=first.slot,accent=first.cues[0]};
    var resolved=ResolveSpokenArc(want,catalog,false,out var chosen);
    check(resolved.gesture=="clip"&&chosen==first.source.id,"turn offer resolves to ready asset");
    want.gesture="m999";want.accent="celebrate";
    var invalid=ResolveSpokenArc(want,catalog,false,out var recovered);
    check(invalid.gesture=="clip"?catalog.actions.Any(h=>h.id==recovered&&HasCue(h,"celebrate")&&!h.requested):MicroNames.Contains(invalid.gesture),"unknown slot uses matching capability only");
    want.gesture="tiltt";
    check(ResolveSpokenArc(want,catalog,false,out _).gesture=="tilt","repair unambiguous micro typo");
    want.gesture=first.slot;
    check(ResolveSpokenArc(want,catalog,true,out _).gesture!="clip","listener never inherits full clip");
    var stale=PlanGestures("闲聊");stale.epoch--;
    check(ResolveSpokenArc(want,stale,false,out var oldId).gesture!="clip"&&oldId==null,"stale menu cannot play");
   }
   string jealous=pet.Expressions.SimpleFish?"custom:压眉生气":pet.Expressions.Find("custom:酸溜溜")!=null?"custom:酸溜溜":"blend:jealous-pout";
   string caught=pet.Expressions.SimpleFish?"preset:surprised":pet.Expressions.Find("custom:心虚冒汗")!=null?"custom:心虚冒汗":"blend:embarrassed-smile";
   if(!memory.Value.actions.Any(a=>a.label=="抱臂偷偷看")||pet.Expressions.Find(jealous)==null||pet.Expressions.Find(caught)==null){
    Debug.Log("SKIP: catalog pack not installed");yield break;
   }
   IEnumerator Perform(string label,string cue,string face,bool interrupt){
    var id=memory.Value.actions.First(a=>a.label==label).id;
    var script=Script(id,cue,face);
    if(interrupt)script.segments[1].text="哎，还是被你发现了。";
    var reply=new ConversationReply{participation="act",performance=script,text=string.Concat(script.segments.Select(s=>s.text))};
    AddChat("user","你怎么看？","QA");
    var owner=currentResponse;
    check(TryStage(reply,PlanGestures("你怎么看？"),reply.text,"QA"),"catalog accepted "+label);
    bool first=false,early=false,paired=false,shot=false;
    float limit=Time.unscaledTime+15;
    while(stage!=null&&Time.unscaledTime<limit){
     if(stage.clock.Part.id=="a"){first=true;early|=stage.clip!=null||motions.ManualBusy;}
     if(stage.clock.Part.id=="b"&&stage.clip?.variantId==id&&motions.ManualBusy&&expressionPlayback.ActiveId==face){
      paired=true;
      if(!shot&&stage.age>.58f){
       shot=true;yield return new WaitForEndOfFrame();
       SaveOverlayPreview(Path.Combine(path,cue+"-second.png"),feet.x-245,feet.y-250,feet.x+233,feet.y+86);
       if(interrupt){
        var grab=feet+new Vector2(0,-110);liftCheckRunning=true;
        BeginDrag(grab);UpdateDrag(grab+new Vector2(12,-32));
        check(stage==null&&!motions.ManualBusy&&owner.actionResult=="interrupted","lift cancels active catalog clip");
        EndDrag();liftCheckRunning=false;break;
       }
      }
     }
     yield return null;
    }
    Debug.Log("PERF catalog "+JsonUtility.ToJson(owner));
    check(first&&!early&&paired&&shot,"clip and face only on second line "+label);
    check(stage==null&&owner.effects?.Any(e=>e.channel=="action"&&e.variantId==id&&e.state==(interrupt?"interrupted":"completed"))==true,"receipt "+label);
    yield return new WaitForSecondsRealtime(2.65f);
   }
   yield return Perform("抱臂偷偷看","sour",jealous,false);
   yield return Perform("捂脸偷瞄","caught",caught,true);
  }
 }
}
