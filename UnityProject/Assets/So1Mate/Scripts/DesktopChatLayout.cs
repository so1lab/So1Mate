using UnityEngine;

namespace Mori {
 internal static class DesktopChatLayout {
  public static Rect Input(Vector2 feet,float width,float height,float unit,bool editing,float editorHeight,
      float bodyClearance=0,float bodyHeight=0) {
   float margin=8*unit;
   float barWidth=Mathf.Min(width-2*margin,(editing?330:104)*unit);
   float barHeight=editing?Mathf.Min(height*.55f,Mathf.Max(88,editorHeight)*unit):34*unit;
   if(!editing&&feet.y+8*unit+barHeight<=height-margin){
    return new Rect(Mathf.Clamp(feet.x-barWidth/2,margin,width-margin-barWidth),feet.y+8*unit,barWidth,barHeight);
   }

   // Near the taskbar the space beneath the pet belongs to Windows.
   float gap=Mathf.Max((editing?92:48)*unit,bodyClearance);
   float right=feet.x+gap,left=feet.x-gap-barWidth;
   bool fitsRight=right+barWidth<=width-margin,fitsLeft=left>=margin;
   float bottom=Mathf.Min(feet.y+(editing?38:0)*unit,height-margin);
   if(!fitsRight&&!fitsLeft){
    float y=Mathf.Clamp(feet.y-Mathf.Max(bodyHeight,barHeight)-barHeight-8*unit,margin,height-margin-barHeight);
    return new Rect(Mathf.Clamp(feet.x-barWidth/2,margin,width-margin-barWidth),y,barWidth,barHeight);
   }
   return new Rect(fitsRight?right:left,Mathf.Clamp(bottom-barHeight,margin,height-margin-barHeight),barWidth,barHeight);
  }

  public static Rect Reply(Vector2 head,Rect input,float width,float height,float unit,float replyWidth,float replyHeight,float headClearance=0) {
   float margin=8*unit;
   float sizeX=Mathf.Min(width-2*margin,replyWidth*unit),sizeY=Mathf.Min(height-2*margin,replyHeight*unit);
   float clearance=Mathf.Max(58*unit,headClearance);
   float xLeft=head.x-clearance-sizeX,xRight=head.x+clearance;
   bool left=xLeft>=margin,right=xRight+sizeX<=width-margin;
   float x=left&&(!right||head.x>=width/2)?xLeft:right?xRight:head.x-sizeX/2;
   float y=left||right?head.y-18*unit:head.y-clearance-sizeY;
   var result=new Rect(Mathf.Clamp(x,margin,width-margin-sizeX),Mathf.Clamp(y,margin,height-margin-sizeY),sizeX,sizeY);
   if(result.Overlaps(input))result.y=Mathf.Clamp(input.yMin-sizeY-6*unit,margin,height-margin-sizeY);
   return result;
  }
 }
}
