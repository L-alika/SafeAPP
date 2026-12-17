import fs from 'node:fs';
import {randomUUID} from 'node:crypto';
import {config} from './config.mjs';

export const profiles={
 'standard':{name:'标准服务',http:{warningMs:800,criticalMs:2000},host:{cpu:[80,95],memory:[80,95],disk:[80,95]}},
 'critical':{name:'关键业务',http:{warningMs:300,criticalMs:900},host:{cpu:[70,90],memory:[75,90],disk:[75,90]}},
 'batch':{name:'批处理节点',http:{warningMs:1500,criticalMs:4000},host:{cpu:[90,98],memory:[85,96],disk:[80,95]}}
};
const clean=(v,d,label,max=70)=>{
 if(v==null||v==='')return d;
 if(typeof v!=='string'||v.length>max||/[\x00-\x1f\x7f]/.test(v))throw Error(label+'无效');
 return v.trim()||d;
};
export function decorate(t){return {...t,group:clean(t.group,'默认分组','分组'),owner:clean(t.owner,'未分配','业务归属'),profile:clean(t.profile,'custom','模板',20),enabled:t.enabled!==false};}
function managed(raw){
 if(!raw||typeof raw!=='object')throw Error('资产格式无效');
 const {id,name,type,url,tokenEnv}=raw;
 if(!['http','agent'].includes(type))throw Error('仅允许录入 HTTP 服务或远程采集器；本机目标仍可通过配置文件设置');
 const profile=clean(raw.profile,'standard','模板',20), p=Object.hasOwn(profiles,profile)?profiles[profile]:null;
 if(!p)throw Error('模板不存在');
 if(typeof url!=='string')throw Error('缺少明确的健康检查地址');
 const u=new URL(url);
 if(u.protocol!=='https:'&&!(u.protocol==='http:'&&['127.0.0.1','[::1]','localhost'].includes(u.hostname)))throw Error('企业资产录入仅允许 HTTPS，或用于验收的回环 HTTP');
 if(u.search)throw Error('地址不允许携带查询参数或凭据');
 if(raw.enabled!==undefined&&typeof raw.enabled!=='boolean')throw Error('启用值无效');
 const row={id,name,type,url:u.href,group:clean(raw.group,'默认分组','分组'),owner:clean(raw.owner,'未分配','业务归属'),profile,enabled:raw.enabled===true};
 if(type==='agent'){if(typeof tokenEnv!=='string'||!/^[A-Z][A-Z0-9_]{0,63}$/.test(tokenEnv))throw Error('令牌环境变量名无效');row.tokenEnv=tokenEnv;}
 const validated=config({targets:[type==='http'?{...row,...p.http}:{...row,thresholds:p.host}]},{deferSecrets:true}).targets[0];
 return {row:{...row,id:validated.id,name:validated.name},target:decorate({...validated,...row})};
}
export function parseCsv(input){
 if(typeof input!=='string'||input.length>50000)throw Error('CSV 太大或内容无效');
 const source=input.replace(/^\uFEFF/,'');let rows=[],row=[],cell='',quoted=false,closed=false;
 const pushCell=()=>{row.push(cell);cell='';closed=false;};
 const pushRow=()=>{pushCell();if(row.some(x=>x!==''))rows.push(row);row=[];if(rows.length>101)throw Error('每次最多 100 条资产');};
 for(let i=0;i<source.length;i++){
 const c=source[i];
 if(quoted){if(c==='"'){if(source[i+1]==='"'){cell+='"';i++;}else{quoted=false;closed=true;}}else cell+=c;continue;}
 if(c===','){pushCell();continue;}
 if(c==='\r'||c==='\n'){if(c==='\r'&&source[i+1]==='\n')i++;pushRow();continue;}
 if(closed)throw Error('CSV 引号格式不正确');
 if(c==='"'){if(cell.length)throw Error('CSV 引号格式不正确');quoted=true;}else cell+=c;
 }
 if(quoted)throw Error('CSV 引号未闭合');
 if(cell||row.length||closed)pushRow();
 const hdr=rows.shift()?.map(x=>x.trim())??[];
 const allowed=['id','name','type','url','group','owner','profile','tokenEnv'];
 if(!['id','name','type','url'].every(k=>hdr.includes(k))||hdr.some(k=>!allowed.includes(k))||new Set(hdr).size!==hdr.length)throw Error('CSV 表头需要 id,name,type,url，可选 group,owner,profile,tokenEnv');
 if(!rows.length)throw Error('CSV 没有资产行');
 return rows.map((x,i)=>{if(x.length!==hdr.length)throw Error('第 '+(i+2)+' 行列数不符');return Object.fromEntries(hdr.map((k,j)=>[k,x[j].trim()]));});
}
export function inventory(base,file,{writable=true}={}){
 const fixed=base.map(decorate);let saved=[];
 const initialIds=new Set(fixed.map(t=>t.id));
 const runtime=rows=>[...fixed,...rows.map(r=>managed(r).target)];
 if(file&&fs.existsSync(file)){
 const loaded=JSON.parse(fs.readFileSync(file,'utf8'));if(!Array.isArray(loaded)||loaded.length+fixed.length>100)throw Error('已保存资产格式或数量无效');
 const seen=new Set(initialIds);saved=loaded.map(r=>{const result=managed(r).row;if(seen.has(result.id))throw Error('已保存资产 ID 重复');seen.add(result.id);return result;});
 }
 let targets=runtime(saved);
 function prepare(rows){
 if(!Array.isArray(rows)||!rows.length||rows.length>100)throw Error('至少一条，最多 100 条资产');
 if(targets.length+rows.length>100)throw Error('此版本总共支持 100 个巡检目标');
 const seen=new Set(targets.map(t=>t.id));return rows.map(entry=>{
 const r=managed({...entry,enabled:false}).row;if(seen.has(r.id))throw Error('资产 ID 重复：'+r.id);seen.add(r.id);return r;
 });
 }
 function write(rows){
 if(!writable||!file)throw Error('此模式不允许改动资产');
 const next=runtime(rows);
 const temporary=file+'.'+randomUUID()+'.tmp';
 try{fs.writeFileSync(temporary,JSON.stringify(rows,null,2)+'\n',{flag:'wx',mode:0o600});fs.renameSync(temporary,file);}finally{if(fs.existsSync(temporary))fs.unlinkSync(temporary);}
 saved=rows;targets=next;
 }
 return {
  targets:()=>targets,
  editable:id=>saved.some(r=>r.id===id),
  preview:prepare,
  add(rows){const staged=prepare(rows);write([...saved,...staged]);return staged;},
  pause(id,enabled){
   if(typeof enabled!=='boolean'||!saved.some(r=>r.id===id))throw Error('资产不可切换或不存在');
   write(saved.map(r=>r.id===id?{...r,enabled}:r));
  }
 };
}
