using System;
using System.IO;
using System.Linq;
using UnityEngine;
using Newtonsoft.Json;

namespace Mori {
 public sealed partial class So1MateApp {
  FileStream vaultSession;
  bool vaultQA;
  string vaultHome,vaultLegacy,vaultChannel,vaultBuild,vaultToken;
  [Serializable] sealed class VaultResponse {public string error,folder,token,notice;}
  VaultResponse Vault(string op) {
   string req=JsonConvert.SerializeObject(new {op,home=vaultHome,build=vaultBuild,channel=vaultChannel,app=Path.GetDirectoryName(WorkerCall.CorePath),legacy=vaultLegacy,path=startupScope,token=vaultToken});
   var answer=JsonConvert.DeserializeObject<VaultResponse>(WorkerCall.Run(WorkerCall.CorePath,"--profiles-v1",req,180000));
   if(answer==null||!string.IsNullOrEmpty(answer.error)||string.IsNullOrEmpty(answer.folder))
    throw new InvalidDataException(answer?.error??"核心没有返回可用档案。");
   return answer;
  }
  [System.Runtime.InteropServices.DllImport("user32.dll",CharSet=System.Runtime.InteropServices.CharSet.Unicode)]
  static extern int MessageBoxW(IntPtr h,string text,string caption,uint flags);
  bool VaultFailure(Exception e){
   Debug.LogError("P42 startup stopped: "+e.GetType().Name);
   if(!vaultQA)MessageBoxW(IntPtr.Zero,(e is InvalidDataException?e.Message:"无法安全打开档案，请检查磁盘、版本和其他运行中的实例。")+"\n没有切换到空档案。","守一桌伴 · 档案保护",0x10);
   enabled=false;Application.Quit(4);return false;
  }
  bool OpenVault(string[] args){
   try{
    bool qa=args.Any(a=>a.StartsWith("--qa-",StringComparison.Ordinal));
    vaultQA=args.Contains("--qa-vault");
    if(qa&&!vaultQA){
     if(String.IsNullOrEmpty(Environment.GetEnvironmentVariable("MORI_TEST_PROFILE"))){
      startupScope=Directory.CreateDirectory(Path.Combine(Path.GetTempPath(),"Isolated-"+Guid.NewGuid().ToString("N"))).FullName;
      Environment.SetEnvironmentVariable("MORI_TEST_PROFILE",startupScope);
     }
     return true;
    }
    var app=Path.GetDirectoryName(WorkerCall.CorePath);
    var local=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"So1Mate","UserData");
    string mode=profileScope.Channel=="agent-preview"?"preview":profileScope.Channel=="development"?"daily":"release";
    vaultChannel=mode;
    vaultHome=Path.Combine(local,mode);
    vaultLegacy=startupScope;
    if(mode=="preview"){
     string product=Application.persistentDataPath;
     string old=Path.Combine(Path.GetDirectoryName(product),"MORI Companion");
     vaultLegacy=File.Exists(Path.Combine(product,"CompanionProfile-v3","pet-profile.json"))?product:old;
    }
    if(vaultQA){
     if(!args.Contains("--qa-profile-root")||String.IsNullOrEmpty(Environment.GetEnvironmentVariable("MORI_TEST_PROFILE")))throw new InvalidDataException();
     vaultHome=Path.Combine(startupScope,"Vault");vaultLegacy=null;vaultChannel="qa";
    }else if(args.Contains("--so1mate-demo")){
     vaultHome=Path.Combine(local,"Demo");vaultLegacy=null;vaultChannel="demo";
    }
    Directory.CreateDirectory(vaultHome);
    vaultSession=new FileStream(Path.Combine(vaultHome,"session.lock"),FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None);
    vaultBuild=Application.version+"-"+Application.buildGUID+"-"+File.GetLastWriteTimeUtc(WorkerCall.CorePath).Ticks;
    var start=Vault("open");
    startupScope=start.folder;vaultToken=start.token;
    if(start.notice!=null&&start.notice.StartsWith("切换未完成",StringComparison.Ordinal))managerNotice=start.notice;
    Environment.SetEnvironmentVariable("SO1MATE_VAULT_FOLDER",startupScope);
    Environment.SetEnvironmentVariable("SO1MATE_LIFE_DIRECTORY",Path.Combine(startupScope,"CompanionProfile-v3","Life-v2"));
    if(vaultQA)Debug.Log("P42 QA opened "+Path.GetFileName(startupScope));
    if(mode=="preview"){
     var temp=Directory.CreateDirectory(Path.Combine(vaultHome,"Temp")).FullName;
     Environment.SetEnvironmentVariable("TEMP",temp);Environment.SetEnvironmentVariable("TMP",temp);
     Environment.SetEnvironmentVariable("SO1MATE_DISABLE_METRICS","1");
    }
    return true;
   }catch(Exception ex){return VaultFailure(ex);}
  }
  bool CommitVault(){
   if(vaultHome==null)return true;
   try{
    if(memory.LoadNotice!=null)throw new InvalidDataException(memory.LoadNotice);
    if(!string.IsNullOrEmpty(vaultToken)){
     memory.Save();
     Vault("commit");
    }
    if(vaultQA)Debug.Log("P42 QA ready");
    return true;
   }catch(Exception ex){return VaultFailure(ex);}
  }
  void VaultManager(System.Diagnostics.ProcessStartInfo info){
   if(vaultHome==null)return;
   var env=info.EnvironmentVariables;
   env["SO1MATE_VAULT_FOLDER"]=startupScope;env["SO1MATE_VAULT_HOME"]=vaultHome;
   env["SO1MATE_VAULT_LEGACY"]=vaultLegacy??"";env["SO1MATE_VAULT_CHANNEL"]=vaultChannel;
  }
 }
}
