using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Text;
using Microsoft.Win32.SafeHandles;

static class WorkspaceCleanup {
 const uint ReadAttributes=0x80,DeleteAccess=0x10000,OpenExisting=3,OpenReparse=0x00200000,BackupSemantics=0x02000000;
 const uint DirectoryFlag=0x10,ReparseFlag=0x400;
 [StructLayout(LayoutKind.Sequential)]struct FileInfoByHandle { public uint attrs,creationLow,creationHigh,accessLow,accessHigh,writeLow,writeHigh,volume,sizeHigh,sizeLow,links,indexHigh,indexLow; }
 [StructLayout(LayoutKind.Sequential)]struct Disposition { [MarshalAs(UnmanagedType.U1)] public bool DeleteFile; }
 [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]static extern SafeFileHandle CreateFileW(string path,uint access,uint share,IntPtr security,uint creation,uint flags,IntPtr template);
 [DllImport("kernel32.dll",SetLastError=true)]static extern bool GetFileInformationByHandle(SafeFileHandle handle,out FileInfoByHandle info);
 [DllImport("kernel32.dll",SetLastError=true)]static extern bool SetFileInformationByHandle(SafeFileHandle handle,int kind,ref Disposition data,uint size);
  [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]static extern uint GetFinalPathNameByHandleW(SafeFileHandle handle,StringBuilder path,uint size,uint flags);
 static void CheckPath(SafeFileHandle handle,string expected){
  var value=new StringBuilder(32768);var n=GetFinalPathNameByHandleW(handle,value,(uint)value.Capacity,0);
  if(n==0||n>=value.Capacity)throw Failure("无法确定工作区实际路径");
  var verified=value.ToString();if(verified.StartsWith(@"\\?\",StringComparison.Ordinal))verified=verified.Substring(4);
  if(!SetupIntegration.Equal(verified,expected))throw new IOException("打开的实际路径与工作区不匹配，未清除数据。");
 }
 static IOException Failure(string message){return new IOException(message+" ("+new Win32Exception(Marshal.GetLastWin32Error()).Message+")");}
 static FileInfoByHandle InspectHandle(SafeFileHandle handle,bool directory){
  FileInfoByHandle info;if(!GetFileInformationByHandle(handle,out info))throw Failure("无法检查工作区文件");
  if((info.attrs&ReparseFlag)!=0||((info.attrs&DirectoryFlag)!=0)!=directory||(!directory&&info.links!=1))throw new IOException("工作区包含链接或非预期的文件类型；未清除数据。");
  return info;
 }
 static SafeFileHandle Open(string p,bool dir,bool deleting=false){
  var h=CreateFileW(p,ReadAttributes|(deleting?DeleteAccess:0),dir?3u:0u,IntPtr.Zero,OpenExisting,OpenReparse|(dir?BackupSemantics:0u),IntPtr.Zero);
  if(h.IsInvalid){h.Dispose();throw Failure("工作区文件被占用或无法访问");}
  try{var info=InspectHandle(h,dir);CheckPath(h,p);if(deleting&&(info.attrs&1)!=0)throw new IOException("工作区包含只读文件，未清除数据。");return h;}catch{h.Dispose();throw;}
 }
 static bool Attr(string path,out FileAttributes attributes){try{attributes=File.GetAttributes(path);return true;}catch(FileNotFoundException){attributes=0;return false;}catch(DirectoryNotFoundException){attributes=0;return false;}}
 static readonly string[] RootFiles={"config.local.json","config.example.json"};
 static readonly string[] DataFiles={"inspection.sqlite","analysis.sqlite","inventory.json","notification-settings.json","model-settings.enc","analysis-policy.json"};
 static bool Owned(string file,string[] allowed){
  foreach(var name in allowed){
   if(String.Equals(file,name,StringComparison.OrdinalIgnoreCase))return true;
   if(name.EndsWith(".sqlite",StringComparison.OrdinalIgnoreCase)&&new[]{"-wal","-shm","-journal"}.Any(s=>String.Equals(file,name+s,StringComparison.OrdinalIgnoreCase)))return true;
   if(Regex.IsMatch(file,"^"+Regex.Escape(name)+@"\.(?:[a-f0-9]{32}|[a-f0-9]{8}-[a-f0-9]{4}-[a-f0-9]{4}-[a-f0-9]{4}-[a-f0-9]{12})\.tmp$",RegexOptions.IgnoreCase))return true;
  }
  return false;
 }
 static void Scan(string directory,string[] allowed,bool isData,List<string> files,ref int unknown){
  foreach(var path in Directory.GetFileSystemEntries(directory)){
   if(!SetupIntegration.Equal(Path.GetDirectoryName(path),directory))throw new IOException("工作区路径越界。");
   FileAttributes attr;if(!Attr(path,out attr))throw new IOException("工作区在检查中发生改变；请重试。");
   if((attr&FileAttributes.ReparsePoint)!=0)throw new IOException("工作区包含符号链接或重解析点；未清除数据。");
   var name=Path.GetFileName(path);
   if((attr&FileAttributes.Directory)!=0){
    if(!isData&&String.Equals(name,"data",StringComparison.OrdinalIgnoreCase))continue;
    unknown++;continue;
   }
   if(Owned(name,allowed))files.Add(path);
   else{using(var h=Open(path,false)){} unknown++;}
  }
 }
 public static string Remove(string root,out bool retainedUnknown){
  retainedUnknown=false;root=SetupIntegration.ValidateRoot(root);
  string workspace=Path.Combine(root,"workspace"),data=Path.Combine(workspace,"data");
  FileAttributes wa;if(!Attr(workspace,out wa))return "";
  if((wa&FileAttributes.Directory)==0||(wa&FileAttributes.ReparsePoint)!=0)throw new IOException("工作区不是可清除的普通目录。");
  var files=new List<string>();var handles=new List<SafeFileHandle>();int unknown=0;bool dataExists=false;
  using(var rootHandle=Open(root,true)){
   using(var workHandle=Open(workspace,true)){
    SafeFileHandle dataHandle=null;
    try{
     FileAttributes da;
     dataExists=Attr(data,out da);
     if(dataExists){if((da&FileAttributes.Directory)==0||(da&FileAttributes.ReparsePoint)!=0)throw new IOException("数据目录不是普通目录。");dataHandle=Open(data,true);}
     Scan(workspace,RootFiles,false,files,ref unknown);
     if(dataExists)Scan(data,DataFiles,true,files,ref unknown);
     // Open every allowlisted file exclusively and pin the directory chain before marking any as deleted.
     foreach(var file in files)handles.Add(Open(file,false,true));
     // A second enumeration detects a changed workspace before any destructive operation.
     var again=new List<string>();int unknownAgain=0;Scan(workspace,RootFiles,false,again,ref unknownAgain);
     if(dataExists)Scan(data,DataFiles,true,again,ref unknownAgain);
     if(unknownAgain!=unknown||!again.OrderBy(x=>x,StringComparer.OrdinalIgnoreCase).SequenceEqual(files.OrderBy(x=>x,StringComparer.OrdinalIgnoreCase),StringComparer.OrdinalIgnoreCase))throw new IOException("工作区在检查中发生改变；请重试。");
     CheckPath(rootHandle,root);CheckPath(workHandle,workspace);if(dataHandle!=null)CheckPath(dataHandle,data);
     for(int i=0;i<handles.Count;i++){InspectHandle(handles[i],false);CheckPath(handles[i],files[i]);}
     var marked=new List<SafeFileHandle>();
     try{
      foreach(var handle in handles){var d=new Disposition{DeleteFile=true};if(!SetFileInformationByHandle(handle,4,ref d,(uint)Marshal.SizeOf(typeof(Disposition))))throw Failure("无法标记工作区文件以删除");marked.Add(handle);}
     }catch(Exception original){
      bool rolledBack=true;foreach(var handle in marked){var cancel=new Disposition{DeleteFile=false};if(!SetFileInformationByHandle(handle,4,ref cancel,(uint)Marshal.SizeOf(typeof(Disposition))))rolledBack=false;}
      throw new IOException(rolledBack?"数据清除失败，已取消全部删除标记。":"数据清除未完成且部分删除标记无法取消；请检查工作区现存数据。",original);
     }
    }finally{foreach(var h in handles)h.Dispose();if(dataHandle!=null)dataHandle.Dispose();}
    if(dataExists&&Directory.Exists(data)&&!Directory.EnumerateFileSystemEntries(data).Any())Directory.Delete(data);
   }
   if(Directory.Exists(workspace)&&!Directory.EnumerateFileSystemEntries(workspace).Any())Directory.Delete(workspace);
  }
  retainedUnknown=unknown>0;
  return unknown>0?"已清除巡航管理的数据；保留了未识别的文件或目录，请按需人工检查工作区。":"用户数据已清除。";
 }
}
