const $=id=>document.getElementById(id);
const labels={ok:'正常',warning:'预警',critical:'严重',waiting:'待巡检',stale:'数据陈旧',unknown:'未知',partial:'未检全',paused:'已暂停'};
const colors={ok:'good',warning:'warn',critical:'bad'};
const types={local:'本机',agent:'远程采集器',http:'HTTP 健康检查'};
const time=new Intl.DateTimeFormat('zh-CN',{month:'2-digit',day:'2-digit',hour:'2-digit',minute:'2-digit',second:'2-digit',hour12:false});
const when=v=>v?time.format(new Date(v)):'—';
const mk=(tag,val,cls)=>{const e=document.createElement(tag);if(val!=null)e.textContent=val;if(cls)e.className=cls;return e;};
const badge=state=>mk('span',labels[state]??'未知','badge '+(colors[state]??''));
const gb=b=>(b/1e9).toFixed(1)+' GB';
const pct=v=>v===undefined?'—':v+'%';
const read=async url=>{const r=await fetch(url,{cache:'no-store',signal:AbortSignal.timeout(8000)});if(!r.ok)throw Error('读取失败');return r.json();};
let model=null, picked=null, busy=false, revision=0;
const views=['overview','targets','detail','events','reports','operations','audit'];
function page(){const hash=location.hash.slice(1);return views.includes(hash)?hash:'overview';}
function navigate(){const v=page();document.body.dataset.view=v;document.querySelectorAll('.top nav a').forEach(a=>{if(a.getAttribute('href')==='#'+v)a.setAttribute('aria-current','page');else a.removeAttribute('aria-current');});if(v==='detail')renderDetail();if(v==='events'&&model)renderEvents();window.scrollTo(0,0);}
function targetState(t){if(!t.enabled)return 'paused';if(t.stale)return 'stale';if(!t.latest)return 'waiting';if(t.latest.status==='critical'&&!Object.keys(t.latest.metrics??{}).length)return 'unknown';return t.latest.status;}
function riskRank(t){const active=t.alerts??[];return active.some(a=>a.level==='critical')||targetState(t)==='critical'?0:active.some(a=>a.level==='warning')||targetState(t)==='warning'?1:['stale','unknown','waiting'].includes(targetState(t))?2:3;}
function renderRisk(){const box=$('riskQueue');const items=(model?.targets??[]).filter(t=>t.enabled&&riskRank(t)<3).sort((a,b)=>riskRank(a)-riskRank(b)).slice(0,6);box.replaceChildren();if(!items.length){box.append(mk('p',model?.targets?.some(t=>t.enabled)?'当前没有待处理风险（仅基于已采集状态）。':'尚无启用的服务器，请先核对资产。','empty-state'));return;}for(const t of items){const b=mk('button',null,'risk-row');b.type='button';const rank=riskRank(t),label=rank===0?'严重':rank===1?'预警':labels[targetState(t)]??'数据未知';const left=mk('span');left.append(mk('strong',t.name),mk('small',t.group+' · '+t.id));b.append(left,mk('span',label,rank===0?'badge bad':rank===1?'badge warn':'badge'));b.addEventListener('click',()=>{picked=t.id;location.hash='detail';renderDetail();});box.append(b);}}

function renderTargets(){
 if(!model)return;const filter=$('filter').value.trim().toLocaleLowerCase();
 const group=$('groupFilter').value;
 const matched=model.targets.filter(t=>(!group||t.group===group)&&(t.name+' '+t.id+' '+t.owner).toLocaleLowerCase().includes(filter));
 const rows=$('targetList'),active=document.activeElement?.dataset?.target;
 rows.replaceChildren();
 for(const t of matched){
  const b=mk('button',null,'target');b.type='button';b.dataset.target=t.id;b.setAttribute('aria-pressed',String(t.id===picked));
  const name=mk('span');name.append(mk('strong',t.name),mk('span',t.id+' · '+t.group,'id'));
  const m=t.latest?.metrics;let reading='—';
  if(m?.latency!==undefined)reading='HTTP '+m.statusCode+' · '+m.latency+' ms';
  if(m?.cpu!==undefined)reading='CPU '+pct(m.cpu)+' · 内存 '+pct(m.memory);
  b.append(name,badge(targetState(t)),mk('span',reading,'reading'),mk('span',t.alerts.length?t.alerts.length+' 条告警':types[t.type],'reading'));
  b.addEventListener('click',()=>{picked=t.id;renderTargets();location.hash='detail';renderDetail();});
  rows.append(b);if(active===t.id)b.focus({preventScroll:true});
 }
 if(!matched.length)rows.append(mk('p',model.targets.length?'没有匹配的目标。':'没有登记资产。请在下方录入或导入服务器。','empty-state'));
}
function table(head,body,empty){
 if(!body.length)return mk('p',empty,'muted');const t=mk('table'),h=mk('thead'),row=mk('tr');
 for(const title of head){const th=mk('th',title);th.scope='col';row.append(th);}h.append(row);t.append(h);
 const b=mk('tbody');for(const entry of body){const tr=mk('tr');for(const cell of entry){const td=mk('td');if(cell instanceof Node)td.append(cell);else td.textContent=cell;tr.append(td);}b.append(tr);}t.append(b);return t;
}
function graph(name,key,history,unit){
 const values=history.map(r=>r.metrics[key]);const valid=values.filter(Number.isFinite);
 if(!valid.length)return null;
 const top=unit==='%'?100:Math.max(100,Math.max(...valid)*1.12);const container=mk('div',null,'chart');
 container.append(mk('strong',name));const svg=document.createElementNS('http://www.w3.org/2000/svg','svg');svg.setAttribute('viewBox','0 0 240 65');svg.setAttribute('preserveAspectRatio','none');svg.setAttribute('role','img');svg.setAttribute('aria-label',name+'趋势，最低 '+Math.min(...valid)+unit+'，最高 '+Math.max(...valid)+unit);
 const svgItem=(tag,attrs)=>{const e=document.createElementNS(svg.namespaceURI,tag);for(const [k,v] of Object.entries(attrs))e.setAttribute(k,v);svg.append(e);};
 svgItem('line',{x1:0,y1:62,x2:240,y2:62});let points=[];
 const flush=()=>{if(points.length===1)svgItem('circle',{cx:points[0][0],cy:points[0][1],r:2});else if(points.length)svgItem('polyline',{points:points.map(a=>a.join(',')).join(' ')});points=[];};
 const start=history[0].ts,end=history.at(-1).ts;
 values.forEach((v,i)=>{if(i&&history[i].ts-history[i-1].ts>model.interval*2250)flush();if(Number.isFinite(v))points.push([4+(end>start?(history[i].ts-start)/(end-start):1)*232,62-v/top*56]);else flush();});flush();
 container.append(svg);const bounds=mk('div',null,'bounds');bounds.append(document.createTextNode('最低 '+Math.min(...valid)+unit),mk('span','最高 '+Math.max(...valid)+unit));container.append(bounds);return container;
}
async function renderDetail(){
 const t=model?.targets.find(x=>x.id===picked);const version=++revision;
 $('detailEmpty').hidden=!!t;$('detailBody').hidden=!t;if(!t||page()!=='detail')return;
 $('detailTitle').textContent=t.name;
 document.dispatchEvent(new CustomEvent('inspection:detail',{detail:t.id}));
 $('lastSample').textContent=t.latest?'最新采样 '+when(t.latest.ts)+(t.stale?' · 数据已陈旧':''):'尚未取得采样';
 const checks=$('detailChecks');checks.replaceChildren();
 for(const c of t.latest?.checks??[])checks.append(mk('div',c.label+' · '+(c.value==null?labels[c.status]:c.value+(c.unit??''))+' '+(c.value==null?'':'／'+labels[c.status]),colors[c.status]));
 for(const d of t.latest?.metrics?.disks??[])checks.append(mk('div',d.path+' · '+(d.unavailable?'不可读':'剩余 '+gb(d.available)+' / '+gb(d.capacity)),d.unavailable?'warn':''));
 for(const a of t.alerts)checks.append(mk('div','活跃告警 · '+a.label+' · '+labels[a.level],colors[a.level]));
 try{
  const history=await read('/api/history?id='+encodeURIComponent(t.id)+'&limit='+$('range').value);
  if(version!==revision)return;const charts=$('charts');charts.replaceChildren();
  for(const args of [['CPU','cpu','%'],['内存','memory','%'],['延迟','latency','ms']]){const g=graph(args[0],args[1],history,args[2]);if(g)charts.append(g);}
  const disk=history.map(r=>{const values=r.metrics.disks?.filter(d=>!d.unavailable).map(d=>d.used)??[];return {...r,metrics:{disk:values.length?Math.max(...values):undefined}};});const g=graph('磁盘最高使用率','disk',disk,'%');if(g)charts.append(g);
  if(!charts.childElementCount)charts.append(mk('p','没有可绘制的数据。','muted'));
  $('sampleTable').replaceChildren(table(['采样时间','状态','CPU','内存','HTTP / 延迟'],history.slice().reverse().map(r=>[when(r.ts),badge(r.status),pct(r.metrics.cpu),pct(r.metrics.memory),r.metrics.latency===undefined?'—':r.metrics.statusCode+' / '+r.metrics.latency+' ms']),'没有历史记录。'));
 }catch{if(version===revision){$('charts').replaceChildren(mk('p','历史数据读取失败。','muted'));$('sampleTable').replaceChildren();}}
}
async function renderEvents(){
 try{
  const scope=$('eventsScope').value,events=await read('/api/events?view='+scope),names=new Map((model?.targets??[]).map(t=>[t.id,t.name]));
  $('eventSummary').textContent=scope==='active'?events.length+' 条尚未恢复的当前告警；确认处理不会改变规则状态。':events.length+' 条最近状态变更（含恢复）。';
  $('eventTable').replaceChildren(table(['时间','资产','检查项','状态','读数','确认'],events.map(e=>[when(e.ts),names.get(e.target)??e.target,e.label,scope==='active'?badge(e.status):(labels[e.previous]??e.previous)+' → '+(labels[e.status]??e.status),e.value==null?'—':e.value+(e.unit??''),e.ackTime?'已确认':'—']),'当前范围暂无告警。'));
 }catch{$('eventSummary').textContent='告警记录读取失败。';$('eventTable').replaceChildren();}
}
async function refresh(){
 if(busy)return;busy=true;$('refresh').setAttribute('aria-busy','true');
 try{
  const x=await read('/api/status');model=x;document.dispatchEvent(new CustomEvent('inspection:model',{detail:x}));$('error').hidden=!x.failure;$('error').textContent=x.failure?'后台巡检未能写入数据，请检查程序日志。':'';
  $('mode').textContent=x.demo?'演示数据':'本机私有';$('mode').className='badge '+(x.demo?'warn':'good');
  $('heartbeat').textContent=(x.lastRun?'最近完成 '+when(x.lastRun):'等待首次巡检')+' · 每 '+x.interval+' 秒检查';
  $('count').textContent=x.targets.length;
  $('ok').textContent=x.targets.filter(t=>t.enabled&&!t.stale&&t.latest?.status==='ok'&&!t.alerts.length).length;
  $('stale').textContent=x.targets.filter(t=>t.enabled&&['stale','waiting','unknown'].includes(targetState(t))).length;
  $('alertCount').textContent=x.targets.reduce((n,t)=>n+(t.enabled?t.alerts.length:0),0);
  picked??=x.targets[0]?.id;
  renderTargets();renderRisk();if(page()==='detail')renderDetail();if(page()==='events')await renderEvents();
 }catch{$('error').textContent='连接失败。检查巡航程序是否仍在运行。';$('error').hidden=false;}
 finally{busy=false;$('refresh').removeAttribute('aria-busy');}
}
$('filter').addEventListener('input',renderTargets);$('groupFilter').addEventListener('change',renderTargets);$('range').addEventListener('change',renderDetail);$('refresh').addEventListener('click',refresh);$('eventsScope').addEventListener('change',renderEvents);window.addEventListener('hashchange',navigate);navigate();
refresh();setInterval(()=>{if(!document.hidden)refresh();},10000);
