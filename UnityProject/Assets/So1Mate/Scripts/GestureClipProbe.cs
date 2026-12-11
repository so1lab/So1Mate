using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Newtonsoft.Json.Linq;

namespace Mori {
 // The catalog probe checks the recorded motion envelope. It does not grant approval for arbitrary poses.
 internal sealed class GestureClipProbe {
  readonly Dictionary<string,(string revision,bool suitable)> cache=new();
  internal bool SupportsConversation(string path,float speed){
   try {
    var info=new FileInfo(path);
    if(!info.Exists)return false;
    string revision=info.Length+":"+info.LastWriteTimeUtc.Ticks+":"+speed;
    if(cache.TryGetValue(path,out var entry)&&entry.revision==revision)return entry.suitable;
    bool suitable=ReadEnvelope(path,speed);
    if(cache.Count>=512)cache.Clear();
    cache[path]=(revision,suitable);
    return suitable;
   }catch(Exception error)when(error is IOException or UnauthorizedAccessException or ArgumentException or
      InvalidOperationException or Newtonsoft.Json.JsonException or OverflowException){return false;}
  }

  static bool ReadEnvelope(string path,float speed){
   using var reader=new BinaryReader(File.OpenRead(path));
   if(reader.ReadUInt32()!=0x46546c67||reader.ReadUInt32()!=2||reader.ReadUInt32()!=reader.BaseStream.Length)return false;
   int size=reader.ReadInt32();
   if(size<=0||size>1024*1024||reader.ReadUInt32()!=0x4e4f534a)return false;
   var json=JObject.Parse(Encoding.UTF8.GetString(reader.ReadBytes(size)).TrimEnd('\0',' '));
   if(!(json["animations"] is JArray animations)||animations.Count!=1)return false;
   var animation=animations[0];
   var channels=animation["channels"] as JArray;
   var samplers=animation["samplers"] as JArray;
   var accessors=json["accessors"] as JArray;
   var views=json["bufferViews"] as JArray;
   var nodes=json["nodes"] as JArray;
   if(channels==null||channels.Count<4||samplers==null||accessors==null||views==null||nodes==null)return false;
   var hips=json["extensions"]?["VRMC_vrm_animation"]?["humanoid"]?["humanBones"]?["hips"]?["node"]?.Value<int>();
   if(!hips.HasValue||hips.Value<0||hips.Value>=nodes.Count)return false;
   double height=Math.Abs(nodes[hips.Value]["translation"]?[1]?.Value<double>()??0);
   if(height<.15||height>5)return false;
   uint binaryLength=reader.ReadUInt32();
   if(reader.ReadUInt32()!=0x004e4942)return false;
   long binary=reader.BaseStream.Position;
   if(binary+binaryLength>reader.BaseStream.Length)return false;
   float duration=0;
   int pelvisChannels=0;
   foreach(var channel in channels){
    int sample=channel["sampler"]?.Value<int>()??-1;
    if(sample<0||sample>=samplers.Count)return false;
    var sampler=samplers[sample];
    int time=sampler["input"]?.Value<int>()??-1;
    if(time<0||time>=accessors.Count)return false;
    float end=accessors[time]["max"]?[0]?.Value<float>()??float.NaN;
    if(float.IsInfinity(end)||float.IsNaN(end))return false;
    duration=Math.Max(end,duration);
    var target=channel["target"];
    if(target?["path"]?.Value<string>()!="translation")continue;
    if(target["node"]?.Value<int>()!=hips.Value||++pelvisChannels>1||
       sampler["interpolation"]?.Value<string>()=="CUBICSPLINE")return false;
    int output=sampler["output"]?.Value<int>()??-1;
    if(output<0||output>=accessors.Count||
       !CheckPelvis(reader,accessors[output],views,binary,binaryLength,height))return false;
   }
   return duration>=.3f&&duration/Math.Max(.4f,speed)<=5.4f;
  }

  static bool CheckPelvis(BinaryReader reader,JToken accessor,JArray views,long binary,uint binaryLength,double height){
   int slot=accessor["bufferView"]?.Value<int>()??-1;
   int count=accessor["count"]?.Value<int>()??0;
   if(slot<0||slot>=views.Count||count<1||count>1200||accessor["sparse"]!=null||
      accessor["type"]?.Value<string>()!="VEC3"||accessor["componentType"]?.Value<int>()!=5126)return false;
   var view=views[slot];
   if(view["buffer"]?.Value<int>()!=0)return false;
   int stride=view["byteStride"]?.Value<int>()??12;
   long start=(view["byteOffset"]?.Value<long>()??0)+(accessor["byteOffset"]?.Value<long>()??0);
   if(stride<12||start<0||start+(long)(count-1)*stride+12>binaryLength)return false;
   var low=new[]{float.PositiveInfinity,float.PositiveInfinity,float.PositiveInfinity};
   var high=new[]{float.NegativeInfinity,float.NegativeInfinity,float.NegativeInfinity};
   for(int i=0;i<count;i++){
    reader.BaseStream.Position=binary+start+(long)i*stride;
    for(int axis=0;axis<3;axis++){
     float value=reader.ReadSingle();
     if(float.IsInfinity(value)||float.IsNaN(value))return false;
     low[axis]=Math.Min(low[axis],value);high[axis]=Math.Max(high[axis],value);
    }
   }
   return high[0]-low[0]<=height*.23&&high[2]-low[2]<=height*.23&&high[1]-low[1]<=height*.30&&
      Math.Max(Math.Abs(low[1]-height),Math.Abs(high[1]-height))<=height*.40;
  }
 }
}
