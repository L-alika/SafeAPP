import test from 'node:test';
import assert from 'node:assert/strict';
import {renderReport,renderDigest,parseAdvice,renderAdvice} from '../src/report-template.mjs';
import {previousDay} from '../src/reports.mjs';
const report={date:'2026-01-15',timezone:'Asia/Shanghai',from:Date.UTC(2026,0,14,16),to:Date.UTC(2026,0,15,16),rows:[
 {id:'ok',name:'Regular',checks:2,unavailable:0,status:'ok',coverage:'complete',metrics:{cpuPeak:0}},
 {id:'none',name:'Not tested',checks:0,unavailable:0,status:'untested',coverage:'untested'},
 {id:'bad',name:'High risk',checks:3,unavailable:1,status:'critical',coverage:'partial',firstSampleAt:Date.UTC(2026,0,14,16,10),lastSampleAt:Date.UTC(2026,0,14,17),maxGapMs:3_600_000,completeSamples:2,validSamples:3,missingSamples:0,availabilityFailures:1,metrics:{cpuPeak:99,diskPeak:null}},
 {id:'lost',name:'Unknown',checks:2,unavailable:2,status:'unknown',coverage:'unknown'}
]};
test('enterprise archive renders independent risk and coverage, correct timezone and explicit absent observations',()=>{
 const t=renderReport(report);
 assert.equal(t.version,2);assert.match(t.period,/2026-01-15 00:00:00/);assert.match(t.period,/Asia\/Shanghai/);
 assert.deepEqual(t.counts,{total:4,critical:1,warning:0,ok:1,unknown:1,partial:0,untested:1});
 assert.deepEqual(t.coverage,{complete:1,partial:1,unknown:1,untested:1,assetsWithGaps:2,samples:7,incompleteSamples:3});
 assert.deepEqual(t.rows.map(r=>r.id),['bad','lost','none','ok']);assert.equal(t.risks.length,3);
 assert.match(t.rows[0].metrics,/CPU \u5cf0\u503c 99%/);assert.match(t.rows[0].metrics,/\u78c1\u76d8\u5cf0\u503c \u672a\u91c7\u96c6\/\u672a\u8bb0\u5f55/);
 assert.match(t.rows[0].observation,/\u8fde\u63a5\u5931\u8d25 1/);assert.match(t.rows[0].observation,/1\u65f60\u52060\u79d2/);
 assert.match(t.rows[3].metrics,/CPU \u5cf0\u503c 0%/);
 const old=renderReport({...report,timezone:undefined,rows:[{id:'old',checks:2,unavailable:2,status:'critical'}]});assert.match(old.period,/UTC/);assert.match(old.period,/\u65e7\u5f52\u6863/);
 assert.match(old.rows[0].observation,/\u8fde\u63a5\u5931\u8d25 \u672a\u8bb0\u5f55/);assert.equal(old.coverage.assetsWithGaps,1);
 assert.equal(typeof previousDay(new Date()).timezone,'string');
 const digest=renderDigest(report,{factsOnly:false,advice:'\u5efa\u8bae'.repeat(5000),jobId:'id'});
 assert(digest.length<=4000&&Buffer.byteLength(digest)<=16000);assert.match(digest,/\u5efa\u8bae\u7701\u7565/);
});
test('model advice only accepts fixed asset IDs and evidence-appropriate action codes',()=>{
 const rows=report.rows.slice(0,2);
 const valid={suggestions:[{assetId:'ok',actions:['continue_monitoring']},{assetId:'none',actions:['review_sampling']}]};
 const parsed=parseAdvice(JSON.stringify(valid),rows);assert.equal(parsed.version,2);assert.match(renderAdvice([parsed]),/ok/);
 for(const bad of [
  {suggestions:[{assetId:'ok',actions:['review_risk']},{assetId:'none',actions:['review_sampling']}]},
  {suggestions:[{assetId:'ok',actions:['continue_monitoring']},{assetId:'unknown',actions:['confirm_status']}]},
  {suggestions:[{assetId:'ok',actions:['continue_monitoring']},{assetId:'ok',actions:['confirm_status']}]},
  {suggestions:[{assetId:'ok',actions:['continue_monitoring'],status:'critical'},{assetId:'none',actions:['review_sampling']}]},
  {suggestions:[{assetId:'ok',actions:['invented reason']},{assetId:'none',actions:['review_sampling']}]}
 ])assert.throws(()=>parseAdvice(JSON.stringify(bad),rows));
});
