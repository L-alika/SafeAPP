import test from 'node:test';
import assert from 'node:assert/strict';
import path from 'node:path';
import os from 'node:os';
import fs from 'node:fs';
import {config} from '../src/config.mjs';
import {createStore} from '../src/store.mjs';
import {inventory} from '../src/inventory.mjs';
import {makeApp} from '../src/main.mjs';
import {inspect} from '../src/probes.mjs';
import {setTimeout as pause} from 'node:timers/promises';
const bad={metrics:{},checks:[{key:'availability',label:'连接超时',status:'critical'}]};
const good={metrics:{statusCode:200},checks:[{key:'availability',label:'HTTP 响应',status:'ok'}]};
const target={id:'internal-01',name:'内网验证点',type:'http',url:'https://inspection.test.invalid/health',group:'业务系统'};
async function reference(cfg,store,probe,options={}){
 const app=makeApp(cfg,store,probe,{canManage:true,...options});
 await new Promise(r=>app.server.listen(0,'127.0.0.1',r));
 cfg.port=app.server.address().port;const base='http://127.0.0.1:'+cfg.port;
 return {app,load:(route)=>fetch(base+'/api/'+route).then(r=>r.json()),post:(route,body)=>fetch(base+'/api/'+route,{method:'POST',headers:{Origin:base,'Content-Type':'application/json'},body:JSON.stringify(body)})};
}
test('empty desktop workspace has no demo or scheduled inspections; imported paused targets may only be probed explicitly',async()=>{
 const cfg=config({targets:[]}),tmp=fs.mkdtempSync(path.join(os.tmpdir(),'inspection-workflows-')),file=path.join(tmp,'inventory.json');
 const st=createStore(':memory:'),assets=inventory(cfg.targets,file);let queried=0;
 const {app,load,post}=await reference(cfg,st,async()=>{queried++;return good;},{assetsInventory:assets,scheduleInitially:false});
 try{
  let state=await load('status');assert.deepEqual(state.targets,[]);assert.equal(state.demo,false);assert.equal(state.scheduleOn,false);
  assert.equal((await post('run',{})).status,409);assert.equal((await post('schedule',{enabled:true})).status,409);
  await post('inventory/import',{rows:[target]});
  assert.equal((await post('probe',{id:target.id})).status,400);assert.equal(queried,0);
  assert.equal((await post('probe',{id:'unconfigured',confirm:true})).status,404);
  const checked=await post('probe',{id:target.id,confirm:true});assert.equal(checked.status,200);assert.equal(queried,1);
  assert.equal(st.latest(target.id),null);assert.equal(st.events(10).length,0);
  assert.equal((await post('inventory/enabled',{id:target.id,enabled:true,confirm:true})).status,200);
  assert.equal((await post('schedule',{enabled:true})).status,200);
  for(let i=0;i<30&&!st.latest(target.id);i++)await pause(10);
  assert.equal(st.latest(target.id).status,'ok');
  assert.equal((await post('schedule',{enabled:false})).status,200);
  state=await load('status');assert.equal(state.scheduleOn,false);
 }finally{await app.close();if(fs.existsSync(file))fs.unlinkSync(file);fs.rmdirSync(tmp);}
});
test('active alerts can be acknowledged without clearing severity; recovery and repeat create separate incidents',async()=>{
 const cfg=config({targets:[target],failuresToAlert:1,successesToRecover:1});const st=createStore(':memory:');
 const {app,load,post}=await reference(cfg,st,async()=>bad,{scheduleInitially:false});
 const t=Date.now();
 try{
  st.add(t-1000,target.id,bad,cfg);const first=(await load('events?view=active'))[0];assert(first.id>0);
  assert.equal((await post('alert/ack',{id:first.id,note:'on it'})).status,200);
  let shown=(await load('events?view=active'))[0];assert.equal(shown.status,'critical');assert.equal(shown.ackNote,'on it');
  st.add(t,target.id,good,cfg);assert.deepEqual(await load('events?view=active'),[]);
  assert.equal((await post('alert/ack',{id:first.id,note:'old incident'})).status,409);
  st.add(t+1000,target.id,bad,cfg);shown=(await load('events?view=active'))[0];assert.notEqual(shown.id,first.id);assert.equal(shown.ackTime,null);
  st.prune(t+40*86400000,30);assert.equal((await load('events?view=active'))[0].id,shown.id);
 }finally{await app.close();}
});

test('an enrolled collector with a missing token does not issue an HTTP request',async()=>{
 const assets=inventory([],null);
 const rows=assets.preview([{id:'new-agent',name:'New agent',type:'agent',url:'https://not-contacted.invalid/metrics',tokenEnv:'INSPECTION_MISSING_TEST_TOKEN'}]);
 assert.equal(rows[0].enabled,false);
 const cfg=config({targets:rows},{deferSecrets:true});
 assert.equal(cfg.targets[0].token,undefined);
 const verdict=await inspect(cfg.targets[0]);
 assert.match(verdict.checks[0].label,/令牌未配置/);
 assert.deepEqual(verdict.metrics,{});
});
