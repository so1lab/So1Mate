using System;
using System.IO;
using System.IO.Compression;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Mori;

public static class DemoBuild {
 static string LocalStorage(){
  string file=Path.GetFullPath(Path.Combine(Application.dataPath,"../../.so1mate-storage"));
  if(!File.Exists(file))return null;
  string root=File.ReadAllText(file).Trim();
  if(!Path.IsPathFullyQualified(root)||!Directory.Exists(root))throw new DirectoryNotFoundException("So1Mate storage unavailable: "+root);
  return root;
 }
 static string DefaultOutput(){
  string root=LocalStorage();
  if(root==null)return Path.GetFullPath(Path.Combine(Application.dataPath,"../../Windows"));
  return Path.Combine(root,"History",DateTime.Now.ToString("yyyyMMdd-HHmmss")+"-"+Guid.NewGuid().ToString("N").Substring(0,8),"Windows");
 }
 [MenuItem("So1Mate/Build Windows Demo")]
 public static void Build(){
  PlayerSettings.companyName="MoriLab";PlayerSettings.productName="守一桌伴 So1Mate Public";
  var appIcon=AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/So1Mate/Editor/So1MateLogo.png");
  if(appIcon==null)throw new InvalidDataException("Missing desktop app icon");
  var standalone=UnityEditor.Build.NamedBuildTarget.Standalone;
  var iconSizes=PlayerSettings.GetIconSizes(standalone,IconKind.Application);
  PlayerSettings.SetIcons(standalone,Array.ConvertAll(iconSizes,size=>appIcon),IconKind.Application);
  PlayerSettings.SetIcons(UnityEditor.Build.NamedBuildTarget.Unknown,new[]{appIcon},IconKind.Any);
  PlayerSettings.defaultScreenWidth=480;PlayerSettings.defaultScreenHeight=360;
  PlayerSettings.fullScreenMode=FullScreenMode.Windowed;PlayerSettings.resizableWindow=false;PlayerSettings.runInBackground=true;
  PlayerSettings.usePlayerLog=true;PlayerSettings.colorSpace=ColorSpace.Gamma;
  PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.StandaloneWindows64,false);
  PlayerSettings.SetGraphicsAPIs(BuildTarget.StandaloneWindows64,new[]{GraphicsDeviceType.Direct3D11});
  PlayerSettings.useFlipModelSwapchain=false;
  PlayerSettings.SetScriptingBackend(UnityEditor.Build.NamedBuildTarget.Standalone,ScriptingImplementation.Mono2x);
  PlayerSettings.SplashScreen.show=false;
  QualitySettings.antiAliasing=4;
  Directory.CreateDirectory("Assets/So1Mate/Scenes");
  var scene=EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
  new GameObject("So1Mate bootstrap").AddComponent<So1MateApp>();
  EditorSceneManager.SaveScene(scene,"Assets/So1Mate/Scenes/Demo.unity");
  var shader=Shader.Find("Mori/SoftToy");
  if(shader==null)throw new Exception("Mori shader is missing");
  Directory.CreateDirectory("Assets/Resources");if(AssetDatabase.LoadAssetAtPath<Material>("Assets/Resources/So1MateShaderKeep.asset")==null)AssetDatabase.CreateAsset(new Material(shader),"Assets/Resources/So1MateShaderKeep.asset");
  // VRMA loads a default glTF material even for skeleton-only clips.
  const string motionMaterial="Assets/Resources/MoriMotionDefault.mat";
  if(AssetDatabase.LoadAssetAtPath<Material>(motionMaterial)==null)
   AssetDatabase.CreateAsset(new Material(UniGLTF.BuiltInGltfPbrMaterialImporter.Shader),motionMaterial);
  AssetDatabase.SaveAssets();
  const string modelPath="Assets/Resources/Companion.vrm";
  const string officialHash="1C53AE96A283AEDF6B3E198A153FC643A3B64969D7E3E71A00F660B00C3270EB";
  if(!File.Exists(modelPath))throw new FileNotFoundException("Supply a licensed humanoid VRM 0.x or 1.x at "+modelPath);
  bool official;
  using(var stream=File.OpenRead(modelPath))
  using(var sha=System.Security.Cryptography.SHA256.Create())
   official=BitConverter.ToString(sha.ComputeHash(stream)).Replace("-","")==officialHash;
  AssetDatabase.ImportAsset(modelPath,ImportAssetOptions.ForceSynchronousImport);
  EditorUtility.UnloadUnusedAssetsImmediate();
  var companion=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Resources/Companion.vrm");
  if(companion==null)throw new Exception("Avatar import failed");
  var animator=companion.GetComponent<Animator>();
  if(companion.GetComponent<UniVRM10.Vrm10Instance>()==null||animator==null||animator.avatar==null||!animator.avatar.isValid||!animator.isHuman)
   throw new InvalidDataException("Companion.vrm must import as a humanoid VRM. Enable UniVRM migration for VRM 0.x.");
  // The official reference pose includes optional toe bones. Other valid humanoids need not.
  if(official)CompanionRig.Validate(animator);
  SelfTest();
  string outDir=Environment.GetEnvironmentVariable("MORI_BUILD_OUTPUT");
  if(string.IsNullOrWhiteSpace(outDir))outDir=DefaultOutput();
  Directory.CreateDirectory(outDir);
  var coreBinary=Array.Find(new[]{Environment.GetEnvironmentVariable("SO1MATE_CORE_BINARY"),Environment.GetEnvironmentVariable("SO1PET_CORE_BINARY"),Environment.GetEnvironmentVariable("MORI_CORE_BINARY")},value=>!string.IsNullOrWhiteSpace(value))
   ??Path.GetFullPath(Path.Combine(Application.dataPath,"../../So1MateCore.exe"));
  if(!File.Exists(coreBinary))throw new FileNotFoundException("Set SO1MATE_CORE_BINARY to a built v1 core.",coreBinary);
  File.Copy(coreBinary,Path.Combine(outDir,"So1MateCore.exe"),true);
  CompileManager(outDir,official);
  var report=BuildPipeline.BuildPlayer(new BuildPlayerOptions{scenes=new[]{"Assets/So1Mate/Scenes/Demo.unity"},locationPathName=Path.Combine(outDir,"So1Mate.exe"),target=BuildTarget.StandaloneWindows64,options=BuildOptions.None,
   extraScriptingDefines=official?new[]{"SO1MATE_OFFICIAL_AVATAR"}:Array.Empty<string>()});
  if(report.summary.result!=BuildResult.Succeeded)throw new Exception("Build failed: "+report.summary.result);
  var streaming=Path.Combine(outDir,"So1Mate_Data","StreamingAssets");
  Directory.CreateDirectory(streaming);
  // Both the resting and VRMA rigs instantiate the Resources prefab. Reject a stale
  // output directory instead of publishing a loose model from a previous build.
  if(Array.Exists(Directory.GetFiles(streaming,"*.vrm",SearchOption.AllDirectories),file=>String.Equals(Path.GetExtension(file),".vrm",StringComparison.OrdinalIgnoreCase)))
   throw new InvalidOperationException("Loose avatar in StreamingAssets. Build into a fresh output directory.");
  if(official){
   const string terms="LICENSE-current-model.txt";
   var sourceTerms=Path.GetFullPath(Path.Combine(Application.dataPath,"../..",terms));
   File.Copy(sourceTerms,Path.Combine(outDir,terms),true);
   File.Copy(sourceTerms,Path.Combine(streaming,terms),true);
  }
  BuildExtensionSamples(streaming);
  var notices=Path.Combine(outDir,"Notices");Directory.CreateDirectory(notices);
  foreach(var file in Directory.GetFiles(Path.GetFullPath("../Notices")))File.Copy(file,Path.Combine(notices,Path.GetFileName(file)),true);
  File.WriteAllText(Path.Combine(outDir,"build-result.txt"),"Unity "+Application.unityVersion+"\n"+DateTime.UtcNow.ToString("o")+"\nBuild succeeded.\nSize: "+report.summary.totalSize);
 }
 static void BuildExtensionSamples(string streaming){
  string output=Path.Combine(streaming,"MoriExtensions");
  Directory.CreateDirectory(output);
  foreach(string sample in new[]{"focus","timer","tool","qq","mail","agent","dsh","mines"}){
   using var file=File.Create(Path.Combine(output,sample+".zip"));
   using var zip=new ZipArchive(file,ZipArchiveMode.Create);
   using var manifest=zip.CreateEntry("manifest.json").Open();
   using var input=File.OpenRead(Path.Combine("PluginSdk","samples",sample,"manifest.json"));
   input.CopyTo(manifest);
  }
  foreach(string cue in new[]{"Blast","Tap","Zip"})
   File.Copy(Path.Combine("PluginSdk","samples","mines",cue+".pcm"),Path.Combine(output,"mines-"+cue+".pcm"),true);
  File.Copy(Path.Combine("PluginSdk","samples","timer","timer_client.py"),Path.Combine(output,"timer_client.py"),true);
  File.Copy(Path.Combine("PluginSdk","samples","tool","clock_client.py"),Path.Combine(output,"clock_client.py"),true);
  foreach(string source in new[]{"connector_worker.py","qq_client.py","mail_client.py"})
   File.Copy(Path.Combine("PluginSdk","samples",source),Path.Combine(output,source),true);
  File.Copy(Path.Combine("PluginSdk","samples","agent","pet_mcp.py"),Path.Combine(output,"pet_mcp.py"),true);
  File.Copy(Path.Combine("PluginSdk","QQ与邮箱.md"),Path.Combine(output,"QQ与邮箱.md"),true);
  string runtime=Environment.GetEnvironmentVariable("MORI_CONNECTOR_RUNTIME");
  if(string.IsNullOrEmpty(runtime)&&LocalStorage()!=null)runtime=Path.Combine(LocalStorage(),"Cache","Connector","dist","So1MateConnectors");
  if(string.IsNullOrEmpty(runtime)||(!File.Exists(Path.Combine(runtime,"So1MateConnectors.exe"))&&!File.Exists(Path.Combine(runtime,"MoriConnectors.exe"))))
   throw new InvalidOperationException("Run build.ps1 to package the connector runtime before building Windows.");
  foreach(string source in Directory.GetFiles(runtime,"*",SearchOption.AllDirectories)){
   string destination=Path.Combine(output,"Runtime",Path.GetRelativePath(runtime,source));
   if(Path.GetFileName(destination)=="MoriConnectors.exe")destination=Path.Combine(Path.GetDirectoryName(destination),"So1MateConnectors.exe");
   Directory.CreateDirectory(Path.GetDirectoryName(destination));
   File.Copy(source,destination,true);
  }
 }
 static void CompileManager(string outDir,bool official){
  string framework=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),"Microsoft.NET","Framework64","v4.0.30319");
  string project=Path.GetFullPath(Path.Combine(Application.dataPath,".."));
  string Quote(string path)=>"\""+path.Replace('/','\\')+"\"";
  string[] refs={"System.Xml.dll","System.IO.Compression.dll","System.Web.Extensions.dll","System.Windows.Forms.dll","System.Drawing.dll","WPF/System.Speech.dll","WPF/UIAutomationClient.dll","WPF/UIAutomationTypes.dll","WPF/WindowsBase.dll"};
  var args=new System.Collections.Generic.List<string>{"/nologo","/codepage:65001","/target:winexe","/platform:anycpu","/out:"+Quote(Path.Combine(outDir,"So1MateManager.exe"))};
  var icon=Quote(Path.Combine(project,"NativeManager/Assets/so1mate-logo.ico"));
  args.Add("/win32icon:"+icon);
  args.Add("/resource:"+icon+",So1MateManager.Logo.ico");
  args.Add("/resource:"+Quote(Path.Combine(Application.dataPath,"So1Mate/Editor/So1MateLogo.png"))+",So1MateManager.Logo.png");
  foreach(string reference in refs)args.Add("/reference:"+Quote(Path.Combine(framework,reference)));
  foreach(string source in Directory.GetFiles(Path.Combine(project,"NativeManager"),"*.cs"))args.Add(Quote(source));
  // Never present the studio character as the user's own avatar in third-party builds.
  if(official)args.Add("/define:SO1MATE_OFFICIAL_AVATAR");
  if(official)args.Add("/resource:"+Quote(Path.Combine(project,"NativeManager/Assets/companion-preview.png"))+",MoriManager.CompanionPreview.png");
  args.Add(Quote(Path.Combine(Application.dataPath,"So1Mate/Scripts/So1MateControlData.cs")));
  args.Add(Quote(Path.Combine(Application.dataPath,"So1Mate/Scripts/So1MateExtensionData.cs")));
  args.Add(Quote(Path.Combine(Application.dataPath,"So1Mate/Scripts/ModelEndpoint.cs")));
  args.Add("/resource:"+Quote(Path.Combine(project,"NativeManager/Assets/So1MateSeaside.png"))+",So1Mate.Live.png");
  CompileNative(framework,args);
  var worker=new System.Collections.Generic.List<string>{"/nologo","/codepage:65001","/target:exe","/reference:System.Web.Extensions.dll",
   "/out:"+Quote(Path.Combine(outDir,"So1MateCapability.exe")),Quote(Path.Combine(project,"CapabilityWorker/Program.cs"))};
  foreach(var src in new[]{"FolderCapability.cs","So1MateExtensionData.cs","So1MateControlData.cs","ModelEndpoint.cs"})
   worker.Add(Quote(Path.Combine(Application.dataPath,"So1Mate/Scripts",src)));
  CompileNative(framework,worker);
  CompileNative(framework,new System.Collections.Generic.List<string>{"/nologo","/codepage:65001","/target:exe","/reference:System.Web.Extensions.dll",
   "/out:"+Quote(Path.Combine(outDir,"So1MateMines.exe")),Quote(Path.Combine(project,"PluginSdk/samples/mines/Game.cs"))});
 }
 static void CompileNative(string framework,System.Collections.Generic.List<string> args){
  using var compiler=System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Path.Combine(framework,"csc.exe"),string.Join(" ",args)){
   UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true});
  var stdout=compiler.StandardOutput.ReadToEndAsync();var stderr=compiler.StandardError.ReadToEndAsync();
  compiler.WaitForExit();
  if(compiler.ExitCode!=0)throw new Exception("Native manager compilation failed:\n"+stdout.Result+stderr.Result);
 }
 [MenuItem("So1Mate/Run File Boundary Tests")]
 public static void SelfTest(){
  string tests=Environment.GetEnvironmentVariable("SO1MATE_TEST_OUTPUT");
  if(string.IsNullOrEmpty(tests)&&LocalStorage()!=null)tests=Path.Combine(LocalStorage(),"Tests","Unity-"+Guid.NewGuid().ToString("N"));
  if(!string.IsNullOrEmpty(tests))Directory.CreateDirectory(tests);
  string path=Path.Combine(tests??Path.GetTempPath(),"MoriTest-"+Guid.NewGuid().ToString("N"));
  try{
   var files=new DemoFiles(path);files.Seed();var plan=files.Plan();Check(plan.Count==3,"seed count");
   bool refused=false;try{files.Checked("../outside.txt");}catch(InvalidOperationException){refused=true;}Check(refused,"path traversal");
   files.Execute(plan[0]);Check(File.Exists(files.Checked(plan[0].destination)),"move exists");Check(!File.Exists(files.Checked(plan[0].source)),"source removed");
   Check(files.Undo()==1,"undo");
   var collision=files.Plan()[0];File.WriteAllText(files.Checked(collision.destination),"keep me");
   refused=false;try{files.Execute(collision);}catch(IOException){refused=true;}Check(refused,"no overwrite");Check(File.ReadAllText(files.Checked(collision.destination))=="keep me","collision preserved");
   File.Delete(files.Checked(collision.destination));
   var changed=files.Plan()[0];File.AppendAllText(files.Checked(changed.source),"changed");
   refused=false;try{files.Execute(changed);}catch(IOException){refused=true;}Check(refused,"stale plan");
   var m=files.Plan()[0];files.Execute(m);File.AppendAllText(files.Checked(m.destination),"user edited");Check(files.Undo()==0,"undo refuses edited file");
   string report="PASS: seed, path boundary, move verification, undo, collision preservation, stale plan, changed destination protection";
   Debug.Log(report);File.WriteAllText(!string.IsNullOrEmpty(tests)?Path.Combine(tests,"verification.txt"):Path.GetFullPath(Path.Combine(Application.dataPath,"../../verification.txt")),report);
  }finally{if(Directory.Exists(path)&&Path.GetFileName(path).StartsWith("MoriTest-"))Directory.Delete(path,true);}
 }
 static void Check(bool value,string test){if(!value)throw new Exception("Test failed: "+test);}
}
