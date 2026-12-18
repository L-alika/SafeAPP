using System;
using System.Drawing;
using System.IO;
using System.Threading;
using System.Reflection;
using System.Windows.Forms;

[assembly:AssemblyTitle("巡航服务器巡检")]
[assembly:AssemblyProduct("巡航服务器巡检")]
[assembly:AssemblyVersion("0.6.1.0")]

static class DesktopEntry {
 [STAThread]public static int Main(string[] arguments){
  Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
  string installRoot=null, result=null;
  bool smoke=arguments.Length==2&&arguments[0]=="--native-smoke";
  if(smoke){
   installRoot=Path.GetFullPath(arguments[1]);
   if(Directory.Exists(installRoot)||!Path.GetFileName(installRoot).StartsWith("native-test-",StringComparison.Ordinal))return 2;
  }
  try{
   bool first;
   using(var mutex=new Mutex(true,"Local\\ServerInspection.Desktop.03."+Environment.UserName+(smoke?".test":""),out first)){
    if(!first){if(!smoke)MessageBox.Show("巡航桌面端已经打开，请从任务栏切换过去。","巡航");return 0;}
    string directory,workspace;
#if PORTABLE
    if(installRoot==null)installRoot=SetupProgram.UserRoot;
    if(smoke)directory=SetupProgram.InstallTo(installRoot);
    else{
     using(var wait=new Form{Text="巡航",StartPosition=FormStartPosition.CenterScreen,FormBorderStyle=FormBorderStyle.FixedDialog,ClientSize=new Size(440,110),ControlBox=false,BackColor=DeskStyle.Surface}){
      var label=DeskStyle.Label("正在准备巡航桌面端…",DeskStyle.Section);label.Location=new Point(26,33);wait.Controls.Add(label);wait.Show();wait.Refresh();Application.DoEvents();
      directory=SetupProgram.InstallTo(installRoot);
     }
    }
    workspace=Path.Combine(installRoot,"workspace");
#else
    directory=AppDomain.CurrentDomain.BaseDirectory;
    workspace=Path.GetFullPath(Path.Combine(directory,"..","workspace"));
    if(smoke)Directory.CreateDirectory(installRoot);
#endif
    if(!Directory.Exists(workspace))throw new InvalidOperationException("巡航工作目录尚未初始化。请运行项目提供的桌面 EXE。");
    if(smoke)result=Path.Combine(installRoot,"native-smoke.txt");
    using(var window=new DesktopForm(directory,workspace,!smoke)){
     if(smoke)window.Shown+=async(s,e)=>await window.VerifyNative(result);
     Application.Run(window);
    }
    return Environment.ExitCode;
   }
  }catch(Exception e){
   if(smoke){try{Directory.CreateDirectory(installRoot);File.WriteAllText(Path.Combine(installRoot,"native-smoke.txt"),"FAIL: "+e);}catch{}}
   else MessageBox.Show("巡航未能启动："+e.Message,"巡航",MessageBoxButtons.OK,MessageBoxIcon.Error);
   return 1;
  }
 }
}
