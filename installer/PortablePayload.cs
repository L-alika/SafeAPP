using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Security.Cryptography;
static class SetupProgram {
 internal const string Release="0.6.1";
 const string NodeHash="48d1892809ac34d21aed7b21b3fbf6d6a4273b34a6637215e02f2d8fcefcb38e";
 const long NodeLength=91081032;
 static Assembly Ass { get {return Assembly.GetExecutingAssembly();} }
 internal static string UserRoot { get {return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"ServerInspection");} }
 static string Hash(string path){using(var h=SHA256.Create())using(var f=File.OpenRead(path))return BitConverter.ToString(h.ComputeHash(f)).Replace("-","").ToLowerInvariant();}
 internal static string EnvironmentIssue(){
  if(!Environment.Is64BitOperatingSystem||!Environment.Is64BitProcess||Environment.GetEnvironmentVariable("PROCESSOR_ARCHITECTURE")!="AMD64")return "此安装包仅支持 Windows x64。";
  var os=Environment.OSVersion.Version;if(os.Major<10||os.Build<17763)return "需要 Windows 10 / Windows Server 2019 或以上（17763+）。";
  return null;
 }
 static void StageNode(string dst){
  using(var embedded=Ass.GetManifestResourceStream("node.runtime")){
   if(embedded==null)throw new InvalidDataException("此免安装包未包含运行时。");
   using(var m=File.Open(dst,FileMode.CreateNew))embedded.CopyTo(m);
  }
  if(new FileInfo(dst).Length!=NodeLength||Hash(dst)!=NodeHash)throw new InvalidDataException("内置运行时的 SHA-256 不匹配。");
 }
 static readonly string[] Required={"src/main.mjs","src/config.mjs","src/settings.mjs","src/analysis.mjs","src/operations.mjs","src/model-settings.mjs","src/report-template.mjs","web/index.html","config.example.json","README.md","NODE-LICENSE.txt","fleet-template.csv","notifications.example.json","ServerInspection.exe"};
 static void ExtractApp(string target){
  using(var stream=Ass.GetManifestResourceStream("app.zip"))
  using(var zip=new ZipArchive(stream,ZipArchiveMode.Read)){
   long total=0;
   foreach(var item in zip.Entries){
    var name=item.FullName.Replace('\\','/');
    if(!(name.StartsWith("src/",StringComparison.Ordinal)||name.StartsWith("web/",StringComparison.Ordinal)||name.StartsWith("linux-agent/",StringComparison.Ordinal)||Array.IndexOf(Required,name)>=0))throw new InvalidDataException("安装包文件清单无效。");
    var output=Path.GetFullPath(Path.Combine(target,name.Replace('/',Path.DirectorySeparatorChar)));
    if(!output.StartsWith(Path.GetFullPath(target)+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase)||item.Length>2000000||(total+=item.Length)>14000000)throw new InvalidDataException("安装包内容超出允许范围。");
    Directory.CreateDirectory(Path.GetDirectoryName(output));
    using(var input=item.Open())using(var dest=File.Open(output,FileMode.CreateNew))input.CopyTo(dest);
   }
  }
  foreach(var name in Required)if(!File.Exists(Path.Combine(target,name.Replace('/',Path.DirectorySeparatorChar))))throw new InvalidDataException("安装包不完整。");
 }
 static void SafeEnvironment(ProcessStartInfo p){
  p.EnvironmentVariables.Remove("NODE_OPTIONS");p.EnvironmentVariables.Remove("NODE_PATH");p.EnvironmentVariables.Remove("NODE_TLS_REJECT_UNAUTHORIZED");
 }
 static void VerifyRuntime(string root){
  var p=new ProcessStartInfo(Path.Combine(root,"node.exe"),"-e \"const d=new (require('node:sqlite').DatabaseSync)(':memory:'); if(d.prepare('select 1 as ok').get().ok!==1) process.exit(1);\""){WorkingDirectory=root,UseShellExecute=false,CreateNoWindow=true};
  SafeEnvironment(p);using(var node=Process.Start(p)){
   if(!node.WaitForExit(12000)){node.Kill();throw new InvalidOperationException("Node.js 自检超时。");}
   if(node.ExitCode!=0)throw new InvalidOperationException("Windows 环境不支持内置 SQLite，安装未完成。");
  }
 }
 static void NoReparse(string a){if(Directory.Exists(a)&&(File.GetAttributes(a)&FileAttributes.ReparsePoint)!=0)throw new IOException("安装目录不能是链接或重解析点。");}
 internal static string InstallTo(string root){
  string issue=EnvironmentIssue();if(issue!=null)throw new PlatformNotSupportedException(issue);
  var drive=new DriveInfo(Path.GetPathRoot(root));if(drive.AvailableFreeSpace<230000000)throw new IOException("至少需要 230 MB 可用空间。");
  SetupIntegration.SafeChain(root);NoReparse(root);Directory.CreateDirectory(root);
  string version=Path.Combine(root,"app-"+Release);
  NoReparse(version);
  string stage=Path.Combine(root,"staged-"+Guid.NewGuid().ToString("N"));
  if(!Directory.Exists(version)){
   Directory.CreateDirectory(stage);
   try{ExtractApp(stage);StageNode(Path.Combine(stage,"node.exe"));VerifyRuntime(stage);SetupIntegration.WriteManifest(stage);Directory.Move(stage,version);}
   finally{if(Directory.Exists(stage))Directory.Delete(stage,true);}
  }else{
   foreach(var name in Required)if(!File.Exists(Path.Combine(version,name.Replace('/',Path.DirectorySeparatorChar))))throw new InvalidDataException("当前版本目录不完整，不能覆盖已有文件。");
   if(Hash(Path.Combine(version,"node.exe"))!=NodeHash)throw new InvalidDataException("已安装的运行时校验失败，不能继续。");
   VerifyRuntime(version);
   if(!File.Exists(Path.Combine(version,SetupIntegration.Manifest)))SetupIntegration.WriteManifest(version);
  }

  string workspace=Path.Combine(root,"workspace");
  NoReparse(workspace);Directory.CreateDirectory(workspace);
  string sample=Path.Combine(workspace,"config.example.json");if(!File.Exists(sample))File.Copy(Path.Combine(version,"config.example.json"),sample,false);
  return version;
 }
}
