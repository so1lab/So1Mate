using System;
using System.Text.RegularExpressions;

namespace Mori {
 public static class ModelEndpoint {
  public const string DeepSeek="https://api.deepseek.com";
  public const string Fangzhou="https://plan.yaosuangpu.com/v1";
  public const string FangzhouDefaultModel="DeepSeek-V4.1-Flash";
  public static readonly string[] FangzhouModels={
   FangzhouDefaultModel,"DeepSeek-V4-Flash","DeepSeek-V4-Pro","GLM-5.3","GLM-5.3-Flash"
  };
  public const string FangzhouConsole="https://fangzhou.sder365.cn/computing/#/h5/package?promote_code=XBnapu5a";
  public const string FangzhouGuide="https://fangzhou.sder365.cn/computing/#/pagehome/Document-detail";
  public const string Ollama="http://127.0.0.1:11434/v1";
  public const string KeyPage="https://platform.deepseek.com/api_keys";
  public const string Guide="https://api-docs.deepseek.com/";
  public const string ModelsPage="https://api-docs.deepseek.com/quick_start/pricing/";
  public const string ErrorsPage="https://api-docs.deepseek.com/quick_start/error_codes/";
  public const string OllamaGuide="https://docs.ollama.com/api/openai-compatibility";
  public const string ChatSuffix="/chat/completions";

  public static bool RequiresKey(string provider){return provider=="deepseek"||provider=="fangzhou";}
  public static string MissingKey(string provider){
   return provider=="fangzhou"?"先保存智算方舟 Token Plan 的 API 密钥。":"先保存 DeepSeek API 密钥。";
  }

  public static ModelProfile Normalize(ModelProfile input) {
   if(input==null)throw new ArgumentException("请填写连接设置。");
   if(input.provider!="deepseek"&&input.provider!="ollama"&&input.provider!="fangzhou"&&input.provider!="compatible")throw new ArgumentException("请选择支持的服务类型。");
   var address=input.provider=="deepseek"?DeepSeek:input.provider=="fangzhou"?Fangzhou:NormalizeBase(input.baseUrl);
   if(input.provider=="ollama"&&!new Uri(address).IsLoopback)throw new ArgumentException("Ollama 预设只连接本机；远程服务可用自定义 HTTPS。");
   var name=(input.model??"").Trim();
   if(name.Length<1||name.Length>120||!Regex.IsMatch(name,@"\A[A-Za-z0-9_.:/-]+\z"))
    throw new ArgumentException("请填写服务提供的模型 ID，例如 deepseek-flash 或 qwen3:8b。");
   return new ModelProfile{provider=input.provider,baseUrl=address,model=name,enabled=input.enabled,
    includeMemory=input.includeMemory,desktopBubble=input.desktopBubble};
  }

  public static string NormalizeBase(string address) {
   Uri uri;
   if(!Uri.TryCreate((address??"").Trim(),UriKind.Absolute,out uri)||string.IsNullOrEmpty(uri.Host)||
    (uri.Scheme!="https"&&(uri.Scheme!="http"||!uri.IsLoopback))||uri.UserInfo.Length>0||uri.Query.Length>0||uri.Fragment.Length>0)
    throw new ArgumentException("请输入 HTTPS API 地址。本机服务可使用 http://127.0.0.1，地址中请勿包含密钥或查询参数。");
   var path=uri.AbsolutePath.TrimEnd('/');
   if(path.EndsWith(ChatSuffix,StringComparison.OrdinalIgnoreCase))path=path.Substring(0,path.Length-ChatSuffix.Length);
   if(path.IndexOfAny(new[]{'\\','\r','\n'})>=0||path.Length>280)throw new ArgumentException("API 路径无效。");
   return uri.GetLeftPart(UriPartial.Authority)+path;
  }

  public static string ChatUrl(ModelProfile profile) {return profile.baseUrl+ChatSuffix;}
 }
}
