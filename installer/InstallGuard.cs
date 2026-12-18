using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;
using System.Text.RegularExpressions;
using System.Security.Cryptography;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;
static class InstallGuard {
 [ComImport,Guid("00021401-0000-0000-C000-000000000046")] class ShellLink {}
 [ComImport,Guid("000214F9-0000-0000-C000-000000000046"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
 interface IShellLinkW { [PreserveSig] int GetPath([MarshalAs(UnmanagedType.LPWStr)] StringBuilder buffer,int size,IntPtr data,uint flags); }
 static string ShortcutTarget(string path){
  var link=new ShellLink();
  try{((IPersistFile)link).Load(path,0);var target=new StringBuilder(32768);return ((IShellLinkW)link).GetPath(target,target.Capacity,IntPtr.Zero,4)==0?target.ToString():"";}
  finally{Marshal.FinalReleaseComObject(link);}
 }
 const string Current="0.6.3",ProductionRegistry=@"Software\Microsoft\Windows\CurrentVersion\Uninstall\ServerInspection.Desktop";
 static readonly string[] Previous={"0.4.0","0.5.0","0.6.0","0.6.1","0.6.2"};
 const string Sha="48d1892809ac34d21aed7b21b3fbf6d6a4273b34a6637215e02f2d8fcefcb38e";
 static string Hash(string path){using(var s=File.OpenRead(path))using(var a=SHA256.Create())return BitConverter.ToString(a.ComputeHash(s)).Replace("-","").ToLowerInvariant();}
 static void CloseCheck(){
  foreach(string prefix in new[]{@"Local\ServerInspection.Desktop.03.",@"Local\ServerInspection.Desktop.05."}){
   try{using(var m=Mutex.OpenExisting(prefix+Environment.UserName)){throw new IOException("请先退出巡航桌面程序，再继续安装或卸载。");}}catch(WaitHandleCannotBeOpenedException){}
  }
 }
 static bool Attr(string path,out FileAttributes a){try{a=File.GetAttributes(path);return true;}catch(FileNotFoundException){a=0;return false;}catch(DirectoryNotFoundException){a=0;return false;}}
 static void AssertLayout(string root){
  foreach(string leaf in new[]{"workspace","app-"+Current}.Concat(Previous.Select(v=>"app-"+v))){
   var path=Path.Combine(root,leaf);FileAttributes a;if(Attr(path,out a)&&((a&FileAttributes.ReparsePoint)!=0||(a&FileAttributes.Directory)==0))throw new IOException("安装目录不能使用文件或目录链接。");SetupIntegration.SafeChain(path);
  }
  foreach(string name in new[]{"Uninstall.exe","InstallGuard.exe","installation.log"}){
   string path=Path.Combine(root,name);FileAttributes a;if(Attr(path,out a)&&((a&FileAttributes.ReparsePoint)!=0||(a&FileAttributes.Directory)!=0))throw new IOException("安装文件不能指向链接。");
  }
 }
 static void VerifyPayload(string root){
  string app=SetupIntegration.VersionDir(root,Current);string node=Path.Combine(app,"node.exe");
  foreach(string p in new[]{node,Path.Combine(app,"ServerInspection.exe"),Path.Combine(app,"src","main.mjs")})
   if(!File.Exists(p)||(File.GetAttributes(p)&FileAttributes.ReparsePoint)!=0)throw new IOException("缺少应用文件，安装已停止。");
  if(Hash(node)!=Sha)throw new IOException("Node.js 官方运行时的 SHA-256 校验失败。");
  var cmd=new ProcessStartInfo(node,"-e \"const d=new(require('node:sqlite').DatabaseSync)(':memory:');process.exit(d.prepare('select 1 a').get().a!==1?3:0)\""){UseShellExecute=false,CreateNoWindow=true,WorkingDirectory=app};
  cmd.EnvironmentVariables.Remove("NODE_OPTIONS");cmd.EnvironmentVariables.Remove("NODE_PATH");
  using(var p=Process.Start(cmd)){if(!p.WaitForExit(9000)){p.Kill();throw new IOException("内置 SQLite 自检超时。");}if(p.ExitCode!=0)throw new IOException("内置 SQLite 自检失败。");}
  if(!File.Exists(Path.Combine(app,SetupIntegration.Manifest)))SetupIntegration.WriteManifest(app);
 }
 static void RegistryBinding(string root,string key,string legacy){
#if QA
  var qa=Regex.Match(key,@"^Software\\Microsoft\\Windows\\CurrentVersion\\Uninstall\\ServerInspection\.QA_([a-f0-9]{32})$");
  if(!qa.Success||!String.Equals(Path.GetFileName(Path.GetDirectoryName(root)),"release-qa-"+qa.Groups[1].Value,StringComparison.OrdinalIgnoreCase))throw new IOException("QA 卸载根目录与登记不匹配。");
#else
  if(!String.Equals(key,ProductionRegistry,StringComparison.Ordinal))throw new IOException("卸载登记不是巡航。");
#endif
  using(var hive=RegistryKey.OpenBaseKey(RegistryHive.CurrentUser,RegistryView.Registry64))using(var entry=hive.OpenSubKey(key)){
   if(entry==null||!String.Equals(legacy,entry.GetValue("PreviousLegacy","") as string,StringComparison.Ordinal)||!SetupIntegration.Equal(root,entry.GetValue("InstallLocation") as string)||!String.Equals(Current,entry.GetValue("DisplayVersion") as string,StringComparison.Ordinal)||!String.Equals("\""+Path.Combine(root,"Uninstall.exe")+"\"",entry.GetValue("UninstallString") as string,StringComparison.OrdinalIgnoreCase))throw new IOException("登记的安装位置、版本或卸载入口不匹配。");
  }
 }
 static string LinkKind(string root,string path){
#if QA
  string start=Path.Combine(root,"Test-Shortcuts","Start"),desktop=Path.Combine(root,"Test-Shortcuts","Desktop");
#else
  string start=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs),"巡航"),desktop=Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
#endif
  if(SetupIntegration.Equal(path,Path.Combine(start,"卸载巡航.lnk")))return "uninstall";
  if(SetupIntegration.Equal(path,Path.Combine(start,"巡航服务器巡检.lnk"))||SetupIntegration.Equal(path,Path.Combine(desktop,"巡航服务器巡检.lnk")))return "app";
  throw new IOException("快捷方式不在产品允许的位置。");
 }
 static bool LinkOwned(string root,string path,string kind){
  SetupIntegration.SafeChain(Path.GetDirectoryName(path));FileAttributes a;
  if(!Attr(path,out a))return false;if((a&(FileAttributes.ReparsePoint|FileAttributes.Directory))!=0)return false;
  string target;try{target=ShortcutTarget(path);}catch(COMException){return false;}if(kind=="uninstall")return SetupIntegration.Equal(target,Path.Combine(root,"Uninstall.exe"));
  return Previous.Concat(new[]{Current}).Any(v=>SetupIntegration.Equal(target,Path.Combine(root,"app-"+v,"ServerInspection.exe")));
 }
 static int Shortcut(string mode,string root,string path){
  string kind=LinkKind(root,path);SetupIntegration.SafeChain(Path.GetDirectoryName(path));FileAttributes a;
  bool exists=Attr(path,out a);if(mode=="desktop-link")return exists&&kind=="app"&&LinkOwned(root,path,kind)?0:1;
  if(mode=="shortcut-ready")return !exists||LinkOwned(root,path,kind)?0:1;
  if(!exists)return 0;
  if(!LinkOwned(root,path,kind)){Console.WriteLine("保留不属于巡航的同名快捷方式。");return 6;}
  using(File.Open(path,FileMode.Open,FileAccess.Read,FileShare.None)){}
  File.Delete(path);return 0;
 }
 static int Remove(string root,string legacy,string key,string mode){
  RegistryBinding(root,key,legacy);
  if(mode!="preserve"&&mode!="confirm"
#if QA
   &&mode!="qa-confirm"
#endif
  )throw new IOException("不支持的数据清理方式。");
  var plans=SetupIntegration.PlanVersions(root,new[]{Current});
  var notices=new List<string>();bool retainedLegacy=false,retainedUnknown=false;
  foreach(var v in legacy.Split(';').Distinct().Where(v=>Previous.Contains(v))){
   try{foreach(var p in SetupIntegration.PlanVersions(root,new[]{v}))plans.Add(p.Key,p.Value);}
   catch(IOException){retainedLegacy=true;notices.Add("旧版 "+v+" 的安装清单无法安全核实，已保留该目录。");}
  }
  SetupIntegration.CheckVersions(plans);
  string stub=Path.Combine(root,"Uninstall.exe");using(File.Open(stub,FileMode.Open,FileAccess.Read,FileShare.None)){}
  if(mode!="preserve"){
   bool allow=false;
#if QA
   if(mode=="qa-confirm")allow=true;
#endif
   if(!allow)allow=MessageBox.Show("即将永久删除巡航管理的配置、服务器资产、历史、AI 任务和加密凭据。无法恢复。\r\n\r\n工作区："+Path.Combine(root,"workspace")+"\r\n\r\n未识别文件会被保留。确认永久清除？","不可恢复的数据清除",MessageBoxButtons.YesNo,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)==DialogResult.Yes;
   if(!allow)throw new IOException("已取消数据清除，未卸载。");
   string result=WorkspaceCleanup.Remove(root,out retainedUnknown);if(result.Length>0)notices.Add(result);
  }
  SetupIntegration.DeleteVersions(plans);
  foreach(var notice in notices)Console.WriteLine(notice);
  return retainedUnknown&&retainedLegacy?12:retainedUnknown?10:retainedLegacy?11:0;
 }
 [STAThread]static int Main(string[] args){
  try{
   if(args.Length<2)return 2;
   var root=SetupIntegration.ValidateRoot(args[1]);
   if(args[0]=="desktop-link"||args[0]=="shortcut-ready"||args[0]=="remove-shortcut")return args.Length==3?Shortcut(args[0],root,args[2]):2;
   AssertLayout(root);CloseCheck();
   switch(args[0]){
    case "preflight":if(new DriveInfo(Path.GetPathRoot(root)).AvailableFreeSpace<230000000)throw new IOException("安装需要至少 230 MB 可用空间。");return 0;
    case "seal":VerifyPayload(root);return 0;
    case "remove":if(args.Length!=5)return 2;return Remove(root,args[2],args[3],args[4]);
    default:return 2;
   }
  }catch(Exception e){Console.WriteLine(e.Message);return 1;}
 }
}
