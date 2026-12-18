import test from 'node:test';
import assert from 'node:assert/strict';
import http from 'node:http';
import {createStore} from '../src/store.mjs';
import {buildDaily} from '../src/reports.mjs';
import {inspect} from '../src/probes.mjs';

const cfg={failuresToAlert:2,successesToRecover:2,intervalSeconds:60};
const d=(status,partial=false)=>({metrics:{cpu:20,memory:30,disks:[{path:'/',used:80,capacity:100,available:20}]},checks:[{key:'disk',label:'disk',status,...(partial?{coverage:'partial'}:{})}]});
test('threshold streaks cannot bridge stale or partial recovery gaps',()=>{
 const st=createStore(':memory:');
 try{
  const t=1000000;
  st.add(t,'s',d('critical'),cfg);
  st.add(t+181000,'s',d('critical'),cfg);assert.equal(st.alerts('s').length,0);
  st.add(t+182000,'s',d('critical'),cfg);assert.equal(st.alerts('s')[0].level,'critical');
  st.add(t+183000,'s',d('ok'),cfg);
  st.add(t+184000,'s',d('ok',true),cfg);
  st.add(t+185000,'s',d('warning',true),cfg);
  assert.equal(st.alerts('s')[0].level,'critical');
  st.add(t+186000,'s',d('ok'),cfg);assert.equal(st.alerts('s')[0].level,'critical');
  st.add(t+187000,'s',d('ok'),cfg);assert.equal(st.alerts('s').length,0);
 }finally{st.close();}
});
test('daily facts retain only observed data, with boundary gaps and no-sample null peaks',()=>{
 const st=createStore(':memory:');
 try{
  const w={key:'2026-01-01',from:1000000,to:2000000};
  st.add(1100000,'s',d('critical'),cfg);
  st.add(1600000,'s',{metrics:{},checks:[{key:'availability',label:'timeout',status:'critical'}]},cfg);
  const rows=buildDaily(st,[{id:'s',name:'s'},{id:'empty',name:'empty'}],w).rows;
  assert.equal(rows[0].status,'critical');
  assert.equal(rows[0].firstSampleAt,1100000);
  assert.equal(rows[0].lastSampleAt,1600000);
  assert.equal(rows[0].maxGapMs,500000);
  assert.deepEqual(rows[0].metrics,{cpuPeak:20,memoryPeak:30,diskPeak:80,latencyPeak:null});
  assert.equal(rows[0].validSamples,1);assert.equal(rows[0].missingSamples,1);assert.equal(rows[0].availabilityFailures,1);
  assert.equal(rows[1].status,'untested');assert.equal(rows[1].firstSampleAt,null);assert.equal(rows[1].maxGapMs,1000000);
  assert.deepEqual(rows[1].metrics,{cpuPeak:null,memoryPeak:null,diskPeak:null,latencyPeak:null});
 }finally{st.close();}
});
test('actual agent response marks a mixed readable/unreadable disk observation partial',async()=>{
 const server=http.createServer((req,res)=>{res.writeHead(200,{'Content-Type':'application/json'}).end(JSON.stringify({cpu:20,memory:30,uptime:100,disks:[{path:'/',used:80,capacity:100,available:20},{path:'/data',unavailable:true}]}));});
 await new Promise(r=>server.listen(0,'127.0.0.1',r));
 try{
  const result=await inspect({type:'agent',url:'http://127.0.0.1:'+server.address().port+'/metrics',token:'x'.repeat(40),timeoutMs:1500,thresholds:{cpu:[80,95],memory:[80,95],disk:[70,90]}});
  assert.equal(result.checks.find(c=>c.key==='disk').coverage,'partial');
  assert.equal(result.checks.find(c=>c.key==='disk').status,'warning');
  assert.equal(result.checks.find(c=>c.key==='disk_availability').status,'warning');
 }finally{server.closeAllConnections();await new Promise(r=>server.close(r));}
});
