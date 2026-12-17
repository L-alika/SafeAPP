export const demoInput={port:8765,intervalSeconds:15,failuresToAlert:2,successesToRecover:2,targets:[
 {id:'edge-01',name:'核心应用节点',group:'生产应用',owner:'平台组',type:'local'},{id:'db-01',name:'数据库节点',group:'数据服务',owner:'数据组',type:'local'},{id:'api',name:'业务 API',group:'生产应用',owner:'平台组',type:'http',url:'https://example.invalid/health'},
 {id:'jobs',name:'任务服务',group:'后台任务',owner:'应用组',type:'http',url:'https://example.invalid/health'}
]};
export function demoProbe(target,step=0){
 const wave=Math.sin(step*0.64),failure=target.id==='jobs'&&step%39<23;
 if(target.type==='http'){
 const latency=failure?1020:Math.round(102+wave*36);const statusCode=failure?503:200;
 return {metrics:{latency,statusCode},checks:[{key:'availability',label:'HTTP 响应',status:failure?'critical':'ok',value:statusCode},{key:'latency',label:'请求延迟',status:failure?'warning':'ok',value:latency,unit:'ms'}]};}
 const cpu=Math.round(41+wave*12+(target.id==='db-01'?26:0)),memory=Math.round(53+wave*7+(target.id==='db-01'?11:0));const used=target.id==='db-01'?88:43;
 return {metrics:{cpu,memory,uptime:331201,disks:[{path:'/data',used,capacity:200e9,available:200e9*(100-used)/100}]},checks:[{key:'availability',label:'数据采集',status:'ok'},{key:'cpu',label:'CPU',status:'ok',value:cpu,unit:'%'},{key:'memory',label:'内存',status:'ok',value:memory,unit:'%'},{key:'disk',label:'磁盘最高使用率',status:used>=80?'warning':'ok',value:used,unit:'%'}]};
}
