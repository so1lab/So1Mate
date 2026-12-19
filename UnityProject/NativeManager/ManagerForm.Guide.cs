using System;
using System.Collections.Generic;
using System.Windows.Forms;
using Mori;

internal sealed partial class ManagerForm {
 readonly Dictionary<Control,string> guideControls=new Dictionary<Control,string>();
 int guideChange;
 string guideChanged;
 void MarkGuide(Control control,string id){
  guideControls[control]=id;
  control.Disposed+=(sender,e)=>guideControls.Remove(control);
  EventHandler changed=(sender,e)=>{guideChanged=id;guideChange++;};
  var choice=control as ComboBox;
  var number=control as NumericUpDown;
  if(choice!=null)choice.SelectionChangeCommitted+=changed;
  else if(number!=null)number.ValueChanged+=changed;
  else control.Click+=changed;
 }
 GuideWindow GuideLayout(){
  var widgets=new List<GuideWidget>();
  if(Visible&&WindowState!=FormWindowState.Minimized&&Enabled)
   foreach(var pair in guideControls){
    Control c=pair.Key;
    if(!c.IsDisposed&&c.IsHandleCreated&&c.Visible)
     widgets.Add(new GuideWidget{id=pair.Value,handle=c.Handle.ToInt64(),enabled=c.Enabled});
   }
  return new GuideWindow{root=Handle.ToInt64(),change=guideChange,changed=guideChanged,widgets=widgets.ToArray()};
 }
}
