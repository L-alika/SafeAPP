export function previousDay(at=new Date()){
 const end=new Date(at.getFullYear(),at.getMonth(),at.getDate());
 const start=new Date(at.getFullYear(),at.getMonth(),at.getDate()-1);
 const key=start.getFullYear()+'-'+String(start.getMonth()+1).padStart(2,'0')+'-'+String(start.getDate()).padStart(2,'0');
 return {key,from:start.getTime(),to:end.getTime(),hour:at.getHours()};
}
export function buildDaily(store,targets,window,generated=Date.now()){
 const rows=targets.map(t=>{
 const counts=store.countSamples(t.id,window.from,window.to);
 const checks=counts.reduce((n,c)=>n+c.count,0);
 const unavailable=store.incompleteSamples(t.id,window.from,window.to);
 const severity=Object.fromEntries(counts.map(c=>[c.status,c.count]));
 const status=!checks?'untested':unavailable===checks?'unknown':unavailable>0?'partial':severity.critical?'critical':severity.warning?'warning':'ok';
 return {id:t.id,name:t.name,group:t.group,owner:t.owner,checks,unavailable,status};
 });
 return {date:window.key,from:window.from,to:window.to,generated,rows};
}
export function maybeDaily(store,targets,at=new Date()){
 const w=previousDay(at);
 if(w.hour<8||store.report(w.key))return null;
 const report=buildDaily(store,targets.filter(t=>t.enabled!==false||store.countSamples(t.id,w.from,w.to).length>0),w,at.getTime());
 store.saveReport(report);return report;
}
