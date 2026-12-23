using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;

// System totals, never attributed to the pet. Only the open performance
// page polls. No processes, external commands or telemetry uploads.
internal sealed partial class ManagerForm {
 ResourceMeter loadPanel;
 Label hardwareName,voiceLoad;
 bool samplingHardware;
 DateTime nextHardware;
 readonly MachineLoad monitor=new MachineLoad();
 async void SampleHardware(){
  var view=loadPanel;
  if(view==null||view.IsDisposed||samplingHardware||WindowState==FormWindowState.Minimized||
     DateTime.UtcNow<nextHardware)return;
  samplingHardware=true;
  try{
   var sample=await Task.Run(()=>monitor.Read());
   if(IsDisposed||loadPanel!=view||view.IsDisposed)return;
   hardwareName.Text=sample.adapter;
   view.ShowSample(sample);
   nextHardware=DateTime.UtcNow.AddMilliseconds(850);
  }finally{samplingHardware=false;}
 }
 sealed class ResourceMeter:Control {
  MachineLoad.Sample value=new MachineLoad.Sample();
  readonly Font textFont=Face(10,true);
  public ResourceMeter(){
   DoubleBuffered=true;TabStop=false;BackColor=Paper;AccessibleRole=AccessibleRole.StaticText;
   ResizeRedraw=true;
  }
  protected override void Dispose(bool disposing){if(disposing)textFont.Dispose();base.Dispose(disposing);}
  public void ShowSample(MachineLoad.Sample s){
   value=s;AccessibleName=string.Join("，",Labels(s));Invalidate();
  }
  static string Percent(int v){return v<0?"—":v+"%";}
  static string[] Labels(MachineLoad.Sample s){
   return new[]{"CPU  "+Percent(s.cpu),"GPU  "+Percent(s.gpu),
    "显存  "+(s.total==0?"—":string.Format("{0:0.0} / {1:0.#} GB",s.used/1073741824.0,s.total/1073741824.0))};
  }
  protected override void OnPaint(PaintEventArgs e){
   base.OnPaint(e);
   var labels=Labels(value);
   int w=(Width-48)/3;
   if(w<1)return;
   for(int i=0;i<3;i++){
    int x=i*(w+24);
    double percent=i==0?value.cpu:i==1?value.gpu:value.total>0?100.0*value.used/value.total:-1;
    TextRenderer.DrawText(e.Graphics,labels[i],textFont,new Rectangle(x,0,w,26),Ink,PaintedText);
    using(var bg=new SolidBrush(Tint))e.Graphics.FillRectangle(bg,x,34,w,7);
    if(percent>0)using(var fill=new SolidBrush(percent>=90?Coral:i==1?Color.FromArgb(50,134,110):i==0?Color.FromArgb(214,139,46):Color.FromArgb(81,128,162)))
     e.Graphics.FillRectangle(fill,x,34,Math.Max(1,(int)(w*Math.Min(percent,100)/100)),7);
   }
  }
 }
}

internal sealed class MachineLoad {
 internal sealed class Sample {
  internal int cpu=-1,gpu=-1;
  internal ulong total,used;
  internal string adapter="整机占用  ·  暂无 NVIDIA 显卡数据";
 }
 [StructLayout(LayoutKind.Sequential)] struct Util{internal uint gpu,memory;}
 [StructLayout(LayoutKind.Sequential)] struct Memory{internal ulong total,free,used;}
 [DllImport("kernel32.dll")] static extern bool GetSystemTimes(out long idle,out long kernel,out long user);
 // NVML is optional. Restrict loading to System32: never load a DLL from
 // a download folder, the current directory or a user-controlled PATH.
 const string Lib="nvml.dll";
 [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
 [DllImport(Lib,CallingConvention=CallingConvention.Cdecl)] static extern int nvmlInit_v2();
 [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
 [DllImport(Lib,CallingConvention=CallingConvention.Cdecl)] static extern int nvmlShutdown();
 [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
 [DllImport(Lib,CallingConvention=CallingConvention.Cdecl)] static extern int nvmlDeviceGetHandleByIndex_v2(uint index,out IntPtr device);
 [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
 [DllImport(Lib,CallingConvention=CallingConvention.Cdecl)] static extern int nvmlDeviceGetName(IntPtr device,StringBuilder name,uint length);
 [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
 [DllImport(Lib,CallingConvention=CallingConvention.Cdecl)] static extern int nvmlDeviceGetUtilizationRates(IntPtr device,out Util utilization);
 [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
 [DllImport(Lib,CallingConvention=CallingConvention.Cdecl)] static extern int nvmlDeviceGetMemoryInfo(IntPtr device,out Memory memory);
 long idle,total;
 bool ready,unavailable;
 internal Sample Read(){
  var sample=new Sample();
  long i,k,u;
  if(GetSystemTimes(out i,out k,out u)){
   long elapsed=k+u-total;
   if(total!=0&&elapsed>0&&i>=idle)sample.cpu=(int)Math.Round(100.0*Math.Max(0,elapsed-(i-idle))/elapsed);
   idle=i;total=k+u;
  }
  if(unavailable)return sample;
  try{
   if(!ready){
    if(nvmlInit_v2()!=0){unavailable=true;return sample;}
    ready=true;
    AppDomain.CurrentDomain.ProcessExit+=delegate{try{nvmlShutdown();}catch(Exception){}};
   }
   IntPtr device;
   if(nvmlDeviceGetHandleByIndex_v2(0,out device)!=0)return sample;
   var name=new StringBuilder(128);
   sample.adapter="整机占用  ·  "+(nvmlDeviceGetName(device,name,128)==0?name.ToString():"NVIDIA GPU 0");
   Util load;
   if(nvmlDeviceGetUtilizationRates(device,out load)==0&&load.gpu<=100)sample.gpu=(int)load.gpu;
   Memory m;
   if(nvmlDeviceGetMemoryInfo(device,out m)==0&&m.total>0&&m.used<=m.total){sample.used=m.used;sample.total=m.total;}
  }catch(Exception){unavailable=true;}
  return sample;
 }
}
