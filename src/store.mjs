import {DatabaseSync} from 'node:sqlite';
import {overall} from './probes.mjs';
export const severity={ok:0,warning:1,critical:2};
export function next(prior,status,failures,recover){
 const old=prior??{level:'ok',candidate:'ok',streak:0};const candidate=status;const streak=status===old.level?0:(status===old.candidate?old.streak+1:1);
 const need=severity[status]>severity[old.level]?failures:recover;
 const level=streak>=need?status:old.level;
 return {level,candidate,streak:level===old.level?streak:0,change:level!==old.level};
}
export function createStore(path){
 const db=new DatabaseSync(path);
 db.exec(`PRAGMA journal_mode=WAL; PRAGMA busy_timeout=4000;
 CREATE TABLE IF NOT EXISTS samples(id INTEGER PRIMARY KEY,ts INTEGER NOT NULL,target TEXT NOT NULL,status TEXT NOT NULL,payload TEXT NOT NULL);
 CREATE INDEX IF NOT EXISTS samples_target_time ON samples(target,ts DESC,id DESC);
 CREATE INDEX IF NOT EXISTS samples_time ON samples(ts);
 CREATE TABLE IF NOT EXISTS states(target TEXT NOT NULL, kind TEXT NOT NULL,level TEXT NOT NULL,candidate TEXT NOT NULL,streak INTEGER NOT NULL,updated INTEGER NOT NULL,label TEXT NOT NULL,PRIMARY KEY(target,kind));
 CREATE TABLE IF NOT EXISTS events(id INTEGER PRIMARY KEY AUTOINCREMENT,ts INTEGER NOT NULL,target TEXT NOT NULL,kind TEXT NOT NULL,label TEXT NOT NULL,previous TEXT NOT NULL,status TEXT NOT NULL,value REAL,unit TEXT);
 CREATE INDEX IF NOT EXISTS events_time ON events(ts);
 CREATE TABLE IF NOT EXISTS incident_ack(event INTEGER PRIMARY KEY,ts INTEGER NOT NULL,note TEXT NOT NULL);
 CREATE TABLE IF NOT EXISTS notice_state(id TEXT PRIMARY KEY,cursor INTEGER NOT NULL,next INTEGER NOT NULL,failures INTEGER NOT NULL,status TEXT NOT NULL);
 CREATE TABLE IF NOT EXISTS daily_reports(day TEXT PRIMARY KEY,payload TEXT NOT NULL);
 CREATE TABLE IF NOT EXISTS activity_log(id INTEGER PRIMARY KEY,ts INTEGER NOT NULL,action TEXT NOT NULL,detail TEXT NOT NULL);`);
 const add=db.prepare('INSERT INTO samples(ts,target,status,payload) VALUES(?,?,?,?)');
 const state=db.prepare('SELECT level,candidate,streak,updated FROM states WHERE target=? AND kind=?');
 const save=db.prepare('INSERT INTO states(target,kind,level,candidate,streak,updated,label) VALUES(?,?,?,?,?,?,?) ON CONFLICT(target,kind) DO UPDATE SET level=excluded.level,candidate=excluded.candidate,streak=excluded.streak,updated=excluded.updated,label=excluded.label');
 const event=db.prepare('INSERT INTO events(id,ts,target,kind,label,previous,status,value,unit) VALUES((SELECT max((SELECT coalesce(max(id),0) FROM events),(SELECT coalesce(max(cursor),0) FROM notice_state))+1),?,?,?,?,?,?,?,?)');
 const latest=db.prepare('SELECT ts,status,payload FROM samples WHERE target=? ORDER BY ts DESC,id DESC LIMIT 1');
 const alerts=db.prepare("SELECT kind,label,level,updated FROM states WHERE target=? AND level!='ok' ORDER BY CASE level WHEN 'critical' THEN 0 ELSE 1 END, kind");
 const history=db.prepare('SELECT ts,status,payload FROM samples WHERE target=? ORDER BY ts DESC,id DESC LIMIT ?');
 const activeJoin=" e.id=(SELECT max(x.id) FROM events x WHERE x.target=e.target AND x.kind=e.kind) AND e.status!='ok' AND EXISTS(SELECT 1 FROM states s WHERE s.target=e.target AND s.kind=e.kind AND s.level=e.status)";
 const fields='e.id,e.ts,e.target,e.kind,e.label,e.previous,e.status,e.value,e.unit,a.ts AS ackTime,a.note AS ackNote';
 const lastEvents=db.prepare('SELECT '+fields+' FROM events e LEFT JOIN incident_ack a ON a.event=e.id ORDER BY e.ts DESC,e.id DESC LIMIT ?');
 const openEvents=db.prepare('SELECT '+fields+' FROM events e LEFT JOIN incident_ack a ON a.event=e.id WHERE '+activeJoin+" ORDER BY CASE e.status WHEN 'critical' THEN 0 ELSE 1 END, e.ts DESC LIMIT ?");
 const incident=db.prepare('SELECT e.target,e.kind FROM events e WHERE e.id=? AND '+activeJoin);
 const cutoff=db.prepare('DELETE FROM samples WHERE ts<?');
 const eventCutoff=db.prepare('DELETE FROM events AS e WHERE e.ts<? AND NOT ('+activeJoin+')');
 const orphanAcks=db.prepare('DELETE FROM incident_ack WHERE NOT EXISTS(SELECT 1 FROM events WHERE events.id=incident_ack.event)');
 const unpack=row=>row?{ts:row.ts,status:row.status,...JSON.parse(row.payload)}:null;
 return {
  add(ts,target,data,opts){
   db.exec('BEGIN IMMEDIATE');
   try{
    add.run(ts,target,overall(data.checks),JSON.stringify(data));
    const measured=new Set(data.checks.map(c=>c.key));
    // Missing observations never confirm recovery or continue a pending streak.
    for(const row of db.prepare('SELECT kind,label,level,updated FROM states WHERE target=?').all(target)){
      if(!measured.has(row.kind))save.run(target,row.kind,row.level,row.level,0,row.updated,row.label);
    }
    for(const c of data.checks){
     let before=state.get(target,c.key);
     // Reset pending streaks across a stale gap, without closing an active incident.
     if(before&&opts.intervalSeconds&&ts-before.updated>Math.max(90,opts.intervalSeconds*3)*1000)
       before={...before,candidate:before.level,streak:0};
     // A measured disk may confirm worsening even when another disk is unreadable,
     // but it cannot confirm that the fleet of disks has recovered or improved.
     if(c.coverage==='partial'&&severity[c.status]<severity[before?.level??'ok']){
       save.run(target,c.key,before.level,before.level,0,before.updated,c.label);continue;
     }
     if(c.coverage==='partial'&&c.status===before?.level){
       save.run(target,c.key,before.level,before.level,0,before.updated,c.label);continue;
     }
     const n=next(before,c.status,opts.failuresToAlert,opts.successesToRecover);
     save.run(target,c.key,n.level,n.candidate,n.streak,ts,c.label);
     if(n.change)event.run(ts,target,c.key,c.label,before?.level??'ok',n.level,c.value??null,c.unit??null);
    }
    db.exec('COMMIT');
   }catch(e){db.exec('ROLLBACK');throw e;}
  },
  prune(at,days){const limit=at-days*86400000;cutoff.run(limit);eventCutoff.run(limit);orphanAcks.run();},
  latest:id=>unpack(latest.get(id)),
  alerts:id=>alerts.all(id),
  history:(id,count)=>history.all(id,count).map(unpack).reverse(),
  events:count=>lastEvents.all(count),
  openEvents:count=>openEvents.all(count),
  isOpen:id=>incident.get(id),
  acknowledge:(id,note)=>db.prepare('INSERT INTO incident_ack(event,ts,note) VALUES(?,?,?) ON CONFLICT(event) DO UPDATE SET ts=excluded.ts,note=excluded.note').run(id,Date.now(),note),
  countSamples:(id,from,to)=>db.prepare('SELECT status,count(*) AS count FROM samples WHERE target=? AND ts>=? AND ts<? GROUP BY status').all(id,from,to),
  dailyCoverage:(id,from,to)=>db.prepare(`
   SELECT count(*) AS checks,min(ts) AS firstSampleAt,max(ts) AS lastSampleAt,
    max(json_extract(payload,'$.metrics.cpu')) AS cpuPeak,
    max(json_extract(payload,'$.metrics.memory')) AS memoryPeak,
    max(json_extract(payload,'$.metrics.latency')) AS latencyPeak,
    max((SELECT max(json_extract(value,'$.used')) FROM json_each(samples.payload,'$.metrics.disks') WHERE coalesce(json_extract(value,'$.unavailable'),0)=0)) AS diskPeak,
    count(*) FILTER (WHERE EXISTS(
      SELECT 1 FROM json_each(samples.payload,'$.checks') WHERE json_extract(value,'$.key')='availability' AND json_extract(value,'$.status')='critical'
    )) AS availabilityFailures,
    count(*) FILTER (WHERE json_extract(payload,'$.metrics')='{}') AS missing,
    count(*) FILTER (WHERE json_extract(payload,'$.metrics')='{}' OR EXISTS(
    SELECT 1 FROM json_each(samples.payload,'$.metrics.disks') WHERE json_extract(value,'$.unavailable')=1
   )) AS unavailable, max(CASE WHEN json_extract(payload,'$.metrics')<>'{}' THEN
    (SELECT max(CASE json_extract(value,'$.status') WHEN 'critical' THEN 2 WHEN 'warning' THEN 1 ELSE 0 END)
     FROM json_each(samples.payload,'$.checks') WHERE json_extract(value,'$.key')<>'disk_availability')
   END) AS finding FROM samples WHERE target=? AND ts>=? AND ts<?
  `).get(id,from,to),
  maxSampleGap:(id,from,to)=>db.prepare(`
    SELECT max(gap) AS gap FROM (
      SELECT ts-lag(ts,1,?) OVER (ORDER BY ts,id) AS gap FROM samples WHERE target=? AND ts>=? AND ts<?
      UNION ALL SELECT ?-coalesce(max(ts),?) FROM samples WHERE target=? AND ts>=? AND ts<?
    )
  `).get(from,id,from,to,to,from,id,from,to).gap,
  report:day=>{const r=db.prepare('SELECT payload FROM daily_reports WHERE day=?').get(day);return r?JSON.parse(r.payload):null;},
  reports:()=>db.prepare('SELECT day FROM daily_reports ORDER BY day DESC LIMIT 90').all().map(r=>r.day),
  saveReport:r=>db.prepare('INSERT OR IGNORE INTO daily_reports(day,payload) VALUES(?,?)').run(r.date,JSON.stringify(r)),
  log:(action,detail)=>db.prepare('INSERT INTO activity_log(ts,action,detail) VALUES(?,?,?)').run(Date.now(),action,detail),
  logs:()=>db.prepare('SELECT ts,action,detail FROM activity_log ORDER BY id DESC LIMIT 100').all(),
  newestEvent:()=>db.prepare('SELECT coalesce(max(id),0) AS id FROM events').get().id,
  noticeEvents:(cursor,limit)=>db.prepare('SELECT id,ts,target,label,status FROM events WHERE id>? ORDER BY id LIMIT ?').all(cursor,limit),
  noticeState:id=>db.prepare('SELECT cursor,next,failures,status FROM notice_state WHERE id=?').get(id),
  noticeUpdate:(id,cursor,next,failures,status)=>db.prepare('INSERT INTO notice_state VALUES(?,?,?,?,?) ON CONFLICT(id) DO UPDATE SET cursor=excluded.cursor,next=excluded.next,failures=excluded.failures,status=excluded.status').run(id,cursor,next,failures,status),
  close:()=>db.close()
 };
}
