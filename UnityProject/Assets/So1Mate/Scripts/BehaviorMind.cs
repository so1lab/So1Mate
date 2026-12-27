using System;
using System.Collections.Generic;
using UnityEngine;

namespace Mori {
 public sealed class BehaviorMind {
  public string State="Idle",Reason="刚刚醒来。";
  public float Until,Affinity=PlayerPrefs.GetFloat("mori.affinity",.35f),Initiative=.60f;
  public bool Autonomous=true,Quiet;
  public Action<string,string> Changed;
  public void Set(string state,string reason,float duration){State=state;Reason=reason;Until=Time.time+duration;Changed?.Invoke(state,reason);}
  string personal;
  public void LoadAffinity(string folder,bool inherit){
   personal=System.IO.Path.Combine(folder,"affinity.json");
   if(!inherit)Affinity=.35f;
   float v;
   if(System.IO.File.Exists(personal)&&float.TryParse(System.IO.File.ReadAllText(personal),System.Globalization.NumberStyles.Float,System.Globalization.CultureInfo.InvariantCulture,out v)&&v>=0&&v<=1)Affinity=v;
   else if(!System.IO.File.Exists(personal))SaveAffinity();
  }
  void SaveAffinity(){
   if(personal==null){PlayerPrefs.SetFloat("mori.affinity",Affinity);return;}
   var temp=personal+".tmp";
   System.IO.File.WriteAllText(temp,Affinity.ToString("R",System.Globalization.CultureInfo.InvariantCulture));
   if(System.IO.File.Exists(personal))System.IO.File.Replace(temp,personal,null);else System.IO.File.Move(temp,personal);
  }
  public void Pet(bool persist=true){Affinity=Mathf.Clamp01(Affinity+.035f);if(persist)SaveAffinity();}
  public static string Label(string state){switch(state){case "Flick":return "弹指互动";case "Idle":return "安静陪伴";case "Look":return "看看你";case "Walk":return "散步中";case "Wave":return "打个招呼";case "Sleep":return "打盹中";case "Rest":return "在桌面休息";case "FocusTravel":return "在桌边走动";case "FocusTucked":return "在桌边陪伴";case "Dragged":return "被你提起来了";case "Fall":return "正在落地";case "Perch":return "坐在窗边";case "Plan":return "检查文件";case "Deliver":return "搬运中";case "Celebrate":return "完成啦";default:return state;}}
 }
}
