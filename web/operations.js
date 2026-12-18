const $=id=>document.getElementById(id);
const get=async u=>{const r=await fetch(u,{signal:AbortSignal.timeout(12000)});if(!r.ok)throw Error('读取失败');return r.json();};
const post=async(u,data)=>{const r=await fetch(u,{method:'POST',headers:{'Content-Type':'application/json'},body:JSON.stringify(data),signal:AbortSignal.timeout(20000)});const x=await r.json();if(!r.ok)throw Error(x.error??'操作失败');return x;};
const msg=t=>$('opsMessage').textContent=t;
const state={pending:'待分析',running:'分析中',complete:'已完成',failed:'可续跑',sent:'已发送',uncertain:'发送结果不明',sending:'发送中'};
let settings,modelSettings,job,busy=false,scopeDate=null;
const option=(v,label)=>{const x=document.createElement('option');x.value=v;x.textContent=label;return x;};
async function safe(fn){if(busy)return;busy=true;try{await fn();}catch(e){msg(e.message);}finally{busy=false;}}
function val(id,v){$(id).value=v??'';}
async function loadSettings(){settings=await get('/api/notice-settings');const e=settings.email,f=settings.feishu;
 for(const [k,v] of Object.entries({opHost:e.host,opPort:e.port,opFrom:e.from,opTo:e.to,opUser:'',opPass:'',opHook:'',opSign:''}))val(k,v);
 $('opMail').checked=e.enabled;$('opFeishu').checked=f.enabled;$('opNoticeState').textContent=[e.enabled?'邮箱':null,f.enabled?'飞书':null].filter(Boolean).join(' + ')||'未启用';
 $('opMasks').textContent=settings.writable?'邮件凭据：'+(e.passwordSet?'已保存':'未保存')+'；飞书凭据：'+(f.webhookSet&&f.signingSecretSet?'已保存':'未保存'):'安全存储不可用；Linux 需配置 INSPECTION_SETTINGS_KEY。';
}
async function loadModel(){modelSettings=await get('/api/model-settings');val('opEndpoint',modelSettings.endpoint);val('opToken','');$('opClearToken').checked=false;$('opTokenState').textContent=modelSettings.tokenSet?'访问令牌已保存（不会回显）':'没有访问令牌';$('opModelState').textContent=modelSettings.endpoint+' · qwen3:4b';}
async function configureModel(){const endpoint=$('opEndpoint').value.trim(),remote=endpoint.toLowerCase().startsWith('https://');
 if(remote&&!confirm('仅选择获授权的受信任模型服务。授权向 '+endpoint+' 发送选中范围的资产 ID 和指标统计？'))return;
 await post('/api/model-settings',{endpoint,token:$('opToken').value,clearToken:$('opClearToken').checked,confirmRemote:remote});await loadModel();await loadPolicy();msg('已保存模型连接；未下载模型。');}
function consentModel(){return !modelSettings?.remote||confirm('将分析范围事实发送至已配置模型 '+modelSettings.endpoint+'？');}
const dest=c=>c==='email'?settings.email.to:'已配置飞书签名机器人';
async function configure(c){const enabled=c==='email'?$('opMail').checked:$('opFeishu').checked;if(enabled&&!confirm('启用后将发送新的告警变更，确认授权？'))return;
 const body=c==='email'?{channel:c,enabled,host:$('opHost').value.trim(),port:Number($('opPort').value),from:$('opFrom').value.trim(),to:$('opTo').value.trim(),username:$('opUser').value,password:$('opPass').value}:{channel:c,enabled,webhook:$('opHook').value,signingSecret:$('opSign').value};
 await post('/api/notice-settings',body);await loadSettings();await loadPolicy();msg('已保存。');
}
async function clear(c){if(confirm('禁用此通知渠道并清除凭据？')){await post('/api/notice-settings',{channel:c,enabled:false,clearCredentials:true});await loadSettings();await loadPolicy();}}
async function test(c){if(confirm('向 '+dest(c)+' 实际发送一条测试消息？')){await post('/api/notice-test',{channel:c,confirm:true});msg('已获得发送成功响应，请核对收件方。');}}
async function loadPolicy(){const p=await get('/api/analysis-policy');$('opAuto').checked=p.enabled;$('opAutoMail').checked=p.channels.includes('email');$('opAutoFeishu').checked=p.channels.includes('feishu');$('opPolicyState').textContent=p.needsConfirmation?'待重新授权':p.enabled?'已启用':'未开启';if(p.needsConfirmation)msg('模型或通知配置有变化，请重新保存自动策略。');}
async function policy(){const enabled=$('opAuto').checked,channels=['email','feishu'].filter((_,i)=>$(i?'opAutoFeishu':'opAutoMail').checked);
 if(enabled&&!consentModel())return;if(enabled&&channels.length&&!confirm('每天自动发送至 '+channels.map(dest).join('、')+'？'))return;
 await post('/api/analysis-policy',{enabled,channels,confirm:true,confirmModel:true});await loadPolicy();msg('自动策略已保存。');
}
async function loadJob(){
 const id=$('opJobs').value,progress=$('opProgress');
 if(!id){job=null;$('opSummary').textContent='暂无分析任务';$('opFull').textContent='';$('opJobInfo').textContent='暂无任务';progress.value=0;progress.max=1;['opResume','opSendMail','opSendFeishu'].forEach(i=>$(i).disabled=true);return;}
 job=await get('/api/analysis-job?id='+encodeURIComponent(id));
 progress.max=Math.max(1,job.total);progress.value=job.done;
 $('opJobInfo').textContent=job.date+' · '+(state[job.status]??job.status)+' · '+job.done+'/'+job.total+' '+(job.error??'')+' '+job.deliveries.map(d=>(d.channel==='mail'?'邮箱':'飞书')+': '+(state[d.state]??d.state)).join(' / ');
 $('opSummary').textContent=job.status==='complete'?(job.preview??job.facts+'\n'+job.summary):(job.factsPreview??job.facts);
 $('opFull').textContent='【确定性事实】\n'+job.facts+'\n\n【AI 建议】\n'+(job.summary||'暂无模型建议');
 $('opResume').disabled=job.status==='complete'||job.status==='running';
 for(const [btn,c] of [['opSendMail','mail'],['opSendFeishu','feishu']])$(btn).disabled=job.status==='running'||job.deliveries.some(d=>d.channel===c&&d.state==='sent');
}
async function loadJobs(){let id=$('opJobs').value;const rows=await get('/api/analysis-jobs');$('opJobs').replaceChildren(...rows.map(j=>option(j.id,j.date+' · '+(state[j.status]??j.status)+' '+j.done+'/'+j.total)));if(rows.some(j=>j.id===id))$('opJobs').value=id;await loadJob();}
function scopeCount(){const n=$('opScope').querySelectorAll('input:checked').length,total=$('opScope').querySelectorAll('input').length;$('opScopeCount').textContent=n+' / '+total+' 台';$('opStart').disabled=!n;}
async function loadScope(){const date=$('opDate').value,box=$('opScope'),prior=new Set(Array.from(box.querySelectorAll('input:checked'),c=>c.value)),same=scopeDate===date;scopeDate=date;box.replaceChildren();if(!date){box.textContent='暂无已归档日报';scopeCount();return;}const p=await get('/api/report?date='+encodeURIComponent(date));for(const row of p.rows){const l=document.createElement('label');l.className='scope-row';const ck=document.createElement('input');ck.type='checkbox';ck.value=row.id;ck.checked=!same||prior.has(row.id);ck.addEventListener('change',scopeCount);const n=document.createElement('span');n.textContent=row.name+' / '+row.id;l.append(ck,n);box.append(l);}scopeCount();}
function setScope(v){$('opScope').querySelectorAll('input').forEach(c=>c.checked=v);scopeCount();}
async function loadDates(){const dates=await get('/api/reports'),v=$('opDate').value;$('opDate').replaceChildren(...dates.map(d=>option(d,d)));if(dates.includes(v))$('opDate').value=v;await loadScope();}
async function start(){const date=$('opDate').value;if(!date)throw Error('没有已归档日报');if(!consentModel())return;const ids=Array.from($('opScope').querySelectorAll('input:checked'),e=>e.value);if(!ids.length)throw Error('至少选择一个资产');const j=await post('/api/analysis-start',{date,ids,confirmModel:true});await loadJobs();$('opJobs').value=j.id;await loadJob();}
async function resume(){if(!job)throw Error('请选择任务');if(!consentModel())return;await post('/api/analysis-resume',{id:job.id,confirmModel:true});await loadJobs();}
async function send(channel){if(!job)throw Error('请选择任务');const prior=job.deliveries.find(d=>d.channel===(channel==='email'?'mail':'feishu'));
 if(prior?.state==='sent'){msg('已发送，不重复投递。');return;}const retryUncertain=['uncertain','sending'].includes(prior?.state);
 if(retryUncertain&&!confirm('先确认目的地未收到，再重试不确定投递？'))return;
 const factsOnly=job.status!=='complete';if(factsOnly&&!confirm('AI 摘要尚未完成，仅发送确定性事实？'))return;
 if(!confirm('实际发送至 '+dest(channel)+'？'))return;
 await post('/api/analysis-send',{id:job.id,channel,confirm:true,retryUncertain,factsOnly});await loadJob();
}
const actions={opsReload:async()=>{await loadDates();await loadJobs();},opAll:()=>setScope(true),opNone:()=>setScope(false),opSaveMail:()=>configure('email'),opTestMail:()=>test('email'),opClearMail:()=>clear('email'),opSaveFeishu:()=>configure('feishu'),opTestFeishu:()=>test('feishu'),opClearFeishu:()=>clear('feishu'),opSaveModel:configureModel,opModel:async()=>{const m=await get('/api/analysis-model');$('opModelState').textContent=m.available?'模型已就绪':m.reachable?'Ollama 在线，模型未安装':'Ollama 未连接';},opSavePolicy:policy,opStart:start,opResume:resume,opSendMail:()=>send('email'),opSendFeishu:()=>send('feishu')};
Object.entries(actions).forEach(([id,fn])=>$(id).addEventListener('click',()=>safe(fn)));$('opJobs').addEventListener('change',()=>safe(loadJob));$('opDate').addEventListener('change',()=>safe(loadScope));
(async()=>{try{await loadSettings();await loadModel();$('operations').hidden=false;await loadPolicy();await loadDates();await loadJobs();setInterval(()=>{if(!document.hidden&&document.body.dataset.view==='operations'&&!busy)safe(loadJobs);},6000);}catch{}})();
