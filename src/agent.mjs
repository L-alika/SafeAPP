import http from 'node:http';
import {createHash,timingSafeEqual} from 'node:crypto';
import {pathToFileURL} from 'node:url';
import {agentConfig,read,validHost} from './config.mjs';
import {sample,validMetrics} from './probes.mjs';
const digest=v=>createHash('sha256').update(v).digest();
export function makeAgent(cfg,collector=sample){
 const expected=digest('Bearer '+cfg.token);let inflight;let cache;let latest=0;
 return http.createServer({maxHeaderSize:8192,requestTimeout:5000,headersTimeout:5000,keepAliveTimeout:2000},async(req,res)=>{
  res.setHeader('Cache-Control','no-store');res.setHeader('X-Content-Type-Options','nosniff');
  if(!validHost(req.headers.host,cfg.port)||req.headers.origin){res.writeHead(403).end();return;}
  if(req.method!=='GET'||req.url!=='/metrics'){res.writeHead(404).end();return;}
  if(!timingSafeEqual(digest(req.headers.authorization??''),expected)){res.writeHead(401).end();return;}
  try{
   if(!cache||Date.now()-latest>=2000){
    inflight??=Promise.resolve().then(()=>collector(cfg.disks)).then(validMetrics).then(m=>{cache=m;latest=Date.now();return m;}).finally(()=>{inflight=null;});
    await inflight;
   }
   res.writeHead(200,{'Content-Type':'application/json; charset=utf-8'}).end(JSON.stringify(cache));
  }catch{res.writeHead(503).end();}
 });
}
if(process.argv[1]&&import.meta.url===pathToFileURL(process.argv[1]).href){
 try{
  const cfg=agentConfig(read(process.argv[2]??'agent.local.json'));const server=makeAgent(cfg);
  server.on('error',e=>{console.error('无法启动采集器：'+e.code);process.exitCode=1;});
  server.listen(cfg.port,'127.0.0.1',()=>console.log('只读采集器已启动：127.0.0.1:'+cfg.port));
 }catch(e){console.error('启动失败：'+e.message);process.exitCode=1;}
}
