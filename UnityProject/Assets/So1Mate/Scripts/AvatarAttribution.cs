using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Newtonsoft.Json.Linq;

namespace Mori {
 internal static class AvatarAttribution {
  public static AvatarNotes BuiltIn()=>new AvatarNotes{
   role="Vivi 喜欢烘焙，性格直率，喜欢看大家品尝点心时的表情。",
   design="模型制作 pixiv Inc.／VRoid Project\n角色 Vivi（ビビ），β Ver AvatarSample_2\n授权 CC0 1.0\nhttps://vroid.pixiv.help/hc/en-us/articles/360014900273"
  };

  internal static AvatarNotes Vivi()=>new AvatarNotes{
   role="Vivi 喜欢烘焙，性格直率，喜欢看大家品尝点心时的表情。",
   design="模型制作 pixiv Inc.／VRoid Project\n角色 Vivi（ビビ），β Ver AvatarSample_2\n授权 CC0 1.0\nhttps://vroid.pixiv.help/hc/en-us/articles/360014900273"
  };

  public static string ReadDesign(string path) {
   try {
    using var reader=new BinaryReader(File.OpenRead(path));
    // VRM metadata lives in the first GLB chunk. Skip mesh and texture data.
    if(reader.BaseStream.Length<20||reader.ReadUInt32()!=0x46546C67||reader.ReadUInt32()!=2)return "";
    reader.ReadUInt32();
    int length=reader.ReadInt32();
    if(reader.ReadUInt32()!=0x4E4F534A||length<2||length>8*1024*1024||length>reader.BaseStream.Length-20)return "";
    var extensions=JObject.Parse(Encoding.UTF8.GetString(reader.ReadBytes(length)).TrimEnd('\0'))["extensions"] as JObject;
    var modern=(extensions?["VRMC_vrm"] as JObject)?["meta"] as JObject;
    var legacy=(extensions?["VRM"] as JObject)?["meta"] as JObject;
    var meta=modern??legacy;
    if(meta==null)return "";
    var entries=new List<string>();
    Append(entries,"模型制作 ",meta[modern!=null?"authors":"author"]);
    Append(entries,"来源／参考 ",meta[modern!=null?"references":"reference"]);
    Append(entries,"许可说明 ",meta["otherLicenseUrl"]);
    var license=legacy?["licenseName"];
    if(modern==null&&license?.Type==JTokenType.String&&!string.Equals((string)license,"Other",StringComparison.OrdinalIgnoreCase))
     Append(entries,"许可标注 ",license);
    return string.Join("\n",entries);
   } catch(Exception error)when(error is IOException or UnauthorizedAccessException or Newtonsoft.Json.JsonException or ArgumentException){
    return "";
   }
  }

  static void Append(List<string> entries,string label,JToken value){
   var parts=value is JArray array?array.AsEnumerable():new[]{value};
   var text=string.Join("、",parts.Where(part=>part?.Type==JTokenType.String).Select(part=>((string)part).Trim())
    .Where(part=>part.Length>0).Distinct());
   if(text.Length==0)return;
   int available=AvatarNotes.MaxLength-label.Length-entries.Sum(entry=>entry.Length+1);
   if(available<=0)return;
   if(text.Length>available)text=text.Substring(0,char.IsHighSurrogate(text[available-1])?available-1:available);
   if(text.Length>0)entries.Add(label+text);
  }
 }
}
