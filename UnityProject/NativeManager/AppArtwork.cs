using System.Drawing;

internal static class AppArtwork {
 public static readonly Icon Window=Load(32);
 public static readonly Icon Tray=Load(System.Windows.Forms.SystemInformation.SmallIconSize.Width);
 public static readonly Bitmap Mark=LoadMark();

 static Icon Load(int size) {
  using(var stream=typeof(AppArtwork).Assembly.GetManifestResourceStream("So1MateManager.Logo.ico"))
  using(var icon=new Icon(stream,size,size))return (Icon)icon.Clone();
 }

 static Bitmap LoadMark() {
  using(var stream=typeof(AppArtwork).Assembly.GetManifestResourceStream("So1MateManager.Logo.png"))
  using(var image=Image.FromStream(stream))return new Bitmap(image);
 }
}
