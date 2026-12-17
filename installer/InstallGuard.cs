using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;
static class InstallGuard {
 const string Current="0.5.0";
 const string Sha="48d1892809ac34d21aed7b21b3fbf6d6a4273b34a6637215e02f2d8fcefcb38e";
 static string Hash(string path){using(var s=File.OpenRead(path))using(var a=SHA256.Create())return BitConverter.ToString(a.ComputeHash(s)).Replace("-","").ToLowerInvariant();}
 static void CloseCheck(){
  foreach(string prefix in new[]{@"Local\ServerInspection.Desktop.03.",@"Local\ServerInspection.Desktop.05."}){
   try{using(var m=Mutex.OpenExisting(prefix+Environment.UserName)){throw new IOException("请先退出巡航桌面程序，再继续安装或卸载。");}}catch(WaitHandleCannotBeOpenedException){}
  }
 }
 static void AssertLayout(string root){
  foreach(string leaf in new[]{"workspace","app-"+Current,"app-0.4.0"})SetupIntegration.SafeChain(Path.Combine(root,leaf));
  foreach(string name in new[]{"Uninstall.exe","InstallGuard.exe","installation.log"}){
   string p=Path.Combine(root,name);if(File.Exists(p)&&(File.GetAttributes(p)&FileAttributes.ReparsePoint)!=0)throw new IOException("安装文件不能指向链接。");
  }
 }
 static void VerifyPayload(string root){
  string app=SetupIntegration.VersionDir(root,Current);
  string node=Path.Combine(app,"node.exe");
  foreach(string p in new[]{node,Path.Combine(app,"ServerInspection.exe"),Path.Combine(app,"src","main.mjs")})
   if(!File.Exists(p)||(File.GetAttributes(p)&FileAttributes.ReparsePoint)!=0)throw new IOException("缺少应用文件，安装已停止。");
  if(Hash(node)!=Sha)throw new IOException("Node.js 官方运行时的 SHA-256 校验失败。");
  var cmd=new ProcessStartInfo(node,"-e \"const d=new(require('node:sqlite').DatabaseSync)(':memory:');process.exit(d.prepare('select 1 a').get().a!==1?3:0)\""){UseShellExecute=false,CreateNoWindow=true,WorkingDirectory=app};
  cmd.EnvironmentVariables.Remove("NODE_OPTIONS");cmd.EnvironmentVariables.Remove("NODE_PATH");
  using(var p=Process.Start(cmd)){if(!p.WaitForExit(9000)){p.Kill();throw new IOException("内置 SQLite 自检超时。");}if(p.ExitCode!=0)throw new IOException("内置 SQLite 自检失败。");}
  if(!File.Exists(Path.Combine(app,SetupIntegration.Manifest)))SetupIntegration.WriteManifest(app);
 }
 static int Main(string[] args){
  try{
   if(args.Length<2||args.Length>3)return 2;
   var root=SetupIntegration.ValidateRoot(args[1]);AssertLayout(root);CloseCheck();
   switch(args[0]){
    case "preflight":
     if(new DriveInfo(Path.GetPathRoot(root)).AvailableFreeSpace<230000000)throw new IOException("安装需要至少 230 MB 可用空间。");
     return 0;
    case "seal":VerifyPayload(root);return 0;
    case "remove":
     SetupIntegration.RemoveVersions(root,new[]{Current});
     if(args.Length==3&&args[2]=="0.4.0"){try{SetupIntegration.RemoveVersions(root,new[]{"0.4.0"});}catch(IOException){Console.WriteLine("旧版程序目录缺少可安全清理的文件，已保留；当前版本正常卸载。");}}
     return 0;
    default:return 2;
   }
  }catch(Exception e){Console.WriteLine(e.Message);return 1;}
 }
}
