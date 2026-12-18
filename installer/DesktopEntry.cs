using System;
using System.Drawing;
using System.IO;
using System.Threading;
using System.Reflection;
using System.Windows.Forms;

[assembly:AssemblyTitle("巡航服务器巡检")]
[assembly:AssemblyProduct("巡航服务器巡检")]
[assembly:AssemblyVersion("0.6.3.0")]

static class DesktopEntry {
 [STAThread]public static int Main(string[] arguments){
  Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
  if(arguments.Length>0&&arguments[0]=="--native-layout-smoke")return RunLayoutSmoke(arguments);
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
      wait.SuspendLayout();var label=DeskStyle.Label("正在准备巡航桌面端…",DeskStyle.Section);label.Dock=DockStyle.Fill;label.AutoSize=false;label.TextAlign=ContentAlignment.MiddleCenter;wait.Controls.Add(label);DeskStyle.FinishDpiLayout(wait,new Size(320,110));wait.Show();wait.Refresh();Application.DoEvents();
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
 static int RunLayoutSmoke(string[] arguments){
  // This path never installs, opens the owner's workspace or starts DesktopEngine.
  // The directory must be new and named for this isolated test.
  if(arguments.Length!=3)return 2;
  int dpi;if(!Int32.TryParse(arguments[2],out dpi))return 2;
  var root=Path.GetFullPath(arguments[1]);if(Directory.Exists(root)||File.Exists(root)||!Path.GetFileName(root).StartsWith("native-layout-",StringComparison.Ordinal))return 2;
  var result=Path.Combine(root,"native-layout-smoke.txt");
  try{
   Directory.CreateDirectory(root);var workspace=Path.Combine(root,"workspace");Directory.CreateDirectory(workspace);
   DeskStyle.UseLayoutTestDpi(dpi);
   using(var form=new DesktopForm(AppDomain.CurrentDomain.BaseDirectory,workspace,false)){
    form.Shown+=(sender,e)=>{
     try{
      form.VerifyLayout(Path.Combine(root,"main-layout.txt"));
      using(var dialog=new AssetEditor())CheckDialog(form,dialog,root,"asset");
      using(var dialog=new ConfigEditor(workspace))CheckDialog(form,dialog,root,"advanced");
      foreach(var tab in new[]{"notice","analysis","model"}){
       using(var dialog=new OperationsDialog(null,null,tab,true))CheckDialog(form,dialog,root,tab);
      }
      File.WriteAllText(result,"PASS: target "+dpi+" DPI; actual display "+DeskStyle.DisplayDpi+" DPI; native main pages and all dialogs checked; isolated, no engine.");
     }catch(Exception ex){File.WriteAllText(result,"FAIL: "+ex);Environment.ExitCode=1;}
     finally{form.Close();}
    };
    Application.Run(form);
   }
   return Environment.ExitCode;
  }catch(Exception ex){try{File.WriteAllText(result,"FAIL: "+ex);}catch{}return 1;}
 }
 static void CheckDialog(Form owner,Form dialog,string root,string name){
  dialog.Show(owner);dialog.PerformLayout();dialog.Refresh();Application.DoEvents();
  if(dialog.Width<=0||dialog.Height<=0||!Screen.FromControl(dialog).WorkingArea.Contains(dialog.Bounds))throw new InvalidOperationException(name+" dialog exceeds monitor work area");
  using(var image=new Bitmap(dialog.Width,dialog.Height)){
   dialog.DrawToBitmap(image,new Rectangle(0,0,dialog.Width,dialog.Height));
   image.Save(Path.Combine(root,name+".png"),System.Drawing.Imaging.ImageFormat.Png);
  }
  CheckTextControls(dialog,name);
  CheckScrollAccess(dialog,name);
  dialog.Close();
 }
 // For scrolling forms, verify that the last actionable child can actually be
 // brought into view. Merely checking its logical bounds would miss an
 // unreachable save button in a clipped settings panel.
 static void CheckScrollAccess(Control parent,string name){
  var scroll=parent as ScrollableControl;
  if(scroll!=null&&scroll.AutoScroll&&scroll.VerticalScroll.Visible){
   Control last=null;int bottom=Int32.MinValue;
   foreach(var child in VisibleDescendants(scroll)){
    if(!(child is Button)&&!(child is CheckBox)&&!(child is TextBox)&&!(child is ComboBox))continue;
    int y=child.RectangleToScreen(child.ClientRectangle).Bottom;
    if(y>bottom&&child.Height<=scroll.ClientSize.Height){last=child;bottom=y;}
   }
   if(last!=null){
    var original=scroll.AutoScrollPosition;
    scroll.ScrollControlIntoView(last);scroll.PerformLayout();Application.DoEvents();
    var target=last.RectangleToScreen(last.ClientRectangle);var view=scroll.RectangleToScreen(scroll.ClientRectangle);
    if(target.Top<view.Top-DeskStyle.ScalePixels(2)||target.Bottom>view.Bottom+DeskStyle.ScalePixels(2))
     throw new InvalidOperationException(name+" scrolling did not reach: "+last.AccessibleName+" "+last.Text);
    scroll.AutoScrollPosition=new Point(-original.X,-original.Y);
   }
  }
  foreach(Control child in parent.Controls)if(child.Visible)CheckScrollAccess(child,name);
 }
 static System.Collections.Generic.IEnumerable<Control> VisibleDescendants(Control parent){
  foreach(Control child in parent.Controls){if(!child.Visible)continue;yield return child;foreach(var nested in VisibleDescendants(child))yield return nested;}
 }
 static void CheckTextControls(Control parent,string name){
  foreach(Control child in parent.Controls){
   if(!child.Visible)continue;
   if(child is Button||child is CheckBox||child is Label){
    if(child.Width<=0||child.Height<=0)throw new InvalidOperationException(name+" has invisible text control: "+child.Text);
    var label=child as Label;
    if(!String.IsNullOrEmpty(child.Text)&&(label==null||!label.AutoEllipsis)){
     using(var graph=child.CreateGraphics()){
      // Use actual text rendering metrics and the measured control bounds,
      // not the intended design size. Allow multiline labels to wrap.
      var flags=TextFormatFlags.NoPadding|TextFormatFlags.NoPrefix;
      int available=Math.Max(1,child.ClientSize.Width-child.Padding.Horizontal);
      if(child is CheckBox)available=Math.Max(1,available-DeskStyle.ScalePixels(20));
      var natural=TextRenderer.MeasureText(graph,child.Text,child.Font,new Size(Int32.MaxValue,Int32.MaxValue),flags|TextFormatFlags.SingleLine);
      var measured=label!=null?TextRenderer.MeasureText(graph,child.Text,child.Font,new Size(available,Int32.MaxValue),flags|TextFormatFlags.WordBreak):natural;
      if(measured.Height>child.ClientSize.Height+DeskStyle.ScalePixels(2)||label==null&&natural.Width>available+DeskStyle.ScalePixels(2))
       throw new InvalidOperationException(name+" clipped text: "+child.Text+" client="+child.ClientSize+" text="+measured);
     }
    }
   }
   CheckTextControls(child,name);
  }
 }
}
