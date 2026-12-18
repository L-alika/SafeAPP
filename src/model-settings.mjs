import fs from 'node:fs';
import {randomUUID} from 'node:crypto';
import {platformProtection} from './settings.mjs';
export const DEFAULT_ENDPOINT='http://127.0.0.1:11434', MODEL='qwen3:4b';
const fail=message=>{throw Error(message);};
export function validateEndpoint(value){
 if(typeof value!=='string'||!value||value.length>512||/[\x00-\x20\x7f\\]/u.test(value))fail('Invalid Ollama endpoint');
 let u;try{u=new URL(value);}catch{fail('Invalid Ollama endpoint');}
 if(u.username||u.password||u.search||u.hash||u.pathname!=='/'||!/^https?:\/\/[^/?#]+\/?$/i.test(value)||value.includes('@'))fail('Use only an Ollama HTTP(S) origin, without credentials or path');
 if(value==='http://localhost:11434'||value==='http://localhost:11434/')return DEFAULT_ENDPOINT;
 if(u.origin===DEFAULT_ENDPOINT&&/^http:\/\/127\.0\.0\.1:11434\/?$/.test(value))return DEFAULT_ENDPOINT;
 if(u.protocol!=='https:')fail('Remote Ollama requires HTTPS');
 return u.origin;
}
function validateToken(token){
 if(typeof token!=='string'||token.length>2048||(!/^[!-~]*$/.test(token)))fail('Invalid model token');
 return token;
}
function validated(row){
 const endpoint=validateEndpoint(row.endpoint), token=validateToken(row.token);
 if(endpoint===DEFAULT_ENDPOINT&&token)fail('Local Ollama must not use a remote token');
 if(endpoint!==DEFAULT_ENDPOINT&&row.confirmed!==true)fail('Remote Ollama not confirmed');
 return {endpoint,token,confirmed:endpoint!==DEFAULT_ENDPOINT};
}
export function createModelSettings(file,{protection=platformProtection()}={}){
 if(!file)fail('Model settings path required');
 let state={endpoint:DEFAULT_ENDPOINT,token:'',confirmed:false},revision=null,broken=false,configured=false;
 if(fs.existsSync(file)){
  configured=true;
  try{
   if(!protection||fs.statSync(file).size>64*1024)throw Error();
   const envelope=JSON.parse(fs.readFileSync(file,'utf8'));
   if(envelope.version!==1||typeof envelope.cipher!=='string'||!/^[A-Za-z0-9+/=]+$/.test(envelope.cipher))throw Error();
   const decoded=JSON.parse(protection.open(Buffer.from(envelope.cipher,'base64')).toString('utf8'));
   if(decoded.kind!=='safeapp-model-settings-v1'||typeof decoded.revision!=='string'||!/^[a-f0-9-]{36}$/.test(decoded.revision))throw Error();
   state=validated(decoded);revision=decoded.revision;
  }catch{broken=true;}
 }
 function view(){return {endpoint:state.endpoint,model:MODEL,remote:state.endpoint!==DEFAULT_ENDPOINT,tokenSet:!!state.token,configured,revision,writable:!!protection&&!broken,error:broken?'Protected model settings cannot be opened':null};}
 function runtime(){if(broken)fail('Protected model settings cannot be opened');return {endpoint:state.endpoint,token:state.token,remote:state.endpoint!==DEFAULT_ENDPOINT};}
 function update(body){
  if(!protection||broken)fail('Secure model settings unavailable');
  if(!body||typeof body!=='object')fail('Invalid model settings');
  const endpoint=validateEndpoint(body.endpoint);
  if(endpoint!==DEFAULT_ENDPOINT&&body.confirmRemote!==true)fail('Confirm remote transmission before saving');
  let token=endpoint===state.endpoint?state.token:'';
  if(body.clearToken===true)token='';
  if(body.token!==undefined&&body.token!=='')token=validateToken(body.token);
  const next=validated({endpoint,token,confirmed:body.confirmRemote===true}),nextRevision=randomUUID();
  const cipher=protection.seal(Buffer.from(JSON.stringify({...next,revision:nextRevision,kind:'safeapp-model-settings-v1'}),'utf8'));
  const temp=file+'.'+randomUUID()+'.tmp';
  try{fs.writeFileSync(temp,JSON.stringify({version:1,cipher:cipher.toString('base64')})+'\n',{flag:'wx',mode:0o600});fs.renameSync(temp,file);}
  catch{fail('Could not save protected model settings');}
  finally{if(fs.existsSync(temp))fs.unlinkSync(temp);}
  state=next;revision=nextRevision;configured=true;return view();
 }
 return {view,update,runtime};
}
