using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using Mori;

internal sealed partial class ManagerForm {
 static bool LifeChanged(LifeView a,LifeView b){
  if(a==null||b==null)return a!=b;
  return (a.reflection==null?null:a.reflection.note)!=(b.reflection==null?null:b.reflection.note)||(a.bond==null?-1:a.bond.revision)!=(b.bond==null?-1:b.bond.revision)||a.persona!=b.persona||a.revision!=b.revision||a.current!=b.current||a.status!=b.status||String.IsNullOrEmpty(a.situation)!=String.IsNullOrEmpty(b.situation);
 }
 static string LifeTitle(string k){
  switch(k){
   case "observe":return "观察周围";
   case "window":return "坐窗沿";
   case "sit":return "地坐休息";
   case "nap":return "打盹";
   case "listen":return "跟随音乐";
   case "company":return "安静陪伴";
   default:return "暂时没有自主活动";
  }
 }
 bool showBond;
 int bondTab;
 void BondPanel(LifeView view){
  var b=view.bond;
  var all=b.items;
  string owner=view.persona;
  Action<string,string> update=(key,mode)=>Send(new ControlRequest{action="life_bond",id=owner,text=key,extra=mode,bondRevision=b.revision});
  var header=Card("相处印象",showBond?164:112);
  var open=At(header,showBond?"收起印象":"看看印象",header.Width-133,14,()=>{
   showBond=!showBond;bondTab=0;stack.AutoScrollPosition=Point.Empty;Render();
  },!showBond,110);
  open.Anchor=AnchorStyles.Top|AnchorStyles.Right;
  var summary=Strong(header,b.paused?"暂停学习中，已保存的相处偏好仍会生效":b.summary,44);
  summary.Width=header.Width-166;
  int n=all.Count(x=>x.confirmed),o=all.Count(x=>!x.confirmed&&x.recorded);
  Description(header,n+" 项明确偏好    ·    "+o+" 项互动观察    ·    "+(showBond?"可逐条纠正。忘记后可重新学。":"点击查看依据，随时可以改。"),76);
  if(!showBond)return;
  At(header,b.paused?"恢复学习":"暂停学习",20,112,()=>update("",b.paused?"resume":"pause"),false,103);
  At(header,"清空印象",135,112,()=>{
   if(MessageBox.Show(this,"清空这个角色的相处印象和互动统计？原有聊天记录、性格、兴趣和生活习惯不变。","清空相处印象",MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)==DialogResult.Yes)
    update("","reset");
  },false,102);
  var captions=new[]{"互动习惯","分享话题","打扰时机"};
  var items=all.Where(i=>bondTab==2?String.IsNullOrEmpty(i.positive):bondTab==1?
    new[]{"music","window","rest","observe"}.Contains(i.key):new[]{"pat","lift","sharing","company","banter"}.Contains(i.key)).ToArray();
  var card=Card("她是怎么了解你的",Math.Max(218,158+items.Length*76));
  for(int j=0;j<captions.Length;j++){
   int slot=j;
   At(card,captions[slot],20+j*117,48,()=>{bondTab=slot;Render();},bondTab==j,106);
  }
  Description(card,bondTab==0?"你明确说过的，比她自己的观察更重要。主动分享仍需单独开启。":
   bondTab==1?"这里只调整主动聊什么，不改变她自己喜欢的活动。":"同一时段多次没接话时放缓分享。不会因此降低亲近感。",89,30);
  if(items.Length==0)Description(card,"目前还没有需要减少打扰的时段。",144);
  int y=131;
  foreach(var row in items){
   var i=row;
   Place(card,TextLabel(i.title,10,true),20,y,90,28);
   var line=Place(card,TextLabel(i.summary,9,false),116,y,card.Width-399,28);
   line.Anchor=AnchorStyles.Top|AnchorStyles.Left|AnchorStyles.Right;
   var basis=Place(card,TextLabel(i.basis,9,false,Muted),116,y+29,card.Width-399,24);
   basis.Anchor=AnchorStyles.Top|AnchorStyles.Left|AnchorStyles.Right;
   if(!String.IsNullOrEmpty(i.positive)){
    var plus=At(card,i.positive,card.Width-264,y+5,()=>update(i.key,"more"),i.confirmed&&i.direction>0,78);
    var minus=At(card,i.negative,card.Width-180,y+5,()=>update(i.key,"less"),i.confirmed&&i.direction<0,78);
    plus.Anchor=minus.Anchor=AnchorStyles.Top|AnchorStyles.Right;
    plus.AccessibleName=i.title+" "+i.positive;minus.AccessibleName=i.title+" "+i.negative;
   }
   var del=At(card,"忘记",card.Width-96,y+5,()=>update(i.key,"forget"),false,74);
   del.Anchor=AnchorStyles.Top|AnchorStyles.Right;del.AccessibleName=i.title+" 忘记";
   del.Enabled=i.recorded;
   y+=76;
  }
  var note=Card("关于这些印象",112);
  Description(note,"保存在本机，每个角色单独记录。开启「使用相关记忆」后才会在模型对话中使用和学习。\n反复的触碰只算一次互动。未确认的观察会淡出，明确偏好保留到你修改或忘记。",44,60);
 }
 bool showHabits;
 int habitPage;
 Label lifeNeeds,lifeSituation,shareStatus,feelingText;
 void HabitPage(LifeView view){
  var all=view.habits??new HabitView[0];
  string owner=view.persona;
  Action<string,string> change=(key,mode)=>Send(new ControlRequest{action="life_habit",id=owner,text=key,extra=mode});
  var intro=Card("生活习惯",148);
  var pause=At(intro,view.habitsPaused?"继续学习":"暂停学习",intro.Width-130,13,
    ()=>change("",view.habitsPaused?"resume_all":"pause_all"),view.habitsPaused,106);
  pause.Anchor=AnchorStyles.Top|AnchorStyles.Right;
  lifeSituation=Strong(intro,"",48);
  Description(intro,view.habitsPaused?"已暂停学习和使用习惯。原有记录仍会随时间淡化，兴趣和用户偏好照常生效。":
   "同一时段、同一场景下，至少有 3 天做完这件事并感到满足，才会影响选择。\n同一天只算一次。最近 42 天以外的记录会淡出。",83,53);
  if(all.Length==0){
   var empty=Card("等她积累一些经历",127);
   Description(empty,"她自己完成一次合适的活动后，这里会显示当时的场景。\n可以在「能力与扩展」的授权应用里标记游戏。全屏静默仍然优先。",45,66);
   return;
  }
  const int perPage=4;
  int pages=(all.Length+perPage-1)/perPage;
  habitPage=Math.Max(0,Math.Min(habitPage,pages-1));
  var rows=all.Skip(habitPage*perPage).Take(perPage).ToArray();
  var card=Card("我的日常   ·   "+all.Count(h=>h.established&&!h.paused)+" 项已养成",64+rows.Length*78+(pages>1?50:0));
  int y=50;
  foreach(var entry in rows){
   var h=entry;
   string name=LifeTitle(h.kind);
   var title=Place(card,TextLabel(h.context+"    "+name,10,true),20,y,card.Width-216,27);
   title.Anchor=AnchorStyles.Left|AnchorStyles.Top|AnchorStyles.Right;
   var interest=view.interests.FirstOrDefault(b=>b.kind==h.kind);
   string stage=h.paused?"这条已暂停":view.habitsPaused?"学习已暂停":interest!=null&&interest.signal<0?"按你的偏好减少":
    h.established?"已养成":h.days>=3?"正在淡化":"正在形成";
   var info=Place(card,TextLabel(stage+"    ·    最近 42 天有 "+h.days+" 天",9,false,Muted),20,y+29,card.Width-216,25);
   info.Anchor=AnchorStyles.Left|AnchorStyles.Top|AnchorStyles.Right;
   var toggle=At(card,h.paused?"恢复":"暂停",card.Width-185,y+8,()=>change(h.id,h.paused?"resume":"pause"),false,75);
   var forget=At(card,"忘记",card.Width-99,y+8,()=>{
    if(MessageBox.Show(this,"忘记「"+h.context+" · "+name+"」的习惯记录？个人兴趣不会改变，今后可以重新养成。","忘记这条习惯",MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)==DialogResult.Yes)
      change(h.id,"forget");
   },false,75);
   toggle.Anchor=forget.Anchor=AnchorStyles.Right|AnchorStyles.Top;
   toggle.AccessibleName=h.context+name+toggle.Text;forget.AccessibleName=h.context+name+"忘记";
   y+=78;
  }
  if(pages>1){
   At(card,"上一页",20,y,()=>{habitPage--;Render();},false,85).Enabled=habitPage>0;
   Place(card,TextLabel((habitPage+1)+" / "+pages,9,false,Muted),124,y,61,31);
   At(card,"下一页",190,y,()=>{habitPage++;Render();},false,85).Enabled=habitPage+1<pages;
  }
 }
 Label planningStatus;
 void IdeaPanel(LifeView view){
  if(String.IsNullOrEmpty(state.ideaStatus))return;
  var prefs=state.settings;
  var v=view.idea;
  bool has=v!=null&&!String.IsNullOrEmpty(v.id),open=has&&v.phase!="closed";
  var panel=Card("接下来的打算",has?282:184);
  Action<string,bool> edit=(key,value)=>Send(new ControlRequest{action="life_idea",id=view.persona,flag=value,extra=key,text=has?v.id:null});
  var allow=Toggle(panel,"组合活动",prefs.disableIdeas==false,panel.Width-135,13,115);
  allow.Anchor=AnchorStyles.Right|AnchorStyles.Top;
  allow.CheckedChanged+=(s,e)=>edit("enabled",allow.Checked);
  var cloud=Toggle(panel,"让 DeepSeek 帮忙规划",prefs.modelIdeas,20,47,213);
  cloud.Enabled=!prefs.disableIdeas;
  cloud.CheckedChanged+=(s,e)=>edit("cloud",cloud.Checked);
  Description(panel,"开启模型规划后，会发送性格、心情、活动摘要和可选活动。每天至多 3 次，间隔至少 45 分钟。\n只安排桌面动作，不会自动发消息或打开应用。主动分享单独设置。",87,52);
  planningStatus=Description(panel,state.ideaStatus,145,26);
  if(!has)return;
  var title=Strong(panel,(open?"正在考虑  ·  ":"上次  ·  ")+v.title+"     "+v.done+" / "+v.total,175);
  if(v.phase=="planning")title.Text="正在选择活动…";
  else if(open)title.Text="现在  ·  "+v.title+"     "+v.done+" / "+v.total;
  title.Width=panel.Width-160;
  if(open){
   var drop=At(panel,"先放下",panel.Width-130,175,()=>edit("drop",false),false,105);
   drop.Anchor=AnchorStyles.Right|AnchorStyles.Top;
  }
  Description(panel,v.origin+"   ·   "+v.trigger+"      "+v.route,211,26);
  Description(panel,(open?v.progress:v.result)+(String.IsNullOrEmpty(v.adjustment)||v.phase=="replan"?"":"    ·    "+v.adjustment),241,28);
 }
 void RefreshNeeds(){
  var v=state.lifeView;
  if(page!=MemoryPage||memoryTab!=2||lifeNeeds==null||lifeNeeds.IsDisposed||v==null)return;
  if(feelingText!=null&&!feelingText.IsDisposed)
   feelingText.Text=v.affect==null?"":"心情   ·   "+v.affect.feeling;
  if(planningStatus!=null&&!planningStatus.IsDisposed)planningStatus.Text=state.ideaStatus;
  if(shareStatus!=null&&!shareStatus.IsDisposed)shareStatus.Text=state.lifeShareStatus;
  if(lifeSituation!=null&&!lifeSituation.IsDisposed)
   lifeSituation.Text="当前场景   ·   "+v.situation;
  lifeNeeds.Text=String.Format("精力  {0:P0}         好奇心  {1:P0}         无聊程度  {2:P0}",v.energy,v.curiosity,v.boredom);
 }
 void ReflectionPanel(LifeView view){
  if(!view.supportsReflection)return;
  var prefs=state.settings;
  bool ready=!prefs.disableDiary&&!prefs.disableAttention&&!prefs.disableInquiry;
  var v=ready&&!prefs.disableReflection?view.reflection:null;
  bool has=v!=null&&!String.IsNullOrEmpty(v.id);
  var card=Card("心里惦着的事",has?238:106);
  var toggle=Toggle(card,"持续思考",!prefs.disableReflection,card.Width-148,12,132);
  toggle.Anchor=AnchorStyles.Top|AnchorStyles.Right;
  toggle.Enabled=ready;
  toggle.CheckedChanged+=(_,__)=>Send(new ControlRequest{action="life_reflection",id=view.persona,flag=toggle.Checked});
  if(!has){
   Description(card,!ready?"请先开启生活手记、环境注意力和自主好奇。":prefs.disableReflection?"已暂停。":"没试明白的事，她会留到空闲时再想。允许手记使用 DeepSeek 时，偶尔会在这里写一句随笔。",47,52);return;
  }
  Strong(card,v.question,45);
  Description(card,v.earlier,78,38);
  Description(card,v.update,120,48);
  var note=Description(card,String.IsNullOrEmpty(v.note)?"只在这里记录，不会弹出对话。":"「"+v.note+"」",174,53);
  note.Width=card.Width-170;
  AtRight(card,"放下这件事",142,177,()=>Send(new ControlRequest{action="life_reflection",id=view.persona,extra="dismiss",text=v.id}),false,120);
 }
 void InquiryPanel(LifeView view){
  if(!view.supportsInquiry)return;
  var prefs=state.settings;
  bool ready=!prefs.disableDiary&&!prefs.disableAttention;
  var v=ready&&!prefs.disableInquiry?view.inquiry:null;
  bool visible=v!=null&&!String.IsNullOrEmpty(v.id);
  var card=Card("她在好奇什么",visible?177:102);
  var toggle=Toggle(card,"自主好奇",!prefs.disableInquiry,card.Width-148,12,132);
  toggle.Anchor=AnchorStyles.Top|AnchorStyles.Right;
  toggle.Enabled=ready;
  toggle.CheckedChanged+=(_,__)=>Send(new ControlRequest{action="life_inquiry",id=view.persona,flag=toggle.Checked});
  if(!visible){
   Description(card,!ready?"开启环境注意力和生活手记后，她能把眼前的变化和自己的经历联系起来。":
    prefs.disableInquiry?"已暂停。原有的兴趣、心愿和日常活动不受影响。":"等遇到让她想起过去经历的变化，她可能会自己试一试。",48,46);return;
  }
  Strong(card,v.question,46);
  Description(card,v.trigger+"   ·   "+v.basis,82,47);
  string label=v.phase=="supported"?"有收获":v.phase=="weak"?"感受一般":v.phase=="closed"?"已放下":
   v.phase=="active"?"尝试中":"想试试";
  Description(card,label+"   ·   "+v.outcome,133,36);
 }
 void AttentionPanel(LifeView view){
  if(!view.supportsAttention)return;
  var a=view.attention;
  bool enabled=!state.settings.disableAttention;
  var card=Card("此刻的注意力",enabled&&a!=null?151:98);
  var toggle=Toggle(card,"环境注意力",enabled,card.Width-148,12,132);
  toggle.Anchor=AnchorStyles.Top|AnchorStyles.Right;
  toggle.CheckedChanged+=(_,__)=>Send(new ControlRequest{action="life_attention",id=view.persona,flag=toggle.Checked});
  if(!enabled||a==null){
   Description(card,enabled?"等下一次环境感知…":"已恢复普通视线跟随。电脑感知权限仍在「能力与扩展」管理。",49,40);return;
  }
  Strong(card,a.title+"    ·    "+a.scene+(a.hush?"    ·    暂缓主动分享":""),46);
  Description(card,a.reason,79);
  var history=new[]{a.recent==a.title?null:a.recent,a.change,a.previousScene}.Where(x=>!String.IsNullOrEmpty(x)).Distinct().ToArray();
  Description(card,history.Length==0?"只根据已允许的信号判断，不读取屏幕内容。":"刚才留意到    "+String.Join("   /   ",history),109,36);
 }
 void WishPanel(LifeView view){
  if(!view.supportsWishes)return;
  var w=view.wish;
  bool enabled=!state.settings.disableWishes&&!state.settings.disableDiary;
  bool visible=enabled&&w!=null&&!String.IsNullOrEmpty(w.id);
  bool open=visible&&w.phase!="done"&&w.phase!="closed";
  var card=Card("她的小心愿",visible?169:109);
  var toggle=Toggle(card,"自主心愿",!state.settings.disableWishes,card.Width-136,12,115);
  toggle.Anchor=AnchorStyles.Top|AnchorStyles.Right;
  toggle.Enabled=!state.settings.disableDiary;
  toggle.CheckedChanged+=(_,__)=>Send(new ControlRequest{action="life_wish",id=view.persona,extra="enabled",flag=toggle.Checked});
  if(!visible){
   Description(card,state.settings.disableDiary?"手记已暂停。恢复记录后才能根据经历产生心愿。":!enabled?"已关闭，不影响平时的自主活动。":"她会从慢慢养成的爱好里选一件想做的事，等合适的机会再行动。",49,53);
   return;
  }
  Strong(card,w.title,47);
  Description(card,w.why+"    ·    有收获的日子 "+w.days+" 天",80,37);
  string status=w.phase=="done"?"已实现":w.phase=="closed"?"已放下":w.phase=="active"?"进行中":"等待机会";
  var note=Description(card,status+"    ·    "+w.detail,122,37);
  if(open){
   note.Width=card.Width-180;
   AtRight(card,"这次先算了",143,123,()=>Send(new ControlRequest{action="life_wish",id=view.persona,extra="drop",text=w.id}),false,121);
  }
 }

 void LifePage(){
  var view=state.lifeView;
  bool hasGoal=view!=null&&view.goal!=null&&!String.IsNullOrEmpty(view.goal.id);
  bool hasFeeling=view!=null&&view.affect!=null&&!String.IsNullOrEmpty(view.affect.feeling);
  var hero=Card("她的生活",(hasGoal?183:128)+(hasFeeling?32:0),true);
  if(view==null||view.interests==null||view.interests.Length!=6){
   Description(hero,"正在等核心同步生活记录。若持续空白，请确认当前核心支持自主生活并已启用。",48,50);return;
  }
  var top=view.interests.Where(b=>b.completed>=2&&b.preference>.05f).OrderByDescending(b=>b.preference).FirstOrDefault();
  if(hasGoal){
   var g=view.goal;
   Strong(hero,(g.phase=="closed"?"刚才   ·   ":"此刻   ·   ")+g.title,42);
   Description(hero,g.why+"   ·   "+g.detail,120,51);
  }else Strong(hero,String.IsNullOrEmpty(view.current)?"她正等着下一件感兴趣的事":"此刻 · "+LifeTitle(view.current),42);
  if(hasFeeling)feelingText=Description(hero,"",hasGoal?177:117,28);
  lifeNeeds=Description(hero,"",81);RefreshNeeds();
  var badge=view.status=="restored"||view.status=="saved"?"本机已保存":view.status=="session"?"仅本次有效":"保存异常，请检查本机档案";
  var saved=Place(hero,TextLabel(badge,9,false,Muted),hero.Width-225,14,200,26);
  saved.TextAlign=ContentAlignment.MiddleRight;saved.Anchor=AnchorStyles.Right|AnchorStyles.Top;
  if(!string.IsNullOrEmpty(view.situation)){
   var switcher=At(hero,showHabits?"查看兴趣":"生活习惯",hero.Width-143,76,()=>{showBond=false;showHabits=!showHabits;habitPage=0;stack.AutoScrollPosition=Point.Empty;Render();},false,120);
   switcher.Anchor=AnchorStyles.Right|AnchorStyles.Top;switcher.BringToFront();
   lifeNeeds.Width=hero.Width-190;
   if(showHabits){HabitPage(view);RefreshNeeds();return;}
  }
  if(view.bond!=null&&view.bond.items!=null&&view.bond.items.Length>0){BondPanel(view);if(showBond)return;}
  AttentionPanel(view);
  ReflectionPanel(view);
  InquiryPanel(view);
  WishPanel(view);
  IdeaPanel(view);
  if(!String.IsNullOrEmpty(state.lifeShareStatus)){
   var panel=Card("偶尔聊聊自己的事",view.supportsTopics?225:140);
   var allow=Toggle(panel,"主动分享",state.settings.shareLife,panel.Width-135,12,117);
   allow.Anchor=AnchorStyles.Right|AnchorStyles.Top;
   allow.CheckedChanged+=(s,e)=>Send(new ControlRequest{action="life_sharing",id=view.persona,flag=allow.Checked});
   Description(panel,"DeepSeek 会根据性格、兴趣和刚完成的体验生成分享，复盘时可带上前后感受。\n每天最多两次，至少间隔一小时。没接话就不再主动开口。",44,56);
   shareStatus=Description(panel,state.lifeShareStatus,101,28);
   if(view.supportsTopics){
    Strong(panel,"从她的兴趣聊起",135).Width=panel.Width-175;
    var ask=Toggle(panel,"偶尔问我",!state.settings.disableTopicQuestions,panel.Width-135,135,117);
    ask.Anchor=AnchorStyles.Right|AnchorStyles.Top;
    ask.Enabled=allow.Checked;
    allow.CheckedChanged+=(s,e)=>ask.Enabled=allow.Checked;
    ask.CheckedChanged+=(s,e)=>Send(new ControlRequest{action="life_questions",id=view.persona,flag=ask.Checked});
    Description(panel,"从生活和聊天中找话题，每天最多一问。保存对话时可记下日常兴趣词。\n需要开启手记的模型使用权限、环境注意力、自主好奇和相处学习。",166,48);
   }
  }
  var card=Card(top==null?"正在了解自己的喜好":"最近偏爱 · "+LifeTitle(top.kind),410);
  Description(card,"绿色是她从体验中积累的兴趣。右侧是你的偏好，再点一次可撤销。",44,26);
  int y=83;
  foreach(var b in view.interests){
   var row=b;var owner=view.persona;
   Place(card,TextLabel(LifeTitle(b.kind),10,true),20,y,100,31);
   var meter=Place(card,new Panel{BackColor=Color.FromArgb(244,229,206)},132,y+12,card.Width-462,9);
   meter.Anchor=AnchorStyles.Left|AnchorStyles.Right|AnchorStyles.Top;
   meter.Paint+=(s,e)=>{
    int w=(int)(meter.Width*Math.Max(0,Math.Min(1,row.preference)));
    if(w>0)using(var fill=new SolidBrush(Color.FromArgb(46,127,107)))e.Graphics.FillRectangle(fill,0,0,w,meter.Height);
   };
   var count=Place(card,TextLabel(b.kind==view.current?"进行中":b.completed==0?"暂无记录":"完成 "+b.completed+" 次",9,false,Muted),card.Width-308,y,112,31);
   count.Anchor=AnchorStyles.Top|AnchorStyles.Right;
   foreach(int n in new[]{1,-1}){
    bool chosen=b.signal==n;
    string vote=chosen?"clear":n==1?"more":"less";
    var button=At(card,n==1?"多一点":"少一点",card.Width-(n==1?195:103),y,
     ()=>Send(new ControlRequest{action="life_signal",id=owner,text=row.kind,extra=vote}),chosen,82);
    button.Anchor=AnchorStyles.Right|AnchorStyles.Top;
    button.AccessibleName=LifeTitle(b.kind)+(chosen?"撤销":"")+button.Text;
   }
   y+=52;
  }
  var events=view.recent??new string[0];
  var history=Card("最近的变化",events.Length==0?109:65+events.Length*32);
  if(events.Length==0)Description(history,"等她自己做完一件事，这里会记下这次体验带来的变化。",46,42);
  for(int i=0;i<events.Length;i++)Description(history,events[i],46+i*32,28);
 }
}
