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
  $('reportPrint').disabled=!list.length;$('reportCsv').hidden=!list.length;
  if(list.length)await loadReport();else $('reportHint').textContent='服务运行时每天 08:00 后生成前一日快照（以管理机时区为准）。暂无已生成日报。';
 }catch{$('reportHint').textContent='无法读取巡检报告。';}
}
async function loadReport(){
 try{
  const p=await get('/api/report?date='+encodeURIComponent($('reportDate').value)),short=p.rows.filter(r=>r.unavailable>0||['unknown','partial','untested'].includes(r.status)).length;
  $('printDate').textContent=(model?.demo?'演示数据 · ':'')+p.date+' 巡检日报';
  $('reportCsv').href='/api/report.csv?date='+encodeURIComponent(p.date);
  $('reportHint').textContent=p.date+' · '+p.rows.length+' 个目标 · '+short+' 个存在采集缺口（未知／未检全／未巡检）';
  $('reportTable').replaceChildren(rows(['资产','分组','采样次数','缺口次数','结果','连接失败','最长间隔 / 分钟'],p.rows.map(r=>[r.name,r.group,r.checks,r.unavailable,status[r.status]??'未知',r.availabilityFailures??'—',r.maxGapMs==null?'—':(r.maxGapMs/60000).toFixed(1)])));
 }catch{$('reportHint').textContent='该日报暂不可用。';$('reportTable').replaceChildren();}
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
$('reportPrint').addEventListener('click',()=>{document.body.classList.add('print-report');window.print();});
window.addEventListener('afterprint',()=>document.body.classList.remove('print-report'));
$('auditReload').addEventListener('click',audit);audit();
