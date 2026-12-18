import {createHmac,createHash} from 'node:crypto';
import tls from 'node:tls';
import {readSmall} from './probes.mjs';

const envName=/^[A-Z][A-Z0-9_]{0,63}$/;
const address=/^[A-Za-z0-9._%+\-]{1,64}@[A-Za-z0-9](?:[A-Za-z0-9.-]{0,190}[A-Za-z0-9])?$/;
const host=/^[a-zA-Z0-9](?:[a-zA-Z0-9.-]{0,251}[a-zA-Z0-9])?$/;
function secret(name,env){
 if(typeof name!=='string'||!envName.test(name)||typeof env[name]!=='string'||!env[name]||env[name].length>1000||/[\x00-\x1f\x7f]/.test(env[name]))throw Error('通知配置缺少合规的环境变量：'+(typeof name==='string'&&envName.test(name)?name:'未填写'));
 return env[name];
}
export function noticeConfig(raw,env=process.env){
 if(raw==null||raw.enabled===false)return null;
 if(raw.enabled!==true)throw Error('通知需显式设置 enabled:true');
 if(typeof raw.id!=='string'||! /^[A-Za-z0-9_-]{1,32}$/.test(raw.id))throw Error('通知渠道 ID 不合法');
 if(raw.type==='feishu'){
  const url=new URL(secret(raw.webhookEnv,env));
  if(url.origin!=='https://open.feishu.cn'||!/^\/open-apis\/bot\/v2\/hook\/[A-Za-z0-9_-]{12,128}$/.test(url.pathname)||url.username||url.password||url.search||url.hash)throw Error('仅允许飞书官方签名机器人 Webhook');
  return {id:raw.id,type:raw.type,url:url.href,signSecret:secret(raw.signingSecretEnv,env)};
 }
 if(raw.type==='email'){
  const port=raw.port??465;
  if(!Number.isInteger(port)||port<1||port>65535||typeof raw.host!=='string'||!host.test(raw.host)||!address.test(raw.from??'')||!address.test(raw.to??''))throw Error('SMTP TLS 中继地址或邮件地址无效');
  const auth=Boolean(raw.userEnv||raw.passwordEnv);const username=auth?secret(raw.userEnv,env):'';const password=auth?secret(raw.passwordEnv,env):'';
  return {id:raw.id,type:raw.type,host:raw.host,port,from:raw.from,to:raw.to,username,password};
 }
 throw Error('仅支持 feishu 或 email 通知');
}
export function feishuBody(text,secret,now=Date.now()){
 const timestamp=String(Math.floor(now/1000));
 return {timestamp,sign:createHmac('sha256',timestamp+'\n'+secret).digest('base64'),msg_type:'text',content:{text}};
}
export async function sendFeishu(cfg,text,fetcher=fetch){
 const r=await fetcher(cfg.url,{method:'POST',headers:{'Content-Type':'application/json; charset=utf-8'},body:JSON.stringify(feishuBody(text,cfg.signSecret)),redirect:'error',signal:AbortSignal.timeout(8000)});
 if(!r.ok){r.body?.cancel().catch(()=>{});throw Error('Feishu HTTP not accepted');}
 const out=JSON.parse(await readSmall(r,8000));
 if((out?.code??out?.StatusCode)!==0)throw Error('Feishu rejected notification');
}
const step=(ok,mark)=>{if(!ok)throw Error('SMTP reply rejected at '+mark);};
export async function sendMail(cfg,text,messageId,connect=tls.connect){
 let socket,limit;
 try{
  const options={host:cfg.host,port:cfg.port,rejectUnauthorized:true,minVersion:'TLSv1.2'};
  if(!/^\d+(?:\.\d+){3}$/.test(cfg.host))options.servername=cfg.host;
  socket=connect(options);
  let remainder='',waiting,lines=[],replies=[],failed;
  const abort=e=>{failed=e;if(waiting){const b=waiting;waiting=null;b.reject(e);}};
  limit=setTimeout(()=>{abort(Error('SMTP timeout'));socket.destroy();},10000);
  socket.setEncoding('utf8');
  socket.on('error',()=>abort(Error('SMTP TLS failed')));socket.on('close',()=>abort(Error('SMTP connection closed')));
  socket.on('data',chunk=>{
   remainder+=chunk;if(remainder.length>16384){abort(Error('SMTP reply too large'));socket.destroy();return;}
   for(;;){
    const x=remainder.indexOf('\r\n');if(x<0)break;
    const row=remainder.slice(0,x);remainder=remainder.slice(x+2);
    if(!/^\d{3}[- ]/.test(row)||lines.length>=50){abort(Error('SMTP bad reply'));socket.destroy();return;}
    lines.push(row);
    if(row[3]===' '){const obj={code:Number(row.slice(0,3)),lines};lines=[];if(waiting){const w=waiting;waiting=null;w.resolve(obj);}else replies.push(obj);}
   }
  });
  const reply=()=>replies.length?Promise.resolve(replies.shift()):failed?Promise.reject(failed):new Promise((resolve,reject)=>{waiting={resolve,reject};});
  async function cmd(data,expected,mark){socket.write(data+'\r\n');const r=await reply();step(expected.includes(r.code),mark);return r;}
  step((await reply()).code===220,'welcome');
  const hello=await cmd('EHLO inspection.local',[250],'hello');
  if(cfg.username){
   step(hello.lines.some(v=>/^250[- ]AUTH(?:[ =].*\bPLAIN\b)/i.test(v)),'auth capability');
   await cmd('AUTH PLAIN '+Buffer.from('\0'+cfg.username+'\0'+cfg.password).toString('base64'),[235],'auth');
  }
  await cmd('MAIL FROM:<'+cfg.from+'>',[250],'sender');
  await cmd('RCPT TO:<'+cfg.to+'>',[250,251],'recipient');
  await cmd('DATA',[354],'data');
  const subject=Buffer.from(cfg.subject??'巡航 · 巡检告警').toString('base64');
  const safeId=createHash('sha256').update(String(messageId)).digest('hex').slice(0,24);
  const body=(Buffer.from(text).toString('base64').match(/.{1,76}/g)??[]).join('\r\n');
  await cmd('From: '+cfg.from+'\r\nTo: '+cfg.to+'\r\nSubject: =?UTF-8?B?'+subject+'?=\r\nDate: '+new Date().toUTCString()+'\r\nMessage-ID: <'+safeId+'@inspection.local>\r\nMIME-Version: 1.0\r\nContent-Type: text/plain; charset=utf-8\r\nContent-Transfer-Encoding: base64\r\n\r\n'+body+'\r\n.',[250],'submit');
  socket.end('QUIT\r\n');
 }finally{clearTimeout(limit);if(socket&&!socket.writableEnded)socket.destroy();}
}
const names={ok:'恢复正常',warning:'预警',critical:'严重'};
export async function notifyBatch(store,cfg,sender=cfg.type==='feishu'?sendFeishu:sendMail,now=Date.now()){
 let state=store.noticeState(cfg.id);
 if(!state){store.noticeUpdate(cfg.id,store.newestEvent(),0,0,'ready');return 'ready';}
 if(now<state.next)return 'waiting';
 const events=store.noticeEvents(state.cursor,20);
 if(!events.length)return 'idle';
 const text='巡航：'+events.length+' 条告警变更\n'+events.map(e=>new Date(e.ts).toISOString()+' '+e.target+' / '+e.label+'：'+(names[e.status]??e.status)).join('\n');
 const max=events.at(-1).id;
 try{
  await sender(cfg,text,cfg.type==='email'?cfg.id+'-'+events[0].id+'-'+max:undefined);
  store.noticeUpdate(cfg.id,max,now+15000,0,'sent');return 'sent';
 }catch{
  const failures=Math.min(state.failures+1,8);store.noticeUpdate(cfg.id,state.cursor,now+Math.min(3600000,60000*2**(failures-1)),failures,'retry');
  return 'retry';
 }
}
