using System;
using System.Globalization;
using System.IO;
using System.Net;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

internal sealed class So1MateRelease {
 const string ApiUrl="https://api.github.com/repos/so1lab/So1Mate/releases?per_page=30";
 const string MirrorUrl="https://so1lab.com/api/so1mate/releases";
 const string ReleasePage="https://github.com/so1lab/So1Mate/releases/tag/";
 const string PackageName="So1Mate-Windows-x64.zip";
 const int MaxResponse=2*1024*1024;
 static readonly Regex StableTag=new Regex(@"^[vV]?([0-9]{1,9}\.[0-9]{1,9}\.[0-9]{1,9})\z",RegexOptions.CultureInvariant);

 internal readonly Version Number;
 internal readonly string Notes, DownloadPage;

 So1MateRelease(Version number,string tag,string notes) {
  Number=number;
  Notes=string.IsNullOrWhiteSpace(notes)?"这一版尚未填写更新说明。":notes.Trim();
  DownloadPage=ReleasePage+Uri.EscapeDataString(tag);
 }

 internal static So1MateRelease Check(out bool usedMirror) {
  ServicePointManager.SecurityProtocol|=SecurityProtocolType.Tls12;
  usedMirror=false;
  try {return Fetch(ApiUrl,false);}
  catch(WebException error) {
   using(var response=error.Response as HttpWebResponse) {
    int status=response==null?0:(int)response.StatusCode;
    if(status!=403&&status!=429)throw;
   }
  }
  var release=Fetch(MirrorUrl,true);
  usedMirror=true;
  return release;
 }

 static So1MateRelease Fetch(string url,bool mirror) {
  var request=(HttpWebRequest)WebRequest.Create(url);
  request.UserAgent="So1Mate-UpdateCheck";
  request.Accept="application/vnd.github+json";
  request.Timeout=10000;
  request.ReadWriteTimeout=5000;
  request.AllowAutoRedirect=false;
  using(var response=(HttpWebResponse)request.GetResponse())
  using(var reader=new StreamReader(response.GetResponseStream())) {
   if(response.StatusCode!=HttpStatusCode.OK)throw new InvalidDataException("Unexpected release response");
   if(mirror) {
    DateTimeOffset modified;
    if(!DateTimeOffset.TryParseExact(response.Headers[HttpResponseHeader.LastModified],"r",
        CultureInfo.InvariantCulture,DateTimeStyles.AssumeUniversal,out modified)||
       modified<DateTimeOffset.UtcNow.AddHours(-24))
     throw new InvalidDataException("Release mirror is stale");
   }
   var buffer=new char[MaxResponse+1];
   int count=reader.ReadBlock(buffer,0,buffer.Length);
   if(count>MaxResponse)throw new InvalidDataException("Release response too large");
   return Parse(new string(buffer,0,count));
  }
 }

 internal static Version StableVersion(string tag) {
  var match=StableTag.Match(tag??"");
  Version number;
  return match.Success&&Version.TryParse(match.Groups[1].Value,out number)?number:null;
 }

 internal static So1MateRelease Parse(string json) {
  var releases=new JavaScriptSerializer{MaxJsonLength=MaxResponse,RecursionLimit=32}.Deserialize<Release[]>(json);
  if(releases==null)throw new InvalidDataException("Missing release list");
  So1MateRelease latest=null;
  foreach(var release in releases) {
   if(release==null||release.draft||release.prerelease||release.assets==null)continue;
   var number=StableVersion(release.tag_name);
   if(number==null||(latest!=null&&number<=latest.Number))continue;
   if(Array.Exists(release.assets,asset=>asset!=null&&asset.name==PackageName&&asset.state=="uploaded"&&asset.size>0))
    latest=new So1MateRelease(number,release.tag_name,release.body);
  }
  return latest;
 }

 sealed class Release {
  public string tag_name {get;set;}
  public string body {get;set;}
  public bool draft {get;set;}
  public bool prerelease {get;set;}
  public Asset[] assets {get;set;}
 }
 sealed class Asset {
  public string name {get;set;}
  public string state {get;set;}
  public long size {get;set;}
 }
}
