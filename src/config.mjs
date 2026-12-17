import fs from 'node:fs';
const integer=(v,d,min,max,label)=>{ v=v??d; if(!Number.isInteger(v)||v<min||v>max) throw Error(label+' 范围错误');return v; };
const idPattern=/^[a-zA-Z0-9][a-zA-Z0-9_-]{0,47}$/;
const envPattern=/^[A-Z][A-Z0-9_]{0,63}$/;
export const validHost=(host,port)=>host==='127.0.0.1:'+port||host==='localhost:'+port;
const object=(v,label)=>{if(!v||Array.isArray(v)||typeof v!=='object')throw Error(label+' 必须是对象');return v;};
const diskList=(v=['.'])=>{if(!Array.isArray(v)||v.length<1||v.length>12||v.some(s=>typeof s!=='string'||!s.trim()||s.length>250)||new Set(v).size!==v.length)throw Error('disks 必须是 1–12 个不同的目录路径');return v;};
export const read=(path)=>JSON.parse(fs.readFileSync(path,'utf8').replace(/^\uFEFF/,''));
function threshold(v,d,label){const t=v??d;if(!Array.isArray(t)||t.length!==2||!t.every(x=>Number.isFinite(x)&&x>0&&x<=100)||t[0]>=t[1])throw Error(label+' 需要 [预警, 严重] 两个递增百分比');return t;}
function urlFor(raw,type){if(typeof raw!=='string'||raw.length>2048)throw Error('URL 无效');const u=new URL(raw);const loop=['127.0.0.1','localhost','[::1]'].includes(u.hostname);
if(!['https:','http:'].includes(u.protocol)||u.username||u.password||u.hash|| (type==='agent'&&u.protocol==='http:'&&!loop))throw Error('URL 协议或凭据不允许；远程采集器必须用 HTTPS');return u.href;}
export function secret(name){if(!envPattern.test(name??''))throw Error('令牌环境变量名无效');const s=process.env[name];if(typeof s!=='string'||! /^[!-~]{32,256}$/.test(s))throw Error('请设置至少 32 个可打印 ASCII 字符的高熵令牌：'+name);return s;}
export function agentConfig(raw){const a=object(raw,'采集器配置');return {port:integer(a.port,8766,1024,65535,'port'),disks:diskList(a.disks),token:secret(a.tokenEnv??'INSPECTION_AGENT_TOKEN')};}
export function config(raw,{deferSecrets=false}={}){const a=object(raw,'项目配置');if(!Array.isArray(a.targets)||a.targets.length>100)throw Error('targets 最多 100 个已授权巡检目标');
const used=new Set();
const targets=a.targets.map(value=>{
const t=object(value,'目标');if(typeof t.id!=='string'||!idPattern.test(t.id)||used.has(t.id))throw Error('目标 ID 无效或重复');used.add(t.id);
if(typeof t.name!=='string'||!t.name.trim()||t.name.length>100)throw Error(t.id+' 名称无效');
if(!['local','http','agent'].includes(t.type))throw Error(t.id+' 类型无效');
const base={id:t.id,name:t.name.trim(),type:t.type,group:t.group,owner:t.owner,profile:t.profile,enabled:t.enabled!==false};
if(t.type==='http'){
const status=t.status??[200];if(!Array.isArray(status)||!status.length||status.length>20||status.some(s=>!Number.isInteger(s)||s<200||s>599))throw Error(t.id+' HTTP 状态配置无效');
const timeoutMs=integer(t.timeoutMs,5000,100,15000,'timeoutMs');const warningMs=integer(t.warningMs,800,1,15000,'warningMs');const criticalMs=integer(t.criticalMs,2000,2,15000,'criticalMs');
if(warningMs>=criticalMs)throw Error('延迟阈值顺序无效');return {...base,url:urlFor(t.url,t.type),status,timeoutMs,warningMs,criticalMs};}
const th=object(t.thresholds??{},'thresholds');const thresholds={cpu:threshold(th.cpu,[80,95],'CPU'),memory:threshold(th.memory,[80,95],'内存'),disk:threshold(th.disk,[80,95],'磁盘')};
if(t.type==='agent'){const url=urlFor(t.url,t.type);if(typeof t.tokenEnv!=='string'||!envPattern.test(t.tokenEnv))throw Error('采集器令牌环境变量名无效');let token;try{token=secret(t.tokenEnv);}catch(e){if(!deferSecrets)throw e;}return {...base,thresholds,url,timeoutMs:integer(t.timeoutMs,5000,100,15000,'timeoutMs'),token};}
return {...base,thresholds,disks:diskList(t.disks)};
});
return {port:integer(a.port,8765,1024,65535,'port'),intervalSeconds:integer(a.intervalSeconds,60,10,3600,'intervalSeconds'),retentionDays:integer(a.retentionDays,30,1,365,'retentionDays'),failuresToAlert:integer(a.failuresToAlert,2,1,10,'failuresToAlert'),successesToRecover:integer(a.successesToRecover,2,1,10,'successesToRecover'),parallel:integer(a.parallel,4,1,8,'parallel'),targets};
}
