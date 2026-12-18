export const TEMPLATE_VERSION=2;
const labels={critical:'\u4e25\u91cd',warning:'\u9884\u8b66',ok:'\u6b63\u5e38',unknown:'\u672a\u77e5',partial:'\u672a\u68c0\u5168',untested:'\u672a\u5de1\u68c0'};
const coverageLabels={complete:'\u91c7\u6837\u65e0\u5df2\u77e5\u7f3a\u9879',partial:'\u5b58\u5728\u91c7\u6837\u7f3a\u9879',unknown:'\u91c7\u6837\u672a\u77e5/\u5168\u5931\u8d25',untested:'\u672a\u5de1\u68c0'};
const order=['critical','warning','unknown','partial','untested','ok'];
const clean=(v,n=100)=>String(v??'').replace(/[\x00-\x1f\x7f]/g,' ').slice(0,n);
const number=v=>typeof v==='number'&&Number.isFinite(v)&&v>=0?v:null;
const fmt=v=>number(v)===null?'\u672a\u8bb0\u5f55':String(Math.round(v*10)/10);
const count=v=>Number.isSafeInteger(v)&&v>=0?v:null;
const actionLabels={
 confirm_status:'\u590d\u6838\u8be5\u8d44\u4ea7\u771f\u5b9e\u8fd0\u884c\u72b6\u6001\u4e0e\u5df2\u5f52\u6863\u5de1\u68c0\u8bc1\u636e',
 review_risk:'\u4f18\u5148\u6838\u5bf9\u5df2\u8bb0\u5f55\u544a\u8b66\u53ca\u5176\u5f71\u54cd\u8303\u56f4',
 verify_connection:'\u68c0\u67e5\u5df2\u6279\u51c6\u7684\u91c7\u96c6\u7aef\u70b9\u3001\u8ba4\u8bc1\u548c\u7f51\u7edc\u8fde\u901a\u6027',
 review_sampling:'\u6838\u67e5\u91c7\u6837\u7f3a\u53e3\u3001\u5de1\u68c0\u8ba1\u5212\u548c\u91c7\u96c6\u670d\u52a1\u72b6\u6001',
 review_resources:'\u7ed3\u5408\u5bb9\u91cf\u4e0e\u4e1a\u52a1\u8d1f\u8f7d\u590d\u6838\u5df2\u91c7\u96c6\u8d44\u6e90\u5cf0\u503c',
 continue_monitoring:'\u7ee7\u7eed\u89c2\u5bdf\u8d8b\u52bf\uff0c\u4e0d\u4ee5\u5355\u6b21\u6b63\u5e38\u8bc1\u660e\u6301\u7eed\u6b63\u5e38'
};
export function allowedActions(row){
 const c=coverageKey(row), result=['confirm_status'];
 if(['critical','warning'].includes(row.status))result.push('review_risk');
 if(number(row.availabilityFailures)>0||c==='unknown')result.push('verify_connection');
 if(c!=='complete'||number(row.unavailable)>0)result.push('review_sampling');
 if(Object.values(row.metrics??{}).some(v=>number(v)!==null))result.push('review_resources');
 if(row.status==='ok'&&c==='complete')result.push('continue_monitoring');
 return result;
}
const displayAction=code=>actionLabels[code]??'\u590d\u6838\u5de1\u68c0\u8bc1\u636e';
function coverageKey(r){
 if(Object.hasOwn(coverageLabels,r.coverage))return r.coverage;
 if(!r.checks)return 'untested';
 if(r.unavailable===r.checks)return 'unknown';
 if(r.unavailable>0)return 'partial';
 return 'complete';
}
const statusKey=r=>Object.hasOwn(labels,r.status)?r.status:'unknown';
function zoneFor(report){
 if(typeof report.timezone==='string'&&report.timezone.length<80){try{new Intl.DateTimeFormat('en',{timeZone:report.timezone}).format();return {zone:report.timezone,unknown:false};}catch{}}
 return {zone:'UTC',unknown:true};
}
function time(v,zone){
 if(number(v)===null||!Number.isFinite(new Date(v).getTime()))return '\u672a\u8bb0\u5f55';
 return new Intl.DateTimeFormat('sv-SE',{timeZone:zone,year:'numeric',month:'2-digit',day:'2-digit',hour:'2-digit',minute:'2-digit',second:'2-digit',hourCycle:'h23'}).format(v);
}
function gap(v){if(number(v)===null)return '\u672a\u8bb0\u5f55';const s=Math.floor(v/1000);return Math.floor(s/3600)+'\u65f6'+Math.floor(s/60)%60+'\u5206'+s%60+'\u79d2';}
function metric(v,unit){return number(v)===null?'\u672a\u91c7\u96c6/\u672a\u8bb0\u5f55':fmt(v)+unit;}
function rowView(row,zone){
 const c=coverageKey(row),status=statusKey(row),m=row.metrics??{};
 const observation='\u91c7\u6837 '+fmt(row.checks)+' \u6b21\uff0c\u7f3a\u9879 '+fmt(row.unavailable)+' \u6b21\uff1b\u6709\u6548 '+fmt(row.validSamples)+' \u6b21\uff0c\u5b8c\u6574 '+fmt(row.completeSamples)+' \u6b21\uff0c\u7f3a\u5931 '+fmt(row.missingSamples)+' \u6b21\uff1b\u8fde\u63a5\u5931\u8d25 '+fmt(row.availabilityFailures)+' \u6b21\uff1b\u9996/\u672b\u91c7\u6837 '+time(row.firstSampleAt,zone)+' / '+time(row.lastSampleAt,zone)+'\uff1b\u6700\u957f\u95f4\u9694\uff08\u542b\u5468\u671f\u8fb9\u754c\uff09 '+gap(row.maxGapMs);
 const metrics='CPU \u5cf0\u503c '+metric(m.cpuPeak,'%')+'\uff5c\u5185\u5b58\u5cf0\u503c '+metric(m.memoryPeak,'%')+'\uff5c\u78c1\u76d8\u5cf0\u503c '+metric(m.diskPeak,'%')+'\uff5c\u54cd\u5e94\u8017\u65f6\u5cf0\u503c '+metric(m.latencyPeak,' ms');
 const steps=allowedActions(row).filter(x=>x!=='confirm_status');
 return {id:clean(row.id,48),name:clean(row.name),group:clean(row.group),owner:clean(row.owner),status,coverage:c,statusLabel:labels[status],coverageLabel:coverageLabels[c],observation,metrics,nextStep:(steps.length?steps:['confirm_status']).map(displayAction).join('\uff1b'),checks:count(row.checks),unavailable:count(row.unavailable)};
}
const line=r=>r.id+' '+r.name+'\uff5c'+r.statusLabel+' / '+r.coverageLabel+'\uff5c'+r.observation+'\uff5c'+r.metrics+'\uff5c\u5efa\u8bae\uff1a'+r.nextStep;
export function renderReport(report){
 const raw=Array.isArray(report?.rows)?report.rows:[],{zone,unknown}=zoneFor(report??{});
 const rows=raw.map(r=>rowView(r,zone)).sort((a,b)=>order.indexOf(a.status)-order.indexOf(b.status)||Number(b.unavailable??0)-Number(a.unavailable??0)||a.id.localeCompare(b.id));
 const counts={total:rows.length,critical:0,warning:0,ok:0,unknown:0,partial:0,untested:0};
 const coverage={complete:0,partial:0,unknown:0,untested:0,assetsWithGaps:0,samples:0,incompleteSamples:0};
 for(const r of rows){counts[r.status]++;coverage[r.coverage]++;if((r.unavailable??0)>0)coverage.assetsWithGaps++;coverage.samples+=r.checks??0;coverage.incompleteSamples+=r.unavailable??0;}
 const risks=rows.filter(r=>r.status!=='ok'||r.coverage!=='complete'||(r.unavailable??0)>0);
 const title='SafeAPP \u4f01\u4e1a\u670d\u52a1\u5668\u5de1\u68c0\u65e5\u62a5\uff5c'+clean(report?.date,10);
 const period=time(report?.from,zone)+' \u81f3 '+time(report?.to,zone)+'\uff08\u53f3\u7aef\u4e0d\u542b\uff0c\u65f6\u533a '+zone+(unknown?'\uff1b\u65e7\u5f52\u6863\u672a\u8bb0\u5f55\u539f\u65f6\u533a\uff0c\u6309 UTC \u5c55\u793a':'')+'\uff09';
 const scope='\u56fa\u5b9a\u5f52\u6863\u8d44\u4ea7 '+rows.length+' \u53f0\uff1b\u53ea\u7edf\u8ba1\u6b64\u5f52\u6863\u5468\u671f\u4e0e\u8303\u56f4\uff0c\u4e0d\u542b\u672a\u7eb3\u5165\u8d44\u4ea7\uff1b\u6700\u957f\u95f4\u9694/\u7f3a\u9879\u53cd\u6620\u53ef\u7528\u8bb0\u5f55\uff0c\u4e0d\u63a8\u7b97\u672a\u914d\u7f6e\u7684\u9884\u671f\u91c7\u6837\u6b21\u6570\u3002';
 const summary='\u98ce\u9669\uff1a\u4e25\u91cd '+counts.critical+' \u53f0\u3001\u9884\u8b66 '+counts.warning+' \u53f0\u3001\u6b63\u5e38 '+counts.ok+' \u53f0\u3001\u672a\u77e5 '+counts.unknown+' \u53f0\u3001\u672a\u68c0\u5168 '+counts.partial+' \u53f0\u3001\u672a\u5de1\u68c0 '+counts.untested+' \u53f0\u3002';
 const integrity='\u72ec\u7acb\u91c7\u6837\u53e3\u5f84\uff1a\u65e0\u5df2\u77e5\u7f3a\u9879 '+coverage.complete+' \u53f0\u3001\u90e8\u5206\u7f3a\u9879 '+coverage.partial+' \u53f0\u3001\u91c7\u6837\u672a\u77e5/\u5168\u5931\u8d25 '+coverage.unknown+' \u53f0\u3001\u672a\u5de1\u68c0 '+coverage.untested+' \u53f0\uff1b\u7f3a\u9879\u8d44\u4ea7 '+coverage.assetsWithGaps+' \u53f0\uff1b\u5b9e\u6536\u91c7\u6837 '+coverage.samples+' \u6b21\uff0c\u5176\u4e2d\u7f3a\u9879 '+coverage.incompleteSamples+' \u6b21\u3002';
 const nextSteps=[];
 if(counts.critical)nextSteps.push('\u4f18\u5148\u590d\u6838\u4e25\u91cd\u8d44\u4ea7\u544a\u8b66\u53ca\u4e1a\u52a1\u5f71\u54cd\u3002');
 if(counts.warning)nextSteps.push('\u590d\u6838\u9884\u8b66\u8d44\u4ea7\u6307\u6807\u4e0e\u5bb9\u91cf\u8d8b\u52bf\u3002');
 if(counts.unknown||coverage.partial||coverage.unknown||coverage.untested||coverage.assetsWithGaps)nextSteps.push('\u6392\u67e5\u91c7\u6837\u7f3a\u53e3\u548c\u672a\u5de1\u68c0\u8d44\u4ea7\uff0c\u4e0d\u80fd\u6309\u6b63\u5e38\u7ed3\u8bba\u5904\u7406\u3002');
 if(!risks.length)nextSteps.push('\u672a\u8bb0\u5f55\u4e25\u91cd/\u9884\u8b66\u6216\u5df2\u77e5\u91c7\u6837\u7f3a\u9879\uff1b\u6301\u7eed\u89c2\u5bdf\uff0c\u4e0d\u4ee3\u8868\u5468\u671f\u5185\u6bcf\u4e00\u65f6\u523b\u6b63\u5e38\u3002');
 if(!rows.length)nextSteps.splice(0,nextSteps.length,'\u5f52\u6863\u8303\u56f4\u4e3a\u7a7a\uff0c\u4e0d\u80fd\u5224\u65ad\u8fd0\u884c\u72b6\u6001\u3002');
 const riskTitle='\u3010\u4f18\u5148\u5173\u6ce8\u3011'+risks.length+' \u53f0';
 const header=[title,'\u5468\u671f\uff1a'+period,'\u8303\u56f4\uff1a'+scope,'\u3010\u6838\u5fc3\u7edf\u8ba1\u3011',summary,integrity];
 const text=[...header,riskTitle,...(risks.length?risks.map(r=>r.id+' '+r.name+'\uff5c'+r.statusLabel+' / '+r.coverageLabel+'\uff5c'+r.nextStep):['\u65e0\u5df2\u8bb0\u5f55\u98ce\u9669\u6761\u76ee\uff08\u4e0d\u4ee3\u8868\u6240\u6709\u8d44\u4ea7\u5747\u6b63\u5e38\uff09']),'\u3010\u9010\u8d44\u4ea7\u89c2\u5bdf\u3011',...rows.map(line),'\u3010\u5efa\u8bae\u590d\u6838\u9879\uff08\u89c4\u5219\u751f\u6210\uff09\u3011',...nextSteps,'\u8bf4\u660e\uff1a\u4ee5\u4e0a\u4e3a\u5f52\u6863\u4e8b\u5b9e\u4e0e\u786e\u5b9a\u6027\u590d\u6838\u5efa\u8bae\uff1b\u4e0d\u5b58\u5728 AI \u544a\u8b66\u5224\u5b9a\u3002'].join('\n');
 return {version:TEMPLATE_VERSION,title,period,scope,counts,coverage,risks,rows,nextSteps,text,header,riskTitle};
}
export function renderDigest(report,{advice='',factsOnly=true,jobId}={}){
 const r=renderReport(report);const cap=3900,bytes=15700;
 let text=[...r.header,r.riskTitle,'\u3010\u9010\u8d44\u4ea7\u660e\u7ec6\uff08\u6309\u98ce\u9669\u6392\u5e8f\uff09\u3011'].join('\n'),shown=0;
 const detailBudget=factsOnly?3000:2550;
 for(const row of r.rows){const candidate=text+'\n'+line(row);if(candidate.length>detailBudget||Buffer.byteLength(candidate)>10200)break;text=candidate;shown++;}
 if(shown<r.rows.length)text+='\n\u3010\u660e\u7ec6\u7701\u7565\u3011'+(r.rows.length-shown)+' \u53f0\uff1b\u6309\u4e25\u91cd/\u9884\u8b66\u53ca\u91c7\u6837\u7f3a\u9879\u4f18\u5148\u5c55\u793a\u3002\u5b8c\u6574\u5f52\u6863\u8bf7\u5728 SafeAPP \u67e5\u770b'+(jobId?'\uff08\u4efb\u52a1 '+clean(jobId,48)+'\uff09':'')+'\u3002';
 text+='\n\u3010\u5efa\u8bae\u590d\u6838\u9879\uff08\u89c4\u5219\u751f\u6210\uff09\u3011\n'+r.nextSteps.join('\n');
 if(factsOnly)return text+'\n\u3010AI \u5efa\u8bae\u3011\u672a\u9644\u52a0 AI \u5efa\u8bae\uff1b\u4e0a\u8ff0\u4e3a\u89c4\u5219\u4e8b\u5b9e\u53ca\u590d\u6838\u5efa\u8bae\u3002';
 const prefix='\n\u3010AI \u5efa\u8bae\uff5c\u4ec5\u4f9b\u53c2\u8003\uff0c\u4e0d\u6539\u53d8\u544a\u8b66\u3011\n';
 const suffix='\n\u3010AI \u5efa\u8bae\u7701\u7565\u3011\u5b8c\u6574\u5efa\u8bae\u8bf7\u5728 SafeAPP \u67e5\u770b\u3002';
 const whole=String(advice??'');let part=whole.slice(0,Math.max(0,cap-(text+prefix+suffix).length));
 while(Buffer.byteLength(text+prefix+part+suffix)>bytes&&part.length)part=part.slice(0,-100);
 // Avoid a UTF-16 surrogate cut at the boundary.
 part=part.replace(/[\uD800-\uDBFF]$/,'');
 return text+prefix+(part||'\u672a\u63d0\u4f9b\u5408\u89c4\u5efa\u8bae\u3002')+(part.length<whole.length?suffix:'');
}
export function renderAdvice(parts){
 const lines=[];
 for(const part of parts){
  if(typeof part==='string'){lines.push('[\u65e7\u7248\u672a\u7ed3\u6784\u6821\u9a8c\uff0c\u5efa\u8bae\u4ec5\u4f9b\u53c2\u8003]\n'+part.slice(0,4000));continue;}
  if(part?.version===TEMPLATE_VERSION&&Array.isArray(part.items))for(const item of part.items){
   lines.push(clean(item.assetId,48)+'\uff1a'+item.actions.map(displayAction).join('\uff1b')+'\u3002');
  }
 }
 return lines.join('\n');
}
export function parseAdvice(response,rows){
 if(typeof response!=='string'||response.length>12000)throw Error('Invalid model advice');
 let data;try{data=JSON.parse(response);}catch{throw Error('Invalid model JSON');}
 if(!data||Object.keys(data).length!==1||!Array.isArray(data.suggestions)||data.suggestions.length!==rows.length)throw Error('Invalid model suggestion scope');
 const seen=new Set(),lookup=new Map(rows.map(r=>[r.id,r]));
 for(const item of data.suggestions){
  if(!item||Object.keys(item).length!==2||typeof item.assetId!=='string'||seen.has(item.assetId)||!lookup.has(item.assetId)||!Array.isArray(item.actions)||item.actions.length<1||item.actions.length>2||new Set(item.actions).size!==item.actions.length)throw Error('Invalid model asset or actions');
  if(item.actions.some(code=>typeof code!=='string'||!allowedActions(lookup.get(item.assetId)).includes(code)))throw Error('Invalid model action for archived facts');
  seen.add(item.assetId);
 }
 return {version:TEMPLATE_VERSION,items:data.suggestions.map(item=>({assetId:item.assetId,actions:item.actions}))};
}
export function adviceSchema(rows){
 return {type:'object',additionalProperties:false,required:['suggestions'],properties:{suggestions:{type:'array',minItems:rows.length,maxItems:rows.length,items:{type:'object',additionalProperties:false,required:['assetId','actions'],properties:{assetId:{type:'string',enum:rows.map(r=>r.id)},actions:{type:'array',minItems:1,maxItems:2,uniqueItems:true,items:{type:'string',enum:Object.keys(actionLabels)}}}}}}};
}
