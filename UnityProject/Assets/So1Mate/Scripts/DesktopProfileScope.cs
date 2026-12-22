using System;
using System.IO;

namespace Mori {
 // The release channel owns both its data directory and its single-instance name.
 // Never seed the release from a developer's profile, even on a first launch.
 internal sealed class DesktopProfileScope {
  const string MarkerFile="So1Mate.distribution";
  const string MarkerValue="so1mate-windows-v1";
  internal readonly string DirectoryPath,InstanceName,Channel;
  internal readonly bool RestoreOldAffinity;

  static bool HasMarker(string folder){
   try{
    using var stream=File.OpenRead(Path.Combine(folder,MarkerFile));
    if(stream.Length>128)throw new InvalidDataException("Invalid distribution marker size.");
    using var reader=new StreamReader(stream);
    if(reader.ReadToEnd().Trim()!=MarkerValue)throw new InvalidDataException("Unrecognized distribution marker.");
    return true;
   }catch(FileNotFoundException){return false;}
   catch(DirectoryNotFoundException){return false;}
  }

  static bool HasProfile(string path,string folder)=>File.Exists(Path.Combine(path,folder,"pet-profile.json"));

  internal DesktopProfileScope(string applicationFolder,string streamingAssets,bool legacyVivi,
    string productRoot,bool test,bool directTestScope){
   // The identical copy in StreamingAssets covers extracting only the player data and executables.
   bool main=HasMarker(applicationFolder),backup=HasMarker(streamingAssets);
   bool distribution=main||backup||legacyVivi;
   Channel=main?"release":backup?"release-backup":legacyVivi?"legacy-release":"development";
   InstanceName=distribution?@"Local\So1Lab.So1Mate.Distribution":@"Local\MoriLab.MoriPet.Public.Desktop";
   DirectoryPath=productRoot;
   if(test&&directTestScope)return; // Preserve existing QA callers that specify the final directory.
   if(distribution){
    DirectoryPath=Path.Combine(productRoot,"Distribution");
    return;
   }
   if(test||HasProfile(productRoot,"CompanionProfile-v3"))return;
   string legacy=Path.Combine(Path.GetDirectoryName(productRoot),"MORI Companion Public");
   if(HasProfile(legacy,"CompanionProfile-v3")||HasProfile(legacy,"CompanionProfile")){
    DirectoryPath=legacy;
    RestoreOldAffinity=true;
   }
  }
 }
}
