using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

static class SetupIntegration {
 public const string Manifest=".inspection-files";
 public static string EqPath(string s){return Path.GetFullPath(s).TrimEnd(Path.DirectorySeparatorChar);}
 public static bool Equal(string a,string b){try{return String.Equals(EqPath(a),EqPath(b),StringComparison.OrdinalIgnoreCase);}catch{return false;}}
 static bool ChildOf(string path,string root){return EqPath(path).StartsWith(EqPath(root)+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase);}
 public static string VersionDir(string root,string release){
  Version v;if(!Version.TryParse(release,out v)||v.Revision>=0||release.IndexOfAny(new[]{'\\','/'})>=0)throw new IOException("版本信息不合法。");
  return Path.Combine(root,"app-"+release);
 }
 public static string ValidateRoot(string input){
  if(String.IsNullOrWhiteSpace(input)||!Path.IsPathRooted(input)||input.StartsWith(@"\\",StringComparison.Ordinal))throw new IOException("请选择此电脑上的本地文件夹。");
  var p=EqPath(input);if(!String.Equals(Path.GetFileName(p),"ServerInspection",StringComparison.OrdinalIgnoreCase)||p.Length>200)throw new IOException("请选择名为 ServerInspection 的应用目录，或通过浏览选择它的上级文件夹。");
  string drive=Path.GetPathRoot(p);
  if(new DriveInfo(drive).DriveType!=DriveType.Fixed)throw new IOException("请选择本机固定磁盘上的安装位置。");
  foreach(var special in new[]{Environment.GetFolderPath(Environment.SpecialFolder.Windows),Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData)}){
   if(special.Length>0&&(Equal(p,special)||ChildOf(p,special)))throw new IOException("当前用户安装不能放在系统目录或公共程序目录。");
  }
  SafeChain(p);return p;
 }
 public static void SafeChain(string path){
  var next=new DirectoryInfo(path);
  while(next!=null){
   try{var attr=File.GetAttributes(next.FullName);if((attr&FileAttributes.ReparsePoint)!=0||(attr&FileAttributes.Directory)==0)throw new IOException("目录不能经过符号链接、文件或重解析点。");}
   catch(FileNotFoundException){}catch(DirectoryNotFoundException){}
   next=next.Parent;
  }
 }
 static bool Allowed(string rel){
  if(new[]{"ServerInspection.exe","Uninstall.exe","node.exe","README.md","NODE-LICENSE.txt","config.example.json","fleet-template.csv","notifications.example.json"}.Contains(rel,StringComparer.Ordinal))return true;
  var names=rel.Split('/');
  if(names.Length!=2||names[1].Length>100||names[1].IndexOfAny(Path.GetInvalidFileNameChars())>=0||names[1]=="."||names[1]=="..")return false;
  var ext=Path.GetExtension(names[1]);
  return names[0]=="src"&&ext==".mjs"||names[0]=="web"&&(ext==".html"||ext==".js"||ext==".css")||names[0]=="linux-agent"&&(ext==".py"||ext==".service"||ext==".example");
 }
 static string PayloadPath(string app,string relative){
  if(!Allowed(relative))throw new IOException("安装清单中存在未知文件。");
  var path=Path.GetFullPath(Path.Combine(app,relative.Replace('/',Path.DirectorySeparatorChar)));
  if(!ChildOf(path,app))throw new IOException("文件超出应用目录。");
  SafeChain(Path.GetDirectoryName(path));
  if(File.Exists(path)&&(File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)throw new IOException("应用文件不允许使用链接。");
  return path;
 }
 public static void WriteManifest(string app){
  var found=new List<string>();
  foreach(var f in Directory.GetFiles(app))if(Allowed(Path.GetFileName(f)))found.Add(Path.GetFileName(f));
  foreach(var d in new[]{"src","web","linux-agent"}){
   var root=Path.Combine(app,d);SafeChain(root);
   if(Directory.Exists(root))foreach(var f in Directory.GetFiles(root)){var entry=d+"/"+Path.GetFileName(f);if(Allowed(entry))found.Add(entry);}
  }
  foreach(var f in found)PayloadPath(app,f);
  using(var stream=new FileStream(Path.Combine(app,Manifest),FileMode.CreateNew,FileAccess.Write))using(var w=new StreamWriter(stream)){foreach(var file in found.OrderBy(x=>x,StringComparer.Ordinal))w.WriteLine(file);}
 }
 public static Dictionary<string,string[]> PlanVersions(string root,string[] versions){
  SafeChain(root);var list=new Dictionary<string,string[]>();
  foreach(var v in versions){
   string app=VersionDir(root,v);if(!Directory.Exists(app))continue;
   SafeChain(app);string m=Path.Combine(app,Manifest);
   if(!File.Exists(m))throw new IOException("缺少安装清单，已保留未知文件。");
   if(new FileInfo(m).Length>65536||(File.GetAttributes(m)&FileAttributes.ReparsePoint)!=0)throw new IOException("安装清单无效。");
   var files=File.ReadAllLines(m).Select(rel=>PayloadPath(app,rel)).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
   if(files.Length<5||files.Length>200)throw new IOException("安装清单无效。");
   list.Add(app,files);
  }
  return list;
 }
 public static void CheckVersions(Dictionary<string,string[]> list){
  foreach(var app in list.Keys){
   SafeChain(app);
   foreach(var f in list[app].Concat(new[]{Path.Combine(app,Manifest)})){
    SafeChain(Path.GetDirectoryName(f));
    if(File.Exists(f)){if((File.GetAttributes(f)&FileAttributes.ReparsePoint)!=0)throw new IOException("安装文件不能为链接。");using(File.Open(f,FileMode.Open,FileAccess.Read,FileShare.None)){}}
   }
  }
 }
 public static void DeleteVersions(Dictionary<string,string[]> list){
  CheckVersions(list);
  foreach(var app in list.Keys){
   foreach(var f in list[app])if(File.Exists(f)){SafeChain(Path.GetDirectoryName(f));if((File.GetAttributes(f)&FileAttributes.ReparsePoint)!=0)throw new IOException("安装文件不能为链接。");File.Delete(f);}
   File.Delete(Path.Combine(app,Manifest));
   foreach(var relative in new[]{"src","web","linux-agent"})DeleteEmpty(Path.Combine(app,relative));
   DeleteEmpty(app);
  }
 }
 public static void RemoveVersions(string root,string[] versions){DeleteVersions(PlanVersions(root,versions));}
 static void DeleteEmpty(string path){if(Directory.Exists(path)&&!Directory.EnumerateFileSystemEntries(path).Any())Directory.Delete(path);}
}
