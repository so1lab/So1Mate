using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using Newtonsoft.Json;
using UnityEngine;

namespace Mori {
 internal sealed partial class PetMemory {
  // The release owns the clip bytes. Profiles own names, permissions, playback options and references.
  sealed class Pack {
   public int schema;
   public string version;
   public Clip[] items;
   public string scenesHash;
   public Withdrawn[] withdrawn;
  }
  sealed class Withdrawn {
   public string id,sha256;
   public string[] aliases;
   public bool optional;
  }
  [Serializable] internal sealed class ActingCard {
   public string[] cues;
   public string family,edition;
   public int strength,millis,attack;
  }
  readonly Dictionary<string,ActingCard> actingCards=new(StringComparer.OrdinalIgnoreCase);
  internal ActingCard ActingFor(string id)=>id!=null&&actingCards.TryGetValue(id,out var card)?card:null;
  sealed class Clip {
   public ActingCard acting;
   public ActionProfile action;
   public string sha256,kind,section;
   public string[] aliases;
   public bool sharedJog,manualOnly;
   [JsonIgnore] public bool optional;
  }
  readonly Dictionary<string,string> bundledClips=new(StringComparer.OrdinalIgnoreCase);
  readonly Dictionary<string,ActionProfile> knownMotions=new(StringComparer.OrdinalIgnoreCase);
  static string Digest(Stream stream){
   using var sha=SHA256.Create();
   return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-","").ToLowerInvariant();
  }
  internal static string MotionHash(string path){
   using var file=File.OpenRead(path);
   return Digest(file);
  }
  internal ActionProfile KnownMotion(string hash)=>knownMotions.TryGetValue(hash,out var existing)?existing:null;

  internal void InstallMotionPack(string streaming){
   if(LoadNotice!=null)return;
   string root=Path.Combine(streaming,"So1MatePacks");
   var manifest=Path.Combine(root,"manifest.json");
   if(!File.Exists(manifest))return;
   byte[] raw=File.ReadAllBytes(manifest);
   string revision=Digest(new MemoryStream(raw));
   var pack=JsonConvert.DeserializeObject<Pack>(System.Text.Encoding.UTF8.GetString(raw).TrimStart('\uFEFF'));
   if(pack?.schema!=1||pack.items==null||pack.items.Length==0)throw new InvalidDataException("Invalid motion pack");
   // Only use the catalog shipped for this exact optional pack. A partial install
   // must never keep the base library from loading.
   var extraRoot=Path.GetFullPath(Path.Combine(streaming,"..","..","So1Mate-Scenes"));
   var extra=ReadScenes(pack,extraRoot);
   revision+=extra==null?":base":":scenes";
   bool upgrading=Value.motionPackRevision!=revision;
   var active=new List<Clip>(pack.items);
   if(extra!=null)active.AddRange(extra.items);
   var inactive=new Dictionary<string,Withdrawn>(StringComparer.OrdinalIgnoreCase);
   var retiredHashes=new Dictionary<string,Withdrawn>(StringComparer.OrdinalIgnoreCase);
   foreach(var item in pack.withdrawn??Array.Empty<Withdrawn>()){
    if(item.optional&&extra!=null)continue;
    inactive.Add(item.id,item);
    retiredHashes.Add(item.sha256,item);
    foreach(var alias in item.aliases??Array.Empty<string>())retiredHashes.Add(alias,item);
   }
   var keys=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
   var hashes=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
   var paths=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
   foreach(var clip in active){
    var action=clip?.action;
    if(!Guid.TryParseExact(action?.id,"N",out _)||!keys.Add(action.id)||inactive.ContainsKey(action.id)||string.IsNullOrEmpty(clip.sha256)||
       !hashes.Add(clip.sha256)||action.autonomous||!GestureMemory.Valid(action.chatMode)||
       clip.kind is not ("cc0" or "original")||clip.section is not ("daily" or "scene")||
       (clip.section=="scene"||clip.manualOnly)&&(action.localMotion||action.chatMode!=GestureChatMode.Request))
      throw new InvalidDataException("Invalid motion entry");
    string path=clip.sharedJog?Path.Combine(streaming,"So1MateMotions","VRMA_Focus_Jog.vrma"):Path.Combine(clip.optional?extraRoot:root,action.id+".vrma");
    if(!clip.optional&&(!File.Exists(path)||upgrading&&MotionHash(path)!=clip.sha256))throw new InvalidDataException("Missing or damaged motion "+action.id);
    paths.Add(action.id,path);
   }

   // Archive metadata only. Never delete local files or match user content by label.
   Value.shelvedMotions??=new List<ActionProfile>();
   bool changed=upgrading;
   var installed=new Dictionary<string,ActionProfile>(StringComparer.OrdinalIgnoreCase);
   var local=new Dictionary<string,ActionProfile>(StringComparer.OrdinalIgnoreCase);
   var byId=new Dictionary<string,ActionProfile>(StringComparer.OrdinalIgnoreCase);
   var localHashes=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
   bool scan=upgrading||Value.actions.FindAll(a=>!string.IsNullOrEmpty(a.packKey)).Count<keys.Count;
   foreach(var a in Value.actions.ToArray()){
    if(!Guid.TryParseExact(a.id,"N",out _))continue;
    byId[a.id]=a;
    var original=Path.Combine(directory,a.id+".vrma");
    string hash=null;
    if(scan&&File.Exists(original))localHashes[a.id]=hash=MotionHash(original);
    Withdrawn item=null;
    if(hash!=null)retiredHashes.TryGetValue(hash,out item);
    else if(!string.IsNullOrEmpty(a.packKey))inactive.TryGetValue(a.packKey,out item);
    if(item!=null){
     a.packKey=item.id;
     Value.shelvedMotions.Add(a);
     Value.actions.Remove(a);
     changed=true;
     continue;
    }
    // A file edited in place is a personal variation, not the retired clip.
    if(!string.IsNullOrEmpty(a.packKey)&&inactive.ContainsKey(a.packKey)){
     a.packKey=a.packKind=a.packSection=null;a.packUseNormalized=false;changed=true;
    }
    if(!string.IsNullOrEmpty(a.packKey))installed[a.packKey]=a;
    if(hash!=null)local[hash]=a;
   }
   foreach(var clip in active){
    string key=clip.action.id;
    var aliases=clip.aliases??Array.Empty<string>();
    if(!installed.TryGetValue(key,out var match)&&!local.TryGetValue(clip.sha256,out match)){
     foreach(var alias in aliases)if(local.TryGetValue(alias,out match))break;
    }
    if(match==null&&clip.optional){
     match=Value.shelvedMotions.Find(a=>a.packKey==key&&!byId.ContainsKey(a.id));
     if(match!=null){
      Value.shelvedMotions.Remove(match);
      Value.actions.Add(match);
      byId[match.id]=match;
      changed=true;
     }
    }
    if(match==null){
     match=clip.action;
     if(byId.ContainsKey(key)||File.Exists(Path.Combine(directory,key+".vrma")))match.id=Guid.NewGuid().ToString("N");
     Value.actions.Add(match);
     byId[match.id]=match;
     changed=true;
    }
    // Migrate once. Subsequent explicit edits survive both restarts and pack toggles.
    if(clip.manualOnly&&!Value.manualMotionDefaultsApplied){
     match.localMotion=false;match.localMotionConfigured=true;
     if(match.chatMode!=GestureChatMode.Off)match.chatMode=GestureChatMode.Request;
     match.chatModeCustomized=true;
     changed=true;
    }
    if(match.packKey!=key||match.packKind!=clip.kind||match.packSection!=clip.section){
     match.packKey=key;match.packKind=clip.kind;match.packSection=clip.section;
     changed=true;
    }
    var original=Path.Combine(directory,match.id+".vrma");
    if(scan&&File.Exists(original)){
     if(!localHashes.TryGetValue(match.id,out string hash))hash=MotionHash(original);
     if(Array.IndexOf(aliases,hash)>=0)match.packUseNormalized=true;
    }
    if(!File.Exists(original)||match.packUseNormalized)bundledClips[match.id]=paths[key];
    if(clip.acting!=null)actingCards[match.id]=clip.acting;
    knownMotions[clip.sha256]=match;
    foreach(var alias in aliases)knownMotions[alias]=match;
   }
   if(active.Exists(c=>c.manualOnly))Value.manualMotionDefaultsApplied=true;
   if(changed){
    Value.motionPackRevision=revision;
    Save();
   }
   Debug.Log($"Motion pack {pack.version} entries={pack.items.Length} optional={extra?.items.Length??0} profile={Value.actions.Count} refreshed={changed}");
  }

  internal bool ScenePackRejected {get;private set;}
  Pack ReadScenes(Pack main,string root){
   if(!Directory.Exists(root)||string.IsNullOrEmpty(main.scenesHash))return null;
   try{
    byte[] raw=File.ReadAllBytes(Path.Combine(root,"manifest.json"));
    if(Digest(new MemoryStream(raw))!=main.scenesHash)throw new InvalidDataException("Scene catalog mismatch");
    var pack=JsonConvert.DeserializeObject<Pack>(System.Text.Encoding.UTF8.GetString(raw).TrimStart('\uFEFF'));
    if(pack?.schema!=1||pack.items==null||pack.items.Length==0)throw new InvalidDataException("Empty scene pack");
    foreach(var clip in pack.items){
     if(!Guid.TryParseExact(clip?.action?.id,"N",out _)||clip.sharedJog||clip.section!="scene"||
        MotionHash(Path.Combine(root,clip.action.id+".vrma"))!=clip.sha256)
      throw new InvalidDataException("Invalid scene clip");
     clip.optional=true;
    }
    return pack;
   }catch(Exception e)when(e is IOException or UnauthorizedAccessException or InvalidDataException or JsonException){
    ScenePackRejected=true;
    Debug.LogWarning("Optional scene pack ignored: "+e.Message);
    return null;
   }
  }
 }
}
