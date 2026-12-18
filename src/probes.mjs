import os from 'node:os';
import {readFile} from 'node:fs/promises';
import {statfs} from 'node:fs/promises';
import {setTimeout as pause} from 'node:timers/promises';
const round=x=>Math.round(x*10)/10;
const cpu=()=>os.cpus().reduce(([i,t],v)=>[i+v.times.idle,t+Object.values(v.times).reduce((a,b)=>a+b,0)],[0,0]);
export async function sample(disks){
 const [idle,total]=cpu();await pause(350);const [i,t]=cpu();
 if(t<=total||i<idle)throw Error('CPU unavailable');
 const memoryTotal=os.totalmem();let free=os.freemem();
 if(process.platform==='linux'){const m=(await readFile('/proc/meminfo','utf8')).match(/^MemAvailable:\s+(\d+)\s+kB/m);if(m)free=Number(m[1])*1024;}
 return {cpu:round(100*(1-(i-idle)/(t-total))),memory:round(100*(1-free/memoryTotal)),uptime:Math.floor(os.uptime()),disks:await Promise.all(disks.map(async path=>{try{const s=await statfs(path);const capacity=s.blocks*s.bsize;const available=s.bavail*s.bsize;if(!capacity||available<0||available>capacity)return {path,unavailable:true};return {path,capacity,available,used:round(100*(1-available/capacity))};}catch{return {path,unavailable:true};}}))};
}
const percent=v=>typeof v==='number'&&Number.isFinite(v)&&v>=0&&v<=100;
export function validMetrics(m){
 if(!m||!percent(m.cpu)||!percent(m.memory)||!Number.isSafeInteger(m.uptime)||m.uptime<0||!Array.isArray(m.disks)||m.disks.length<1||m.disks.length>12)throw Error('invalid sample');
 const seen=new Set();
 const disks=m.disks.map(d=>{if(!d||typeof d.path!=='string'||!d.path.trim()||d.path.length>250||seen.has(d.path))throw Error('invalid disk');seen.add(d.path);if(d.unavailable===true)return {path:d.path,unavailable:true};
 if(!percent(d.used)||!Number.isSafeInteger(d.capacity)||d.capacity<=0||!Number.isSafeInteger(d.available)||d.available<0||d.available>d.capacity||Math.abs(d.used-100*(1-d.available/d.capacity))>0.1)throw Error('invalid capacity');return {path:d.path,used:d.used,available:d.available,capacity:d.capacity};});
 return {cpu:m.cpu,memory:m.memory,uptime:m.uptime,disks};
}
export async function readSmall(response,max=16384){
 const declared=Number(response.headers.get('content-length'));if(declared>max){await response.body?.cancel();throw Error('large response');}
 if(!response.body)throw Error('missing body');
 const reader=response.body.getReader();let size=0;const parts=[];
 try{for(;;){const {done,value}=await reader.read();if(done)break;size+=value.byteLength;if(size>max){await reader.cancel();throw Error('large response');}parts.push(value);}}finally{reader.releaseLock();}
 return Buffer.concat(parts).toString('utf8');
}
const level=(v,[warn,critical])=>v>=critical?'critical':v>=warn?'warning':'ok';
const rank={ok:0,warning:1,critical:2};
const condition=(key,label,value,unit,bounds)=>({key,label,value,unit,status:level(value,bounds)});
export async function inspect(target){
 try{
  if(target.type==='http'){
   const start=performance.now();const r=await fetch(target.url,{method:'GET',redirect:'manual',cache:'no-store',signal:AbortSignal.timeout(target.timeoutMs)});
   const latency=Math.round(performance.now()-start);r.body?.cancel().catch(()=>{});
   const status=target.status.includes(r.status)&&!(r.status>=300&&r.status<400)?'ok':'critical';
   return {metrics:{statusCode:r.status,latency},checks:[{key:'availability',label:'HTTP 响应',status,value:r.status,unit:''},condition('latency','请求延迟',latency,'ms',[target.warningMs,target.criticalMs])]};
  }
  let data;
  if(target.type==='local')data=await sample(target.disks);
  else{
   if(!target.token)return {metrics:{},checks:[{key:'availability',label:'采集器令牌未配置或长度不合规',status:'critical'}]};
   const r=await fetch(target.url,{method:'GET',headers:{Authorization:'Bearer '+target.token,Accept:'application/json'},redirect:'manual',cache:'no-store',signal:AbortSignal.timeout(target.timeoutMs)});
   if(!r.ok||!/^application\/json(?:;|$)/i.test(r.headers.get('content-type')??'')){r.body?.cancel().catch(()=>{});throw Error('agent response');}
   data=await readSmall(r).then(JSON.parse);
  }
  const m=validMetrics(data),b=target.thresholds;
  const disks=m.disks.filter(d=>!d.unavailable);
  const checks=[{key:'availability',label:'数据采集',status:'ok'},condition('cpu','CPU',m.cpu,'%',b.cpu),condition('memory','内存',m.memory,'%',b.memory)];
  const partial=m.disks.some(d=>d.unavailable);
  if(disks.length)checks.push({...condition('disk','磁盘最高使用率',Math.max(...disks.map(d=>d.used)),'%',b.disk),...(partial?{coverage:'partial'}:{})});
  checks.push({key:'disk_availability',label:'磁盘采集完整性',status:m.disks.some(d=>d.unavailable)?'warning':'ok'});
  return {metrics:m,checks};
 }catch(e){
   const reason=['TimeoutError','AbortError'].includes(e?.name)?'连接或读取超时':target.type==='local'?'主机指标读取失败':target.type==='agent'?'采集器不可用或返回数据无效':'服务连接失败';
   return {metrics:{},checks:[{key:'availability',label:reason,status:'critical'}]};
 }
}
export const overall=checks=>checks.reduce((a,c)=>rank[a]>=rank[c.status]?a:c.status,'ok');
