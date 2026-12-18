import test from 'node:test';
import assert from 'node:assert/strict';
import http from 'node:http';
import {config,validHost} from '../src/config.mjs';
import {inspect,validMetrics,sample} from '../src/probes.mjs';
import {createStore,next} from '../src/store.mjs';
import {makeAgent} from '../src/agent.mjs';
import {csv,makeApp} from '../src/main.mjs';
import {demoInput,demoProbe} from './fixtures.mjs';
const healthy={cpu:17,memory:42,uptime:333,disks:[{path:'.',used:56,capacity:100000,available:44000}]};
const cfg=config(demoInput);
function check(key,status,label=key){return {key,status,label};}
function data(...checks){return {metrics:{},checks};}
async function listen(server){
 await new Promise((resolve,reject)=>{server.once('error',reject);server.listen(0,'127.0.0.1',resolve);});
 return server.address().port;
}
const close=s=>new Promise(resolve=>s.close(resolve));
const rawStatus=(port,path,headers)=>new Promise((resolve,reject)=>{http.get({host:'127.0.0.1',port,path,headers},res=>{res.resume();resolve(res.statusCode);}).on('error',reject);});
test('配置严格校验，目标 ID 不重复、令牌不允许随不安全远程 HTTP 发送',()=>{
 assert.equal(validHost('localhost:8765',8765),true);
 assert.equal(validHost('localhost.evil.test:8765',8765),false);
 assert.throws(()=>config({...demoInput,targets:[demoInput.targets[0],demoInput.targets[0]]}),/重复/);
 assert.throws(()=>config({...demoInput,targets:[{id:'s',name:'agent',type:'agent',url:'http://10.0.0.1/metrics'}]}),/HTTPS/);
 assert.throws(()=>config({...demoInput,targets:[{...demoInput.targets[2],url:'https://user:password@health.invalid/'}]}),/凭据/);
 assert.throws(()=>config({...demoInput,targets:[{...demoInput.targets[0],thresholds:{cpu:[95,85]}}]}),/递增/);
});
test('连续采样门槛，跳变与正常值不会误计数',()=>{
 let s=next(null,'critical',2,2);assert.equal(s.level,'ok');s=next(s,'warning',2,2);
 assert.equal(s.level,'ok');s=next(s,'warning',2,2);assert.equal(s.level,'warning');
 s=next(s,'ok',2,2);assert.equal(s.level,'warning');s=next(s,'ok',2,2);assert.equal(s.level,'ok');
});
test('SQLite 留存、事件、活动告警；样本缺失不会让资源指标恢复',()=>{
 const st=createStore(':memory:');
 try{
  const ts=Date.now();
  st.add(ts-3*86400000,'s',data(check('cpu','critical')),cfg);
  st.add(ts-3*86400000+500,'s',data(check('cpu','critical')),cfg);
  st.add(ts-400,'s',data(check('cpu','ok')),cfg);
  st.add(ts-300,'s',data(check('availability','critical')),cfg);
  st.add(ts-200,'s',data(check('cpu','ok')),cfg);
  assert.equal(st.alerts('s')[0].level,'critical');
  st.add(ts-100,'s',data(check('cpu','ok')),cfg);
  assert.equal(st.alerts('s').length,0);
  assert.deepEqual(st.events(10).map(x=>x.status),['ok','critical']);
  st.prune(ts,1);assert.equal(st.history('s',60).length,4);
 }finally{st.close();}
});
test('指标严格过滤，不接受非法百分比或磁盘容量',()=>{
 assert.deepEqual(validMetrics({...healthy,secret:'no'}),healthy);
 assert.throws(()=>validMetrics({...healthy,cpu:101}));
 assert.throws(()=>validMetrics({...healthy,disks:[{...healthy.disks[0],available:110000}]}));
});
test('本机采样读取操作系统并区分无效磁盘',async()=>{
 const v=validMetrics(await sample(['.','./__inspection_nonexistent_18718__']));
 assert(v.cpu>=0&&v.memory>=0);assert(v.disks[0].capacity>0);
 assert.equal(v.disks[1].unavailable,true);
});
test('健康检查支持响应状态、超时，不跟随重定向',async()=>{
 let redirected=0;
 const server=http.createServer((req,res)=>{
 if(req.url==='/slow')return;
 if(req.url==='/go')return res.writeHead(302,{Location:'/private'}).end();
 if(req.url==='/private')redirected++;
 res.writeHead(req.url==='/ok'?204:503).end();
 });
 const port=await listen(server);
 try{
  const inspectPath=pathname=>inspect({type:'http',url:'http://127.0.0.1:'+port+pathname,status:[204],timeoutMs:250,warningMs:200,criticalMs:300});
  assert.equal((await inspectPath('/ok')).checks[0].status,'ok');
  assert.equal((await inspectPath('/go')).checks[0].status,'critical');
  assert.equal((await inspectPath('/slow')).checks[0].label,'连接或读取超时');
  assert.equal(redirected,0);
 }finally{server.closeAllConnections();await close(server);}
});
test('采集器拒绝越权与错误 Host，只返回只读指标；巡检端可读取合法样本',async()=>{
 const token='a'.repeat(45),options={port:0,token,disks:['.']};let collected=0;
 const server=makeAgent(options,async()=>{collected++;return healthy;});
 const port=await listen(server);options.port=port;const url='http://127.0.0.1:'+port+'/metrics';
 try{
  assert.equal((await fetch(url)).status,401);
  assert.equal(await rawStatus(port,'/metrics',{Host:'other.test:'+port,Authorization:'Bearer '+token}),403);
  assert.equal((await fetch(url,{method:'POST',headers:{Authorization:'Bearer '+token}})).status,404);
  assert.equal(collected,0);
  const res=await inspect({...cfg.targets[0],type:'agent',url,token,timeoutMs:500});
  assert.equal(res.metrics.cpu,17);assert.equal(collected,1);
 }finally{await close(server);}
});
test('采集器返回超限 JSON 时不保存正文',async()=>{
 const server=http.createServer((req,res)=>{res.writeHead(200,{'Content-Type':'application/json'}).end(JSON.stringify({test:'x'.repeat(20000)}));});
 const port=await listen(server);
 try{const r=await inspect({...cfg.targets[0],type:'agent',url:'http://127.0.0.1:'+port,token:'token',timeoutMs:500});assert.equal(r.checks[0].status,'critical');assert.deepEqual(r.metrics,{});}
 finally{await close(server);}
});
test('控制台安全响应头、只读 API、历史范围和告警 CSV；不暴露地址或令牌',async()=>{
 const config={...cfg};const storage=createStore(':memory:');
 const app=makeApp(config,storage,t=>Promise.resolve(demoProbe(t,4)),{demo:true});
 const port=await listen(app.server);config.port=port;const url='http://127.0.0.1:'+port;
 try{
  await app.cycle();await app.cycle();
  const home=await fetch(url);assert.match(await home.text(),/服务器巡检/);assert.match(home.headers.get('content-security-policy'),/frame-ancestors 'none'/);
  const dashboard=await fetch(url+'/api/status').then(r=>r.json());assert.equal(dashboard.targets.length,4);assert.equal(dashboard.demo,true);assert(!JSON.stringify(dashboard).includes('example.invalid'));
  assert.equal((await fetch(url+'/api/status',{method:'POST'})).status,405);
  assert.equal((await fetch(url+'/api/status',{headers:{Origin:'https://foreign.test'}})).status,403);
  assert.equal(await rawStatus(port,'/app.js',{Origin:url,'Sec-Fetch-Site':'same-origin'}),200);
  assert.equal(await rawStatus(port,'/api/status',{Host:'foreign.test:'+port}),403);
  assert.equal((await fetch(url+'/api/history?id=edge-01&limit=9999')).status,400);
  const history=await fetch(url+'/api/history?id=edge-01').then(r=>r.json());assert.equal(history.length,2);
  const events=await fetch(url+'/api/events.csv');assert.match(events.headers.get('content-type'),/text\/csv/);assert.match(await events.text(),/磁盘最高使用率/);
 }finally{await app.close();}
});
test('CSV 转义电子表格公式和引号',()=>{
 assert(csv([{ts:1000,target:'name',label:' =cmd(1)',previous:'ok',status:'critical'}]).includes('"\' =cmd(1)"'));
 assert(csv([{ts:1000,target:'name',label:'abc"def',previous:'ok',status:'critical'}]).includes('"abc""def"'));
});
