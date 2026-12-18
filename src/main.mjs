import http from 'node:http';
import {timingSafeEqual} from 'node:crypto';
import fs from 'node:fs';
import path from 'node:path';
import {pathToFileURL} from 'node:url';
import {config,read,validHost} from './config.mjs';
import {inspect} from './probes.mjs';
import {createStore} from './store.mjs';
import {inventory,parseCsv,profiles} from './inventory.mjs';
import {maybeDaily} from './reports.mjs';
import {noticeConfig,notifyBatch} from './notify.mjs';
import {createNoticeSettings} from './settings.mjs';
import {createAnalysis} from './analysis.mjs';
import {renderReport} from './report-template.mjs';
import {createModelSettings} from './model-settings.mjs';
import {createOperations,operationRoutes} from './operations.mjs';
const assets=new Map([['/',['index.html','text/html']],['/app.js',['app.js','text/javascript']],['/style.css',['style.css','text/css']],['/enterprise.js',['enterprise.js','text/javascript']],['/operations.js',['operations.js','text/javascript']],['/enterprise.css',['enterprise.css','text/css']]].map(([key,[file,mime]])=>[key,[fs.readFileSync(new URL('../web/'+file,import.meta.url)),mime]]));
const escapeCsv=value=>{let s=String(value??'');if(/^[\s\uFEFF]*[=+\-@]|^[\t\r\n]/u.test(s))s="'"+s;return '"'+s.replaceAll('"','""')+'"';};
export function csv(rows){
 return '\uFEFF'+[['时间 UTC','目标 ID','指标','原状态','现状态','读数','单位'],...rows.map(r=>[new Date(r.ts).toISOString(),r.target,r.label,r.previous,r.status,r.value,r.unit])].map(a=>a.map(escapeCsv).join(',')).join('\r\n')+'\r\n';
}
export function makeApp(cfg,store,probe=inspect,{demo=false,assetsInventory=inventory(cfg.targets,null,{writable:false}),canManage=false,notice=null,desktopKey=null,desktopStop=null,scheduleInitially=true,noticeWarning=null,noticeSettings=null,operations=null}={}){
 let timer, running, scheduleOn=scheduleInitially, active=false, closed=false, lastRun=null, failure=false, probing=false;
 const find=id=>assetsInventory.targets().find(t=>t.id===id);
 const getTargets=()=>assetsInventory.targets();
 const notices=()=>noticeSettings?noticeSettings.active():notice?[notice]:[];
 async function run(){
  for(const channel of notices())if(!store.noticeState(channel.id))await notifyBatch(store,channel);
  let next=0, writeFailed=false;const batch=getTargets().filter(t=>t.enabled);
  await Promise.all(Array.from({length:Math.min(cfg.parallel,batch.length)},async()=>{
   while(next<batch.length&&!closed){const t=batch[next++];try{const result=await probe(t);store.add(Date.now(),t.id,result,cfg);}catch{writeFailed=true;}}
  }));
  if(!demo&&getTargets().length)maybeDaily(store,getTargets());
  for(const channel of notices())await notifyBatch(store,channel);
  if(scheduleOn&&operations&&!demo)operations.daily();
  store.prune(Date.now(),cfg.retentionDays);if(writeFailed)throw Error("sample write failed");lastRun=Date.now();failure=false;
 }
 function cycle(){
  if(closed||active)return running;
  if(probing){if(scheduleOn){clearTimeout(timer);timer=setTimeout(cycle,1000);}return running;}
  clearTimeout(timer);active=true;
  running=run().catch(()=>{failure=true;console.error('巡检任务写入失败；检查数据目录权限和剩余空间。');}).finally(()=>{
   active=false;
   if(!closed&&scheduleOn)timer=setTimeout(cycle,cfg.intervalSeconds*1000);
  });
  return running;
 }
 const status=()=>({demo,interval:cfg.intervalSeconds,lastRun,failure,now:Date.now(),canManage,active,scheduleOn,noticeWarning,notification:notices().length?{type:notices().map(n=>n.type).join('+'),status:notices().map(n=>store.noticeState(n.id)?.status??'ready').join('+')}:null,targets:getTargets().map(t=>{
  const latest=store.latest(t.id);return {id:t.id,name:t.name,type:t.type,group:t.group,owner:t.owner,profile:t.profile,enabled:t.enabled,editable:assetsInventory.editable(t.id),latest,stale:latest&&t.enabled?Date.now()-latest.ts>Math.max(90,cfg.intervalSeconds*3)*1000:false,alerts:store.alerts(t.id)};
 })});
 const activeEvents=count=>store.events(count).filter(e=>find(e.target));
 const server=http.createServer({maxHeaderSize:8192,requestTimeout:8000,headersTimeout:5000,keepAliveTimeout:2000},async(req,res)=>{
  res.setHeader('Cache-Control','no-store');
  res.setHeader('X-Content-Type-Options','nosniff');
  res.setHeader('X-Frame-Options','DENY');
  res.setHeader('Referrer-Policy','no-referrer');
  res.setHeader('Cross-Origin-Resource-Policy','same-origin');
  res.setHeader('Content-Security-Policy',"default-src 'none'; script-src 'self'; style-src 'self'; connect-src 'self'; img-src 'self'; base-uri 'none'; frame-ancestors 'none'; form-action 'none'");
  const json=(x,code=200)=>res.writeHead(code,{'Content-Type':'application/json; charset=utf-8'}).end(JSON.stringify(x));
  if(!validHost(req.headers.host,cfg.port)||(req.headers.origin&&req.headers.origin!=='http://'+req.headers.host)||(req.headers['sec-fetch-site']&&!['none','same-origin'].includes(req.headers['sec-fetch-site'])))return json({error:'仅允许本机访问'},403);
  if(desktopKey){const h=req.headers['x-inspection-desktop'];const b=typeof h==='string'?Buffer.from(h):Buffer.alloc(0),expected=Buffer.from(desktopKey);if(b.length!==expected.length||!timingSafeEqual(b,expected))return json({error:'仅限桌面客户端专用连接'},403);if(!req.url?.startsWith('/api/'))return json({error:'桌面模式不提供网页'},404);}
  if(req.method==='POST'){
   if(desktopKey&&desktopStop&&req.url==='/api/desktop-stop'&&req.headers.origin==='http://'+req.headers.host){req.resume();res.once('finish',()=>setImmediate(desktopStop));return json({stopping:true});}
   if(!canManage)return json({error:'此模式不允许改动资产'},405);
   if(req.headers.origin!=='http://'+req.headers.host||!/^application\/json(?:;|$)/i.test(req.headers['content-type']??''))return json({error:'请从同源控制台操作'},403);
   const route=req.url;
   if(!['/api/inventory/preview','/api/inventory/import','/api/inventory/enabled','/api/run','/api/schedule','/api/probe','/api/alert/ack'].includes(route)&&!(operations&&operationRoutes.has(route)))return json({error:'页面不存在'},404);
   try{
    const declared=Number(req.headers['content-length']);if(!Number.isInteger(declared)||declared<2||declared>64000){req.resume();return json({error:'请求大小无效'},413);}
    const parts=[];let length=0;for await(const part of req){length+=part.length;if(length>64000)throw Error('请求太大');parts.push(part);}
    const body=JSON.parse(Buffer.concat(parts).toString('utf8'));
    if(operations&&operationRoutes.has(route))return json(await operations.post(route,body,{active}));
    if(route==='/api/alert/ack'){const id=body.id;const note=typeof body.note==='string'?body.note.trim():'';if(!Number.isSafeInteger(id)||id<1||note.length<2||note.length>240||/[\x00-\x1f\x7f]/.test(note))return json({error:'请填写 2–240 字的确认备注（单行）。'},400);const incident=store.isOpen(id);if(!incident||!find(incident.target)?.enabled)return json({error:'该告警已恢复、暂停或不再是当前告警，请刷新。'},409);store.acknowledge(id,note);store.log('ack',incident.target+' / '+incident.kind);return json({saved:true});}
    if(route==='/api/probe'){const t=find(body.id);if(!t)return json({error:'资产不存在'},404);if(body.confirm!==true)return json({error:'请先确认已获准测试此目标'},400);if(active||probing)return json({error:'已有巡检或连接验证进行中，请稍后重试'},409);probing=true;try{const result=await probe(t);return json(result);}finally{probing=false;}}
    if(route==='/api/schedule'){if(typeof body.enabled!=='boolean')return json({error:'调度设置无效'},400);if(body.enabled&&!getTargets().some(t=>t.enabled))return json({error:'请先录入并启用至少一台服务器。'},409);scheduleOn=body.enabled;clearTimeout(timer);store.log(body.enabled?'schedule-on':'schedule-off',body.enabled?'启动定时巡检':'停止定时巡检');if(scheduleOn)cycle();return json({scheduleOn});}
    if(route==='/api/run'){if(!getTargets().some(t=>t.enabled))return json({error:'请先启用至少一台服务器。'},409);if(active||probing)return json({error:'已有巡检进行中'},409);store.log('run','手动发起全量巡检');cycle();return json({started:true},202);}
    if(route==='/api/inventory/enabled'){if(body.enabled===true&&body.confirm!==true)throw Error('启用前请确认获得巡检授权');assetsInventory.pause(body.id,body.enabled);store.log(body.enabled?'enable':'pause',body.id);return json({saved:true});}
    const rows=body.csv!==undefined?parseCsv(body.csv):body.rows;
    if(route.endsWith('/preview'))return json({rows:assetsInventory.preview(rows)});
    const added=assetsInventory.add(rows);store.log('import',added.map(t=>t.id).join(', '));return json({rows:added},201);
   }catch(e){const message=e instanceof SyntaxError?'JSON 格式无效':e.code?'无法保存；请检查数据目录并稍后重试':e.message;return json({error:message},400);}
  }
  if(req.method!=='GET')return json({error:'不支持该请求方式'},405);
  try{
   if(!req.url?.startsWith('/')||req.url.startsWith('//'))return json({error:'无效路径'},400);
   const u=new URL(req.url,'http://127.0.0.1');
   const a=assets.get(u.pathname);
   if(a)return res.writeHead(200,{'Content-Type':a[1]+'; charset=utf-8'}).end(a[0]);
   if(u.pathname==='/api/status')return json(status());
   if(u.pathname==='/api/history'){
    const id=u.searchParams.get('id');if(!find(id))return json({error:'目标不存在'},404);
    const n=Number(u.searchParams.get('limit')??60);
    if(![30,60,120,240].includes(n))return json({error:'历史范围无效'},400);
    return json(store.history(id,n));
   }
   if(u.pathname==='/api/profiles')return json(profiles);
   if(u.pathname==='/api/audit')return json(store.logs());
   if(u.pathname==='/api/notification')return json(notice?{type:notice.type,status:store.noticeState(notice.id)?.status??'ready'}:null);
   if(operations&&['/api/model-settings','/api/notice-settings','/api/analysis-policy','/api/analysis-model','/api/analysis-jobs','/api/analysis-job'].includes(u.pathname))return json(await operations.get(u.pathname,u.searchParams));
   if(u.pathname==='/api/reports')return json(store.reports());
   if(u.pathname==='/api/report.csv'){const date=u.searchParams.get('date');if(!/^\d{4}-\d{2}-\d{2}$/.test(date??''))return json({error:'报告日期无效'},400);const report=store.report(date);if(!report)return json({error:'没有日报'},404);const stamp=v=>typeof v==='number'?new Date(v).toISOString():'';const rows=[['日期','资产','分组','归属','首采样 UTC','末采样 UTC','最长间隔 ms','可用性失败','有效采样','完整采样','CPU 峰值 %','内存峰值 %','磁盘峰值 %','延迟峰值 ms','采样','缺口','结果'],...report.rows.map(e=>[report.date,e.name,e.group,e.owner,stamp(e.firstSampleAt),stamp(e.lastSampleAt),e.maxGapMs,e.availabilityFailures,e.validSamples,e.completeSamples,e.metrics?.cpuPeak,e.metrics?.memoryPeak,e.metrics?.diskPeak,e.metrics?.latencyPeak,e.checks,e.unavailable,({ok:'正常',warning:'预警',critical:'严重',unknown:'未知',partial:'未检全',untested:'未巡检'})[e.status]??'未知'])];return res.writeHead(200,{'Content-Type':'text/csv; charset=utf-8','Content-Disposition':'attachment; filename="report-'+date+'.csv"'}).end('\uFEFF'+rows.map(row=>row.map(escapeCsv).join(',')).join('\r\n')+'\r\n');}
   if(u.pathname==='/api/report.txt'){const date=u.searchParams.get('date');if(!/^\d{4}-\d{2}-\d{2}$/.test(date??''))return json({error:'报告日期无效'},400);const item=store.report(date);if(!item)return json({error:'没有日报'},404);return res.writeHead(200,{'Content-Type':'text/plain; charset=utf-8','Content-Disposition':'attachment; filename="report-'+date+'.txt"'}).end('\uFEFF'+renderReport(item).text);}
   if(u.pathname==='/api/report'){const date=u.searchParams.get('date');if(!/^\d{4}-\d{2}-\d{2}$/.test(date??''))return json({error:'报告日期无效'},400);const item=store.report(date);return item?json({...item,template:renderReport(item)}):json({error:'没有日报'},404);}
   if(u.pathname==='/api/events')return json(u.searchParams.get('view')==='active'?store.openEvents(200).filter(e=>find(e.target)?.enabled):activeEvents(100));
   if(u.pathname==='/api/events.csv')return res.writeHead(200,{'Content-Type':'text/csv; charset=utf-8','Content-Disposition':'attachment; filename="inspection-events.csv"'}).end(csv(activeEvents(5000)));
   return json({error:'页面不存在'},404);
  }catch{return json({error:'控制台数据暂不可用'},500);}
 });
 return {server,cycle,async close(){closed=true;clearTimeout(timer);if(server.listening)await new Promise(resolve=>server.close(resolve));await running;if(operations)await operations.close();store.close();}};
}
if(process.argv[1]&&import.meta.url===pathToFileURL(process.argv[1]).href){
 try{
  if(process.argv.includes('--demo'))throw Error('本版本不提供演示模式');
  const custom=process.argv.find((a,i)=>i>=2&&!a.startsWith('--'));
  const filename=custom??'config.local.json';
  const raw=fs.existsSync(filename)?read(filename):{targets:[]};
  const desktopKey=process.env.INSPECTION_DESKTOP_KEY??null;
  if(desktopKey&&!/^[a-f0-9]{48}$/.test(desktopKey))throw Error('invalid desktop session');
  if(desktopKey)raw.port=Number(process.env.INSPECTION_DESKTOP_PORT);
  const cfg=config(raw,{deferSecrets:!!desktopKey});
  let notice=null,noticeWarning=null;try{notice=noticeConfig(raw.notification);}catch(e){if(!desktopKey)throw e;noticeWarning="通知配置无效，暂不发送；不影响资产和巡检。";}
  if(process.env.NODE_TLS_REJECT_UNAUTHORIZED==='0')throw Error('TLS certificate verification is required');
  const dataPath=path.resolve('data');fs.mkdirSync(dataPath,{recursive:true,mode:0o700});
  const store=createStore(path.join(dataPath,'inspection.sqlite'));
  const registry=inventory(cfg.targets,path.join(dataPath,'inventory.json'));
  const noticeSettings=createNoticeSettings(path.join(dataPath,'notification-settings.json'),{legacy:notice});
  const modelSettings=createModelSettings(path.join(dataPath,'model-settings.enc'));
  const analysis=createAnalysis(path.join(dataPath,'analysis.sqlite'),{modelSettings});
  const operations=createOperations(store,noticeSettings,analysis,path.join(dataPath,'analysis-policy.json'),{modelSettings});
  let stopping=false;let app;async function shutdown(){if(!stopping){stopping=true;await app.close();}}
  app=makeApp(cfg,store,inspect,{assetsInventory:registry,canManage:true,notice,desktopKey,desktopStop:shutdown,scheduleInitially:!desktopKey,noticeWarning,noticeSettings,operations});
  app.server.on('error',async e=>{console.error('无法启动控制台：'+e.code);await app.close();process.exitCode=1;});
  app.server.listen(cfg.port,'127.0.0.1',()=>{console.log(desktopKey?'desktop-ready: '+desktopKey:'正式巡检 · http://127.0.0.1:'+cfg.port);if(!desktopKey)app.cycle();});
  for(const sig of ['SIGINT','SIGTERM'])process.on(sig,shutdown);
 }catch(e){console.error('启动失败：'+e.message);process.exitCode=1;}
}
