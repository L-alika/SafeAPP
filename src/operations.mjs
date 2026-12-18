import fs from 'node:fs';
import {randomUUID} from 'node:crypto';
import {previousDay} from './reports.mjs';

const channels=['email','feishu'];
const emptyPolicy={enabled:false,channels:[],revision:null,modelEndpoint:null};
export const operationRoutes=new Set(['/api/model-settings','/api/notice-settings','/api/notice-test','/api/analysis-policy','/api/analysis-start','/api/analysis-resume','/api/analysis-send']);
const safeId=x=>typeof x==='string'&&/^[a-zA-Z0-9_-]{1,80}$/.test(x);
export function createOperations(store,settings,analysis,file,{now=Date.now,modelSettings=null}={}){
 let policy=emptyPolicy,noticeBusy=false,closing=false,task=null,nextAuto=0,lastTest=0;
 try{if(fs.existsSync(file)){const p=JSON.parse(fs.readFileSync(file,'utf8'));if(typeof p.enabled==='boolean'&&Array.isArray(p.channels)&&p.channels.every(c=>channels.includes(c))&&p.channels.length<=2)policy={enabled:p.enabled,channels:[...new Set(p.channels)],revision:p.revision??null,modelEndpoint:p.modelEndpoint??null};}}catch{}
 const currentModel=()=>modelSettings?.view()??{endpoint:null,remote:false,error:null};
 const modelChanged=()=>policy.enabled&&policy.modelEndpoint!==currentModel().endpoint;
 const view=()=>({...policy,needsConfirmation:modelChanged()||policy.channels.length>0&&policy.revision!==settings.view().revision});
 const audit=(action,detail)=>store.log(action,detail);
 function save(p){
  const temp=file+'.'+randomUUID()+'.tmp';
  try{fs.writeFileSync(temp,JSON.stringify(p),{flag:'wx',mode:0o600});fs.renameSync(temp,file);}finally{if(fs.existsSync(temp))fs.unlinkSync(temp);}
  policy=p;
 }
 function requireChannel(c){if(!channels.includes(c))throw Error('Invalid notification channel');if(!settings.view()[c]?.enabled)throw Error('Channel is not enabled');}
 async function delivery(id,c,retryUncertain=false,factsOnly=false,revision=undefined){
  requireChannel(c);if(noticeBusy)throw Error('Notification operation is busy');
  noticeBusy=true;
  try{return await analysis.deliver(id,c==='email'?'mail':c,(text,info)=>settings.send(c,text,info.id,revision),{retryUncertain,factsOnly});}
  finally{noticeBusy=false;}
 }
 function background(fn){
  if(closing||task)throw Error('An analysis task is already running');
  task=Promise.resolve().then(fn).catch(()=>{}).finally(()=>{task=null;});
 }
 function daily(){
  if(closing||task||!policy.enabled||modelChanged()||currentModel().error||now()<nextAuto)return;
  const w=previousDay(new Date(now())),report=w.hour>=8?store.report(w.key):null;
  if(!report?.rows?.length)return;
  nextAuto=now()+600000;
  const snapshot={...policy,channels:[...policy.channels]};
  background(async()=>{
   const job=analysis.start(report,{confirmRemote:true});
   const id=job.id;if(job.status!=='complete')await analysis.resume(id);
   if(analysis.get(id)?.status!=='complete')return;
   for(const c of snapshot.channels){
    if(closing||!policy.enabled||!policy.channels.includes(c)||snapshot.revision!==settings.view().revision||snapshot.revision!==policy.revision||modelChanged()||snapshot.modelEndpoint!==policy.modelEndpoint)break;
    try{await delivery(id,c,false,false,snapshot.revision);}catch{}
   }
  });
 }
 return {
  daily,
  get(route,params){
   if(route==='/api/model-settings'){if(!modelSettings)throw Error('Model settings unavailable');return modelSettings.view();}
   if(route==='/api/notice-settings')return settings.view();
   if(route==='/api/analysis-policy')return view();
   if(route==='/api/analysis-model')return analysis.checkModel();
   if(route==='/api/analysis-jobs')return analysis.list();
   if(route==='/api/analysis-job'){const id=params.get('id');if(!safeId(id))throw Error('Invalid job ID');const result=analysis.get(id);if(!result)throw Error('Job not found');return result;}
   throw Error('Unsupported operation');
  },
  async post(route,body,{active=false}={}){
   if(!body||Array.isArray(body)||typeof body!=='object')throw Error('Invalid request');
   if(route==='/api/model-settings'){
    if(!modelSettings||task||noticeBusy)throw Error('Wait for the current analysis or delivery to finish');
    const result=modelSettings.update(body);audit('model-settings','updated');return result;
   }
   if(route==='/api/notice-settings'){
    if(active||noticeBusy)throw Error('Wait for the current inspection or delivery to finish');
    const result=settings.update(body);
    for(const cfg of settings.active())if(cfg.type===body.channel)store.noticeUpdate(cfg.id,store.newestEvent(),0,0,'ready');
    audit('notice-settings',body.channel);
    return result??settings.view();
   }
   if(route==='/api/notice-test'){
    if(body.confirm!==true)throw Error('Confirm test delivery first');requireChannel(body.channel);
    if(active||noticeBusy)throw Error('Notification operation is busy');
    if(Date.now()-lastTest<15000)throw Error('Wait 15 seconds before testing again');lastTest=Date.now();
    noticeBusy=true;try{await settings.send(body.channel,'SafeAPP notification connection test.',randomUUID());audit('notice-test',body.channel);return {sent:true};}finally{noticeBusy=false;}
   }
   if(route==='/api/analysis-policy'){
    if(typeof body.enabled!=='boolean'||!Array.isArray(body.channels)||body.channels.some(c=>!channels.includes(c)))throw Error('Invalid daily analysis settings');
    const chosen=[...new Set(body.channels)];
    if(body.enabled&&chosen.length){if(body.confirm!==true)throw Error('Confirm automatic delivery first');chosen.forEach(requireChannel);if(!settings.view().revision)throw Error('Save and re-confirm the notification settings first');}
    if(body.enabled&&currentModel().remote&&body.confirmModel!==true)throw Error('Confirm remote model analysis first');
    save({enabled:body.enabled,channels:chosen,revision:settings.view().revision??null,modelEndpoint:currentModel().endpoint});
    audit('analysis-policy',body.enabled?'enabled':'disabled');nextAuto=0;
    return view();
   }
   if(route==='/api/analysis-start'){
    if(task)throw Error('An analysis task is already running');
    if(typeof body.date!=='string'||!/^\d{4}-\d{2}-\d{2}$/.test(body.date))throw Error('Choose an archived report date');
    const report=store.report(body.date);if(!report?.rows?.length)throw Error('Archived report is unavailable or contains no targets');
    const job=analysis.start(report,{ids:body.ids,confirmRemote:body.confirmModel===true});
    if(job.status!=='complete')background(()=>analysis.resume(job.id));
    audit('analysis-start',job.id);return job;
   }
   if(route==='/api/analysis-resume'){
    if(!safeId(body.id)||!analysis.get(body.id))throw Error('Job not found');
    if(modelSettings&&analysis.get(body.id).endpoint!==currentModel().endpoint)throw Error('Restore the original model endpoint or create a new analysis task');
    if(currentModel().remote&&body.confirmModel!==true)throw Error('Confirm resume with remote model first');
    background(()=>analysis.resume(body.id));audit('analysis-resume',body.id);return {started:true};
   }
   if(route==='/api/analysis-send'){
    if(!safeId(body.id)||!analysis.get(body.id)||body.confirm!==true)throw Error('Confirm delivery first');
    const result=await delivery(body.id,body.channel,body.retryUncertain===true,body.factsOnly===true);
    audit('analysis-send',body.id+' / '+body.channel);return result;
   }
   throw Error('Unsupported operation');
  },
  async close(){closing=true;await analysis.close();if(task)await task;}
 };
}
