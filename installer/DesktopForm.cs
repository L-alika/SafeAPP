using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Printing;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
sealed class DesktopForm : Form {
 readonly DesktopEngine engine; readonly string work;
 readonly System.Windows.Forms.Timer timer=new System.Windows.Forms.Timer();
 readonly Panel host=new Panel{Dock=DockStyle.Fill,AutoScroll=true,Name="MainPageHost"}; readonly Panel[] pages=new Panel[6]; readonly Button[] nav=new Button[6];
 readonly Label header=DeskStyle.Label("巡检概览",DeskStyle.Title), sub=DeskStyle.Label("服务器健康 · 本机运维工作台"), hint=DeskStyle.Label("正在准备…",DeskStyle.Small), mode=DeskStyle.Label("准备就绪");
 readonly Label[] kpis=new Label[4], reportKpis=new Label[4];
 readonly ComboBox reportFilter=DeskStyle.Choice("风险筛选",135);
 readonly Label reportDetail=DeskStyle.Label("",DeskStyle.Small);
 readonly Label homeContext=DeskStyle.Label("等待本地工作区",DeskStyle.Small);
 readonly Button reportTxt=DeskStyle.Button("导出 TXT…"),reportOpen=DeskStyle.Button("预览报告"),reportAi=DeskStyle.Button("创建 AI 总结",true);
 IDictionary<string,object>[] reportRows=new IDictionary<string,object>[0];
 IDictionary<string,object> reportTemplate=new Dictionary<string,object>();
 readonly DataGridView overview=DeskStyle.Grid("服务器","分组","最新状态","主要读数"), assets=DeskStyle.Grid("名称 / ID","分组","业务归属","采集类型","状态","告警"),
 details=DeskStyle.Grid("时间","状态","CPU %","内存 %","HTTP / 延迟"), alerts=DeskStyle.Grid("时间","资产","检查项","状态","读数","确认状态"),
 reports=DeskStyle.Grid("资产","分组","采样次数","缺口次数","报告结果","连接失败","最长间隔"), audit=DeskStyle.Grid("时间","操作","摘要");
 readonly TrendView trend=new TrendView();
 readonly Panel empty=new Panel{Dock=DockStyle.Fill,BackColor=Color.White,Padding=new Padding(24)};
 readonly ComboBox alarmView=DeskStyle.Choice("告警范围",138),group=DeskStyle.Choice("分组"), target=DeskStyle.Choice("目标",220), range=DeskStyle.Choice("采样数",90), date=DeskStyle.Choice("日报日期",145);
 readonly TextBox filter=DeskStyle.Input("资产名称或 ID",170);
 readonly Button schedule=DeskStyle.Button("开始定时巡检",true),probe=DeskStyle.Button("验证连接"),scan=DeskStyle.Button("立即巡检"), refresh=DeskStyle.Button("刷新"), add=DeskStyle.Button("录入资产",true), import=DeskStyle.Button("导入 CSV…"), toggle=DeskStyle.Button("启用 / 暂停"), export=DeskStyle.Button("导出 CSV…"), print=DeskStyle.Button("打印／存 PDF…");
 readonly Label checkInfo=DeskStyle.Label("选择目标查看趋势",DeskStyle.Small), reportInfo=DeskStyle.Label("每天 08:00 后生成前一日归档。",DeskStyle.Small);
 readonly string[] titles={"巡检概览","服务器资产","巡检详情","告警中心","巡检日报","操作审计"};
 readonly string[] descriptions={"服务器健康和最近巡检","按分组管理巡检目标","查看最新检查、指标趋势和历史","查看异常、升级与恢复记录","归档结果区分未知、未检全和未巡检","记录资产录入、启停和手动巡检"};
 IDictionary<string,object>[] records=new IDictionary<string,object>[0];
 IDictionary<string,object> last=new Dictionary<string,object>();
 bool changing,fetching,settling,closing,permitClose,manage;int page,revision,session;
 public DesktopForm(string app,string workspace,bool autoStart){
  SuspendLayout();work=workspace;engine=new DesktopEngine(app,workspace);Text="巡航 · 服务器巡检";Name="ServerInspectionDesktop";AccessibleName=Text;try{Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);}catch{}
  Font=DeskStyle.Body;BackColor=DeskStyle.Surface;ForeColor=DeskStyle.Ink;AutoScaleDimensions=DeskStyle.DesignDpi;AutoScaleMode=AutoScaleMode.Dpi;
  ClientSize=new Size(1260,775);StartPosition=FormStartPosition.CenterScreen;
  var frame=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=2,RowCount=1,Margin=Padding.Empty,Name="MainFrame"};frame.RowStyles.Add(new RowStyle(SizeType.Percent,100));
  frame.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,168));frame.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));frame.Controls.Add(Sidebar());
  var content=LayoutGrid(4);content.Padding=new Padding(12,8,12,6);AutoRow(content);AutoRow(content);FillRow(content);AutoRow(content);
  var banner=new TableLayoutPanel{Dock=DockStyle.Top,AutoSize=true,AutoSizeMode=AutoSizeMode.GrowAndShrink,ColumnCount=2,RowCount=2,Margin=Padding.Empty,Padding=new Padding(0,4,0,4),Name="MainBanner"};
  banner.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));banner.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));AutoRow(banner);AutoRow(banner);
  sub.ForeColor=DeskStyle.Sub;mode.ForeColor=DeskStyle.Blue;banner.Controls.Add(header,0,0);banner.Controls.Add(sub,0,1);banner.SetColumnSpan(sub,2);WrapLabel(sub);banner.Controls.Add(mode,1,0);mode.Anchor=AnchorStyles.Right;content.Controls.Add(banner);
  var bar=MainBar();var prefs=DeskStyle.Button("高级设置");
  refresh.Click+=async(s,e)=>{if(!engine.Running)await Start();else await Reload();};
  schedule.Click+=async(s,e)=>await Guard(async()=>{bool go=!Y(last,"scheduleOn");if(go&&MessageBox.Show(this,"开始后会定时请求已启用的服务器。请确认你已获得巡检授权。","启动定时巡检",MessageBoxButtons.YesNo,MessageBoxIcon.Question)!=DialogResult.Yes)return;await engine.Post("/api/schedule",DesktopEngine.Data("enabled",go));await Reload();});
  prefs.Click+=(s,e)=>{using(var dialog=new ConfigEditor(work))if(dialog.ShowDialog(this)==DialogResult.OK){Say("配置已保存，重新打开巡航后生效。");if(!engine.Running)BeginInvoke(new Action(async()=>await Start()));}};
   scan.Click+=async(s,e)=>await Guard(async()=>{await engine.Post("/api/run",DesktopEngine.Data());await Reload();});
  bar.Controls.AddRange(new Control[]{schedule,scan,refresh,prefs});content.Controls.Add(bar);content.Controls.Add(host);hint.Name="MainStatus";WrapLabel(hint);content.Controls.Add(hint);frame.Controls.Add(content);Controls.Add(frame);
  pages[0]=Home();pages[1]=Inventory();pages[2]=Details();pages[3]=Alerts();pages[4]=Reports();pages[5]=Audit();
  for(int i=0;i<pages.Length;i++){var p=pages[i];p.Name="MainPage"+i;p.Dock=DockStyle.Top;p.Visible=false;host.Controls.Add(p);}host.SizeChanged+=(s,e)=>ResizePage();
  timer.Interval=9000;timer.Tick+=async(s,e)=>await Reload(false);
  FormClosing+=FinishClosing;FormClosed+=(s,e)=>{timer.Dispose();engine.Dispose();};
  ShowPage(0);ControlsState();ResumeLayout(true);
  if(autoStart)Shown+=async(s,e)=>await Start();
 }
 static TableLayoutPanel LayoutGrid(int rows){var t=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=1,RowCount=rows,Margin=Padding.Empty};t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));return t;}
 static int DpiPx(Control control,int logical){return DeskStyle.ScalePixels(logical);}
 sealed class AdaptiveBar:FlowLayoutPanel {
  bool fitting;readonly Dictionary<Control,int> preferredWidths=new Dictionary<Control,int>();
  protected override void OnControlAdded(ControlEventArgs e){base.OnControlAdded(e);if(e.Control is ComboBox||e.Control is TextBox)preferredWidths[e.Control]=e.Control.Width;}
  public AdaptiveBar(){Dock=DockStyle.Top;AutoSize=true;AutoSizeMode=AutoSizeMode.GrowAndShrink;WrapContents=true;AutoScroll=false;Margin=new Padding(0,2,0,2);Padding=new Padding(0,3,0,3);}
  int Available(int proposed){if(proposed>0&&proposed<Int32.MaxValue)return proposed;return Parent!=null&&Parent.ClientSize.Width>0?Math.Max(1,Parent.ClientSize.Width-Parent.Padding.Horizontal-Margin.Horizontal):Math.Max(1,Width);}
  public override Size GetPreferredSize(Size proposed){
   int width=Available(proposed.Width),limit=Math.Max(1,width-Padding.Horizontal),used=0,row=0,total=Padding.Vertical;
   foreach(Control c in Controls){
    Size size=c is Label||c is Button?c.GetPreferredSize(new Size(Math.Max(1,limit-c.Margin.Horizontal),0)):c.Size;
    int w=Math.Min(limit,Math.Max(c.MinimumSize.Width,size.Width)+c.Margin.Horizontal),h=Math.Max(c.MinimumSize.Height,size.Height)+c.Margin.Vertical;
    if(used!=0&&used+w>limit){total+=row;row=0;used=0;}
    used+=w;row=Math.Max(row,h);
   }
   return new Size(1,Math.Max(1,total+row));
  }
  protected override void OnLayout(LayoutEventArgs e){
   if(!fitting){fitting=true;try{
    int width=Math.Max(1,ClientSize.Width-Padding.Horizontal);
    foreach(Control c in Controls){int available=Math.Max(1,width-c.Margin.Horizontal);if(c is Label){var max=new Size(available,0);if(c.MaximumSize!=max)c.MaximumSize=max;}else if(preferredWidths.ContainsKey(c)){int preferred=FindForm()!=null&&FindForm().IsHandleCreated?DpiPx(this,preferredWidths[c]):preferredWidths[c];int w=Math.Min(available,preferred);if(c.Width!=w)c.Width=w;}}
   }finally{fitting=false;}}
   base.OnLayout(e);
  }
 }
 static AdaptiveBar MainBar(){return new AdaptiveBar();}
 static void AutoRow(TableLayoutPanel table){table.RowStyles.Add(new RowStyle(SizeType.AutoSize));}
 static void FillRow(TableLayoutPanel table){table.RowStyles.Add(new RowStyle(SizeType.Percent,100));}
 static void WrapLabel(Label label){
  label.AutoSize=true;label.Anchor=AnchorStyles.Left|AnchorStyles.Right;
  Action attach=()=>{var parent=label.Parent;if(parent==null)return;Action fit=()=>{if(label.Parent==parent){int width=Math.Max(1,parent.ClientSize.Width-parent.Padding.Horizontal-label.Margin.Horizontal);var max=new Size(width,0);if(label.MaximumSize!=max)label.MaximumSize=max;}};parent.SizeChanged+=(x,y)=>fit();fit();};label.ParentChanged+=(s,e)=>attach();attach();
 }
 sealed class KpiPanel:TableLayoutPanel {
  readonly int logicalHeight;int shownCols,shownHeight;bool configuring;
  public KpiPanel(int height){logicalHeight=height;Dock=DockStyle.Top;AutoSize=true;AutoSizeMode=AutoSizeMode.GrowAndShrink;ColumnCount=4;RowCount=1;Margin=new Padding(0,0,0,3);}
  int Columns(int w){return w>=DpiPx(this,680)?4:2;}
  int Available(int proposed){if(proposed>0&&proposed<Int32.MaxValue)return proposed;return Parent!=null&&Parent.ClientSize.Width>0?Math.Max(1,Parent.ClientSize.Width-Parent.Padding.Horizontal-Margin.Horizontal):Math.Max(1,Width);}
  public override Size GetPreferredSize(Size proposed){int cols=Columns(Available(proposed.Width));return new Size(1,Math.Max(1,(Controls.Count+cols-1)/cols)*DpiPx(this,logicalHeight));}
  protected override void OnLayout(LayoutEventArgs e){
   int cols=Columns(Math.Max(1,ClientSize.Width)),height=DpiPx(this,logicalHeight);
   if(!configuring&&(cols!=shownCols||height!=shownHeight||RowStyles.Count==0||Math.Abs(RowStyles[0].Height-height)>1)&&Controls.Count==4){
    configuring=true;SuspendLayout();try{
     var children=Controls.Cast<Control>().ToArray();ColumnCount=cols;RowCount=(children.Length+cols-1)/cols;ColumnStyles.Clear();RowStyles.Clear();
     for(int i=0;i<cols;i++)ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100f/cols));
     for(int i=0;i<RowCount;i++)RowStyles.Add(new RowStyle(SizeType.Absolute,height));
     for(int i=0;i<children.Length;i++){SetColumn(children[i],i%cols);SetRow(children[i],i/cols);children[i].Margin=new Padding(0,0,i%cols==cols-1?0:DpiPx(this,8),DpiPx(this,4));}
     shownCols=cols;shownHeight=height;
    }finally{ResumeLayout(false);configuring=false;}
   }
   base.OnLayout(e);
  }
 }
 static void ConfigureDialog(Form form,Size minimum){
  form.SuspendLayout();form.AutoScaleDimensions=DeskStyle.DesignDpi;form.AutoScaleMode=AutoScaleMode.Dpi;form.Load+=(s,e)=>DeskStyle.FitWindow(form,minimum);
 }
 void ClampToWorkArea(){DeskStyle.FitWindow(this,new Size(720,440));}
 protected override void OnLoad(EventArgs e){base.OnLoad(e);ClampToWorkArea();ResizePage();}
 void ResizePage(){
  if(page<0||page>=pages.Length||pages[page]==null)return;
  var p=pages[page];bool narrow=host.ClientSize.Width<DpiPx(this,680);int min=page==4?(narrow?630:440):page==0?(narrow?420:310):page==2?345:page==1?320:270;
  int height=Math.Max(host.ClientSize.Height,DpiPx(this,min));
  if(p.Height!=height)p.Height=height;
 }

 Panel Sidebar(){
  var side=new Panel{Dock=DockStyle.Fill,AutoScroll=true,BackColor=DeskStyle.Navy,Padding=new Padding(8,10,8,8),Margin=Padding.Empty,Name="MainSidebar"};
  var list=LayoutGrid(12);list.Dock=DockStyle.Top;list.AutoSize=true;list.AutoSizeMode=AutoSizeMode.GrowAndShrink;AutoRow(list);
  var brand=DeskStyle.Label("◈  巡  航",DeskStyle.Section);brand.ForeColor=Color.White;brand.Margin=new Padding(12,12,0,0);list.Controls.Add(brand,0,0);
  for(int i=0;i<6;i++){int ix=i;AutoRow(list);var b=new Button{Dock=DockStyle.Top,AutoSize=true,MinimumSize=new Size(0,40),Text=titles[i],TextAlign=ContentAlignment.MiddleLeft,FlatStyle=FlatStyle.Flat,ForeColor=Color.FromArgb(219,233,249),BackColor=DeskStyle.Navy,Margin=new Padding(1,2,1,2),Padding=new Padding(9,0,0,0),UseVisualStyleBackColor=false,AccessibleName=titles[i]};b.FlatAppearance.BorderSize=0;b.FlatAppearance.MouseOverBackColor=Color.FromArgb(34,68,104);b.Click+=async(s,e)=>{ShowPage(ix);await LoadPage();};nav[i]=b;list.Controls.Add(b,0,i+1);}
  AutoRow(list);var apps=DeskStyle.Label("运维工具",DeskStyle.Small);apps.ForeColor=Color.FromArgb(155,180,211);apps.Margin=new Padding(10,9,0,0);list.Controls.Add(apps,0,7);
  string[] sections={"analysis","notice","model"},names={"AI 分析任务","邮件 / 飞书","模型连接"};for(int i=0;i<3;i++){string sec=sections[i];AutoRow(list);var tool=new Button{Dock=DockStyle.Top,AutoSize=true,MinimumSize=new Size(0,38),Text=names[i],TextAlign=ContentAlignment.MiddleLeft,FlatStyle=FlatStyle.Flat,ForeColor=Color.FromArgb(219,233,249),BackColor=DeskStyle.Navy,Margin=new Padding(1,1,1,1),Padding=new Padding(9,0,0,0),UseVisualStyleBackColor=false};tool.FlatAppearance.BorderSize=0;tool.FlatAppearance.MouseOverBackColor=Color.FromArgb(34,68,104);tool.Click+=(s,e)=>OpenOperations(sec);list.Controls.Add(tool,0,8+i);}
  AutoRow(list);var foot=DeskStyle.Label("Windows "+typeof(DesktopForm).Assembly.GetName().Version.ToString(3),DeskStyle.Small);foot.ForeColor=Color.FromArgb(155,180,211);foot.Margin=new Padding(10,3,0,0);list.Controls.Add(foot,0,11);side.Controls.Add(list);return side;
 }
 void OpenOperations(string section,string day=null){if(!engine.Running){Say("工作区尚未就绪。",true);return;}using(var dialog=new OperationsDialog(engine,day,section)){dialog.ShowDialog(this);}}
 static int Risk(string state){switch(state){case "critical":return 0;case "warning":return 1;case "unknown":case "stale":case "partial":return 2;case "waiting":case "untested":return 3;case "ok":return 4;default:return 5;}}
 static Panel View(Control bar,Control body,Control caption=null){
  var p=new Panel{BackColor=DeskStyle.Surface};var l=LayoutGrid(caption==null?2:3);
  AutoRow(l);if(caption!=null){AutoRow(l);if(caption is Label)WrapLabel((Label)caption);}FillRow(l);
  l.Controls.Add(bar);if(caption!=null)l.Controls.Add(caption);l.Controls.Add(body);p.Controls.Add(l);return p;
 }
 Panel Home(){
  var p=new Panel();var l=LayoutGrid(3);AutoRow(l);AutoRow(l);FillRow(l);
  var cards=new KpiPanel(96);string[] names={"已登记资产","最新正常","活跃告警","待检／未知"};
  for(int i=0;i<4;i++){cards.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,25));var card=LayoutGrid(2);card.BackColor=Color.White;card.Padding=new Padding(15,9,8,5);card.Margin=new Padding(0,0,i==3?0:10,3);AutoRow(card);AutoRow(card);var label=DeskStyle.Label(names[i],DeskStyle.Small);label.ForeColor=DeskStyle.Sub;card.Controls.Add(label);kpis[i]=DeskStyle.Label("—",DeskStyle.Title);kpis[i].ForeColor=i==1?DeskStyle.Green:i==2?DeskStyle.Red:DeskStyle.Ink;card.Controls.Add(kpis[i]);cards.Controls.Add(card);}
  var headline=MainBar();headline.Controls.Add(DeskStyle.Inline("风险优先"));homeContext.Margin=new Padding(8,10,8,0);homeContext.ForeColor=DeskStyle.Sub;headline.Controls.Add(homeContext);var all=DeskStyle.Button("服务器资产");all.Click+=async(s,e)=>{ShowPage(1);await LoadPage();};headline.Controls.Add(all);var daily=DeskStyle.Button("巡检日报");daily.Click+=async(s,e)=>{ShowPage(4);await LoadPage();};headline.Controls.Add(daily);l.Controls.Add(cards);l.Controls.Add(headline);var area=new Panel{Dock=DockStyle.Fill};area.Controls.Add(overview);area.Controls.Add(empty);empty.BringToFront();l.Controls.Add(area);p.Controls.Add(l);
  var emptyLayout=LayoutGrid(3);emptyLayout.Dock=DockStyle.Top;emptyLayout.AutoSize=true;emptyLayout.AutoSizeMode=AutoSizeMode.GrowAndShrink;AutoRow(emptyLayout);AutoRow(emptyLayout);AutoRow(emptyLayout);var first=DeskStyle.Label("还没有服务器",DeskStyle.Section);first.Name="EmptyTitle";first.Margin=new Padding(0,6,0,10);WrapLabel(first);
  var note=DeskStyle.Label("录入授权目标 → 验证连接 → 启用并开始巡检。",DeskStyle.Body);note.ForeColor=DeskStyle.Sub;note.Margin=new Padding(0,0,0,12);WrapLabel(note);
  var firstAdd=DeskStyle.Button("录入服务器",true);firstAdd.Name="EmptyAdd";firstAdd.Click+=(s,e)=>{ShowPage(1);add.PerformClick();};
  var listImport=DeskStyle.Button("导入 CSV…");listImport.Name="EmptyImport";listImport.Click+=(s,e)=>{ShowPage(1);import.PerformClick();};var cta=MainBar();cta.Controls.AddRange(new Control[]{firstAdd,listImport});emptyLayout.Controls.Add(first,0,0);emptyLayout.Controls.Add(note,0,1);emptyLayout.Controls.Add(cta,0,2);empty.Controls.Add(emptyLayout);overview.CellDoubleClick+=async(s,e)=>{if(e.RowIndex>=0)await OpenTarget(overview.Rows[e.RowIndex].Tag as string);};return p;
 }
 Panel Inventory(){
  var b=MainBar();group.Items.Add("所有分组");group.SelectedIndex=0;b.Controls.AddRange(new Control[]{DeskStyle.Inline("分组"),group,filter,add,import,probe,toggle});
  group.SelectedIndexChanged+=(s,e)=>RenderInventory();filter.TextChanged+=(s,e)=>RenderInventory();
  assets.SelectionChanged+=(s,e)=>{if(!settling)ControlsState();};assets.CellDoubleClick+=async(s,e)=>{if(e.RowIndex>=0)await OpenTarget(assets.Rows[e.RowIndex].Tag as string);};
  add.Click+=async(s,e)=>{using(var dialog=new AssetEditor())if(dialog.ShowDialog(this)==DialogResult.OK)await Preview(DesktopEngine.Data("rows",new[]{dialog.Row}));};
  import.Click+=async(s,e)=>await Guard(async()=>{using(var dialog=new OpenFileDialog{Title="选择资产 CSV",Filter="CSV 文件 (*.csv)|*.csv",CheckFileExists=true}){if(dialog.ShowDialog(this)!=DialogResult.OK)return;if(new FileInfo(dialog.FileName).Length>50000)throw new InvalidOperationException("CSV 文件超过 50 KB。");await Preview(DesktopEngine.Data("csv",File.ReadAllText(dialog.FileName,new System.Text.UTF8Encoding(false,true))));}});
  probe.Click+=async(s,e)=>await TestConnection();toggle.Click+=async(s,e)=>await Toggle();
  return View(b,assets,DeskStyle.Inline("双击资产查看详情。新资产默认暂停，确认授权后再启用。"));
 }
 Panel Details(){
  var b=MainBar();range.Items.AddRange(new object[]{30,60,120,240});range.SelectedIndex=1;
  b.Controls.AddRange(new Control[]{DeskStyle.Inline("巡检目标"),target,DeskStyle.Inline("最近采样"),range});
  target.SelectedIndexChanged+=async(s,e)=>{if(!settling&&page==2)await Guard(GetDetail);};range.SelectedIndexChanged+=async(s,e)=>{if(!settling&&page==2)await Guard(GetDetail);};
  var l=LayoutGrid(2);l.RowStyles.Add(new RowStyle(SizeType.Absolute,187));FillRow(l);l.Controls.Add(trend);l.Controls.Add(details);return View(b,l,checkInfo);
 }
 Panel Alerts(){var b=MainBar();var button=DeskStyle.Button("导出 CSV…");var ack=DeskStyle.Button("确认处理");alarmView.Items.AddRange(new object[]{"待处理／当前","全部历史"});alarmView.SelectedIndex=0;alarmView.SelectedIndexChanged+=async(s,e)=>await Guard(GetAlerts);button.Click+=async(s,e)=>await Save("/api/events.csv","巡检告警.csv");ack.Click+=async(s,e)=>await Acknowledge();b.Controls.AddRange(new Control[]{alarmView,ack,button});return View(b,alerts,DeskStyle.Inline("确认只是记录已知悉，系统仍会监控异常并记录恢复。"));}
 Panel Reports(){
  var b=MainBar();reportFilter.Items.AddRange(new object[]{"全部资产","严重 / 预警","采集缺口"});reportFilter.SelectedIndex=0;reportFilter.SelectedIndexChanged+=(s,e)=>RenderReport();
  b.Controls.AddRange(new Control[]{DeskStyle.Inline("日期"),date,reportFilter,reportOpen,reportAi});
  var exports=MainBar();exports.Controls.AddRange(new Control[]{export,reportTxt,print,reportInfo});reportInfo.Margin=new Padding(5,10,0,0);
  date.SelectedIndexChanged+=async(s,e)=>{if(!settling&&page==4)await Guard(GetReport);};
  export.Click+=async(s,e)=>{if(date.SelectedItem!=null){var d=(string)date.SelectedItem;await Save("/api/report.csv?date="+Uri.EscapeDataString(d),"巡检日报-"+d+".csv");}};
  reportAi.Click+=(s,e)=>OpenOperations("analysis",date.SelectedItem as string);
  reportOpen.Click+=(s,e)=>PreviewReport();
  reportTxt.Click+=async(s,e)=>{if(date.SelectedItem!=null)await Save("/api/report.txt?date="+Uri.EscapeDataString((string)date.SelectedItem),"巡检日报-"+date.SelectedItem+".txt","TXT 文件 (*.txt)|*.txt","txt");};
  print.Click+=(s,e)=>PrintReport();
  var panel=new Panel();var body=LayoutGrid(5);AutoRow(body);AutoRow(body);AutoRow(body);FillRow(body);AutoRow(body);
  var cards=new KpiPanel(96);string[] labels={"归档资产","严重 / 预警","存在采集缺口","无采样"};
  for(int i=0;i<4;i++){cards.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,25));var card=LayoutGrid(2);card.BackColor=Color.White;card.Padding=new Padding(11,6,0,0);card.Margin=new Padding(0,0,i==3?0:8,5);AutoRow(card);AutoRow(card);var title=DeskStyle.Label(labels[i],DeskStyle.Small);title.ForeColor=DeskStyle.Sub;card.Controls.Add(title);reportKpis[i]=DeskStyle.Label("—",DeskStyle.Section);reportKpis[i].ForeColor=i==1?DeskStyle.Red:DeskStyle.Ink;card.Controls.Add(reportKpis[i]);cards.Controls.Add(card);}
  WrapLabel(reportDetail);reportDetail.Padding=new Padding(9,5,8,1);reportDetail.BackColor=Color.White;reportDetail.ForeColor=DeskStyle.Sub;
  reports.SelectionChanged+=(s,e)=>RefreshReportDetail();
  body.Controls.Add(b);body.Controls.Add(exports);body.Controls.Add(cards);body.Controls.Add(reports);body.Controls.Add(reportDetail);panel.Controls.Add(body);return panel;
 }
 Panel Audit(){var b=MainBar();b.Controls.Add(DeskStyle.Inline("资产录入、启停和手动巡检都保留本地操作记录。"));return View(b,audit);}
 async Task Start(){
  if(changing||closing||engine.Running)return;changing=true;revision++;session++;fetching=false;timer.Stop();ControlsState();Say("正在打开工作区…");
  try{await engine.Start();await Reload();}catch(Exception e){mode.Text="未运行";Say(e.Message,true);}
  changing=false;if(engine.Running&&!closing)timer.Start();ControlsState();
 }
 async Task TestConnection(){
  var item=Record(Key(assets));if(item==null)return;
  if(MessageBox.Show(this,"向「"+T(item,"name")+"」的已配置地址发出一次只读请求？结果不记入巡检历史，也不发送告警。","验证连接",MessageBoxButtons.YesNo,MessageBoxIcon.Question)!=DialogResult.Yes)return;
  await Guard(async()=>{
   var res=M(await engine.Post("/api/probe",DesktopEngine.Data("id",T(item,"id"),"confirm",true)));
   var checks=S(A(res,"checks")).Select(M).ToArray();bool available=checks.Any(c=>T(c,"key")=="availability"&&T(c,"status")=="ok");
   var lines=checks.Select(c=>T(c,"label")+"： "+DeskStyle.Level(T(c,"status"))+(A(c,"value")==null?"":"  "+T(c,"value")+T(c,"unit"))).ToArray();
   MessageBox.Show(this,(available?"目标已响应。":"未能通过连接检查。")+"\r\n\r\n"+String.Join("\r\n",lines),"验证结果",MessageBoxButtons.OK,available?MessageBoxIcon.Information:MessageBoxIcon.Warning);
  });
 }
 async Task Guard(Func<Task> task){try{await task();}catch(Exception e){if(!closing)Say(e.Message,true);}}
 void Say(string text,bool error=false){hint.Text=text;hint.ForeColor=error?DeskStyle.Red:DeskStyle.Sub;}
 static IDictionary<string,object> M(object o){return DesktopEngine.AsMap(o);}
 static object A(IDictionary<string,object> x,string k){return DesktopEngine.At(x,k);}
 static string T(IDictionary<string,object> x,string k,string d=""){return DesktopEngine.Text(x,k,d);}
 static bool Y(IDictionary<string,object> x,string k){return DesktopEngine.Yes(x,k);}
 static object[] S(object o){return DesktopEngine.Seq(o);}
 static string Readout(IDictionary<string,object> m){if(A(m,"cpu")!=null)return "CPU "+T(m,"cpu")+"%  ·  内存 "+T(m,"memory")+"%";if(A(m,"latency")!=null)return "HTTP "+T(m,"statusCode")+"  ·  "+T(m,"latency")+" ms";return "—";}
 static string Key(DataGridView g){return g.CurrentRow==null?null:g.CurrentRow.Tag as string;}
 IDictionary<string,object> Record(string id){return records.FirstOrDefault(r=>T(r,"id")==id);}
 static string State(IDictionary<string,object> t){if(!Y(t,"enabled"))return "paused";if(Y(t,"stale"))return "stale";var latest=M(A(t,"latest"));if(latest.Count>0&&M(A(latest,"metrics")).Count==0&&T(latest,"status")=="critical")return "unknown";return T(latest,"status","waiting");}
 static void SelectRow(DataGridView g,string id){if(id!=null)foreach(DataGridViewRow r in g.Rows)if((r.Tag as string)==id){g.CurrentCell=r.Cells[0];return;}}
 void AddTarget(DataGridView grid,IDictionary<string,object> t,bool summary){
  var state=State(t);string id=T(t,"id");int row;
  if(summary){row=grid.Rows.Add(T(t,"name"),T(t,"group"),DeskStyle.Level(state),Readout(M(A(M(A(t,"latest")),"metrics"))));grid.Rows[row].Cells[2].Style.ForeColor=DeskStyle.LevelColor(state);}
  else{string type=T(t,"type");row=grid.Rows.Add(T(t,"name")+"  /  "+id,T(t,"group"),T(t,"owner"),type=="agent"?"远程采集":type=="http"?"HTTP 检查":"本机采集",DeskStyle.Level(state),S(A(t,"alerts")).Length);grid.Rows[row].Cells[4].Style.ForeColor=DeskStyle.LevelColor(state);}
  grid.Rows[row].Tag=id;
 }
 void RenderInventory(){
  if(settling)return;settling=true;
  try{string old=Key(assets), q=filter.Text.Trim(), g=group.SelectedIndex<=0?null:group.Text;assets.Rows.Clear();foreach(var r in records)if((g==null||T(r,"group")==g)&&(q.Length==0||(T(r,"name")+" "+T(r,"id")+" "+T(r,"owner")).IndexOf(q,StringComparison.CurrentCultureIgnoreCase)>=0))AddTarget(assets,r,false);SelectRow(assets,old);}
  finally{settling=false;ControlsState();}
 }
 void RenderHome(){
  empty.Visible=records.Length==0;overview.Visible=records.Length!=0;if(empty.Visible)empty.BringToFront();
  var old=Key(overview);overview.Rows.Clear();foreach(var r in records.OrderBy(r=>Risk(State(r))).ThenBy(r=>T(r,"name")))AddTarget(overview,r,true);SelectRow(overview,old);
  kpis[0].Text=records.Length.ToString();kpis[1].Text=records.Count(r=>State(r)=="ok"&&S(A(r,"alerts")).Length==0).ToString();
  homeContext.Text="已启用 "+records.Count(r=>Y(r,"enabled"))+"  ·  已暂停 "+records.Count(r=>!Y(r,"enabled"));
  kpis[2].Text=records.Where(r=>Y(r,"enabled")).Sum(r=>S(A(r,"alerts")).Length).ToString();kpis[3].Text=records.Count(r=>State(r)=="waiting"||State(r)=="stale"||State(r)=="unknown").ToString();
 }
 async Task Reload(bool announce=true){
  if(fetching||!engine.Running||closing)return;fetching=true;int generation=session;
  try{
   var update=M(await engine.Get("/api/status"));if(generation!=session||closing)return;last=update;records=S(A(last,"targets")).Select(M).ToArray();manage=Y(last,"canManage");
   var n=M(A(last,"notification"));mode.Text=(Y(last,"scheduleOn")?"定时巡检运行中":"待命 · 定时巡检未开启")+(n.Count==0?"":"  /  "+(T(n,"type")=="feishu"?"飞书":T(n,"type")=="email"?"邮件":"邮件 + 飞书"));
   settling=true;
   try{
    string current=group.Text;var old=target.SelectedItem as Target;group.Items.Clear();group.Items.Add("所有分组");group.Items.AddRange(records.Select(r=>T(r,"group")).Distinct().OrderBy(v=>v).Cast<object>().ToArray());
    int gi=group.FindStringExact(current);group.SelectedIndex=gi>=0?gi:0;target.Items.Clear();foreach(var r in records)target.Items.Add(new Target(T(r,"id"),T(r,"name")));int ti=old==null?-1:records.ToList().FindIndex(r=>T(r,"id")==old.Id);if(records.Length>0)target.SelectedIndex=ti>=0?ti:0;
   }finally{settling=false;}
   RenderHome();RenderInventory();if(announce||page==2||page==3)await LoadPage();
   if(Y(last,"failure"))Say("巡检写入失败，请检查磁盘空间或目录权限。",true);
   else if(A(last,"noticeWarning")!=null)Say(T(last,"noticeWarning"),true);
   else if(announce)Say(Y(last,"active")?"正在巡检":A(last,"lastRun")==null?"没有真实巡检记录。可以先验证一台服务器。":"最近完成 "+DesktopEngine.Date(last,"lastRun"));
  }catch(Exception e){if(!closing&&generation==session)Say(e.Message,true);}
  finally{if(generation==session){fetching=false;ControlsState();}}
 }
 void ControlsState(){
  bool ready=!changing&&engine.Running&&!closing;var own=Record(Key(assets));
  bool hasActive=records.Any(r=>Y(r,"enabled"));schedule.Text=Y(last,"scheduleOn")?"停止定时巡检":"开始定时巡检";schedule.Enabled=ready&&manage&&(hasActive||Y(last,"scheduleOn"));scan.Enabled=ready&&manage&&hasActive&&!Y(last,"active");refresh.Enabled=!changing&&!closing;add.Enabled=import.Enabled=ready&&manage;probe.Enabled=ready&&manage&&own!=null&&!Y(last,"active");toggle.Enabled=ready&&manage&&own!=null&&Y(own,"editable");export.Enabled=print.Enabled=reportTxt.Enabled=reportOpen.Enabled=reportAi.Enabled=ready&&date.SelectedItem!=null&&reportRows.Length>0;
 }
 void ShowPage(int ix){page=ix;revision++;header.Text=titles[ix];sub.Text=descriptions[ix];for(int i=0;i<6;i++){pages[i].Visible=i==ix;nav[i].BackColor=i==ix?Color.FromArgb(38,79,122):DeskStyle.Navy;}pages[ix].BringToFront();host.AutoScrollPosition=Point.Empty;ResizePage();}
 async Task LoadPage(){if(!engine.Running)return;await Guard(async()=>{switch(page){case 2:await GetDetail();break;case 3:await GetAlerts();break;case 4:await GetDates();break;case 5:await GetAudit();break;}});}
 async Task OpenTarget(string id){
  if(id==null)return;settling=true;for(int i=0;i<target.Items.Count;i++)if(((Target)target.Items[i]).Id==id){target.SelectedIndex=i;break;}settling=false;ShowPage(2);await LoadPage();
 }
 async Task GetDetail(){
  var selected=target.SelectedItem as Target;if(selected==null)return;int rev=++revision;
  var r=Record(selected.Id);if(r==null)return;
  var rows=S(await engine.Get("/api/history?id="+Uri.EscapeDataString(selected.Id)+"&limit="+range.SelectedItem.ToString()));
  if(rev!=revision||page!=2)return;
  var latest=M(A(r,"latest"));var reading=S(A(latest,"checks")).Select(o=>{var c=M(o);return T(c,"label")+" "+(A(c,"value")==null?DeskStyle.Level(T(c,"status")):T(c,"value")+T(c,"unit"));}).ToArray();
  checkInfo.Text=T(r,"group")+" / "+T(r,"owner")+"   ·   "+String.Join("   ·   ",reading);
  trend.SetData(rows);details.Rows.Clear();
  foreach(var raw in rows.Reverse()){var x=M(raw);var m=M(A(x,"metrics"));string level=T(x,"status");int i=details.Rows.Add(DesktopEngine.Date(x,"ts"),DeskStyle.Level(m.Count==0?"unknown":level),T(m,"cpu","—"),T(m,"memory","—"),A(m,"latency")==null?"—":Readout(m));details.Rows[i].Cells[1].Style.ForeColor=DeskStyle.LevelColor(level);}
 }
 async Task GetAlerts(){
  int rev=revision;string selected=alerts.CurrentRow==null?"":T(M(alerts.CurrentRow.Tag),"id");var all=S(await engine.Get("/api/events?view="+(alarmView.SelectedIndex==0?"active":"history")));if(rev!=revision||page!=3)return;alerts.Rows.Clear();
  var listed=all.Select(M);if(alarmView.SelectedIndex==0)listed=listed.OrderBy(r=>Risk(T(r,"status"))).ThenBy(r=>A(r,"ackTime")==null?0:1);int selection=-1;
  foreach(var x in listed){string id=T(x,"target");var r=Record(id);string level=T(x,"status");int i=alerts.Rows.Add(DesktopEngine.Date(x,"ts"),r==null?id:T(r,"name"),T(x,"label"),DeskStyle.Level(level),T(x,"value","—")+T(x,"unit"),A(x,"ackTime")==null?"未确认":"已确认");alerts.Rows[i].Tag=x;alerts.Rows[i].Cells[3].Style.ForeColor=DeskStyle.LevelColor(level);if(A(x,"ackTime")!=null)alerts.Rows[i].Cells[5].ToolTipText=T(x,"ackNote");if(T(x,"id")==selected)selection=i;}
  if(selection>=0)alerts.CurrentCell=alerts.Rows[selection].Cells[0];else if(selected.Length>0)alerts.CurrentCell=null;
 }
 async Task Acknowledge(){
  if(alarmView.SelectedIndex!=0||alerts.CurrentRow==null||!engine.Running){Say("请从当前告警中选一条。");return;}
  var alarm=M(alerts.CurrentRow.Tag);long id=Convert.ToInt64(A(alarm,"id"));if(id<1)return;
  using(var d=new Form{Text="确认当前告警",StartPosition=FormStartPosition.CenterParent,ClientSize=new Size(500,220),BackColor=DeskStyle.Surface,Font=DeskStyle.Body}){ConfigureDialog(d,new Size(350,170));
   var label=DeskStyle.Label("填写处理人或排查进展（不关闭告警）");WrapLabel(label);var note=DeskStyle.Input("确认备注",450);note.Text=T(alarm,"ackNote");note.MaxLength=240;note.Dock=DockStyle.Top;var ok=DeskStyle.Button("保存备注",true);ok.DialogResult=DialogResult.OK;var no=DeskStyle.Button("取消");no.DialogResult=DialogResult.Cancel;var l=LayoutGrid(3);l.Padding=new Padding(16);AutoRow(l);AutoRow(l);FillRow(l);var bar=MainBar();bar.Controls.AddRange(new Control[]{ok,no});l.Controls.Add(label);l.Controls.Add(note);l.Controls.Add(bar);d.Controls.Add(l);d.AcceptButton=ok;d.CancelButton=no;d.ResumeLayout(true);if(d.ShowDialog(this)!=DialogResult.OK)return;
   await Guard(async()=>{await engine.Post("/api/alert/ack",DesktopEngine.Data("id",id,"note",note.Text.Trim()));await GetAlerts();Say("确认已保存，后续状态仍会继续更新。");});
  }
 }
 async Task GetDates(){
  int rev=revision;var list=S(await engine.Get("/api/reports"));if(rev!=revision||page!=4)return;
  string old=date.SelectedItem as string;settling=true;date.Items.Clear();date.Items.AddRange(list);if(list.Length>0){int i=date.FindStringExact(old??"");date.SelectedIndex=i>=0?i:0;}settling=false;
  if(date.SelectedItem==null){reportRows=new IDictionary<string,object>[0];reportTemplate.Clear();RenderReport();reportInfo.Text="暂无已归档日报（每日 08:00 后归档）";}else await GetReport();ControlsState();
 }
 static string Gap(IDictionary<string,object> x){var v=A(x,"maxGapMs");if(v==null)return "—";try{return (Convert.ToDouble(v)/60000).ToString("0.#")+" min";}catch{return "—";}}
 static bool ReportGap(IDictionary<string,object> x){string coverage=T(x,"coverage",T(x,"status"));return T(x,"unavailable")!="0"||coverage=="unknown"||coverage=="partial"||coverage=="untested";}
 static bool ReportRisk(IDictionary<string,object> x){return T(x,"status")=="critical"||T(x,"status")=="warning";}
 static bool NoSample(IDictionary<string,object> x){return T(x,"checks")=="0"||T(x,"status")=="untested";}
 void RenderReport(){
  if(reportKpis[0]==null)return;
  int risks=reportRows.Count(ReportRisk),gaps=reportRows.Count(ReportGap);
  reportKpis[0].Text=reportRows.Length.ToString();reportKpis[1].Text=risks.ToString();reportKpis[2].Text=gaps.ToString();reportKpis[3].Text=reportRows.Count(NoSample).ToString();if(reportRows.Length==0)foreach(var kpi in reportKpis)kpi.Text="—";
  reports.Rows.Clear();foreach(var x in reportRows.OrderBy(r=>Risk(T(r,"status"))).ThenByDescending(ReportGap).ThenBy(r=>T(r,"name"))){
   if(reportFilter.SelectedIndex==1&&!ReportRisk(x)||reportFilter.SelectedIndex==2&&!ReportGap(x))continue;
   string status=T(x,"status");int i=reports.Rows.Add(T(x,"name"),T(x,"group"),T(x,"checks","—"),T(x,"unavailable","—"),DeskStyle.Level(status),T(x,"availabilityFailures","—"),Gap(x));reports.Rows[i].Tag=x;reports.Rows[i].Cells[4].Style.ForeColor=DeskStyle.LevelColor(status);
  }
  reportInfo.Text=reportRows.Length==0?"暂无报告":(date.SelectedItem+" · "+reports.Rows.Count+" / "+reportRows.Length+" 个资产");RefreshReportDetail();
 }
 void RefreshReportDetail(){
  var r=reports.CurrentRow==null?null:reports.CurrentRow.Tag as IDictionary<string,object>;
  if(r==null){reportDetail.Text=reportRows.Length==0?"暂无真实归档。巡检完成且归档生成后可查看。":"当前筛选无记录。";return;}
  var selected=S(A(reportTemplate,"rows")).Select(M).FirstOrDefault(x=>T(x,"id")==T(r,"id"));
  string kind=T(r,"coverage","unknown");string coverage=selected==null?(kind=="complete"?"已有样本均完整":DeskStyle.Level(kind)):T(selected,"coverageLabel","未确认");
  var metrics=M(A(r,"metrics"));reportDetail.Text=T(r,"name")+"  ·  "+coverage+"  ·  最大采样间隔 "+Gap(r)+"\r\n"+
    "CPU 峰值 "+T(metrics,"cpuPeak","—")+"   内存峰值 "+T(metrics,"memoryPeak","—")+"   磁盘峰值 "+T(metrics,"diskPeak","—")+"   HTTP 延迟峰值 "+T(metrics,"latencyPeak","—");
 }
 async Task GetReport(){
  string day=date.SelectedItem as string;if(day==null)return;int rev=++revision;
  reportRows=new IDictionary<string,object>[0];reportTemplate.Clear();RenderReport();ControlsState();reportInfo.Text="正在读取归档…";
  var report=M(await engine.Get("/api/report?date="+Uri.EscapeDataString(day)));if(rev!=revision||page!=4)return;
  reportRows=S(A(report,"rows")).Select(M).ToArray();reportTemplate=M(A(report,"template"));RenderReport();ControlsState();
 }
 string ReportText(){string t=T(reportTemplate,"text");if(!String.IsNullOrWhiteSpace(t))return t.Replace("\r\n","\n").Replace("\n","\r\n");return "巡航 · 巡检日报 "+date.SelectedItem+"\r\n"+String.Join("\r\n",reportRows.Select(x=>T(x,"name")+" | "+DeskStyle.Level(T(x,"status"))+" | 采样 "+T(x,"checks","—")+" | 缺口 "+T(x,"unavailable","—")));}
 void PreviewReport(){
  if(reportRows.Length==0)return;
  using(var d=new Form{Text="巡检日报 · 完整预览",StartPosition=FormStartPosition.CenterParent,ClientSize=new Size(880,650),BackColor=DeskStyle.Surface,Font=DeskStyle.Body}){ConfigureDialog(d,new Size(420,300));
   var layout=LayoutGrid(3);layout.Padding=new Padding(15);AutoRow(layout);FillRow(layout);AutoRow(layout);
   layout.Controls.Add(DeskStyle.Label("归档报告 · "+date.SelectedItem,DeskStyle.Section));var preview=new TextBox{Dock=DockStyle.Fill,Multiline=true,ReadOnly=true,ScrollBars=ScrollBars.Vertical,BackColor=Color.White,Text=ReportText(),Font=DeskStyle.Body};layout.Controls.Add(preview);
   var bar=MainBar();var printPreview=DeskStyle.Button("打印 / PDF",true);printPreview.Click+=(s,e)=>PrintReport();var close=DeskStyle.Button("关闭");close.DialogResult=DialogResult.OK;bar.Controls.AddRange(new Control[]{printPreview,close});layout.Controls.Add(bar);d.Controls.Add(layout);d.ResumeLayout(true);d.ShowDialog(this);
  }
 }
 async Task GetAudit(){
  int rev=revision;var list=S(await engine.Get("/api/audit"));if(rev!=revision||page!=5)return;audit.Rows.Clear();
  foreach(var raw in list){var x=M(raw);string label=T(x,"action");switch(label){case "enable":label="启用资产";break;case "pause":label="暂停资产";break;case "import":label="录入资产";break;case "run":label="手动巡检";break;case "ack":label="确认告警";break;case "schedule-on":label="启用定时巡检";break;case "schedule-off":label="暂停定时巡检";break;}audit.Rows.Add(DesktopEngine.Date(x,"ts"),label,T(x,"detail"));}
 }
 sealed class Target{public readonly string Id,Name;public Target(string id,string name){Id=id;Name=name;}public override string ToString(){return Name+"  /  "+Id;}}
 async Task Preview(object request){
  await Guard(async()=>{
   var entries=S(A(M(await engine.Post("/api/inventory/preview",request)),"rows"));if(entries.Length==0)throw new InvalidOperationException("没有可导入的资产。");
   using(var form=new Form{Text="核对资产清单",StartPosition=FormStartPosition.CenterParent,ClientSize=new Size(730,405),Font=DeskStyle.Body,BackColor=DeskStyle.Surface,MinimizeBox=false}){ConfigureDialog(form,new Size(420,300));
    var l=LayoutGrid(3);l.Padding=new Padding(16);AutoRow(l);FillRow(l);AutoRow(l);
    l.Controls.Add(DeskStyle.Label("核对 "+entries.Length+" 条资产。保存后仍处于暂停状态。"));
    var g=DeskStyle.Grid("资产 ID","名称","分组","归属","模板");foreach(var item in entries){var r=M(item);g.Rows.Add(T(r,"id"),T(r,"name"),T(r,"group"),T(r,"owner"),T(r,"profile"));}l.Controls.Add(g);
    var bar=MainBar();var ok=DeskStyle.Button("保存为暂停资产",true);ok.DialogResult=DialogResult.OK;var cancel=DeskStyle.Button("取消");cancel.DialogResult=DialogResult.Cancel;form.AcceptButton=ok;form.CancelButton=cancel;bar.Controls.AddRange(new Control[]{ok,cancel});l.Controls.Add(bar);form.Controls.Add(l);form.ResumeLayout(true);
    if(form.ShowDialog(this)!=DialogResult.OK)return;
   }
   await engine.Post("/api/inventory/import",request);await Reload();Say("已保存 "+entries.Length+" 条暂停资产。");
  });
 }
 async Task Toggle(){
  var item=Record(Key(assets));if(item==null||!Y(item,"editable"))return;bool enable=!Y(item,"enabled");
  if(enable&&MessageBox.Show(this,"确认已获得对「"+T(item,"name")+"」发起只读巡检的授权？","启用资产",MessageBoxButtons.YesNo,MessageBoxIcon.Question)!=DialogResult.Yes)return;
  await Guard(async()=>{await engine.Post("/api/inventory/enabled",DesktopEngine.Data("id",T(item,"id"),"enabled",enable,"confirm",enable));await Reload();Say(enable?"已启用，下轮纳入巡检。":"已暂停；进行中的单次任务可能完成。");});
 }
 async Task Save(string route,string name,string fileFilter="CSV 文件 (*.csv)|*.csv",string extension="csv"){
  if(!engine.Running){Say("巡检尚未启动。",true);return;}
  using(var d=new SaveFileDialog{Filter=fileFilter,FileName=name,DefaultExt=extension,AddExtension=true,OverwritePrompt=true})
   if(d.ShowDialog(this)==DialogResult.OK)await Guard(async()=>{File.WriteAllBytes(d.FileName,await engine.Download(route));Say("已导出 "+Path.GetFileName(d.FileName));});
 }
 void PrintReport(){
  if(date.SelectedItem==null)return;
  try{
   using(var doc=new PrintDocument())using(var dialog=new PrintDialog{UseEXDialog=true}){
    doc.DocumentName="巡航日报 "+date.SelectedItem;dialog.Document=doc;string body=ReportText();int next=0,pageNumber=1;
    doc.BeginPrint+=(s,e)=>{next=0;pageNumber=1;};
    doc.PrintPage+=(s,e)=>{
     float y=e.MarginBounds.Top,x=e.MarginBounds.Left;e.Graphics.DrawString(doc.DocumentName,DeskStyle.Section,Brushes.Black,x,y);y+=35;
     var rect=new RectangleF(x,y,e.MarginBounds.Width,e.MarginBounds.Bottom-y-30);string rest=body.Substring(next);int chars,lines;
     using(var format=new StringFormat{Trimming=StringTrimming.None,FormatFlags=StringFormatFlags.LineLimit}){
      e.Graphics.MeasureString(rest,DeskStyle.Body,rect.Size,format,out chars,out lines);
      if(chars==0&&rest.Length>0){e.Cancel=true;return;}
      e.Graphics.DrawString(rest.Substring(0,chars),DeskStyle.Body,Brushes.Black,rect,format);next+=chars;
     }
     e.Graphics.DrawString("第 "+pageNumber+++" 页",DeskStyle.Small,Brushes.Black,x,e.MarginBounds.Bottom-18);
     e.HasMorePages=next<body.Length;
    };
    if(dialog.ShowDialog(this)==DialogResult.OK)doc.Print();
   }
  }catch(Exception e){Say("打印未成功："+e.Message,true);}
 }
 async void FinishClosing(object sender,FormClosingEventArgs e){
  if(permitClose)return;e.Cancel=true;if(closing)return;
  if(engine.Running&&Y(last,"scheduleOn")&&e.CloseReason==CloseReason.UserClosing&&MessageBox.Show(this,"关闭窗口会停止本机正式巡检。继续？","巡航",MessageBoxButtons.YesNo,MessageBoxIcon.Question)!=DialogResult.Yes)return;
  closing=true;timer.Stop();await engine.Stop();permitClose=true;BeginInvoke(new Action(Close));
 }
 static IEnumerable<Control> LayoutDescendants(Control root){
  foreach(Control child in root.Controls){yield return child;foreach(var nested in LayoutDescendants(child))yield return nested;}
 }
 static string LayoutName(Control control){return String.IsNullOrEmpty(control.Name)?control.GetType().Name+"["+control.Text+"]":control.Name+"["+control.Text+"]";}
 static void VerifyLayoutControl(Control c){
  if(!c.Visible||c.Parent==null)return;
  if(c.Width<=0||c.Height<=0)throw new InvalidOperationException("Zero-size visible control: "+LayoutName(c));
  if(c is Label&&!String.IsNullOrWhiteSpace(c.Text)){
   var preferred=c.GetPreferredSize(new Size(Math.Max(1,c.Width),0));
   if(preferred.Height>c.Height+DeskStyle.ScalePixels(3))throw new InvalidOperationException("Clipped label: "+LayoutName(c)+" preferred="+preferred+" actual="+c.Size);
  }
  if(c is Button&&!String.IsNullOrWhiteSpace(c.Text)){
   var measured=TextRenderer.MeasureText(c.Text,c.Font,Size.Empty,TextFormatFlags.NoPrefix|TextFormatFlags.SingleLine);
   if(measured.Width>c.ClientSize.Width-c.Padding.Horizontal+DeskStyle.ScalePixels(3)||measured.Height>c.ClientSize.Height-c.Padding.Vertical+DeskStyle.ScalePixels(3))
    throw new InvalidOperationException("Clipped button: "+LayoutName(c)+" text="+measured+" actual="+c.ClientSize);
  }
  if(c is AdaptiveBar){
   var list=c.Controls.Cast<Control>().Where(x=>x.Visible).ToArray();
   foreach(var child in list){if(child.Left<0||child.Top<0||child.Right>c.ClientSize.Width+DeskStyle.ScalePixels(2)||child.Bottom>c.ClientSize.Height+DeskStyle.ScalePixels(2))throw new InvalidOperationException("Toolbar child clipped: "+LayoutName(child)+" in "+c.Size+" at "+child.Bounds);}
   for(int i=0;i<list.Length;i++)for(int j=i+1;j<list.Length;j++)if(Rectangle.Intersect(list[i].Bounds,list[j].Bounds).Width>0&&Rectangle.Intersect(list[i].Bounds,list[j].Bounds).Height>0)throw new InvalidOperationException("Overlapping toolbar controls: "+LayoutName(list[i])+" / "+LayoutName(list[j]));
  }
  if(c is KpiPanel){
   var cards=c.Controls.Cast<Control>().ToArray();
   foreach(var child in cards){if(child.Right>c.ClientSize.Width+DeskStyle.ScalePixels(2)||child.Bottom>c.ClientSize.Height+DeskStyle.ScalePixels(2))throw new InvalidOperationException("KPI card clipped: "+child.Bounds+" in "+c.Size);}
   for(int i=0;i<cards.Length;i++)for(int j=i+1;j<cards.Length;j++)if(cards[i].Bounds.IntersectsWith(cards[j].Bounds))throw new InvalidOperationException("KPI cards overlap.");
  }
 }
 internal void VerifyLayout(string output){
  // Layout-only smoke uses in-memory text; it neither starts the backend nor writes a workspace.
  if(engine.Running)throw new InvalidOperationException("Layout smoke must not use a running backend.");
  RenderHome();
  var values=kpis.Concat(reportKpis).Select(k=>k.Text).ToArray();
  var allKpis=kpis.Concat(reportKpis).ToArray();string previousDetail=reportDetail.Text;
  Size original=Size;int previousPage=page;
  try{
   for(int i=0;i<allKpis.Length;i++)allKpis[i].Text=(i%4==0?"128":i%4==1?"107":i%4==2?"21":"17");
   // Synthetic in-memory chart values only; never put them into inventory or SQLite.
   trend.SetData(new object[]{DesktopEngine.Data("metrics",DesktopEngine.Data("cpu",12.2,"memory",35.8,"latency",110.5,"disks",new object[]{DesktopEngine.Data("used",42.4)})),DesktopEngine.Data("metrics",DesktopEngine.Data("cpu",90.6,"memory",61.5,"latency",650.2,"disks",new object[]{DesktopEngine.Data("used",83.4)}))});
   reportDetail.Text="CPU 99.5%  |  RAM 88.2%  |  DISK 94.0%  |  HTTP 1250 ms\r\nSampling coverage and maximum intervals remain visible.";
   var area=Screen.FromControl(this).WorkingArea;
   var narrow=new Size(Math.Min(area.Width,Math.Max(MinimumSize.Width,DeskStyle.ScalePixels(820))),Math.Min(area.Height,Math.Max(MinimumSize.Height,DeskStyle.ScalePixels(560))));
   var sizes=new[]{original,narrow};
   var log=new List<string>();
   for(int variant=0;variant<sizes.Length;variant++){
    Size=sizes[variant];
    for(int ix=0;ix<pages.Length;ix++){
     ShowPage(ix);PerformLayout();ResizePage();Application.DoEvents();PerformLayout();Refresh();
     if(!pages[ix].Visible||host.ClientSize.Width<=0||host.ClientSize.Height<=0)throw new InvalidOperationException("Main page unavailable at size "+Size+": "+ix);
     foreach(Control c in LayoutDescendants(this))VerifyLayoutControl(c);
     log.Add("PASS page "+ix+" size "+ClientSize+" DPI "+DeskStyle.ScaleFactor.ToString("0.00")+" variant "+variant);
     if(!String.IsNullOrEmpty(output)){using(var bmp=new Bitmap(Width,Height)){DrawToBitmap(bmp,new Rectangle(0,0,Width,Height));bmp.Save(Path.ChangeExtension(output,".layout-"+variant+"-"+ix+".png"),System.Drawing.Imaging.ImageFormat.Png);}}
    }
   }
   if(!String.IsNullOrEmpty(output))File.WriteAllLines(output,log);
  }finally{trend.SetData(new object[0]);
   for(int i=0;i<allKpis.Length;i++)allKpis[i].Text=values[i];reportDetail.Text=previousDetail;Size=original;ShowPage(previousPage);
  }
 }
 public async Task VerifyNative(string output){
  try{
   await Start();await Reload(false);
   if(!engine.Running||records.Length!=0||overview.Rows.Count!=0||overview.Visible||!empty.Visible||!manage||Y(last,"scheduleOn"))throw new InvalidOperationException("Desktop must start empty and with scheduling off: "+hint.Text);
   ShowPage(0);PerformLayout();Refresh();using(var initial=new Bitmap(Width,Height)){DrawToBitmap(initial,new Rectangle(0,0,Width,Height));initial.Save(Path.ChangeExtension(output,".empty.png"),System.Drawing.Imaging.ImageFormat.Png);}
   var request=DesktopEngine.Data("rows",new[]{DesktopEngine.Data("id","form-lab","name","隔离测试设备","type","http","url","https://desktop-lab.invalid/health","group","验收测试","owner","桌面回归","profile","standard")});
   var preview=M(await engine.Post("/api/inventory/preview",request));if(S(A(preview,"rows")).Length!=1)throw new InvalidOperationException("Native asset preview API failed.");
   await engine.Post("/api/inventory/import",request);await Reload(false);var row=Record("form-lab");
   if(row==null||Y(row,"enabled")||A(row,"latest")!=null)throw new InvalidOperationException("Paused import was not preserved.");
   ShowPage(1);if(assets.Rows.Count!=1)throw new InvalidOperationException("Native assets grid did not show the imported row.");
   try{await engine.Post("/api/run",DesktopEngine.Data());throw new Exception("manual run unexpectedly accepted a paused asset");}catch(InvalidOperationException){}
   ShowPage(5);await LoadPage();if(audit.Rows.Count!=1)throw new InvalidOperationException("Missing import audit entry.");
   ShowPage(0);PerformLayout();Refresh();using(var bmp=new Bitmap(Width,Height)){DrawToBitmap(bmp,new Rectangle(0,0,Width,Height));bmp.Save(Path.ChangeExtension(output,".png"),System.Drawing.Imaging.ImageFormat.Png);}
   var settings=M(await engine.Get("/api/notice-settings"));if(Y(M(A(settings,"email")),"enabled")||Y(M(A(settings,"feishu")),"enabled")||!Y(settings,"writable"))throw new InvalidOperationException("New notification settings must start disabled with protected storage available.");
   if(Y(M(await engine.Get("/api/model-settings")),"remote"))throw new InvalidOperationException("Initial model endpoint must be loopback.");
   if(S(await engine.Get("/api/analysis-jobs")).Length!=0||Y(M(await engine.Get("/api/analysis-policy")),"enabled"))throw new InvalidOperationException("Unexpected initial AI job/policy.");
   using(var ops=new OperationsDialog(engine)){ops.Show(this);for(int i=0;i<30&&!ops.Loaded;i++)await Task.Delay(100);if(!ops.Loaded)throw new InvalidOperationException("New operations dialog failed to initialize.");ops.PerformLayout();using(var pic=new Bitmap(ops.Width,ops.Height)){ops.DrawToBitmap(pic,new Rectangle(0,0,ops.Width,ops.Height));pic.Save(Path.ChangeExtension(output,".notifications.png"),System.Drawing.Imaging.ImageFormat.Png);}ops.Close();}
   ShowPage(4);await LoadPage();PerformLayout();Refresh();using(var reportPic=new Bitmap(Width,Height)){DrawToBitmap(reportPic,new Rectangle(0,0,Width,Height));reportPic.Save(Path.ChangeExtension(output,".report.png"),System.Drawing.Imaging.ImageFormat.Png);}
   using(var ops=new OperationsDialog(engine,null,"model")){ops.Show(this);for(int i=0;i<30&&!ops.Loaded;i++)await Task.Delay(100);if(!ops.Loaded)throw new InvalidOperationException("Model connection dialog failed to initialize.");ops.PerformLayout();using(var pic=new Bitmap(ops.Width,ops.Height)){ops.DrawToBitmap(pic,new Rectangle(0,0,ops.Width,ops.Height));pic.Save(Path.ChangeExtension(output,".model.png"),System.Drawing.Imaging.ImageFormat.Png);}ops.Close();}
   using(var ops=new OperationsDialog(engine,"")){ops.Show(this);for(int i=0;i<30&&!ops.Loaded;i++)await Task.Delay(100);if(!ops.Loaded)throw new InvalidOperationException("Analysis dialog failed to initialize.");ops.PerformLayout();using(var pic=new Bitmap(ops.Width,ops.Height)){ops.DrawToBitmap(pic,new Rectangle(0,0,ops.Width,ops.Height));pic.Save(Path.ChangeExtension(output,".analysis.png"),System.Drawing.Imaging.ImageFormat.Png);}ops.Close();}
   File.WriteAllText(output,"PASS: native WinForms window, empty real workbench, no background polling, paused import, audit, new settings and AI dialog");
  }catch(Exception e){File.WriteAllText(output,"FAIL: "+e);Environment.ExitCode=1;}
  finally{Close();}
 }
}
