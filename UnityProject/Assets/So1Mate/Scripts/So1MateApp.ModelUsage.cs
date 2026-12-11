using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using UnityEngine;

namespace Mori {
 public sealed partial class So1MateApp {
  ModelUsageView ReadModelUsage(){
   var entries=new List<(DateTimeOffset time,ModelUsageEntry entry)>();
   bool skipped=false;
   var today=DateTime.Today;
   var beginning=new DateTime(today.Year,today.Month,1);
   if(today.AddDays(-6)<beginning)beginning=today.AddDays(-6);
   for(var month=new DateTime(beginning.Year,beginning.Month,1);month<=today;month=month.AddMonths(1)){
    var dir=Path.Combine(profileDirectory,"model-usage-v1",month.ToString("yyyy-MM",CultureInfo.InvariantCulture));
    try{
     if(!Directory.Exists(dir))continue;
     foreach(string path in Directory.EnumerateFiles(dir,"*.json")){
      try{
       if(!Guid.TryParseExact(Path.GetFileNameWithoutExtension(path),"N",out _))continue;
       using var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete);
       if(stream.Length>4096){skipped=true;continue;}
       using var reader=new StreamReader(stream);
       var entry=JsonUtility.FromJson<ModelUsageEntry>(reader.ReadToEnd());
       if(entry==null||!DateTimeOffset.TryParse(entry.at,CultureInfo.InvariantCulture,DateTimeStyles.None,out var timestamp)||
          string.IsNullOrEmpty(entry.model)||string.IsNullOrEmpty(entry.provider)){skipped=true;continue;}
       if(timestamp.LocalDateTime.Date>=beginning&&timestamp.LocalDateTime.Date<=today)entries.Add((timestamp,entry));
      }catch(Exception error)when(error is IOException or UnauthorizedAccessException or ArgumentException){skipped=true;}
     }
    }catch(Exception error)when(error is IOException or UnauthorizedAccessException){skipped=true;}
   }
   return new ModelUsageView{
    error=skipped?"部分本机用量记录暂时无法读取。":null,
    recent=entries.OrderByDescending(row=>row.time).Take(30).Select(row=>row.entry).ToArray(),
    groups=entries.GroupBy(row=>new{day=row.time.LocalDateTime.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture),
      row.entry.provider,row.entry.model,row.entry.kind}).Select(rows=>new ModelUsageGroup{
      day=rows.Key.day,provider=rows.Key.provider,model=rows.Key.model,kind=rows.Key.kind,requests=rows.Count(),
      unknown=rows.Count(row=>!row.entry.known),input=rows.Sum(row=>row.entry.known?(long)row.entry.input:0),
      output=rows.Sum(row=>row.entry.known?(long)row.entry.output:0)
    }).ToArray()
   };
  }
 }
}
