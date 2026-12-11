using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using Mori;

internal sealed partial class ManagerForm {
 int aiTab;

 async void ModelUsagePage(){
  var summary=Card("算力概览",157,true);
  var today=Strong(summary,"正在读取用量…",50);
  var month=Description(summary,"",85);
  var note=Description(summary,"",115,28);
  var refresh=At(summary,"刷新",summary.Width-105,15,()=>{},false,85);
  refresh.Anchor=AnchorStyles.Top|AnchorStyles.Right;

  var trend=Card("近 7 天用量",276);
  var legend=Place(trend,TextLabel("输入与输出合计 · Token",9,false,Muted),trend.Width-192,23,172,22);
  legend.TextAlign=ContentAlignment.MiddleRight;
  legend.Anchor=AnchorStyles.Top|AnchorStyles.Right;
  var chart=Place(trend,new UsageTrend{BackColor=Paper,AccessibleName="近七天已确认 Token 折线图"},20,50,trend.Width-40,200);
  chart.Anchor=AnchorStyles.Top|AnchorStyles.Left|AnchorStyles.Right;

  Func<Task> load=async ()=>{
   refresh.Enabled=false;
   var data=await ExtensionRequest<ModelUsageView>(new ControlRequest{action="model_usage"});
   if(summary.IsDisposed)return;
   refresh.Enabled=true;
   if(data==null){note.Text="暂时无法读取用量，请刷新重试。";return;}
   var rows=data.groups??new ModelUsageGroup[0];
   var day=DateTime.Today;
   var monthStart=UsageDay(new DateTime(day.Year,day.Month,1));
   var todayRows=rows.Where(row=>row.day==UsageDay(day)).ToArray();
   var monthRows=rows.Where(row=>string.CompareOrdinal(row.day,monthStart)>=0).ToArray();
   today.Text="今天已确认 "+ConfirmedTokens(todayRows).ToString("N0")+" Token";
   month.Text="本月已确认 "+ConfirmedTokens(monthRows).ToString("N0")+" Token";
   int unknown=monthRows.Sum(row=>row.unknown);
   note.Text=!string.IsNullOrWhiteSpace(data.error)?data.error:unknown>0?"本月另有 "+unknown+" 次请求用量未知。":"";
   var dates=Enumerable.Range(0,7).Select(i=>day.AddDays(i-6)).ToArray();
   chart.SetDays(dates,dates.Select(date=>ConfirmedTokens(rows.Where(row=>row.day==UsageDay(date)))).ToArray(),
    rows.Any(row=>string.CompareOrdinal(row.day,UsageDay(dates[0]))>=0&&row.requests>row.unknown));
  };
  refresh.Click+=async (_,__)=>await load();
  await load();
 }

 static string UsageDay(DateTime value){return value.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture);}
 static long ConfirmedTokens(System.Collections.Generic.IEnumerable<ModelUsageGroup> rows){
  return rows.Sum(row=>row.input+row.output);
 }

 sealed class UsageTrend : Control {
  DateTime[] dates;
  long[] totals;
  bool hasKnown;
  public UsageTrend(){
   SetStyle(ControlStyles.OptimizedDoubleBuffer|ControlStyles.AllPaintingInWmPaint|ControlStyles.ResizeRedraw,true);
   Font=Face(9);
  }
  public void SetDays(DateTime[] days,long[] values,bool known){
   dates=days;totals=values;hasKnown=known;Invalidate();
  }
  protected override void OnPaint(PaintEventArgs e){
   base.OnPaint(e);
   if(Width<180||Height<90)return;
   if(dates==null||!hasKnown){
    TextRenderer.DrawText(e.Graphics,dates==null?"正在读取…":"近 7 天暂无已确认用量",Font,ClientRectangle,Muted,
     TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter);
    return;
   }
   var g=e.Graphics;
   g.SmoothingMode=SmoothingMode.AntiAlias;
   var plot=Rectangle.FromLTRB(58,12,Width-19,Height-30);
   double max=Math.Max(4d,totals.Max()),raw=max/4d;
   double order=Math.Pow(10,Math.Floor(Math.Log10(raw)));
   double scale=raw/order;
   double step=order*(scale<=1?1:scale<=2?2:scale<=5?5:10);
   double top=step*4;
   var points=new PointF[dates.Length];
   using(var grid=new Pen(Line))
   using(var stroke=new Pen(Color.FromArgb(36,112,81),2.5f))
   using(var shade=new SolidBrush(Color.FromArgb(108,Mint)))
   using(var dot=new SolidBrush(Color.FromArgb(36,112,81)))
   using(var captions=new SolidBrush(Muted))
   using(var centered=new StringFormat{Alignment=StringAlignment.Center}){
    for(int i=0;i<=4;i++){
     float y=plot.Bottom-plot.Height*i/4f;
     g.DrawLine(grid,plot.Left,y,plot.Right,y);
     g.DrawString(AxisNumber(i*step),Font,captions,0,y-Font.Height/2f);
    }
    for(int i=0;i<dates.Length;i++){
     float x=plot.Left+plot.Width*i/(dates.Length-1f);
     points[i]=new PointF(x,plot.Bottom-(float)(totals[i]/top*plot.Height));
     g.DrawString(dates[i].ToString("M/d",CultureInfo.InvariantCulture),Font,captions,x,plot.Bottom+9,centered);
    }
    var fill=points.Concat(new[]{new PointF(plot.Right,plot.Bottom),new PointF(plot.Left,plot.Bottom)}).ToArray();
    g.FillPolygon(shade,fill);
    g.DrawLines(stroke,points);
    foreach(var point in points)g.FillEllipse(dot,point.X-3,point.Y-3,6,6);
   }
  }
  static string AxisNumber(double value){
   if(value>=1000000)return (value/1000000).ToString("0.#")+"M";
   if(value>=1000)return (value/1000).ToString("0.#")+"k";
   return value.ToString("0");
  }
 }
}
