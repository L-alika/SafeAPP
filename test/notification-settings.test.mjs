import test from 'node:test';
import assert from 'node:assert/strict';
import os from 'node:os';
import path from 'node:path';
import fs from 'node:fs';
import {createNoticeSettings,platformProtection} from '../src/settings.mjs';

const key=Buffer.alloc(32,4).toString('base64');
const protection=()=>platformProtection('linux',{INSPECTION_SETTINGS_KEY:key});
const mail={channel:'email',enabled:true,host:'smtp.example.invalid',port:465,from:'sender@example.invalid',to:'receiver@example.invalid',username:'secret-user',password:'secret-password'};
const bot={channel:'feishu',enabled:true,webhook:'https://open.feishu.cn/open-apis/bot/v2/hook/testing-secret-webhook',signingSecret:'secret-signing-value'};
function withFile(fn){
 const dir=fs.mkdtempSync(path.join(os.tmpdir(),'safeapp-notice-test-'));const file=path.join(dir,'notification-settings.json');
 return Promise.resolve().then(()=>fn(file)).finally(()=>{if(fs.existsSync(file))fs.unlinkSync(file);fs.rmdirSync(dir);});
}
test('encrypted settings support both channels, restart, update without revealing secrets, and explicit clearing',()=>withFile(async file=>{
 const seen=[];
 const deps={protection:protection(),mailSender:async(cfg,text,id)=>seen.push([cfg.type,cfg.password,text,id]),feishuSender:async(cfg,text)=>seen.push([cfg.type,cfg.signSecret,text])};
 const s=createNoticeSettings(file,deps);
 assert.equal(s.active().length,0);
 assert.equal(s.view().email.enabled,false);
 assert.equal(s.update({...mail,enabled:false}).email.passwordSet,true);
 s.update({...mail,password:'',username:''});s.update(bot);
 assert.deepEqual(s.active().map(r=>r.type),['email','feishu']);
 const raw=fs.readFileSync(file,'utf8'),view=JSON.stringify(s.view());
 for(const secret of [mail.password,mail.username,bot.webhook,bot.signingSecret]){assert(!raw.includes(secret));assert(!view.includes(secret));}
 const revision=s.view().revision;
 const reloaded=createNoticeSettings(file,deps);assert.equal(reloaded.view().revision,revision);
 assert.equal(reloaded.view().email.host,mail.host);assert.equal(reloaded.view().email.to,mail.to);
 assert.equal(await reloaded.send('email','summary','fixed-123',revision),true);
 assert.equal(await reloaded.send('feishu','summary','fixed-456'),true);
 assert.deepEqual(seen,[['email',mail.password,'summary','fixed-123'],['feishu',bot.signingSecret,'summary']]);
 assert.throws(()=>reloaded.update({channel:'feishu',enabled:true,clearCredentials:true}));
 reloaded.update({channel:'feishu',enabled:false,clearCredentials:true});
 assert.notEqual(reloaded.view().revision,revision);
 await assert.rejects(reloaded.send('email','summary','stale-routing',revision),/routing has changed/);
 assert.equal(reloaded.view().feishu.webhookSet,false);
 await assert.rejects(reloaded.send('feishu','summary','no-delivery'));
}));
test('invalid settings are not persisted and corrupt protected file fails closed',()=>withFile(async file=>{
 const s=createNoticeSettings(file,{protection:protection()});
 assert.throws(()=>s.update({...bot,webhook:'https://evil.example.invalid/open-apis/bot/v2/hook/nope'}));
 assert.throws(()=>s.update({...mail,to:'a@example.invalid\r\nBcc: x@example.invalid'}));
 assert.equal(fs.existsSync(file),false);
 s.update(mail);
 const raw=JSON.parse(fs.readFileSync(file));const bytes=Buffer.from(raw.cipher,'base64');bytes[13]^=1;raw.cipher=bytes.toString('base64');fs.writeFileSync(file,JSON.stringify(raw));
 const reopened=createNoticeSettings(file,{protection:protection()});
 assert.equal(reopened.active().length,0);assert.equal(reopened.view().writable,false);
 assert.throws(()=>reopened.update(bot));
}));
test('legacy environment config works without writable encryption; disabled incomplete settings save only when protection works',()=>withFile(file=>{
 const legacy={id:'ops',type:'email',host:mail.host,port:465,from:mail.from,to:mail.to,username:mail.username,password:mail.password};
 const s=createNoticeSettings(file,{legacy,protection:null});
 assert.equal(s.active()[0].id,'ops');assert.equal(s.view().writable,false);assert.throws(()=>s.update(mail));
 const t=createNoticeSettings(file,{protection:protection()});t.update({channel:'email',enabled:false,host:'draft'});
 assert.equal(t.view().email.host,'draft');assert.equal(t.active().length,0);
}));
test('delivery refusal is sanitized and ambiguous delivery is never auto-retried by settings',()=>withFile(async file=>{
 let count=0;
 const s=createNoticeSettings(file,{protection:protection(),mailSender:async()=>{count++;throw Error(mail.password);}});
 s.update(mail);await assert.rejects(s.send('email','summary','fixed'),/Delivery not confirmed/);assert.equal(count,1);
}));
test('Windows production protection survives restart without plaintext', {skip:process.platform!=='win32'},()=>withFile(file=>{
 const s=createNoticeSettings(file);assert.equal(s.view().writable,true);
 s.update(mail);
 assert(!fs.readFileSync(file,'utf8').includes(mail.password));
 assert.equal(createNoticeSettings(file).active()[0].password,mail.password);
}));
