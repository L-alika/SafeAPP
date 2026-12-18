export function previousDay(at=new Date()){
 const end=new Date(at.getFullYear(),at.getMonth(),at.getDate());
 const start=new Date(at.getFullYear(),at.getMonth(),at.getDate()-1);
 const key=start.getFullYear()+'-'+String(start.getMonth()+1).padStart(2,'0')+'-'+String(start.getDate()).padStart(2,'0');
 return {key,from:start.getTime(),to:end.getTime(),hour:at.getHours(),timezone:Intl.DateTimeFormat().resolvedOptions().timeZone??null};
}
export function buildDaily(store,targets,window,generated=Date.now()){
 const rows=targets.map(t=>{
 const {checks,missing,unavailable,finding,firstSampleAt,lastSampleAt,cpuPeak,memoryPeak,diskPeak,latencyPeak,availabilityFailures}=store.dailyCoverage(t.id,window.from,window.to);
 const coverage=!checks?'untested':missing===checks?'unknown':unavailable>0?'partial':'complete';
 const status=finding===2?'critical':finding===1?'warning':coverage==='complete'?'ok':coverage;
 return {id:t.id,name:t.name,group:t.group,owner:t.owner,checks,unavailable,status,coverage,
   firstSampleAt,lastSampleAt,maxGapMs:store.maxSampleGap(t.id,window.from,window.to),
   validSamples:checks-missing,completeSamples:checks-unavailable,missingSamples:missing,availabilityFailures,
   metrics:{cpuPeak,memoryPeak,diskPeak,latencyPeak}};
 });
 return {date:window.key,from:window.from,to:window.to,timezone:window.timezone??null,generated,rows};
}
export function maybeDaily(store,targets,at=new Date()){
 const w=previousDay(at);
 if(w.hour<8||store.report(w.key))return null;
 const report=buildDaily(store,targets.filter(t=>t.enabled!==false||store.countSamples(t.id,w.from,w.to).length>0),w,at.getTime());
 store.saveReport(report);return report;
}
