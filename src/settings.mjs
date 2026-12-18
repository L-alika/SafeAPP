import fs from 'node:fs';
import path from 'node:path';
import {spawnSync} from 'node:child_process';
import {randomBytes,createCipheriv,createDecipheriv,randomUUID} from 'node:crypto';
import {noticeConfig,sendFeishu,sendMail} from './notify.mjs';

const LIMIT=64*1024;
const MAX_TEXT=4000;
const scope=Buffer.from('safeapp-notification-settings-v1','utf8');
const defaults=()=>({email:{enabled:false,id:'settings-email',host:'',port:465,from:'',to:'',username:'',password:''},feishu:{enabled:false,id:'settings-feishu',webhook:'',signingSecret:''}});
const fail=message=>{throw Error(message);};
const field=(v,max)=>typeof v==='string'&&v.length<=max&&!/[\x00-\x1f\x7f]/u.test(v);
function dpapi(operation,value){
 const script="$ErrorActionPreference='Stop';Add-Type -AssemblyName System.Security;"+
  "$v=[Convert]::FromBase64String([Console]::In.ReadToEnd());"+
  "$e=[Text.Encoding]::UTF8.GetBytes('safeapp-notification-settings-v1');"+
  "$r=[Security.Cryptography.ProtectedData]::"+operation+"($v,$e,[Security.Cryptography.DataProtectionScope]::CurrentUser);"+
  "[Console]::Write([Convert]::ToBase64String($r));";
 const host=path.join(process.env.SystemRoot??'C:\\Windows','System32','WindowsPowerShell','v1.0','powershell.exe');
 const out=spawnSync(host,['-NoLogo','-NoProfile','-NonInteractive','-EncodedCommand',Buffer.from(script,'utf16le').toString('base64')],{encoding:'utf8',input:Buffer.from(value).toString('base64'),timeout:8000,windowsHide:true,maxBuffer:256*1024});
 if(out.error||out.status!==0||typeof out.stdout!=='string'||!/^[A-Za-z0-9+/=]+\s*$/.test(out.stdout))fail('Windows credential protection failed');
 const result=Buffer.from(out.stdout.trim(),'base64');
 if(!result.length)fail('Windows credential protection failed');
 return result;
}
export function platformProtection(platform=process.platform,env=process.env){
 if(platform==='win32')return {seal:v=>dpapi('Protect',v),open:v=>dpapi('Unprotect',v)};
 const encoded=env.INSPECTION_SETTINGS_KEY??'';
 if(!/^[A-Za-z0-9+/]{43}=$/.test(encoded))return null;
 const key=Buffer.from(encoded,'base64');if(key.length!==32)return null;
 return {
  seal(v){const nonce=randomBytes(12),cipher=createCipheriv('aes-256-gcm',key,nonce);cipher.setAAD(scope);return Buffer.concat([nonce,cipher.update(v),cipher.final(),cipher.getAuthTag()]);},
  open(v){if(v.length<28)fail('Invalid protected settings');const decipher=createDecipheriv('aes-256-gcm',key,v.subarray(0,12));decipher.setAAD(scope);decipher.setAuthTag(v.subarray(-16));return Buffer.concat([decipher.update(v.subarray(12,-16)),decipher.final()]);}
 };
}
function fromLegacy(legacy){
 const result=defaults();
 if(legacy?.type==='email')result.email={enabled:true,id:legacy.id,host:legacy.host,port:legacy.port,from:legacy.from,to:legacy.to,username:legacy.username??'',password:legacy.password??''};
 if(legacy?.type==='feishu')result.feishu={enabled:true,id:legacy.id,webhook:legacy.url,signingSecret:legacy.signSecret};
 if(result.email.id===result.feishu.id){if(legacy?.type==='email')result.feishu.id='settings-feishu-new';else result.email.id='settings-email-new';}
 return result;
}
function asConfig(channel,row){
 if(!row.enabled)return null;
 const base={id:row.id,type:channel,enabled:true};
 if(channel==='email'){
  const auth=Boolean(row.username||row.password);
  return noticeConfig({...base,host:row.host,port:row.port,from:row.from,to:row.to,...(auth?{userEnv:'SMTP_USER',passwordEnv:'SMTP_PASSWORD'}:{})},{SMTP_USER:row.username,SMTP_PASSWORD:row.password});
 }
 return noticeConfig({...base,webhookEnv:'FEISHU_WEBHOOK',signingSecretEnv:'FEISHU_SIGN'},{FEISHU_WEBHOOK:row.webhook,FEISHU_SIGN:row.signingSecret});
}
function validate(channel,row){
 if(typeof row.enabled!=='boolean'||typeof row.id!=='string'||!/^[A-Za-z0-9_-]{1,32}$/.test(row.id))fail('Invalid notification settings');
 if(channel==='email'){
  for(const [k,max] of Object.entries({host:253,from:255,to:255,username:1000,password:1000}))if(!field(row[k],max))fail('Invalid SMTP settings');
  if(!Number.isInteger(row.port)||row.port<1||row.port>65535)fail('Invalid SMTP port');
 }else{
  if(!field(row.webhook,1000)||!field(row.signingSecret,1000))fail('Invalid Feishu settings');
  if(row.webhook){
   try{const u=new URL(row.webhook);if(u.origin!=='https://open.feishu.cn'||!/^\/open-apis\/bot\/v2\/hook\/[A-Za-z0-9_-]{12,128}$/.test(u.pathname)||u.username||u.password||u.hash||u.search)throw Error();}
   catch{fail('Invalid Feishu webhook');}
  }
 }
 if(row.enabled){try{asConfig(channel,row);}catch{fail(channel==='email'?'SMTP settings incomplete or invalid':'Feishu requires valid webhook and signing secret');}}
 return row;
}
export function createNoticeSettings(file,{legacy=null,protection=platformProtection(),mailSender=sendMail,feishuSender=sendFeishu}={}){
 let state=fromLegacy(legacy),configured=false,broken=false,revision=null;
 if(!file)fail('Notification path required');
 if(fs.existsSync(file)){
  configured=true;
  try{
   if(!protection||fs.statSync(file).size>LIMIT)throw Error();
   const envelope=JSON.parse(fs.readFileSync(file,'utf8'));
   if(envelope.version!==1||typeof envelope.cipher!=='string'||!/^[A-Za-z0-9+/=]+$/.test(envelope.cipher))throw Error();
   const decoded=JSON.parse(protection.open(Buffer.from(envelope.cipher,'base64')).toString('utf8'));
   if(typeof decoded.revision!=='string'||!/^[a-f0-9-]{36}$/.test(decoded.revision))throw Error();
   state={email:validate('email',decoded.email),feishu:validate('feishu',decoded.feishu)};revision=decoded.revision;
  }catch{state=defaults();broken=true;}
 }
 function view(){
  const {email:e,feishu:f}=state;
  return {configured,revision,writable:!!protection&&!broken,error:broken?'Protected notification settings cannot be opened':null,email:{enabled:e.enabled,host:e.host,port:e.port,from:e.from,to:e.to,usernameSet:!!e.username,passwordSet:!!e.password},feishu:{enabled:f.enabled,webhookSet:!!f.webhook,signingSecretSet:!!f.signingSecret}};
 }
 function update(body){
  if(!protection||broken)fail('Secure notification storage unavailable');
  if(!body||typeof body!=='object'||!['email','feishu'].includes(body.channel)||typeof body.enabled!=='boolean')fail('Invalid notification settings');
  const channel=body.channel,row={...state[channel],enabled:body.enabled};
  const credentials=channel==='email'?['username','password']:['webhook','signingSecret'];
  if(channel==='email')for(const k of ['host','port','from','to'])if(body[k]!==undefined)row[k]=body[k];
  if(body.clearCredentials===true){
   if(row.enabled)fail('Disable the notification channel before clearing credentials');
   for(const k of credentials)row[k]='';
  }else for(const k of credentials){if(body[k]!==undefined&&body[k]!=='')row[k]=body[k];}
  validate(channel,row);
  const next={...state,[channel]:row};
  const nextRevision=randomUUID();
  const cipher=protection.seal(Buffer.from(JSON.stringify({...next,revision:nextRevision}),'utf8'));
  const temp=file+'.'+randomUUID()+'.tmp';
  try{
   fs.writeFileSync(temp,JSON.stringify({version:1,cipher:cipher.toString('base64')})+'\n',{mode:0o600,flag:'wx'});fs.renameSync(temp,file);
  }catch{fail('Could not save protected notification settings');}
  finally{if(fs.existsSync(temp))fs.unlinkSync(temp);}
  state=next;configured=true;revision=nextRevision;
  return view();
 }
 function active(){return ['email','feishu'].map(key=>asConfig(key,state[key])).filter(Boolean);}
 async function send(channel,text,messageId,expectedRevision=undefined){
  if(expectedRevision!==undefined&&(!revision||revision!==expectedRevision))fail('Notification routing has changed; confirm settings again');
  if(!['email','feishu'].includes(channel)||typeof text!=='string'||!text.trim()||text.length>MAX_TEXT||Buffer.byteLength(text)>16000||typeof messageId!=='string'||messageId.length>200||!messageId)fail('Invalid notification request');
  const cfg=asConfig(channel,state[channel]);if(!cfg)fail('Notification channel is disabled');
  try{if(channel==='email')await mailSender({...cfg,subject:text==='SafeAPP notification connection test.'?'巡航 · 通知连接测试':'巡航 · 巡检总结'},text,messageId);else await feishuSender(cfg,text);return true;}
  catch{fail('Delivery not confirmed; check the destination before retrying');}
 }
 return {view,update,active,send};
}
