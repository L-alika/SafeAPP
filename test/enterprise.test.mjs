import test from 'node:test';
import assert from 'node:assert/strict';
import os from 'node:os';
import path from 'node:path';
import fs from 'node:fs';
import {Duplex} from 'node:stream';
import {setTimeout as pause} from 'node:timers/promises';
import {config} from '../src/config.mjs';
import {inventory,parseCsv} from '../src/inventory.mjs';
import {makeApp} from '../src/main.mjs';
import {createStore} from '../src/store.mjs';
import {buildDaily,maybeDaily,previousDay} from '../src/reports.mjs';
import {feishuBody,noticeConfig,notifyBatch,sendFeishu,sendMail} from '../src/notify.mjs';
const row=(i)=>({id:'linux-'+i,name:'Linux '+i,type:'http',url:'https://node'+i+'.internal.example/health',group:i%2?'生产一组':'生产二组',owner:'基础设施',profile:'critical'});
const base={targets:[{id:'local',name:'巡检管理机',type:'local'}]};
const ok={metrics:{statusCode:200,latency:10},checks:[{key:'availability',label:'HTTP 响应',status:'ok'}]};
const failed={metrics:{},checks:[{key:'availability',label:'采集超时',status:'critical'}]};
test('批量资产解析、重复和类型校验；保存默认暂停，重启读取且不泄漏环境变量',()=>{
 const dir=fs.mkdtempSync(path.join(os.tmpdir(),'inspection-registry-'));const file=path.join(dir,'assets.json');
 const c=config(base);const x=inventory(c.targets,file);
 const rows=parseCsv('id,name,type,url,group,owner,profile\r\nlinux-1,"数据库, 一号",http,https://one.internal/health,数据组,基础设施,critical');
 assert.equal(rows[0].name,'数据库, 一号');
 assert.throws(()=>parseCsv('id,name,type,url\nlinux-1,"broken,http,https://x.invalid'));
 assert.throws(()=>x.add([row(1),row(1)]),/重复/);
 assert.throws(()=>x.preview([{...row(2),url:'https://user:password@example.invalid/health'}]));
 assert.throws(()=>x.preview([{...row(2),url:'http://192.168.0.20/health'}]),/HTTPS/);
 assert.equal(x.add(rows)[0].enabled,false);assert.equal(x.targets()[1].warningMs,300);
 x.pause('linux-1',true);assert.equal(inventory(c.targets,file).targets()[1].enabled,true);
 assert(!JSON.stringify(inventory(c.targets,file).targets()).includes('tokenEnv'));
 fs.unlinkSync(file);fs.rmdirSync(dir);
});
test('20 台模拟服务器都执行，最多四个并发，暂停资产不执行；不会叠加同一轮',async()=>{
 const c=config({targets:Array.from({length:20},(_,i)=>({...row(i),enabled:i!==19})),parallel:4});
 const s=createStore(':memory:');let hits=[],active=0,peak=0;
 const x=makeApp(c,s,async t=>{hits.push(t.id);peak=Math.max(peak,++active);await pause(12);active--;return ok;});
 try{await Promise.all([x.cycle(),x.cycle()]);assert.equal(hits.length,19);assert.equal(new Set(hits).size,19);assert.equal(peak,4);assert.equal(s.latest('linux-19'),null);}
 finally{await x.close();}
});
test('企业写入接口拒绝无同源来源的请求，确认前不得启用，手动巡检与审计可回读',async()=>{
 const c=config(base);const st=createStore(':memory:');const dir=fs.mkdtempSync(path.join(os.tmpdir(),'inspection-http-'));const file=path.join(dir,'assets.json');const a=inventory(c.targets,file);
 const app=makeApp(c,st,async()=>ok,{assetsInventory:a,canManage:true});
 await new Promise(r=>app.server.listen(0,'127.0.0.1',r));c.port=app.server.address().port;
 const baseUrl='http://127.0.0.1:'+c.port;
 const post=(path,body,origin=baseUrl)=>fetch(baseUrl+'/api/'+path,{method:'POST',headers:{Origin:origin,'Content-Type':'application/json'},body:JSON.stringify(body)});
 try{
  assert.equal((await post('inventory/import',{rows:[row(2)]},'https://wrong.invalid')).status,403);
  assert.equal((await post('inventory/preview',{rows:[row(2)]})).status,200);assert.equal(a.targets().length,1);
  assert.equal((await post('inventory/import',{rows:[row(2)]})).status,201);
  assert.equal((await post('inventory/enabled',{id:'linux-2',enabled:true})).status,400);
  assert.equal((await post('inventory/enabled',{id:'linux-2',enabled:true,confirm:true})).status,200);
  assert.equal((await post('run',{})).status,202);await app.cycle();assert(st.latest('linux-2'));
  const data=await fetch(baseUrl+'/api/status').then(r=>r.json());assert(!JSON.stringify(data).includes('internal.example'));assert.equal(data.targets[1].group,'生产二组');
  assert.equal((await fetch(baseUrl+'/api/audit').then(r=>r.json())).length,3);
 }finally{await app.close();if(fs.existsSync(file))fs.unlinkSync(file);fs.rmdirSync(dir);}
});
test('日报区分缺采样、无法采集、部分不可用和正常，并在 08:00 后只归档一次',async()=>{
 const st=createStore(':memory:');const c=config({targets:[0,1,2,3,4,5].map(row)});
 const app=makeApp(c,st,async()=>ok,{scheduleInitially:false});
 const morning=new Date(2026,8,4,8,3);const w=previousDay(morning);const t=w.from+2000;
 st.add(t,'linux-0',ok,c);st.add(t,'linux-1',failed,c);st.add(t,'linux-2',failed,c);st.add(t+1,'linux-2',ok,c);
 st.add(t,'linux-4',failed,c);
 st.add(t+1,'linux-4',{...ok,checks:[...ok.checks,{key:'cpu',label:'CPU',status:'critical'}]},c);
 st.add(t,'linux-5',{metrics:{cpu:40,disks:[{path:'/',unavailable:true}]},checks:[...ok.checks,{key:'disk_availability',label:'disk',status:'warning'}]},c);
 try{
  const report=buildDaily(st,c.targets,w);
  assert.deepEqual(report.rows.map(r=>r.status),['ok','unknown','partial','untested','critical','partial']);
  assert.deepEqual(report.rows.map(r=>r.unavailable),[0,1,1,0,1,1]);
  assert.equal(report.rows[4].coverage,'partial');
  assert.equal(maybeDaily(st,c.targets,new Date(2026,8,4,7,59)),null);
  assert.equal(maybeDaily(st,c.targets,morning).date,'2026-09-03');
  assert.equal(maybeDaily(st,c.targets,morning),null);assert.deepEqual(st.reports(),['2026-09-03']);
  await new Promise(r=>app.server.listen(0,'127.0.0.1',r));
  c.port=app.server.address().port;
  const baseUrl='http://127.0.0.1:'+c.port;
  const api=await fetch(baseUrl+'/api/report?date='+w.key).then(r=>r.json());
  assert.equal(api.rows[4].status,'critical');assert.equal(api.rows[4].unavailable,1);
  const csv=await fetch(baseUrl+'/api/report.csv?date='+w.key).then(r=>r.text());
  assert(csv.split('\r\n').some(line=>line.includes('Linux 4')&&line.endsWith(',"2","1","\u4e25\u91cd"')));
 }finally{await app.close();}
});
test('飞书签名必填、限制目的域、禁止跳转，业务错误不能判为送达',async()=>{
 const env={HOOK:'https://open.feishu.cn/open-apis/bot/v2/hook/aaaaaaaaaaaaaaaa',SIGN:'test-key'};
 const cfg=noticeConfig({enabled:true,id:'ops',type:'feishu',webhookEnv:'HOOK',signingSecretEnv:'SIGN'},env);
 assert.throws(()=>noticeConfig({enabled:true,id:'ops',type:'feishu',webhookEnv:'HOOK',signingSecretEnv:'SIGN'},{...env,HOOK:'https://different.invalid/open-apis/bot/v2/hook/aaaaaaaaaaaaaaaa'}));
 const b=feishuBody('sample','test-key',1000);assert.equal(b.timestamp,'1');assert.equal(b.sign,'9UQbEvAZod4COWFscXPwL+veYpXUu5/RlXfzRvCJpLw=');
 await sendFeishu(cfg,'message',async (url,opts)=>{assert.equal(opts.redirect,'error');assert.equal(JSON.parse(opts.body).content.text,'message');return Response.json({code:0});});
 await assert.rejects(()=>sendFeishu(cfg,'test',async()=>Response.json({code:19021})),/rejected/);
});
test('邮件仅走验证证书的隐式 TLS；仅服务器接受 DATA 后算成功',async()=>{
 const cfg=noticeConfig({enabled:true,id:'email',type:'email',host:'relay.internal',from:'ops@example.test',to:'team@example.test'});
 let seen=[];
 const connection=opts=>{
  assert.equal(opts.rejectUnauthorized,true);assert.equal(opts.minVersion,'TLSv1.2');assert.equal(opts.port,465);
  const s=new Duplex({read(){},write(value,enc,cb){
    const command=value.toString();seen.push(command);
    if(command.startsWith('EHLO'))this.push('250-relay\r\n250 OK\r\n');
    else if(command.startsWith('MAIL ')||command.startsWith('RCPT '))this.push('250 OK\r\n');
    else if(command==='DATA\r\n')this.push('354 ready\r\n');
    else if(command.startsWith('From: '))this.push('250 queued\r\n');
    cb();
  }});
  queueMicrotask(()=>s.push('220 relay\r\n'));return s;
 };
 await sendMail(cfg,'测试巡检','test-1',connection);assert(seen.some(x=>x.includes('Content-Transfer-Encoding: base64')));
});
test('通知默认关闭；只从启用之后发送，失败可重试，不包含账户、地址或令牌',async()=>{
 assert.equal(noticeConfig({enabled:false}),null);const st=createStore(':memory:');const opts={failuresToAlert:1,successesToRecover:1};
 const cfg={id:'test',type:'email'};const now=Date.now();
 st.add(now-2000,'old',failed,opts);
 try{
  await notifyBatch(st,cfg,()=>assert.fail('historical event'),now);
  st.add(now-1000,'fresh',failed,opts);let delivered;
  assert.equal(await notifyBatch(st,cfg,async()=>{throw Error('test fail');},now),'retry');
  assert.equal(await notifyBatch(st,cfg,async()=>assert.fail(),now+1000),'waiting');
  assert.equal(await notifyBatch(st,cfg,async(_,text)=>{delivered=text;},now+60001),'sent');
  assert.match(delivered,/fresh/);assert.doesNotMatch(delivered,/old|http|token/);
  assert.equal(await notifyBatch(st,cfg,async()=>assert.fail(),now+76000),'idle');
 }finally{st.close();}
});
