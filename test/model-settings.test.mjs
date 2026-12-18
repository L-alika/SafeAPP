import test from 'node:test';
import assert from 'node:assert/strict';
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import {randomBytes} from 'node:crypto';
import {platformProtection} from '../src/settings.mjs';
import {createModelSettings,validateEndpoint,DEFAULT_ENDPOINT} from '../src/model-settings.mjs';
import {createAnalysis} from '../src/analysis.mjs';
const json=x=>new Response(JSON.stringify(x),{status:200});
const report={date:'2026-01-15',from:Date.UTC(2026,0,15),to:Date.UTC(2026,0,16),rows:[{id:'node-1',name:'private name',checks:2,unavailable:0,status:'ok'}]};
test('protected remote settings, explicit consent, origin-only and credential rotation',()=>{
 const dir=fs.mkdtempSync(path.join(os.tmpdir(),'safeapp-model-')),file=path.join(dir,'settings.enc');
 const protection=platformProtection('linux',{INSPECTION_SETTINGS_KEY:randomBytes(32).toString('base64')});
 try{
  let m=createModelSettings(file,{protection});
  assert.equal(m.runtime().endpoint,DEFAULT_ENDPOINT);assert.equal(validateEndpoint('http://localhost:11434/'),DEFAULT_ENDPOINT);
  for(const url of ['http://example.invalid:11434','http://127.1:11434','https://user:pass@example.invalid','https://example.invalid/api','https://example.invalid/?','https://example.invalid/#','https://example.invalid/../','https://example.invalid\\@else.invalid','file:///tmp'])assert.throws(()=>validateEndpoint(url),url);
  assert.throws(()=>m.update({endpoint:'https://model.example.invalid',token:'TOP-secret'}),/Confirm/);
  const saved=m.update({endpoint:'https://model.example.invalid',token:'TOP-secret',confirmRemote:true});
  assert.equal(saved.remote,true);assert.equal(saved.tokenSet,true);assert(!JSON.stringify(saved).includes('TOP-secret'));assert(!fs.readFileSync(file,'utf8').includes('TOP-secret'));
  m=createModelSettings(file,{protection});assert.equal(m.runtime().token,'TOP-secret');
  m.update({endpoint:'https://model.example.invalid',token:'rotated',confirmRemote:true});assert.equal(m.runtime().token,'rotated');
  m.update({endpoint:'https://different.example.invalid',confirmRemote:true});assert.equal(m.runtime().token,'');
  m.update({endpoint:DEFAULT_ENDPOINT});assert.equal(m.runtime().remote,false);
 }finally{fs.rmSync(dir,{recursive:true,force:true});}
});
test('remote fixed scope needs consent; endpoint change cannot resume old task; credentials never returned',async()=>{
 let config={endpoint:'https://first.example.invalid',token:'alpha',remote:true};
 const calls=[];
 const fetcher=async(url,opts)=>{
  calls.push({url,headers:opts.headers});
  assert.equal(opts.redirect,'error');
  if(url.endsWith('/tags'))return json({models:[{model:'qwen3:4b'}]});
  assert(!opts.body.includes('private name'));
  return json({done:true,response:JSON.stringify({suggestions:[{assetId:'node-1',actions:['continue_monitoring']}]})});
 };
 const a=createAnalysis(':memory:',{modelSettings:{runtime:()=>config},fetcher});
 try{
  assert.throws(()=>a.start(report),/Confirm/);
  const old=a.start(report,{confirmRemote:true});assert.equal(old.endpoint,config.endpoint);assert(!JSON.stringify(old).includes('alpha'));assert.equal(calls.length,0);
  config={endpoint:'https://second.example.invalid',token:'beta',remote:true};
  await assert.rejects(a.resume(old.id),/endpoint changed/i);assert.equal(calls.length,0);
  const current=a.start(report,{confirmRemote:true});assert.notEqual(current.id,old.id);
  config={endpoint:'https://first.example.invalid',token:'rotated',remote:true};
  assert.equal((await a.resume(old.id)).status,'complete');assert.equal(calls.length,2);
  assert(calls.every(c=>c.url.startsWith(config.endpoint+'/api/')&&c.headers.Authorization==='Bearer rotated'));
  assert(!JSON.stringify(a.get(old.id)).includes('rotated'));
 }finally{await a.close();}
});
