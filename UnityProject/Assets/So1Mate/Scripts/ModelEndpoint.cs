using System;
using System.Text.RegularExpressions;
using System.Linq;

namespace Mori {
 public static class ModelEndpoint {
  public const int McpBrowser=1,McpFiles=2,McpSlides=4,McpKnown=McpBrowser|McpFiles|McpSlides;
  public static int McpPermitted(bool web,bool work) {
   return (web?McpBrowser:0)|(work?McpFiles|McpSlides:0);
  }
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

  static McpServerProfile[] LocalServers(McpServerProfile[] items,bool independent) {
   if(items==null||items.Length==0)return new McpServerProfile[0];
   if(items.Length>8)throw new ArgumentException("最多可登记 8 个本机 MCP 服务。");
   var names=new System.Collections.Generic.HashSet<string>(StringComparer.Ordinal){"browser","files","slides"};
   int active=0,total=0;
   foreach(var item in items){
    if(item==null||!Regex.IsMatch(item.name??"",@"\A[a-z][a-z0-9_]{0,23}\z")||item.name.Contains("__")||!names.Add(item.name))
     throw new ArgumentException("MCP 名称重复、保留或无效。请用小写字母开头，不要使用连续下划线。");
    if(item.tools==null||item.tools.Length==0||item.tools.Length>128||item.tools.Any(t=>t==null||String.IsNullOrEmpty(t.name)||t.name.Length>48||(t.description??"").Length>500)||
       String.IsNullOrEmpty(item.seal)||item.seal.Length>180000||String.IsNullOrEmpty(item.entry)||item.entry.Length>1024||
       item.args==null||item.args.Length>32||item.args.Any(a=>a==null||a.Length>1024))
     throw new ArgumentException("第三方服务信息不完整，请重新扫描。");
    total+=item.seal.Length+item.tools.Sum(x=>(x.description??"").Length)+item.args.Sum(x=>x.Length);
    if(!independent)item.enabled=false;
    if(item.enabled){
     int count=item.tools.Count(t=>t.enabled);
     if(count<1||count>24)throw new ArgumentException("每个已启用的服务请选择 1 到 24 个工具。");
     active+=count;
    }
   }
   if(active>48||total>480000)throw new ArgumentException("本机 MCP 目录过大。最多同时授权 48 个工具，请精简服务或工具。");
   return items;
  }
  public static ModelProfile Normalize(ModelProfile input) {
   if(input==null)throw new ArgumentException("请填写连接设置。");
   if(input.provider!="deepseek"&&input.provider!="ollama"&&input.provider!="fangzhou"&&input.provider!="compatible")throw new ArgumentException("请选择支持的服务类型。");
   var address=input.provider=="deepseek"?DeepSeek:input.provider=="fangzhou"?Fangzhou:NormalizeBase(input.baseUrl);
   if(input.provider=="ollama"&&!new Uri(address).IsLoopback)throw new ArgumentException("Ollama 预设只连接本机；远程服务可用自定义 HTTPS。");
   var name=(input.model??"").Trim();
   if(name.Length<1||name.Length>120||!Regex.IsMatch(name,@"\A[A-Za-z0-9_.:/-]+\z"))
    throw new ArgumentException("请填写服务提供的模型 ID，例如 deepseek-flash 或 qwen3:8b。");
   bool independent=input.provider=="deepseek"&&input.agentRuntime=="dsh";
   int registered=independent&&input.agentMcpInstalled>=0?input.agentMcpInstalled&McpKnown:0;
   int grants=input.agentMcpEnabled>=0?input.agentMcpEnabled&registered&McpPermitted(!input.disableWeb,input.agentWorkspace):0;
   return new ModelProfile{provider=input.provider,baseUrl=address,model=name,enabled=input.enabled,
    agentRuntime=independent?"dsh":"builtin",agentWorkspace=independent&&input.agentWorkspace,
    agentMcpInstalled=registered,agentMcpEnabled=grants,agentMcpServers=LocalServers(input.agentMcpServers,independent),
    agentCompute=independent&&input.agentCompute,agentExport=independent&&input.agentWorkspace&&input.agentExport,
    includeMemory=input.includeMemory,desktopBubble=input.desktopBubble,disableWeb=input.disableWeb};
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
