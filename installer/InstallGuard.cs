using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;
using System.Security.Cryptography;
using System.Threading;
static class InstallGuard {
 [ComImport,Guid("00021401-0000-0000-C000-000000000046")]
 class ShellLink {}
 [ComImport,Guid("000214F9-0000-0000-C000-000000000046"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
 interface IShellLinkW {
  [PreserveSig] int GetPath([MarshalAs(UnmanagedType.LPWStr)] StringBuilder buffer,int size,IntPtr data,uint flags);
 }
 static string ShortcutTarget(string path){
  var link=new ShellLink();
  try{
   ((IPersistFile)link).Load(path,0);
   var target=new StringBuilder(32768);
   return ((IShellLinkW)link).GetPath(target,target.Capacity,IntPtr.Zero,4)==0?target.ToString():"";
  }finally{Marshal.FinalReleaseComObject(link);}
 }
 const string Current="0.6.1";
 const string Sha="48d1892809ac34d21aed7b21b3fbf6d6a4273b34a6637215e02f2d8fcefcb38e";
 static string Hash(string path){using(var s=File.OpenRead(path))using(var a=SHA256.Create())return BitConverter.ToString(a.ComputeHash(s)).Replace("-","").ToLowerInvariant();}
 static void CloseCheck(){
  foreach(string prefix in new[]{@"Local\ServerInspection.Desktop.03.",@"Local\ServerInspection.Desktop.05."}){
   try{using(var m=Mutex.OpenExisting(prefix+Environment.UserName)){throw new IOException("请先退出巡航桌面程序，再继续安装或卸载。");}}catch(WaitHandleCannotBeOpenedException){}
  }
 }
 static void AssertLayout(string root){
  foreach(string leaf in new[]{"workspace","app-"+Current,"app-0.4.0","app-0.5.0","app-0.6.0"})SetupIntegration.SafeChain(Path.Combine(root,leaf));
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
   if(args[0]=="desktop-link"){
    if(args.Length!=3||!File.Exists(args[2])||(File.GetAttributes(args[2])&FileAttributes.ReparsePoint)!=0)return 1;
    var rootPath=SetupIntegration.ValidateRoot(args[1]);
    var target=ShortcutTarget(args[2]);
    return new[]{"0.4.0","0.5.0","0.6.0",Current}.Any(version=>String.Equals(target,Path.Combine(rootPath,"app-"+version,"ServerInspection.exe"),StringComparison.OrdinalIgnoreCase))?0:1;
   }
   var root=SetupIntegration.ValidateRoot(args[1]);AssertLayout(root);CloseCheck();
   switch(args[0]){
    case "preflight":
     if(new DriveInfo(Path.GetPathRoot(root)).AvailableFreeSpace<230000000)throw new IOException("安装需要至少 230 MB 可用空间。");
     return 0;
    case "seal":VerifyPayload(root);return 0;
    case "remove":
     SetupIntegration.RemoveVersions(root,new[]{Current});
     if(args.Length==3)foreach(var legacy in args[2].Split(';').Distinct().Where(v=>v=="0.4.0"||v=="0.5.0"||v=="0.6.0")){try{SetupIntegration.RemoveVersions(root,new[]{legacy});}catch(IOException){Console.WriteLine("旧版程序目录缺少可安全清理的文件，已保留；当前版本正常卸载。");}}
     return 0;
    default:return 2;
   }
  }catch(Exception e){Console.WriteLine(e.Message);return 1;}
 }
}
