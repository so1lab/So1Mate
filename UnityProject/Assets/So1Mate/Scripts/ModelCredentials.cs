using System;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
namespace Mori {
 internal static class ModelCredentials {
  const string CredentialName="MoriLab/MoriPetPublic/DeepSeek";
  [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)] struct Credential {
   public uint flags,type;
   public string target,comment;
   public System.Runtime.InteropServices.ComTypes.FILETIME lastWritten;
   public uint blobSize;
   public IntPtr blob;
   public uint persist,attributeCount;
   public IntPtr attributes;
   public string alias,user;
  }
  [DllImport("advapi32.dll",EntryPoint="CredWriteW",CharSet=CharSet.Unicode,SetLastError=true)] static extern bool CredWrite(ref Credential value,uint flags);
  [DllImport("advapi32.dll",EntryPoint="CredReadW",CharSet=CharSet.Unicode,SetLastError=true)] static extern bool CredRead(string target,uint type,uint flags,out IntPtr value);
  [DllImport("advapi32.dll",EntryPoint="CredDeleteW",CharSet=CharSet.Unicode,SetLastError=true)] static extern bool CredDelete(string target,uint type,uint flags);
  [DllImport("advapi32.dll")] static extern void CredFree(IntPtr value);

  static string KeyTarget(ModelProfile profile) {
   if(profile.baseUrl==ModelEndpoint.DeepSeek)return CredentialName;
   using(var sha=SHA256.Create())
   return "MoriLab/MoriPetPublic/Endpoint/"+Convert.ToBase64String(sha.ComputeHash(Encoding.UTF8.GetBytes(profile.baseUrl)));
  }
  public static bool HasKey(ModelProfile profile) {
   IntPtr pointer;
   if(!CredRead(KeyTarget(profile),1,0,out pointer))return false;
   CredFree(pointer);return true;
  }
  public static void SaveKey(ModelProfile profile,string key) {
   if(string.IsNullOrWhiteSpace(key)||key.Length>250||System.Linq.Enumerable.Any(key,c=>c<33||c>126))
    throw new ArgumentException("请输入服务商提供的完整 API 密钥。");
   SaveCredential(KeyTarget(profile),"MoriPet API",key);
  }

  internal static void SaveCredential(string target,string label,string key) {
   if(string.IsNullOrEmpty(key)||key.Length>1280)throw new ArgumentException("凭据内容过长。");
   IntPtr secret=Marshal.StringToCoTaskMemUni(key);
   try {
    var value=new Credential{type=1,target=target,blob=secret,blobSize=(uint)(key.Length*2),persist=2,user=label};
    if(!CredWrite(ref value,0))throw new InvalidOperationException("Windows 凭据管理器未能保存密钥。");
   } finally { Marshal.ZeroFreeCoTaskMemUnicode(secret); }
  }
  public static void DeleteKey(ModelProfile profile){DeleteCredential(KeyTarget(profile));}

  internal static void DeleteCredential(string target) {
   if(!CredDelete(target,1,0)&&Marshal.GetLastWin32Error()!=1168)
    throw new InvalidOperationException("Windows 凭据管理器未能删除密钥。");
  }

  public static string ReadKey(ModelProfile profile) {
   try {return ReadCredential(KeyTarget(profile));}
   catch(InvalidOperationException){return null;}
  }

  internal static string ReadCredential(string target) {
   IntPtr pointer;
   if(!CredRead(target,1,0,out pointer)){
    if(Marshal.GetLastWin32Error()==1168)return null;
    throw new InvalidOperationException("Windows 凭据管理器暂时不可读取。");
   }
   try {var value=Marshal.PtrToStructure<Credential>(pointer);return Marshal.PtrToStringUni(value.blob,(int)value.blobSize/2);}
   finally { CredFree(pointer); }
  }

 }
}
