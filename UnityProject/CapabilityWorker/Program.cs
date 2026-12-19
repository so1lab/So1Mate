using System;
using System.IO;
using System.Collections.Generic;
using System.Threading;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;
namespace Mori {
 internal static partial class FolderCapability {
  static int Main(){
   try{
    var json=new JavaScriptSerializer{MaxJsonLength=int.MaxValue};
    using(var input=new StreamReader(Console.OpenStandardInput(),Encoding.UTF8))
    using(var output=new StreamWriter(Console.OpenStandardOutput(),new UTF8Encoding(false))){
     var grant=json.Deserialize<CapabilityFolder>(input.ReadLine());
     output.WriteLine(json.Serialize(Scan(grant,CancellationToken.None)));
    }
    return 0;
   }catch(Exception){return 1;}
  }
 }
}
