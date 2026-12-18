import test from 'node:test';
import assert from 'node:assert/strict';
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import {createAnalysis} from '../src/analysis.mjs';
const report={date:'2026-01-15',from:Date.UTC(2026,0,15),to:Date.UTC(2026,0,16),rows:Array.from({length:12},(_,i)=>({id:'test-'+i,name:'Fixture '+i,checks:3,unavailable:i===0?1:0,status:i===0?'critical':'ok',coverage:i===0?'partial':'complete'}))};
const json=(x)=>new Response(JSON.stringify(x),{status:200,headers:{'content-type':'application/json'}});
test('fixed analysis snapshot, checkpoint and delivery survive restart without rescanning',async()=>{
 const dir=fs.mkdtempSync(path.join(os.tmpdir(),'safeapp-analysis-')),file=path.join(dir,'jobs.sqlite');
 let runs=0,fail=true,generated=[],sent=0;
 const fetcher=async(url,opts)=>{
  assert.match(url,/^http:\/\/127\.0\.0\.1:11434\/api\/(tags|generate)$/);assert.equal(opts.redirect,'error');
  if(url.endsWith('/tags'))return json({models:[{name:'qwen3:4b'}]});
  const body=JSON.parse(opts.body);assert.equal(body.model,'qwen3:4b');assert.equal(body.stream,false);assert.equal(body.think,false);assert(!body.prompt.includes('Fixture'));
  generated.push(body.prompt);runs++;assert.equal(body.format.type,'object');const rows=JSON.parse(body.prompt.split('Facts JSON:\n')[1]);const suggestions=rows.map(r=>({assetId:r.id,actions:['confirm_status']}));if(fail&&runs===2)suggestions[0].actions=['erase_server'];return json({response:JSON.stringify({suggestions}),done:true});
 };
 let a=createAnalysis(file,{fetcher});
 try{
  const job=a.start(report);assert.equal(a.start(report).id,job.id);assert.equal(job.total,12);assert.match(job.facts,/test-0 Fixture 0/);
  const first=await a.resume(job.id);assert.equal(first.status,'failed');assert.equal(first.done,5);
  await assert.rejects(a.deliver(job.id,'mail',async()=>true),/incomplete/);
  await a.close();a=createAnalysis(file,{fetcher});fail=false;
  const completed=await a.resume(job.id);assert.equal(completed.done,12);assert.equal(completed.status,'complete');assert.equal(runs,4);
  assert(!generated[2].includes('"id":"test-0"'));assert(generated[2].includes('"id":"test-5"'));
  assert.equal((await a.deliver(job.id,'mail',async(text)=>{sent++;assert.match(text,/AI \u5efa\u8bae/);assert.match(text,/test-0/);})).deliveries[0].state,'sent');
  await a.deliver(job.id,'mail',async()=>{sent++;});assert.equal(sent,1);
  await a.deliver(job.id,'feishu',async()=>{throw Error('socket closed');});
  assert.equal(a.get(job.id).deliveries.find(x=>x.channel==='feishu').state,'uncertain');
  await assert.rejects(a.deliver(job.id,'feishu',async()=>{}),/uncertain/);
  const scoped=a.start(report,{ids:['test-0']});assert.equal(scoped.total,1);assert.notEqual(scoped.id,job.id);
  assert.equal((await a.deliver(scoped.id,'mail',async(t)=>{assert.match(t,/\u672a\u9644\u52a0 AI/);},{factsOnly:true})).deliveries[0].state,'sent');
  await a.close();a=createAnalysis(file,{fetcher});assert.equal(a.get(job.id).status,'complete');assert.equal(a.get(job.id).deliveries.length,2);
 }finally{await a.close();fs.rmSync(dir,{recursive:true,force:true});}
});
test('local-only model readiness and no fabricated AI output',async()=>{
 const a=createAnalysis(':memory:',{fetcher:async(url)=>{assert.equal(url,'http://127.0.0.1:11434/api/tags');return json({models:[]});}});
 try{
  const j=a.start(report);assert.deepEqual(await a.checkModel(),{reachable:true,available:false,model:'qwen3:4b',error:'Model not installed'});
  assert.equal((await a.resume(j.id)).status,'failed');assert.equal(a.get(j.id).done,0);assert.equal(a.get(j.id).summary,'');
  assert.throws(()=>a.start(report,{ids:['bad']}));assert.throws(()=>a.start(report,{model:'remote'}));
 }finally{await a.close();}
});

test('bounded delivery retains whole-scope counts and critical rows first',async()=>{
 const a=createAnalysis(':memory:');
 try{
  const rows=Array.from({length:100},(_,i)=>({id:'node-'+i,name:'\u6570'.repeat(90),checks:5,unavailable:i===99?2:0,status:i===99?'critical':'ok',coverage:i===99?'partial':'complete',metrics:{cpuPeak:i===99?99:1},validSamples:5,completeSamples:i===99?3:5}));
  const j=a.start({...report,rows});assert.equal(j.rows[99].metrics.cpuPeak,99);assert.equal(j.rows[99].completeSamples,3);
  const delivered=await a.deliver(j.id,'feishu',async text=>{
   assert(text.length<=4000);assert(Buffer.byteLength(text)<=16000);assert.match(text,/\u56fa\u5b9a\u5f52\u6863\u8d44\u4ea7 100/);assert.match(text,/node-99/);assert.match(text,/CPU \u5cf0\u503c 99/);assert.match(text,/\u660e\u7ec6\u7701\u7565/);
  },{factsOnly:true});assert.equal(delivered.deliveries[0].state,'sent');
 }finally{await a.close();}
});

test('old completed job preserves bytes, avoids duplicate scope and never sends unvalidated model text',async()=>{
 const dir=fs.mkdtempSync(path.join(os.tmpdir(),'safeapp-legacy-report-')),file=path.join(dir,'jobs.sqlite');
 let a=createAnalysis(file);
 try{
  const init=a.start(report,{ids:['test-0']});await a.close();
  const {DatabaseSync}=await import('node:sqlite');const db=new DatabaseSync(file);
  const row=db.prepare('SELECT snapshot FROM analysis_jobs WHERE id=?').get(init.id);
  const legacy=JSON.parse(row.snapshot);delete legacy.templateVersion;delete legacy.timezone;
  const snapshot=JSON.stringify(legacy),parts=JSON.stringify(['legacy fabricated string']);
  db.prepare("UPDATE analysis_jobs SET snapshot=?,parts=?,status='complete',cursor=1 WHERE id=?").run(snapshot,parts,init.id);db.close();
  a=createAnalysis(file);
  const job=a.start(report,{ids:['test-0']});
  assert.equal(job.id,init.id);assert.equal(job.templateVersion,1);assert.equal(job.report.version,2);
  assert.match(job.summary,/legacy fabricated string/);assert(!job.preview.includes('legacy fabricated string'));
  const result=await a.deliver(job.id,'mail',async(text)=>{assert.equal(text,job.preview);assert(!text.includes('legacy fabricated string'));});
  assert.equal(result.deliveries[0].state,'sent');await a.close();
  const verify=new DatabaseSync(file);try{const old=verify.prepare('SELECT snapshot,parts FROM analysis_jobs WHERE id=?').get(init.id);assert.equal(old.snapshot,snapshot);assert.equal(old.parts,parts);assert.equal(verify.prepare('SELECT COUNT(*) n FROM analysis_jobs').get().n,1);}finally{verify.close();}
 }finally{await a.close();fs.rmSync(dir,{recursive:true,force:true});}
});
