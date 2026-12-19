using System;

namespace Mori {
 // Pixels are top-down BGRA. Match only against the approved reference, never
 // replace it with a prediction: a temporary occluder must not become the target.
 internal sealed class VisualTemplate {
  internal struct Hit { internal int x,y,cost; internal bool valid; }
  readonly int width,height,rx,ry;
  readonly int[] offsets,colors;
  readonly int threshold;
  int Distance(int a,int b){
   int r=Math.Abs(((a>>16)&255)-((b>>16)&255));
   int g=Math.Abs(((a>>8)&255)-((b>>8)&255));
   int blue=Math.Abs((a&255)-(b&255));
   return Math.Min(300,r+g+blue);
  }
  internal VisualTemplate(int[] pixels,int w,int h,int x,int y){
   width=w;height=h;
   rx=Math.Min(42,Math.Min(x,w-1-x));ry=Math.Min(30,Math.Min(y,h-1-y));
   if(rx<12||ry<10)throw new InvalidOperationException("目标太靠近蓝框边缘，请把它移到中间。");
   // Fixed stratified samples, centre first. Shuffle the remaining samples
   // with a coprime stride for early rejection of unrelated candidates.
   const int count=17*13;
   offsets=new int[count];colors=new int[count];
   int red=0,green=0,blue=0;
   for(int i=0;i<count;i++){
    int k=(count/2+73*i)%count;
    int dx=(k%17-8)*rx/8,dy=(k/17-6)*ry/6;
    offsets[i]=dy*w+dx;
    int c=colors[i]=pixels[(y+dy)*w+x+dx];
    red+=(c>>16)&255;green+=(c>>8)&255;blue+=c&255;
   }
   int avg=((red/count)<<16)|((green/count)<<8)|(blue/count),texture=0;
   foreach(int c in colors)texture+=Distance(c,avg);
   if(texture<count*17)throw new InvalidOperationException("这块太平了，指一下有轮廓或纹理的地方吧。");
   threshold=Math.Min(67,Math.Max(12,texture/count*52/100));
  }
  int Score(int[] pixels,int x,int y,int cutoff,int n){
   int at=y*width+x,score=0;
   for(int i=0;i<n;i++){
    score+=Distance(colors[i],pixels[at+offsets[i]]);
    if(score>=cutoff)return cutoff;
   }
   return score;
  }
  Hit Refine(int[] data,int x,int y,int radius){
   int n=colors.Length,best=(threshold+1)*n;
   var hit=new Hit{cost=int.MaxValue};
   for(int j=Math.Max(ry,y-radius);j<=Math.Min(height-1-ry,y+radius);j++)
    for(int i=Math.Max(rx,x-radius);i<=Math.Min(width-1-rx,x+radius);i++){
     int cost=Score(data,i,j,best,n);
     if(cost>=best)continue;
     best=cost;hit=new Hit{x=i,y=j,cost=cost/n,valid=true};
     if(best==0)return hit;
    }
   return hit;
  }
  internal Hit Find(int[] data,int guessX,int guessY){
   // Scan the whole authorised crop, including vertical jumps after a wheel event.
   // Keep separate minima to avoid switching to another copy of the same button.
   var shortlist=new Hit[6];
   for(int k=0;k<shortlist.Length;k++)shortlist[k].cost=int.MaxValue;
   const int n=33;
   int limit=(threshold+47)*n;
   for(int y=ry;y<height-ry;y+=5)
    for(int x=rx;x<width-rx;x+=5){
     int score=Score(data,x,y,limit,n);
     if(score>=limit)continue;
     int slot=0;
     for(int k=0;k<shortlist.Length;k++){
      var h=shortlist[k];
      if(h.valid&&Math.Abs(x-h.x)<20&&Math.Abs(y-h.y)<18){slot=k;break;}
      if(h.cost>shortlist[slot].cost)slot=k;
     }
     if(score>=shortlist[slot].cost)continue;
     shortlist[slot]=new Hit{x=x,y=y,cost=score,valid=true};
     int worst=0;
     for(int k=0;k<shortlist.Length;k++)worst=Math.Max(worst,shortlist[k].cost);
     limit=Math.Min(limit,worst);
    }
   Hit best=Refine(data,guessX,guessY,4);
   int runner=int.MaxValue;
   foreach(var candidate in shortlist){
    if(!candidate.valid)continue;
    var hit=Refine(data,candidate.x,candidate.y,5);
    // A wheel scroll usually keeps X fixed. Text strokes on the five-pixel
    // search grid can otherwise pull the estimate sideways by a character.
    if(Math.Abs(candidate.x-guessX)<=36){
     var scroll=Refine(data,guessX,candidate.y,5);
     if(scroll.cost<hit.cost)hit=scroll;
    }
    // Repeated stripes sometimes produce a nearby local minimum.
    // Search a wider neighbourhood only for a weak candidate.
    if(hit.valid&&hit.cost>threshold/2)hit=Refine(data,hit.x,hit.y,10);
    if(!hit.valid)continue;
    bool distinct=best.valid&&(Math.Abs(hit.x-best.x)>19||Math.Abs(hit.y-best.y)>16);
    if(hit.cost<best.cost){
     if(distinct)runner=Math.Min(runner,best.cost);
     best=hit;
    }else if(distinct)runner=Math.Min(runner,hit.cost);
   }
   if(best.valid&&runner<=best.cost+4)best.valid=false;
   return best;
  }
 }
}

