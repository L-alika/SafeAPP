using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Text;
using System.Windows.Forms;

static class DeskStyle {
 public static readonly Color Navy=Color.FromArgb(16,34,58), Surface=Color.FromArgb(242,246,251), Border=Color.FromArgb(220,229,241), Ink=Color.FromArgb(21,40,65), Sub=Color.FromArgb(78,99,125), Blue=Color.FromArgb(28,87,162), Green=Color.FromArgb(10,109,88), Red=Color.FromArgb(152,38,71), Gold=Color.FromArgb(146,80,13);
 // Authored in 96-DPI logical pixels; point fonts already scale with the display.
 static float actualDpi=ReadDisplayDpi(), requestedDpi=0;
 static float ReadDisplayDpi(){using(var graphics=Graphics.FromHwnd(IntPtr.Zero))return graphics.DpiX;}
 public static float ScaleFactor {get{return (requestedDpi>0?requestedDpi:actualDpi)/96f;}}
 public static int ScalePixels(int logical){return Math.Max(1,(int)Math.Round(logical*ScaleFactor));}
 public static SizeF DesignDpi {get{float basis=requestedDpi>0?actualDpi*96f/requestedDpi:96f;return new SizeF(basis,basis);}}
 public static Font Body=new Font("Microsoft YaHei UI",10), Small=new Font("Microsoft YaHei UI",9), Title=new Font("Microsoft YaHei UI",24,FontStyle.Bold), Section=new Font("Microsoft YaHei UI",15,FontStyle.Bold);
 // Isolated layout test only. Emulate geometry and text pixels without changing
 // desktop scaling or persistent configuration.
 internal static void UseLayoutTestDpi(int dpi){
  if(dpi!=96&&dpi!=120&&dpi!=144&&dpi!=192)throw new ArgumentException("Unsupported layout test DPI");
  requestedDpi=dpi;float ratio=dpi/actualDpi;
  Body=new Font("Microsoft YaHei UI",10*ratio);Small=new Font("Microsoft YaHei UI",9*ratio);
  Title=new Font("Microsoft YaHei UI",24*ratio,FontStyle.Bold);Section=new Font("Microsoft YaHei UI",15*ratio,FontStyle.Bold);
 }
 internal static float DisplayDpi {get{return actualDpi;}}
 public static void FitWindow(Form form,Size logicalMinimum){
  var screen=Screen.FromControl(form).WorkingArea;
  var maxWidth=Math.Max(1,screen.Width-8);var maxHeight=Math.Max(1,screen.Height-8);
  form.MinimumSize=new Size(Math.Min(maxWidth,ScalePixels(logicalMinimum.Width)),Math.Min(maxHeight,ScalePixels(logicalMinimum.Height)));
  if(form.WindowState!=FormWindowState.Normal)return;
  var width=Math.Min(maxWidth,Math.Max(form.MinimumSize.Width,form.Width));
  var height=Math.Min(maxHeight,Math.Max(form.MinimumSize.Height,form.Height));
  form.Size=new Size(width,height);
  if(!screen.Contains(form.Bounds)){
   form.Location=new Point(Math.Max(screen.Left,Math.Min(form.Left,screen.Right-width)),Math.Max(screen.Top,Math.Min(form.Top,screen.Bottom-height)));
  }
 }
 public static void FinishDpiLayout(Form form,Size logicalMinimum){
  form.AutoScaleDimensions=DesignDpi;form.AutoScaleMode=AutoScaleMode.Dpi;
  form.ResumeLayout(false);form.PerformAutoScale();form.PerformLayout();
  form.Load+=(s,e)=>FitWindow(form,logicalMinimum);
 }
 internal static Font Mono(){return new Font("Consolas",10*(requestedDpi>0?requestedDpi/actualDpi:1f));}
 public static Label Label(string text,Font font=null){return new Label{Text=text,Font=font??Body,ForeColor=Ink,AutoSize=true,UseMnemonic=false,TextAlign=ContentAlignment.MiddleLeft};}
 public static Button Button(string text,bool primary=false){
  var b=new Button{Text=text,AutoSize=true,AutoSizeMode=AutoSizeMode.GrowAndShrink,MinimumSize=new Size(92,36),FlatStyle=FlatStyle.Flat,UseVisualStyleBackColor=false,BackColor=primary?Blue:Color.White,ForeColor=primary?Color.White:Blue,Padding=new Padding(9,0,9,0),Margin=new Padding(0,0,8,0),UseMnemonic=false,Font=Body};
  b.FlatAppearance.BorderColor=primary?Blue:Border;b.FlatAppearance.MouseOverBackColor=primary?Color.FromArgb(21,69,131):Color.FromArgb(231,241,251);b.EnabledChanged+=(sender,e)=>{b.BackColor=b.Enabled?(primary?Blue:Color.White):Color.FromArgb(237,242,248);b.FlatAppearance.BorderColor=b.Enabled&&primary?Blue:Border;};return b;
 }
 public static DataGridView Grid(params string[] headers){
  var g=new DataGridView{Dock=DockStyle.Fill,ReadOnly=true,AllowUserToAddRows=false,AllowUserToDeleteRows=false,AllowUserToResizeRows=false,MultiSelect=false,SelectionMode=DataGridViewSelectionMode.FullRowSelect,RowHeadersVisible=false,BackgroundColor=Color.White,BorderStyle=BorderStyle.None,CellBorderStyle=DataGridViewCellBorderStyle.SingleHorizontal,GridColor=Border,AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.Fill,EnableHeadersVisualStyles=false,ColumnHeadersHeight=38,ColumnHeadersHeightSizeMode=DataGridViewColumnHeadersHeightSizeMode.AutoSize,Font=Body};
  g.RowTemplate.Height=38;g.HandleCreated+=(sender,e)=>{g.RowTemplate.Height=ScalePixels(38);g.RowTemplate.MinimumHeight=Math.Max(ScalePixels(32),g.Font.Height+ScalePixels(8));g.AutoSizeRowsMode=DataGridViewAutoSizeRowsMode.DisplayedCellsExceptHeaders;};g.DefaultCellStyle.Padding=new Padding(6,0,5,0);g.ColumnHeadersDefaultCellStyle.Padding=new Padding(6,0,5,0);g.ColumnHeadersDefaultCellStyle.BackColor=Color.FromArgb(232,240,250);g.ColumnHeadersDefaultCellStyle.ForeColor=Navy;
  g.DefaultCellStyle.ForeColor=Ink;g.DefaultCellStyle.SelectionForeColor=Navy;g.DefaultCellStyle.SelectionBackColor=Color.FromArgb(220,237,252);
  g.AlternatingRowsDefaultCellStyle.BackColor=Color.FromArgb(249,251,254);
  foreach(var h in headers){int i=g.Columns.Add("c"+g.Columns.Count,h);g.Columns[i].SortMode=DataGridViewColumnSortMode.NotSortable;g.Columns[i].MinimumWidth=65;}
  return g;
 }
 public static FlowLayoutPanel Bar(){return new FlowLayoutPanel{Dock=DockStyle.Fill,WrapContents=false,AutoScroll=true,Margin=new Padding(0,1,0,1),Padding=new Padding(0,3,0,0)};}
 public static Label Inline(string text){var l=Label(text,Small);l.Margin=new Padding(0,10,8,0);l.ForeColor=Sub;return l;}
 public static TextBox Input(string name,int width=160){return new TextBox{AccessibleName=name,Width=width,Font=Body,Margin=new Padding(0,8,12,0)};}
 public static ComboBox Choice(string name,int width=150){return new ComboBox{AccessibleName=name,Width=width,DropDownStyle=ComboBoxStyle.DropDownList,Font=Body,Margin=new Padding(0,8,12,0)};}
 public static string Level(string s){
  switch(s){case "ok":return "正常";case "warning":return "预警";case "critical":return "严重";case "unknown":return "未知";case "partial":return "未检全";case "untested":return "未巡检";case "paused":return "已暂停";case "stale":return "数据陈旧";default:return "待巡检";}
 }
 public static Color LevelColor(string s){return s=="critical"?Red:s=="warning"||s=="partial"||s=="stale"?Gold:s=="ok"?Green:Sub;}
}
sealed class TrendView:Control {
 readonly Color[] colors={DeskStyle.Blue,DeskStyle.Green,DeskStyle.Gold,DeskStyle.Red};
 readonly string[] names={"CPU","内存","磁盘","HTTP 延迟"};
 readonly string[] units={"%","%","%"," ms"};
 readonly List<double?[]> samples=new List<double?[]>();
 public TrendView(){DoubleBuffered=true;BackColor=Color.White;Dock=DockStyle.Fill;AccessibleName="CPU、内存、磁盘和延迟趋势";}
 public int SampleCount {get{return samples.Count;}}
 public void SetData(object[] values){
  samples.Clear();foreach(var o in values){
   var m=DesktopEngine.AsMap(DesktopEngine.At(DesktopEngine.AsMap(o),"metrics"));
   double? max=null;foreach(var d in DesktopEngine.Seq(DesktopEngine.At(m,"disks"))){var n=Value(DesktopEngine.AsMap(d),"used");if(n.HasValue&&(!max.HasValue||n.Value>max.Value))max=n;}
   samples.Add(new[]{Value(m,"cpu"),Value(m,"memory"),max,Value(m,"latency")});
  }
  Invalidate();
 }
 static double? Value(IDictionary<string,object> d,string k){var o=DesktopEngine.At(d,k);if(o==null)return null;try{return Convert.ToDouble(o);}catch{return null;}}
 protected override void OnPaint(PaintEventArgs e){
  base.OnPaint(e);e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;
  int count=0;var channels=new List<int>();
  for(int c=0;c<4;c++){bool any=false;foreach(var s in samples)if(s[c].HasValue){any=true;break;}if(any){count++;channels.Add(c);}}
  int margin=DeskStyle.ScalePixels(10);
  if(count==0){TextRenderer.DrawText(e.Graphics,"暂无趋势数据",DeskStyle.Body,new Rectangle(margin,margin,Math.Max(1,Width-2*margin),Math.Max(1,Height-2*margin)),DeskStyle.Sub,TextFormatFlags.NoPrefix|TextFormatFlags.WordBreak);return;}
  int cols=Math.Min(count,Math.Max(1,Width/DeskStyle.ScalePixels(172)));
  if(count==4&&cols==3)cols=2;
  int rows=(count+cols-1)/cols;
  int cellWidth=Math.Max(1,(Width-margin*2)/cols), cellHeight=Math.Max(1,(Height-margin*2)/rows);
  int titleHeight=(int)Math.Ceiling(DeskStyle.Body.GetHeight(e.Graphics))+DeskStyle.ScalePixels(4),legendHeight=(int)Math.Ceiling(DeskStyle.Small.GetHeight(e.Graphics))+DeskStyle.ScalePixels(3);
  var flags=TextFormatFlags.NoPrefix|TextFormatFlags.SingleLine|TextFormatFlags.EndEllipsis;
  foreach(var c in channels){
   int index=channels.IndexOf(c),x=margin+(index%cols)*cellWidth,y=margin+(index/cols)*cellHeight;
   int w=Math.Max(1,cellWidth-margin),h=cellHeight-titleHeight-legendHeight-DeskStyle.ScalePixels(8);
   var origin=new Point(x,y+titleHeight+legendHeight);
   double peak=c==3?100:100, min=Double.MaxValue, max=0;
   foreach(var s in samples)if(s[c].HasValue){min=Math.Min(min,s[c].Value);max=Math.Max(max,s[c].Value);}
   if(c==3)peak=Math.Max(100,max*1.15);
   TextRenderer.DrawText(e.Graphics,names[c],DeskStyle.Body,new Rectangle(x,y,w,Math.Min(cellHeight,titleHeight)),DeskStyle.Ink,flags);
   if(cellHeight>titleHeight)TextRenderer.DrawText(e.Graphics,"最小 "+min.ToString("0.#")+units[c]+"  最大 "+max.ToString("0.#")+units[c],DeskStyle.Small,new Rectangle(x,y+titleHeight,w,Math.Min(legendHeight,cellHeight-titleHeight)),DeskStyle.Sub,flags);
   if(h<DeskStyle.ScalePixels(10))continue;
   using(var guide=new Pen(DeskStyle.Border)){for(int k=0;k<=2;k++){int guideY=origin.Y+k*h/2;e.Graphics.DrawLine(guide,origin.X,guideY,origin.X+w,guideY);}}
   using(var pen=new Pen(colors[c],Math.Max(1f,2.2f*DeskStyle.ScaleFactor)))using(var fill=new SolidBrush(colors[c])){
    PointF? previous=null;
    for(int i=0;i<samples.Count;i++){
     if(!samples[i][c].HasValue){previous=null;continue;}
     var pt=new PointF(origin.X+(samples.Count==1?w/2f:i*w/(float)(samples.Count-1)),origin.Y+h-(float)(samples[i][c].Value/peak*h));
     if(previous.HasValue)e.Graphics.DrawLine(pen,previous.Value,pt);else e.Graphics.FillEllipse(fill,pt.X-2,pt.Y-2,4,4);
     previous=pt;
    }
   }
  }
 }
}
sealed class AssetEditor:Form {
 readonly TextBox id=DeskStyle.Input("资产 ID"), name=DeskStyle.Input("服务器名称"), url=DeskStyle.Input("巡检地址"), group=DeskStyle.Input("分组"), owner=DeskStyle.Input("业务归属"), token=DeskStyle.Input("令牌环境变量");
 readonly ComboBox type=DeskStyle.Choice("采集方式"), profile=DeskStyle.Choice("阈值模板");
 public object Row {get{return DesktopEngine.Data("id",id.Text.Trim(),"name",name.Text.Trim(),"url",url.Text.Trim(),"group",group.Text.Trim(),"owner",owner.Text.Trim(),"tokenEnv",token.Text.Trim(),"type",type.SelectedIndex==0?"agent":"http","profile",new[]{"standard","critical","batch"}[profile.SelectedIndex]);}}
 public AssetEditor(){
  SuspendLayout();
  Text="录入巡检资产";StartPosition=FormStartPosition.CenterParent;ClientSize=new Size(600,520);Font=DeskStyle.Body;MinimizeBox=MaximizeBox=false;BackColor=DeskStyle.Surface;
  var shell=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=1,RowCount=2,Padding=new Padding(14)};shell.RowStyles.Add(new RowStyle(SizeType.Percent,100));shell.RowStyles.Add(new RowStyle(SizeType.AutoSize));
  var scroll=new Panel{Dock=DockStyle.Fill,AutoScroll=true};var l=new TableLayoutPanel{Dock=DockStyle.Top,AutoSize=true,AutoSizeMode=AutoSizeMode.GrowAndShrink,ColumnCount=2,RowCount=9,Padding=new Padding(4,6,10,8),MinimumSize=new Size(400,0)};
  l.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,154));l.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
  type.Items.AddRange(new object[]{"Linux / 远程采集器","HTTP 健康检查"});profile.Items.AddRange(new object[]{"标准服务","关键业务","批处理节点"});type.SelectedIndex=0;profile.SelectedIndex=0;
  Control[] values={id,name,type,url,token,group,owner,profile};
  string[] captions={"资产 ID","服务器名称","采集方式","巡检地址","令牌变量名称","分组","业务归属","阈值模板"};
  for(int i=0;i<values.Length;i++){l.RowStyles.Add(new RowStyle(SizeType.AutoSize));var lab=DeskStyle.Label(captions[i]);lab.Anchor=AnchorStyles.Left;values[i].Dock=DockStyle.Fill;values[i].Margin=new Padding(3,8,6,8);l.Controls.Add(lab,0,i);l.Controls.Add(values[i],1,i);}
  var desc=DeskStyle.Label("只填写令牌环境变量名称，不填写令牌。新资产默认暂停。",DeskStyle.Small);desc.ForeColor=DeskStyle.Sub;l.Controls.Add(desc,0,8);l.SetColumnSpan(desc,2);l.RowStyles.Add(new RowStyle(SizeType.AutoSize));scroll.SizeChanged+=(s,e)=>desc.MaximumSize=new Size(Math.Max(DeskStyle.ScalePixels(360),l.ClientSize.Width-l.Padding.Horizontal-DeskStyle.ScalePixels(12)),0);
  var bar=DeskStyle.Bar();var next=DeskStyle.Button("核对资产",true);var cancel=DeskStyle.Button("取消");cancel.DialogResult=DialogResult.Cancel;CancelButton=cancel;AcceptButton=next;
  next.Click+=(s,e)=>{if(String.IsNullOrWhiteSpace(id.Text)||String.IsNullOrWhiteSpace(name.Text)||String.IsNullOrWhiteSpace(url.Text)){MessageBox.Show(this,"请填资产 ID、名称和巡检地址。","巡航");return;}DialogResult=DialogResult.OK;};
  bar.Controls.AddRange(new Control[]{next,cancel});bar.Dock=DockStyle.Top;bar.AutoSize=true;bar.AutoScroll=false;bar.WrapContents=true;scroll.Controls.Add(l);shell.Controls.Add(scroll,0,0);shell.Controls.Add(bar,0,1);Controls.Add(shell);DeskStyle.FinishDpiLayout(this,new Size(440,300));
 }
}
sealed class ConfigEditor:Form {
 readonly TextBox edit;readonly string file;
 public ConfigEditor(string workspace){
  SuspendLayout();
  Text="巡航设置";StartPosition=FormStartPosition.CenterParent;ClientSize=new Size(730,560);BackColor=DeskStyle.Surface;Font=DeskStyle.Body;
  file=Path.Combine(workspace,"config.local.json");
  var panel=new TableLayoutPanel{Dock=DockStyle.Fill,Padding=new Padding(20),ColumnCount=1,RowCount=4};
  panel.RowStyles.Add(new RowStyle(SizeType.AutoSize));panel.RowStyles.Add(new RowStyle(SizeType.AutoSize));panel.RowStyles.Add(new RowStyle(SizeType.Percent,100));panel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
  panel.Controls.Add(DeskStyle.Label("正式巡检配置",DeskStyle.Section));var path=DeskStyle.Label(workspace,DeskStyle.Small);path.ForeColor=DeskStyle.Sub;path.AutoSize=false;path.AutoEllipsis=true;path.Dock=DockStyle.Fill;path.Height=26;panel.Controls.Add(path);
  string sample=Path.Combine(workspace,"config.example.json");
  edit=new TextBox{Multiline=true,ScrollBars=ScrollBars.Both,WordWrap=false,AcceptsTab=true,Dock=DockStyle.Fill,Font=DeskStyle.Mono(),AccessibleName="正式配置 JSON",Text=File.Exists(file)?File.ReadAllText(file):File.Exists(sample)?File.ReadAllText(sample):"{}"};
  panel.Controls.Add(edit);
  var bar=DeskStyle.Bar();var save=DeskStyle.Button("保存配置",true);var close=DeskStyle.Button("取消");close.DialogResult=DialogResult.Cancel;CancelButton=close;
  save.Click+=(s,e)=>{
   try{var json=new System.Web.Script.Serialization.JavaScriptSerializer();if(!(json.DeserializeObject(edit.Text) is IDictionary<string,object>))throw new FormatException("配置必须为 JSON 对象");
    string temp=file+"."+Guid.NewGuid().ToString("N")+".tmp";
    try{File.WriteAllText(temp,edit.Text,new UTF8Encoding(false));if(File.Exists(file))File.Replace(temp,file,null);else File.Move(temp,file);}finally{if(File.Exists(temp))File.Delete(temp);}
    DialogResult=DialogResult.OK;
   }catch(Exception ex){MessageBox.Show(this,"未保存："+ex.Message,"巡航");}
  };
  bar.Controls.AddRange(new Control[]{save,close});bar.Dock=DockStyle.Top;bar.AutoSize=true;bar.AutoScroll=false;bar.WrapContents=true;panel.Controls.Add(bar);Controls.Add(panel);DeskStyle.FinishDpiLayout(this,new Size(440,300));
 }
}
