using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Text;
using System.Windows.Forms;

static class DeskStyle {
 public static readonly Color Navy=Color.FromArgb(16,34,58), Surface=Color.FromArgb(242,246,251), Border=Color.FromArgb(220,229,241), Ink=Color.FromArgb(21,40,65), Sub=Color.FromArgb(78,99,125), Blue=Color.FromArgb(28,87,162), Green=Color.FromArgb(10,109,88), Red=Color.FromArgb(152,38,71), Gold=Color.FromArgb(146,80,13);
 public static readonly Font Body=new Font("Microsoft YaHei UI",10), Small=new Font("Microsoft YaHei UI",9), Title=new Font("Microsoft YaHei UI",24,FontStyle.Bold), Section=new Font("Microsoft YaHei UI",15,FontStyle.Bold);
 public static Label Label(string text,Font font=null){return new Label{Text=text,Font=font??Body,ForeColor=Ink,AutoSize=true,UseMnemonic=false,TextAlign=ContentAlignment.MiddleLeft};}
 public static Button Button(string text,bool primary=false){
  var b=new Button{Text=text,AutoSize=true,AutoSizeMode=AutoSizeMode.GrowAndShrink,MinimumSize=new Size(92,36),FlatStyle=FlatStyle.Flat,UseVisualStyleBackColor=false,BackColor=primary?Blue:Color.White,ForeColor=primary?Color.White:Blue,Padding=new Padding(9,0,9,0),Margin=new Padding(0,0,8,0),UseMnemonic=false,Font=Body};
  b.FlatAppearance.BorderColor=primary?Blue:Border;b.FlatAppearance.MouseOverBackColor=primary?Color.FromArgb(21,69,131):Color.FromArgb(231,241,251);b.EnabledChanged+=(sender,e)=>{b.BackColor=b.Enabled?(primary?Blue:Color.White):Color.FromArgb(237,242,248);b.FlatAppearance.BorderColor=b.Enabled&&primary?Blue:Border;};return b;
 }
 public static DataGridView Grid(params string[] headers){
  var g=new DataGridView{Dock=DockStyle.Fill,ReadOnly=true,AllowUserToAddRows=false,AllowUserToDeleteRows=false,AllowUserToResizeRows=false,MultiSelect=false,SelectionMode=DataGridViewSelectionMode.FullRowSelect,RowHeadersVisible=false,BackgroundColor=Color.White,BorderStyle=BorderStyle.None,CellBorderStyle=DataGridViewCellBorderStyle.SingleHorizontal,GridColor=Border,AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.Fill,EnableHeadersVisualStyles=false,ColumnHeadersHeight=38,ColumnHeadersHeightSizeMode=DataGridViewColumnHeadersHeightSizeMode.DisableResizing,Font=Body};
  g.RowTemplate.Height=38;g.DefaultCellStyle.Padding=new Padding(6,0,5,0);g.ColumnHeadersDefaultCellStyle.Padding=new Padding(6,0,5,0);g.ColumnHeadersDefaultCellStyle.BackColor=Color.FromArgb(232,240,250);g.ColumnHeadersDefaultCellStyle.ForeColor=Navy;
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
  if(count==0){TextRenderer.DrawText(e.Graphics,"暂无可绘制数据",DeskStyle.Body,new Point(18,18),DeskStyle.Sub);return;}
  int top=12, part=Math.Max(1,(Width-12)/count);
  foreach(var c in channels){
   int x=12+channels.IndexOf(c)*part;int w=Math.Max(4,part-22);int h=Math.Max(10,Height-76);var origin=new Point(x,top+42);
   double peak=c==3?100:100, min=Double.MaxValue, max=0;
   foreach(var s in samples)if(s[c].HasValue){min=Math.Min(min,s[c].Value);max=Math.Max(max,s[c].Value);}
   if(c==3)peak=Math.Max(100,max*1.15);
   TextRenderer.DrawText(e.Graphics,names[c],DeskStyle.Body,new Point(x,top),DeskStyle.Ink);
   TextRenderer.DrawText(e.Graphics,"最低 "+min.ToString("0.#")+units[c]+"   最高 "+max.ToString("0.#")+units[c],DeskStyle.Small,new Point(x,top+20),DeskStyle.Sub);
   using(var guide=new Pen(DeskStyle.Border)){for(int k=0;k<=2;k++){int y=origin.Y+k*h/2;e.Graphics.DrawLine(guide,origin.X,y,origin.X+w,y);}}
   using(var pen=new Pen(colors[c],2.2f))using(var fill=new SolidBrush(colors[c])){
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
  Text="录入巡检资产";StartPosition=FormStartPosition.CenterParent;ClientSize=new Size(540,430);Font=DeskStyle.Body;MinimizeBox=MaximizeBox=false;BackColor=DeskStyle.Surface;
  var l=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=2,RowCount=10,Padding=new Padding(20)};
  l.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,154));l.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
  type.Items.AddRange(new object[]{"Linux / 远程采集器","HTTP 健康检查"});profile.Items.AddRange(new object[]{"标准服务","关键业务","批处理节点"});type.SelectedIndex=0;profile.SelectedIndex=0;
  Control[] values={id,name,type,url,token,group,owner,profile};
  string[] captions={"资产 ID","服务器名称","采集方式","巡检地址","令牌变量名称","分组","业务归属","阈值模板"};
  for(int i=0;i<values.Length;i++){l.RowStyles.Add(new RowStyle(SizeType.Absolute,36));var lab=DeskStyle.Label(captions[i]);lab.Anchor=AnchorStyles.Left;values[i].Dock=DockStyle.Fill;l.Controls.Add(lab,0,i);l.Controls.Add(values[i],1,i);}
  var desc=DeskStyle.Label("只填写令牌环境变量名称，不填写令牌。新资产默认暂停。",DeskStyle.Small);desc.ForeColor=DeskStyle.Sub;l.Controls.Add(desc,0,8);l.SetColumnSpan(desc,2);
  var bar=DeskStyle.Bar();var next=DeskStyle.Button("核对资产",true);var cancel=DeskStyle.Button("取消");cancel.DialogResult=DialogResult.Cancel;CancelButton=cancel;AcceptButton=next;
  next.Click+=(s,e)=>{if(String.IsNullOrWhiteSpace(id.Text)||String.IsNullOrWhiteSpace(name.Text)||String.IsNullOrWhiteSpace(url.Text)){MessageBox.Show(this,"请填资产 ID、名称和巡检地址。","巡航");return;}DialogResult=DialogResult.OK;};
  bar.Controls.AddRange(new Control[]{next,cancel});l.Controls.Add(bar,0,9);l.SetColumnSpan(bar,2);l.RowStyles.Add(new RowStyle(SizeType.Absolute,28));l.RowStyles.Add(new RowStyle(SizeType.Percent,100));Controls.Add(l);
 }
}
sealed class ConfigEditor:Form {
 readonly TextBox edit;readonly string file;
 public ConfigEditor(string workspace){
  Text="巡航设置";StartPosition=FormStartPosition.CenterParent;ClientSize=new Size(690,540);MinimumSize=new Size(570,450);BackColor=DeskStyle.Surface;Font=DeskStyle.Body;
  file=Path.Combine(workspace,"config.local.json");
  var panel=new TableLayoutPanel{Dock=DockStyle.Fill,Padding=new Padding(20),ColumnCount=1,RowCount=4};
  panel.RowStyles.Add(new RowStyle(SizeType.Absolute,26));panel.RowStyles.Add(new RowStyle(SizeType.Absolute,33));panel.RowStyles.Add(new RowStyle(SizeType.Percent,100));panel.RowStyles.Add(new RowStyle(SizeType.Absolute,54));
  panel.Controls.Add(DeskStyle.Label("正式巡检配置",DeskStyle.Section));var path=DeskStyle.Label(workspace,DeskStyle.Small);path.ForeColor=DeskStyle.Sub;panel.Controls.Add(path);
  string sample=Path.Combine(workspace,"config.example.json");
  edit=new TextBox{Multiline=true,ScrollBars=ScrollBars.Both,WordWrap=false,AcceptsTab=true,Dock=DockStyle.Fill,Font=new Font("Consolas",10),AccessibleName="正式配置 JSON",Text=File.Exists(file)?File.ReadAllText(file):File.Exists(sample)?File.ReadAllText(sample):"{}"};
  panel.Controls.Add(edit);
  var bar=DeskStyle.Bar();var save=DeskStyle.Button("保存配置",true);var close=DeskStyle.Button("取消");close.DialogResult=DialogResult.Cancel;CancelButton=close;
  save.Click+=(s,e)=>{
   try{var json=new System.Web.Script.Serialization.JavaScriptSerializer();if(!(json.DeserializeObject(edit.Text) is IDictionary<string,object>))throw new FormatException("配置必须为 JSON 对象");
    string temp=file+"."+Guid.NewGuid().ToString("N")+".tmp";
    try{File.WriteAllText(temp,edit.Text,new UTF8Encoding(false));if(File.Exists(file))File.Replace(temp,file,null);else File.Move(temp,file);}finally{if(File.Exists(temp))File.Delete(temp);}
    DialogResult=DialogResult.OK;
   }catch(Exception ex){MessageBox.Show(this,"未保存："+ex.Message,"巡航");}
  };
  bar.Controls.AddRange(new Control[]{save,close});panel.Controls.Add(bar);Controls.Add(panel);
 }
}
