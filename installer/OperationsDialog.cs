using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
sealed class OperationsDialog : Form {
 readonly DesktopEngine engine;readonly string preferredDate;
 IDictionary<string,object> modelSettings=new Dictionary<string,object>();
 readonly Label message=DeskStyle.Label("正在读取运维设置…",DeskStyle.Small),model=DeskStyle.Label("Ollama: 127.0.0.1:11434 / qwen3:4b",DeskStyle.Small),scope=DeskStyle.Label("",DeskStyle.Small);
 readonly Label modelStatus=DeskStyle.Label("尚未检测连接",DeskStyle.Section), jobStatus=DeskStyle.Label("尚未选择任务",DeskStyle.Small), deliveryStatus=DeskStyle.Label("",DeskStyle.Small);
 readonly ProgressBar progress=new ProgressBar{Dock=DockStyle.Fill,Minimum=0,Maximum=100};
 readonly TextBox facts=ReadOnlyText(), deliveryPreview=ReadOnlyText();
 readonly TabControl resultTabs=new TabControl{Dock=DockStyle.Fill};
 Button createJob,resumeJob,mailJob,feishuJob;
 readonly CheckBox mailEnabled=new CheckBox{Text="启用邮件告警",AutoSize=true},feishuEnabled=new CheckBox{Text="启用飞书告警",AutoSize=true},auto=new CheckBox{Text="每天归档后自动分析全部日报资产",AutoSize=true},autoMail=new CheckBox{Text="自动发送邮箱",AutoSize=true},autoFeishu=new CheckBox{Text="自动发送飞书",AutoSize=true};
 readonly TextBox host=DeskStyle.Input("SMTP 主机"),port=DeskStyle.Input("SMTP 端口"),from=DeskStyle.Input("发件地址"),to=DeskStyle.Input("收件地址"),user=DeskStyle.Input("SMTP 用户"),password=DeskStyle.Input("SMTP 密码 / 授权码"),webhook=DeskStyle.Input("飞书机器人 Webhook"),sign=DeskStyle.Input("飞书签名密钥");
 readonly Label mailMask=DeskStyle.Label("",DeskStyle.Small),feishuMask=DeskStyle.Label("",DeskStyle.Small);
 readonly ComboBox dates=DeskStyle.Choice("归档日期",158);
 readonly CheckedListBox targets=new CheckedListBox{Dock=DockStyle.Fill,CheckOnClick=true,BorderStyle=BorderStyle.FixedSingle};
 readonly DataGridView jobs=DeskStyle.Grid("日报日期","状态","进度");
 readonly TextBox summary=new TextBox{Dock=DockStyle.Fill,Multiline=true,ScrollBars=ScrollBars.Vertical,ReadOnly=true,BackColor=Color.White,Font=DeskStyle.Body};
 readonly Timer refresh=new Timer{Interval=4000};
 readonly TabControl tabs=new TabControl{Dock=DockStyle.Fill};
 IDictionary<string,object> settings=new Dictionary<string,object>(),job=new Dictionary<string,object>();
 bool busy,settling,disposed;internal bool Loaded {get;private set;}
 static IDictionary<string,object> M(object x){return DesktopEngine.AsMap(x);}
 static object A(IDictionary<string,object> x,string k){return DesktopEngine.At(x,k);}
 static string T(IDictionary<string,object> x,string k,string d=""){return DesktopEngine.Text(x,k,d);}
 static bool Y(IDictionary<string,object> x,string k){return DesktopEngine.Yes(x,k);}
 static object[] S(object x){return DesktopEngine.Seq(x);}
 static object D(params object[] x){return DesktopEngine.Data(x);}
 public OperationsDialog(DesktopEngine client,string day=null,string section=null){
  engine=client;preferredDate=day;Text="运维设置 · 通知与本地 AI";StartPosition=FormStartPosition.CenterParent;ClientSize=new Size(1040,730);MinimumSize=new Size(880,655);BackColor=DeskStyle.Surface;Font=DeskStyle.Body;
  var layout=new TableLayoutPanel{Dock=DockStyle.Fill,RowCount=2,ColumnCount=1,Padding=new Padding(12)};
  layout.RowStyles.Add(new RowStyle(SizeType.Percent,100));layout.RowStyles.Add(new RowStyle(SizeType.Absolute,40));
  tabs.TabPages.Add(NoticePage());tabs.TabPages.Add(AnalysisPage());tabs.TabPages.Add(ModelPage());
  tabs.SelectedIndex=section=="model"?2:section=="analysis"||day!=null?1:0;
  layout.Controls.Add(tabs,0,0);message.Dock=DockStyle.Fill;message.ForeColor=DeskStyle.Sub;layout.Controls.Add(message,0,1);Controls.Add(layout);
  Shown+=async(s,e)=>await Work(async()=>{await LoadSettings();await LoadModelSettings();await LoadPolicy();await LoadDates();await LoadJobs();Loaded=true;});
  refresh.Tick+=async(s,e)=>{if(!busy&&!disposed&&tabs.SelectedIndex==1)await Work(LoadJobs,false);};refresh.Start();
  FormClosed+=(s,e)=>{disposed=true;refresh.Dispose();};UpdateActions();
 }
 async Task Work(Func<Task> action,bool tell=true){
  if(busy||disposed)return;busy=true;UpdateActions();if(tell){message.ForeColor=DeskStyle.Sub;message.Text="正在处理，请稍候…";}try{await action();if(tell&&!disposed&&message.ForeColor!=DeskStyle.Gold){message.ForeColor=DeskStyle.Green;message.Text="已更新。";}}catch(Exception ex){if(!disposed){message.ForeColor=DeskStyle.Red;message.Text=ex.Message;}}finally{busy=false;if(!disposed)UpdateActions();}
 }
 static TextBox ReadOnlyText(){return new TextBox{Dock=DockStyle.Fill,Multiline=true,ReadOnly=true,ScrollBars=ScrollBars.Vertical,BackColor=Color.White,Font=DeskStyle.Body};}
 static void SetText(TextBox box,string value){if(box.Text!=value)box.Text=value;}
 static TabPage TextPage(string name,Control body){var p=new TabPage(name){BackColor=Color.White,Padding=new Padding(6)};p.Controls.Add(body);return p;}
 static TableLayoutPanel Grid(int rows,int cols=1){return new TableLayoutPanel{Dock=DockStyle.Fill,RowCount=rows,ColumnCount=cols,Padding=new Padding(8)};}
 static void Row(TableLayoutPanel table,int i,string label,Control value){
  table.RowStyles.Add(new RowStyle(SizeType.Absolute,38));var l=DeskStyle.Label(label);l.Anchor=AnchorStyles.Left;table.Controls.Add(l,0,i);value.Dock=DockStyle.Fill;table.Controls.Add(value,1,i);
 }
 static Button Btn(string text,Func<Task> action,bool primary=false){var b=DeskStyle.Button(text,primary);b.Click+=async(s,e)=>await action();return b;}
 TabPage NoticePage(){
  var page=new TabPage("通知渠道"){BackColor=DeskStyle.Surface};
  var columns=Grid(1,2);columns.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,54));columns.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,46));
  var left=new GroupBox{Dock=DockStyle.Fill,Text="邮箱 SMTP（隐式 TLS）",Padding=new Padding(12)};
  var right=new GroupBox{Dock=DockStyle.Fill,Text="飞书签名机器人",Padding=new Padding(12)};
  var l=Grid(11,2);l.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,122));l.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
  var r=Grid(7,2);r.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,106));r.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
  Row(l,0,"SMTP 主机",host);Row(l,1,"端口（465）",port);Row(l,2,"发件人",from);Row(l,3,"收件人",to);Row(l,4,"用户",user);Row(l,5,"授权码 / 密码",password);
  user.UseSystemPasswordChar=true;password.UseSystemPasswordChar=true;webhook.UseSystemPasswordChar=true;sign.UseSystemPasswordChar=true;
  Row(l,6,"状态",mailEnabled);Row(l,7,"凭据",mailMask);
  var lb=DeskStyle.Bar();lb.Controls.AddRange(new Control[]{Btn("保存邮箱",()=>SaveChannel("email"),true),Btn("测试邮件",()=>TestChannel("email")),Btn("清除凭据",()=>ClearChannel("email"))});
  l.Controls.Add(lb,0,8);l.SetColumnSpan(lb,2);l.RowStyles.Add(new RowStyle(SizeType.Absolute,55));
  var lh=DeskStyle.Label("仅支持证书验证的 SMTP TLS。空白凭据保留原值。\r\n启用后只推送新产生的告警变更。",DeskStyle.Small);lh.MaximumSize=new Size(420,0);l.Controls.Add(lh,0,9);l.SetColumnSpan(lh,2);
  Row(r,0,"Webhook",webhook);Row(r,1,"签名密钥",sign);Row(r,2,"状态",feishuEnabled);Row(r,3,"凭据",feishuMask);
  var rb=DeskStyle.Bar();rb.Controls.AddRange(new Control[]{Btn("保存飞书",()=>SaveChannel("feishu"),true),Btn("测试飞书",()=>TestChannel("feishu")),Btn("清除凭据",()=>ClearChannel("feishu"))});
  r.Controls.Add(rb,0,4);r.SetColumnSpan(rb,2);r.RowStyles.Add(new RowStyle(SizeType.Absolute,55));
  var rh=DeskStyle.Label("请输入官方飞书自定义机器人地址及签名。空白保留原值。\r\n测试按钮将向已保存的目的地实际发送测试消息。",DeskStyle.Small);rh.MaximumSize=new Size(345,0);r.Controls.Add(rh,0,5);r.SetColumnSpan(rh,2);
  left.Controls.Add(l);right.Controls.Add(r);columns.Controls.Add(left,0,0);columns.Controls.Add(right,1,0);page.Controls.Add(columns);return page;
 }
 TabPage AnalysisPage(){
  var page=new TabPage("固定范围 / AI 任务"){BackColor=DeskStyle.Surface};
  var l=Grid(6);l.RowStyles.Add(new RowStyle(SizeType.Absolute,48));l.RowStyles.Add(new RowStyle(SizeType.Percent,36));l.RowStyles.Add(new RowStyle(SizeType.Absolute,48));l.RowStyles.Add(new RowStyle(SizeType.Absolute,23));l.RowStyles.Add(new RowStyle(SizeType.Absolute,32));l.RowStyles.Add(new RowStyle(SizeType.Percent,64));
  var filter=DeskStyle.Bar();createJob=Btn("创建分析",()=>StartJob(),true);
  filter.Controls.AddRange(new Control[]{DeskStyle.Inline("固定日报"),dates,Btn("全选",()=>Work(()=>{for(int i=0;i<targets.Items.Count;i++)targets.SetItemChecked(i,true);return Task.FromResult(0);},false)),createJob,scope});
  dates.SelectedIndexChanged+=async(s,e)=>{if(!settling&&!busy)await Work(LoadTargets,false);};
  targets.ItemCheck+=(s,e)=>{if(IsHandleCreated&&!disposed)BeginInvoke(new Action(UpdateActions));};
  var split=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=2,RowCount=1};split.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,38));split.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,62));
  var rangeBox=new GroupBox{Text="本次分析范围（固定快照）",Dock=DockStyle.Fill,Padding=new Padding(8)};rangeBox.Controls.Add(targets);
  var jobBox=new GroupBox{Text="任务历史（选择后查看详情）",Dock=DockStyle.Fill,Padding=new Padding(8)};jobBox.Controls.Add(jobs);split.Controls.Add(rangeBox,0,0);split.Controls.Add(jobBox,1,0);
  jobs.SelectionChanged+=async(s,e)=>{if(!settling&&!busy)await Work(LoadJob,false);};
  var ops=DeskStyle.Bar();resumeJob=Btn("断点续跑",()=>Resume(),true);mailJob=Btn("发邮箱",()=>Send("email"));feishuJob=Btn("发飞书",()=>Send("feishu"));
  ops.Controls.AddRange(new Control[]{Btn("刷新任务",()=>Work(LoadJobs,false)),resumeJob,mailJob,feishuJob,jobStatus});
  var progressRow=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=2,RowCount=1};progressRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));progressRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,240));progressRow.Controls.Add(progress,0,0);deliveryStatus.ForeColor=DeskStyle.Sub;deliveryStatus.Dock=DockStyle.Fill;progressRow.Controls.Add(deliveryStatus,1,0);
  var note=DeskStyle.Label("先看确定性事实；AI 建议不影响告警。发送前可查看投递预览。",DeskStyle.Small);note.ForeColor=DeskStyle.Sub;note.Margin=new Padding(3,8,0,0);
  resultTabs.TabPages.Add(TextPage("巡检事实",facts));resultTabs.TabPages.Add(TextPage("AI 建议",summary));resultTabs.TabPages.Add(TextPage("投递预览",deliveryPreview));
  l.Controls.Add(filter,0,0);l.Controls.Add(split,0,1);l.Controls.Add(ops,0,2);l.Controls.Add(progressRow,0,3);l.Controls.Add(note,0,4);l.Controls.Add(resultTabs,0,5);page.Controls.Add(l);return page;
 }
 TabPage ModelPage(){
  var page=new TabPage("模型 / 定时策略"){BackColor=DeskStyle.Surface};
  var l=Grid(2);l.RowStyles.Add(new RowStyle(SizeType.Absolute,200));l.RowStyles.Add(new RowStyle(SizeType.Percent,100));
  var connection=new GroupBox{Text="Ollama 模型连接",Dock=DockStyle.Fill,Padding=new Padding(14)};var c=Grid(4);c.RowStyles.Add(new RowStyle(SizeType.Absolute,40));c.RowStyles.Add(new RowStyle(SizeType.Absolute,28));c.RowStyles.Add(new RowStyle(SizeType.Absolute,47));c.RowStyles.Add(new RowStyle(SizeType.Percent,100));
  c.Controls.Add(modelStatus,0,0);model.ForeColor=DeskStyle.Sub;c.Controls.Add(model,0,1);
  var action=DeskStyle.Bar();action.Controls.AddRange(new Control[]{Btn("连接配置…",()=>ModelConnection(),true),Btn("检测模型",()=>Work(CheckModel))});c.Controls.Add(action,0,2);
  var connectionInfo=DeskStyle.Label("使用已部署的 qwen3:4b（本机、SSH 转发或受信任 HTTPS）；不会自动下载模型。",DeskStyle.Small);connectionInfo.ForeColor=DeskStyle.Sub;c.Controls.Add(connectionInfo,0,3);connection.Controls.Add(c);l.Controls.Add(connection,0,0);
  var policy=new GroupBox{Text="定时分析与通知策略",Dock=DockStyle.Fill,Padding=new Padding(14)};var p=Grid(5);p.RowStyles.Add(new RowStyle(SizeType.Absolute,38));p.RowStyles.Add(new RowStyle(SizeType.Absolute,40));p.RowStyles.Add(new RowStyle(SizeType.Absolute,46));p.RowStyles.Add(new RowStyle(SizeType.Absolute,42));p.RowStyles.Add(new RowStyle(SizeType.Percent,100));
  p.Controls.Add(auto,0,0);var channels=DeskStyle.Bar();channels.Controls.AddRange(new Control[]{autoMail,autoFeishu});p.Controls.Add(channels,0,1);var saveBar=DeskStyle.Bar();saveBar.Controls.Add(Btn("保存自动策略",()=>SavePolicy(),true));p.Controls.Add(saveBar,0,2);
  var policyInfo=DeskStyle.Label("仅在巡检服务运行、日报归档后触发；发送目的地取自已保存的通知渠道。",DeskStyle.Small);policyInfo.ForeColor=DeskStyle.Sub;p.Controls.Add(policyInfo,0,3);
  policy.Controls.Add(p);l.Controls.Add(policy,0,1);page.Controls.Add(l);return page;
 }
 void UpdateActions(){
  if(disposed||createJob==null)return;
  bool has=SelectedId()!=null&&job.Count>0;string state=T(job,"status");createJob.Enabled=!busy&&dates.SelectedItem!=null&&targets.CheckedItems.Count>0;
  resumeJob.Enabled=!busy&&has&&(state=="pending"||state=="failed");mailJob.Enabled=!busy&&has&&Y(M(A(settings,"email")),"enabled")&&!Sent("mail");feishuJob.Enabled=!busy&&has&&Y(M(A(settings,"feishu")),"enabled")&&!Sent("feishu");
  scope.Text=targets.Items.Count==0?"暂无可选范围":targets.CheckedItems.Count+" / "+targets.Items.Count+" 已选";
 }
 bool Sent(string channel){return S(A(job,"deliveries")).Select(M).Any(d=>T(d,"channel")==channel&&T(d,"state")=="sent");}
 async Task LoadSettings(){
  settings=M(await engine.Get("/api/notice-settings"));var e=M(A(settings,"email"));var f=M(A(settings,"feishu"));
  host.Text=T(e,"host");port.Text=T(e,"port","465");from.Text=T(e,"from");to.Text=T(e,"to");
  mailEnabled.Checked=Y(e,"enabled");feishuEnabled.Checked=Y(f,"enabled");
  user.Clear();password.Clear();webhook.Clear();sign.Clear();
  mailMask.Text=(Y(e,"enabled")?"已启用":"已关闭")+" · "+(Y(e,"usernameSet")?"用户已存":"无用户")+" / "+(Y(e,"passwordSet")?"密码已存":"无密码");
  feishuMask.Text=(Y(f,"enabled")?"已启用":"已关闭")+" · "+(Y(f,"webhookSet")?"地址已存":"无地址")+" / "+(Y(f,"signingSecretSet")?"签名已存":"无签名");
  mailMask.ForeColor=Y(e,"enabled")?DeskStyle.Green:DeskStyle.Sub;feishuMask.ForeColor=Y(f,"enabled")?DeskStyle.Green:DeskStyle.Sub;
  if(!Y(settings,"writable"))mailMask.Text=feishuMask.Text="安全凭据存储不可用";
 }
 string Destination(string channel){var e=M(A(settings,channel));return channel=="email"?T(e,"to","未配置"):"已保存的飞书签名机器人（地址不回显）";}
 bool Confirm(string prompt){return MessageBox.Show(this,prompt,"确认运维操作",MessageBoxButtons.YesNo,MessageBoxIcon.Question)==DialogResult.Yes;}
 async Task SaveChannel(string channel){
  await Work(async()=>{
   bool enable=channel=="email"?mailEnabled.Checked:feishuEnabled.Checked;
   if(enable&&!Confirm("启用后会向此渠道发送新告警变更。确认保存并授权？"))return;
   int p=465;if(channel=="email"&&!Int32.TryParse(port.Text.Trim(),out p))throw new InvalidOperationException("SMTP 端口无效。");
   var data=channel=="email"?D("channel",channel,"enabled",enable,"host",host.Text.Trim(),"port",p,"from",from.Text.Trim(),"to",to.Text.Trim(),"username",user.Text,"password",password.Text):D("channel",channel,"enabled",enable,"webhook",webhook.Text,"signingSecret",sign.Text);
   await engine.Post("/api/notice-settings",data);await LoadSettings();await LoadPolicy();
  });
 }
 async Task ClearChannel(string channel){await Work(async()=>{if(!Confirm("禁用此渠道并清除已保存凭据？"))return;await engine.Post("/api/notice-settings",D("channel",channel,"enabled",false,"clearCredentials",true));await LoadSettings();await LoadPolicy();});}
 async Task TestChannel(string channel){await Work(async()=>{if(!Confirm("实际向 "+Destination(channel)+" 发送一条测试消息？"))return;await engine.Post("/api/notice-test",D("channel",channel,"confirm",true));MessageBox.Show(this,"已获得发送成功响应，请在相应渠道确认收到。","测试通知");});}
 async Task LoadPolicy(){var p=M(await engine.Get("/api/analysis-policy"));auto.Checked=Y(p,"enabled");var c=S(A(p,"channels")).Select(x=>Convert.ToString(x)).ToArray();autoMail.Checked=c.Contains("email");autoFeishu.Checked=c.Contains("feishu");if(Y(p,"needsConfirmation")){message.Text="模型或通知配置有变化，需重新保存自动策略。";message.ForeColor=DeskStyle.Gold;}}
 async Task SavePolicy(){await Work(async()=>{var c=new List<string>();if(autoMail.Checked)c.Add("email");if(autoFeishu.Checked)c.Add("feishu");if(auto.Checked&&!ConfirmModel())return;if(auto.Checked&&c.Count>0&&!Confirm("定时巡检运行时，每天归档后自动分析并发送到：\r\n"+String.Join("\r\n",c.Select(Destination))+"\r\n确认长期启用？"))return;await engine.Post("/api/analysis-policy",D("enabled",auto.Checked,"channels",c.ToArray(),"confirm",true,"confirmModel",true));await LoadPolicy();});}
 async Task LoadModelSettings(){modelSettings=M(await engine.Get("/api/model-settings"));model.Text=T(modelSettings,"endpoint","未配置")+" / qwen3:4b";modelStatus.Text=Y(modelSettings,"configured")?"连接已配置 · 尚未检测":"默认本机地址 · 尚未检测";modelStatus.ForeColor=DeskStyle.Sub;}
 async Task ModelConnection(){await Work(async()=>{
  using(var d=new Form{Text="Ollama 模型连接",StartPosition=FormStartPosition.CenterParent,ClientSize=new Size(670,300),BackColor=DeskStyle.Surface,Font=DeskStyle.Body}){
   var l=Grid(5,2);l.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,120));l.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
   var endpoint=DeskStyle.Input("模型服务地址");endpoint.Text=T(modelSettings,"endpoint","http://127.0.0.1:11434");var bearer=DeskStyle.Input("访问令牌");bearer.UseSystemPasswordChar=true;
   var clear=new CheckBox{Text="清除保存的令牌",AutoSize=true};Row(l,0,"服务地址",endpoint);Row(l,1,"Bearer 令牌",bearer);Row(l,2,Y(modelSettings,"tokenSet")?"令牌已存":"令牌可选",clear);
   var h=DeskStyle.Label("使用已部署模型：本机/SSH 转发 http://127.0.0.1:11434，或经证书验证的 HTTPS 服务。\r\n保存不会下载模型；只发送固定归档范围的统计数据。空白保留旧令牌，同端点才可续跑。",DeskStyle.Small);h.MaximumSize=new Size(620,0);l.Controls.Add(h,0,3);l.SetColumnSpan(h,2);l.RowStyles.Add(new RowStyle(SizeType.Absolute,75));
   var bar=DeskStyle.Bar();var ok=DeskStyle.Button("保存连接",true);ok.DialogResult=DialogResult.OK;var cancel=DeskStyle.Button("取消");cancel.DialogResult=DialogResult.Cancel;bar.Controls.AddRange(new Control[]{ok,cancel});d.AcceptButton=ok;d.CancelButton=cancel;l.Controls.Add(bar,0,4);l.SetColumnSpan(bar,2);d.Controls.Add(l);
   if(d.ShowDialog(this)!=DialogResult.OK)return;string url=endpoint.Text.Trim();bool remote=url.StartsWith("https://",StringComparison.OrdinalIgnoreCase);if(remote&&!Confirm("授权把选定范围的资产 ID、指标统计和异常状态发送到 "+url+" 的 Ollama 服务？请仅使用受信任的内网模型。"))return;
   await engine.Post("/api/model-settings",D("endpoint",url,"token",bearer.Text,"clearToken",clear.Checked,"confirmRemote",remote));await LoadModelSettings();await LoadPolicy();
  }
 });}
 bool ConfirmModel(){return !Y(modelSettings,"remote")||Confirm("将此次固定范围的巡检事实发给已配置模型 "+T(modelSettings,"endpoint")+"？");}
 async Task CheckModel(){var m=M(await engine.Get("/api/analysis-model"));modelStatus.Text=Y(m,"available")?"qwen3:4b 已就绪":Y(m,"reachable")?"Ollama 在线，模型未就绪":"Ollama 未连接";modelStatus.ForeColor=Y(m,"available")?DeskStyle.Green:DeskStyle.Gold;}
 sealed class ScopeTarget{public string Id,Name;public override string ToString(){return Name+" / "+Id;}}
 async Task LoadDates(){settling=true;try{dates.Items.Clear();dates.Items.AddRange(S(await engine.Get("/api/reports")));if(dates.Items.Count>0){int i=dates.FindStringExact(preferredDate??"");dates.SelectedIndex=i>=0?i:0;}}finally{settling=false;}await LoadTargets();}
 async Task LoadTargets(){targets.Items.Clear();if(dates.SelectedItem==null){scope.Text="暂无已归档日报";UpdateActions();return;}var report=M(await engine.Get("/api/report?date="+Uri.EscapeDataString(Convert.ToString(dates.SelectedItem))));foreach(var raw in S(A(report,"rows"))){var r=M(raw);targets.Items.Add(new ScopeTarget{Id=T(r,"id"),Name=T(r,"name")},true);}UpdateActions();}
 string SelectedId(){return jobs.CurrentRow==null?null:jobs.CurrentRow.Tag as string;}
 static string State(string s){switch(s){case "pending":return "待分析";case "running":return "分析中";case "failed":return "可续跑";case "complete":return "已完成";case "sent":return "已发送";case "sending":return "发送中/待确认";case "uncertain":return "发送结果不明";default:return s;}}
 async Task LoadJobs(){
  string old=SelectedId();var list=S(await engine.Get("/api/analysis-jobs"));settling=true;
  try{jobs.Rows.Clear();foreach(var raw in list){var r=M(raw);int i=jobs.Rows.Add(T(r,"date"),State(T(r,"status")),T(r,"done")+" / "+T(r,"total"));jobs.Rows[i].Tag=T(r,"id");jobs.Rows[i].Cells[1].Style.ForeColor=T(r,"status")=="complete"?DeskStyle.Green:T(r,"status")=="failed"?DeskStyle.Gold:DeskStyle.Blue;if(old==T(r,"id"))jobs.CurrentCell=jobs.Rows[i].Cells[0];}}finally{settling=false;}await LoadJob();
 }
 async Task LoadJob(){
  string id=SelectedId();if(id==null){summary.Text="暂无 AI 建议。";facts.Text=dates.SelectedItem==null?"暂无已归档日报。归档生成后，可固定日期与资产范围创建分析。":"请选择日报资产并创建分析，或选择历史任务。";deliveryPreview.Text="尚无待发送内容。";job.Clear();progress.Value=0;jobStatus.Text="尚未选择任务";deliveryStatus.Text="";return;}
  job=M(await engine.Get("/api/analysis-job?id="+Uri.EscapeDataString(id)));
  var deliveries=S(A(job,"deliveries")).Select(M).Select(d=>(T(d,"channel")=="mail"?"邮箱":"飞书")+": "+State(T(d,"state"))).ToArray();
  deliveryStatus.Text=deliveries.Length==0?"尚未投递":String.Join("  ·  ",deliveries);
  int done,total;Int32.TryParse(T(job,"done"),out done);Int32.TryParse(T(job,"total"),out total);progress.Value=total>0?(int)Math.Max(0,Math.Min(100,100L*done/total)):0;
  jobStatus.Text=T(job,"date")+" · "+State(T(job,"status"))+" · "+done+"/"+total;jobStatus.ForeColor=T(job,"status")=="failed"?DeskStyle.Gold:DeskStyle.Sub;
  SetText(facts,T(job,"facts",T(job,"factsPreview","暂无巡检事实。")).Replace("\r\n","\n").Replace("\n","\r\n"));
  SetText(summary,T(job,"summary","暂无完整 AI 建议；可对失败或待分析任务续跑。")+"\r\n"+T(job,"error"));
  string preview=T(job,"preview");SetText(deliveryPreview,String.IsNullOrWhiteSpace(preview)?facts.Text:preview.Replace("\r\n","\n").Replace("\n","\r\n"));
 }
 async Task StartJob(){await Work(async()=>{if(dates.SelectedItem==null)throw new InvalidOperationException("请选择归档日报");var ids=targets.CheckedItems.Cast<ScopeTarget>().Select(x=>x.Id).ToArray();if(ids.Length==0)throw new InvalidOperationException("至少选择一个资产");if(!ConfirmModel())return;var d=M(await engine.Post("/api/analysis-start",D("date",Convert.ToString(dates.SelectedItem),"ids",ids,"confirmModel",true)));await LoadJobs();foreach(DataGridViewRow row in jobs.Rows)if((row.Tag as string)==T(d,"id")){jobs.CurrentCell=row.Cells[0];break;}await LoadJob();});}
 async Task Resume(){await Work(async()=>{string id=SelectedId();if(id==null)throw new InvalidOperationException("请选择分析任务");if(!ConfirmModel())return;await engine.Post("/api/analysis-resume",D("id",id,"confirmModel",true));await LoadJobs();});}
 async Task Send(string channel){await Work(async()=>{string id=SelectedId();if(id==null)throw new InvalidOperationException("请选择分析任务");var prior=S(A(job,"deliveries")).Select(M).FirstOrDefault(d=>T(d,"channel")== (channel=="email"?"mail":"feishu"));string state=prior==null?"":T(prior,"state");if(state=="sent")throw new InvalidOperationException("该渠道已发送，无需重复");bool retry=state=="uncertain"||state=="sending";if(retry&&!Confirm("上次发送结果不明。请先检查收件方确实未收到，再确认尝试重发。"))return;bool facts=T(job,"status")!="complete";if(facts&&!Confirm("AI 摘要尚未完成，是否仅发送确定性巡检事实？"))return;if(!Confirm("向 "+Destination(channel)+" 发送当前固定范围总结？"))return;await engine.Post("/api/analysis-send",D("id",id,"channel",channel,"confirm",true,"factsOnly",facts,"retryUncertain",retry));await LoadJob();});}
}
