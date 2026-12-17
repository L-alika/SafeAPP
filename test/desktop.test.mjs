import test from 'node:test';
import assert from 'node:assert/strict';
import {config} from '../src/config.mjs';
import {createStore} from '../src/store.mjs';
import {makeApp} from '../src/main.mjs';
import {demoInput,demoProbe} from './fixtures.mjs';
test('native desktop session rejects browser access and wrong keys while permitting its dedicated API and stop',async()=>{
 const cfg=config(demoInput),key='a'.repeat(48);let shutdown=0;
 const app=makeApp(cfg,createStore(':memory:'),async t=>demoProbe(t,4),{demo:true,desktopKey:key,desktopStop:()=>{shutdown++;}});
 await new Promise(r=>app.server.listen(0,'127.0.0.1',r));cfg.port=app.server.address().port;const base='http://127.0.0.1:'+cfg.port;
 const audit={'X-Inspection-Desktop':key};
 const stop={'X-Inspection-Desktop':key,Origin:base,'Content-Type':'application/json'};
 try{
  assert.equal((await fetch(base+'/api/status')).status,403);
  assert.equal((await fetch(base+'/api/status',{headers:{'X-Inspection-Desktop':'b'.repeat(48)}})).status,403);
  assert.equal((await fetch(base+'/',{headers:audit})).status,404);
  assert.equal((await fetch(base+'/app.js',{headers:audit})).status,404);
  assert.equal((await fetch(base+'/api/status',{headers:audit}).then(r=>r.json())).targets.length,4);
  assert.equal((await fetch(base+'/api/desktop-stop',{method:'POST',headers:{...stop,Origin:'https://foreign.invalid'},body:'{}'})).status,403);
  assert.equal((await fetch(base+'/api/desktop-stop',{method:'POST',headers:stop,body:'{}'})).status,200);
  await new Promise(resolve=>setImmediate(resolve));
  assert.equal(shutdown,1);
 }finally{await app.close();}
});
