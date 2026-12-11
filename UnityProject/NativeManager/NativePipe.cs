using System.IO;
using System.IO.Pipes;
using System.Text;
using System.Web.Script.Serialization;
using Mori;

internal static class NativePipe {
 public static T Request<T>(string pipe,ControlRequest request,int timeout=1200) {
  var serializer=new JavaScriptSerializer{MaxJsonLength=int.MaxValue};
  byte[] bytes=Encoding.UTF8.GetBytes(serializer.Serialize(request));
  using(var client=new NamedPipeClientStream(".",pipe,PipeDirection.InOut)) {
   client.Connect(timeout);
   using(var writer=new BinaryWriter(client))using(var reader=new BinaryReader(client)) {
    writer.Write(bytes.Length);writer.Write(bytes);writer.Flush();
    return serializer.Deserialize<T>(reader.ReadString());
   }
  }
 }
}
