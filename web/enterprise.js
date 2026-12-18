const $=id=>document.getElementById(id);
const node=(tag,text,cls)=>{const e=document.createElement(tag);if(text!=null)e.textContent=text;if(cls)e.className=cls;return e;};
const msg=(el,text,bad=false)=>{el.textContent=text;el.classList.toggle('bad',bad);};
const get=async u=>{const r=await fetch(u,{signal:AbortSignal.timeout(8000)});if(!r.ok)throw Error('读取失败');return r.json();};
const post=async (u,body)=>{const r=await fetch(u,{method:'POST',headers:{'Content-Type':'application/json'},body:JSON.stringify(body),signal:AbortSignal.timeout(8000)});const data=await r.json();if(!r.ok)throw Error(data.error??'操作失败');return data;};
const status={ok:'正常',warning:'预警',critical:'严重',unknown:'未知',partial:'未检全',untested:'未巡检'};
const kind={http:'HTTP 服务',agent:'Linux / 远程采集器'};
const titles={standard:'标准服务',critical:'关键业务',batch:'批处理节点',custom:'配置文件'};
const fmt=new Intl.DateTimeFormat('zh-CN',{dateStyle:'short',timeStyle:'short'});
let model, picked, pending=null, loadedReports=false, canManage=false;
function rows(head,records){
 if(!records.length)return node('p','暂无记录。','muted');
 const table=node('table'),thead=node('thead'),header=node('tr');
 head.forEach(v=>{const h=node('th',v);h.scope='col';header.append(h);});thead.append(header);table.append(thead);
 const body=node('tbody');records.forEach(record=>{const t=node('tr');record.forEach(value=>{const c=node('td');if(value instanceof Node)c.append(value);else c.textContent=value;t.append(c);});body.append(t);});table.append(body);return table;
}
function groupOptions(x){
 const g=$('groupFilter'), value=g.value;
 const names=[...new Set(x.targets.map(t=>t.group))].sort((a,b)=>a.localeCompare(b,'zh-CN'));
 const next=['',...names];if(Array.from(g.options,o=>o.value).join('\n')===next.join('\n'))return;
 g.replaceChildren(...next.map((v,i)=>{const o=node('option',i?v:'所有分组');o.value=v;return o;}));g.value=names.includes(value)?value:'';
}
function summary(x){
 model=x;canManage=x.canManage===true;
 $('runNow').hidden=!canManage;$('runNow').disabled=x.active;$('configAsset').hidden=!canManage;
 $('assetMode').textContent=canManage?'新增资产先进入暂停状态，核对地址和授权后再启用。':'演示只展示样例，不修改真实资产。';
 $('serverScope').textContent=x.targets.filter(t=>t.enabled).length+' 个启用 · '+new Set(x.targets.map(t=>t.group)).size+' 个分组'+(x.notification?' · '+(x.notification.type==='feishu'?'飞书':'邮件')+' '+({ready:'已配置',sent:'上次发送成功',retry:'等待重试'}[x.notification.status]??'已配置'):'');
 groupOptions(x);if(picked)detail(picked);
 if(!loadedReports){loadedReports=true;loadReports();}
}
function detail(id){
 picked=id;const t=model?.targets.find(r=>r.id===id), button=$('enableAsset');
 if(!t){button.hidden=true;return;}
 $('assetMeta').textContent=t.group+' / '+t.owner+' / '+(titles[t.profile]??t.profile)+(t.enabled?'':' · 已暂停');
 button.hidden=!canManage||!t.editable;button.textContent=t.enabled?'暂停此资产':'启用此资产';
}
function draftRows(){
 const form=new FormData($('assetForm'));
 return [{id:form.get('id'),name:form.get('name'),type:form.get('type'),url:form.get('url'),group:form.get('group'),owner:form.get('owner'),profile:form.get('profile'),tokenEnv:form.get('tokenEnv')}];
}
async function preview(body){
 pending=null;$('applyAssets').disabled=true;$('importTable').replaceChildren();
 try{
  const r=await post('/api/inventory/preview',body);pending=body;
  $('importTable').replaceChildren(rows(['资产 ID','名称','类型','分组','归属','模板'],r.rows.map(t=>[t.id,t.name,kind[t.type],t.group,t.owner,titles[t.profile]])));
  $('applyAssets').disabled=false;msg($('importResult'),'已核对 '+r.rows.length+' 条；保存不会立即发起网络巡检。');
 }catch(e){msg($('importResult'),e.message,true);}
}
async function loadReports(){
 try{
  const list=await get('/api/reports'),select=$('reportDate'),prev=select.value;
  select.replaceChildren(...list.map(date=>{const o=node('option',date);o.value=date;return o;}));if(list.includes(prev))select.value=prev;
  $('reportPrint').disabled=!list.length;$('reportCsv').hidden=!list.length;$('reportTxt').hidden=!list.length;
  if(list.length)await loadReport();else{$('reportHint').textContent='暂无已归档日报；定时巡检运行时每天 08:00 后归档前一天。';['reportSummary','reportRisk','reportTable','reportActions'].forEach(id=>$(id).replaceChildren());}
 }catch{$('reportHint').textContent='无法读取巡检报告。';}
}
async function loadReport(){
 try{
  const p=await get('/api/report?date='+encodeURIComponent($('reportDate').value)),t=p.template;
  $('reportCsv').href='/api/report.csv?date='+encodeURIComponent(p.date);
  $('reportTxt').href='/api/report.txt?date='+encodeURIComponent(p.date);
  $('printDate').textContent=t?.title??p.date+' 巡检日报';
  if(!t){$('reportHint').textContent=p.date+' · '+p.rows.length+' 个目标';$('reportTable').replaceChildren(rows(['资产','分组','采样次数','缺口次数','结果'],p.rows.map(r=>[r.name,r.group,r.checks,r.unavailable,status[r.status]??'未知'])));return;}
  $('reportHint').textContent=t.period+' · '+t.scope;
  const count=t.counts,c=t.coverage;
  const grid=node('div',null,'report-stat-grid');
  for(const [label,value,cls] of [['范围资产',count.total,''],['严重',count.critical,'bad'],['预警',count.warning,'warn'],['正常',count.ok,'good'],['采集缺口资产',c.assetsWithGaps,'warn'],['未知/未巡检',count.unknown+count.untested,'']]){
   const card=node('div',null,'report-stat');card.append(node('span',label),node('strong',value==null?'—':value,cls));grid.append(card);
  }
  const quality=node('p','采样 '+(c.samples??'—')+' 次 · 不完整 '+(c.incompleteSamples??'—')+' 次；完整性与严重程度独立展示。','muted');
  $('reportSummary').replaceChildren(grid,quality);
  const risk=$('reportRisk'),h=node('h3',t.riskTitle||'重点风险与缺口');risk.replaceChildren(h);
  if(t.risks.length){risk.append(rows(['资产','状态','采集覆盖','观测','建议检查'],t.risks.map(r=>[r.name+' / '+r.id,node('span',r.statusLabel,'badge '+(r.status==='critical'?'bad':r.status==='warning'?'warn':'')),r.coverageLabel,r.observation,r.nextStep])));}else risk.append(node('p','本归档范围未记录优先风险，请结合采样完整性判断。','muted'));
  $('reportTable').replaceChildren(rows(['资产','归属','状态','采集质量','观测','指标峰值'],t.rows.map(r=>[r.name+' / '+r.id,r.group+' / '+r.owner,r.statusLabel,r.coverageLabel,r.observation,r.metrics])));
  const actions=node('ul');for(const x of t.nextSteps)actions.append(node('li',x));$('reportActions').replaceChildren(node('h3','下一步检查'),actions);
 }catch{$('reportHint').textContent='该日报暂不可用。';['reportSummary','reportRisk','reportTable','reportActions'].forEach(id=>$(id).replaceChildren());}
}
async function audit(){
 try{
  const x=await get('/api/audit');const names={enable:'启用资产',pause:'暂停资产',import:'录入资产',run:'手动巡检'};
  $('auditTable').replaceChildren(rows(['时间','操作','摘要'],x.map(a=>[fmt.format(new Date(a.ts)),names[a.action]??a.action,a.detail])));
 }catch{$('auditTable').textContent='无法读取操作记录。';}
}
document.addEventListener('inspection:model',e=>summary(e.detail));
document.addEventListener('inspection:detail',e=>detail(e.detail));
$('assetForm').addEventListener('submit',e=>{e.preventDefault();preview({rows:draftRows()});});
$('assetForm').addEventListener('input',()=>{pending=null;$('applyAssets').disabled=true;});
$('csvInput').addEventListener('input',()=>{pending=null;$('applyAssets').disabled=true;});
$('previewCsv').addEventListener('click',()=>preview({csv:$('csvInput').value}));
$('applyAssets').addEventListener('click',async()=>{
 if(!pending)return;
 const body=pending;pending=null;$('applyAssets').disabled=true;
 try{const r=await post('/api/inventory/import',body);$('importTable').replaceChildren();msg($('importResult'),'已保存 '+r.rows.length+' 条暂停资产。');$('refresh').click();audit();}
 catch(e){msg($('importResult'),e.message,true);}
});
$('enableAsset').addEventListener('click',async()=>{
 const t=model?.targets.find(r=>r.id===picked);if(!t)return;
 if(!t.enabled&&!window.confirm('确认你已获授权对「'+t.name+'」发起只读巡检？'))return;
 try{await post('/api/inventory/enabled',{id:t.id,enabled:!t.enabled,confirm:!t.enabled});msg($('taskResult'),t.enabled?'已暂停；正在执行的请求可能完成。':'已启用；下一轮自动纳入。');$('refresh').click();audit();}
 catch(e){msg($('taskResult'),e.message,true);}
});
$('runNow').addEventListener('click',async()=>{
 try{await post('/api/run',{});msg($('taskResult'),'已发起巡检，可在工作台查看进度。');$('refresh').click();audit();}
 catch(e){msg($('taskResult'),e.message,true);}
});
$('reportDate').addEventListener('change',loadReport);$('reportReload').addEventListener('click',loadReports);
let reportDetailsOpen=true;
$('reportPrint').addEventListener('click',()=>{reportDetailsOpen=$('reportDetails').open;$('reportDetails').open=true;document.body.classList.add('print-report');window.print();});
window.addEventListener('afterprint',()=>{document.body.classList.remove('print-report');$('reportDetails').open=reportDetailsOpen;});
$('auditReload').addEventListener('click',audit);audit();
