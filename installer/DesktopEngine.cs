using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

sealed class DesktopEngine : IDisposable {
 readonly string directory, workspace;
 readonly HttpClient client;
 readonly JavaScriptSerializer serializer=new JavaScriptSerializer{MaxJsonLength=4000000,RecursionLimit=50};
 Process process;
 string root, key;
 static bool Alive(Process child){try{return child!=null&&!child.HasExited;}catch(InvalidOperationException){return false;}}
 public bool Running {get {return root!=null&&Alive(process);}}
 public DesktopEngine(string app,string work){
  directory=app;workspace=work;
  client=new HttpClient(new HttpClientHandler{UseProxy=false,AllowAutoRedirect=false,UseCookies=false});
  client.Timeout=TimeSpan.FromSeconds(20);
 }
 public async Task Start(){
  if(process!=null)await Stop();
  var listener=new TcpListener(IPAddress.Loopback,0);listener.Start();int port=((IPEndPoint)listener.LocalEndpoint).Port;listener.Stop();
  byte[] bytes=new byte[24];using(var rng=RandomNumberGenerator.Create())rng.GetBytes(bytes);
  string marker=BitConverter.ToString(bytes).Replace("-","").ToLowerInvariant();
  var prepared=new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
  string error=null;
  var start=new ProcessStartInfo(Path.Combine(directory,"node.exe"),"\""+Path.Combine(directory,"src","main.mjs")+"\""){
   WorkingDirectory=workspace,UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true,StandardOutputEncoding=Encoding.UTF8,StandardErrorEncoding=Encoding.UTF8
  };
  start.EnvironmentVariables.Remove("NODE_OPTIONS");start.EnvironmentVariables.Remove("NODE_PATH");start.EnvironmentVariables.Remove("NODE_TLS_REJECT_UNAUTHORIZED");
  start.EnvironmentVariables["INSPECTION_DESKTOP_PORT"]=port.ToString();
  start.EnvironmentVariables["INSPECTION_DESKTOP_KEY"]=marker;
  var child=new Process{StartInfo=start,EnableRaisingEvents=true};
  child.OutputDataReceived+=(s,e)=>{if(e.Data=="desktop-ready: "+marker)prepared.TrySetResult(true);};
  child.ErrorDataReceived+=(s,e)=>{if(!String.IsNullOrWhiteSpace(e.Data))error=e.Data.Length>240?e.Data.Substring(0,240):e.Data;};
  child.Exited+=(s,e)=>prepared.TrySetResult(false);
  process=child;
  Exception failure=null;
  try{
   child.Start();child.BeginOutputReadLine();child.BeginErrorReadLine();
   if(await Task.WhenAny(prepared.Task,Task.Delay(12000))!=prepared.Task)throw new InvalidOperationException("等待巡检服务启动超时。");
   if(!await prepared.Task)throw new InvalidOperationException(error??"本机巡检服务未能启动。");
   root="http://127.0.0.1:"+port.ToString();key=marker;
   await Get("/api/status");
  }catch(Exception ex){failure=ex;}
  if(failure!=null){await Stop();System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();}
 }
 async Task<byte[]> Request(string path,string method,object body){
  string endpoint=root, token=key;
  if(endpoint==null||token==null)throw new InvalidOperationException("巡检尚未启动。");
  if(!path.StartsWith("/api/",StringComparison.Ordinal))throw new ArgumentException("Invalid API path");
  using(var req=new HttpRequestMessage(new HttpMethod(method),endpoint+path)){
   req.Headers.TryAddWithoutValidation("X-Inspection-Desktop",token);
   if(body!=null){
    req.Headers.TryAddWithoutValidation("Origin",endpoint);
    req.Content=new StringContent(serializer.Serialize(body),Encoding.UTF8,"application/json");
   }
   using(var response=await client.SendAsync(req)){
    byte[] payload=await response.Content.ReadAsByteArrayAsync();
    if(!response.IsSuccessStatusCode){
     var reason="操作未完成（"+((int)response.StatusCode).ToString()+"）";
     try{var value=AsMap(serializer.DeserializeObject(Encoding.UTF8.GetString(payload)));if(At(value,"error")!=null)reason=Text(value,"error");}catch{}
     throw new InvalidOperationException(reason);
    }
    return payload;
   }
  }
 }
 public async Task<object> Get(string path){return serializer.DeserializeObject(Encoding.UTF8.GetString(await Request(path,"GET",null)));}
 public async Task<object> Post(string path,object payload){return serializer.DeserializeObject(Encoding.UTF8.GetString(await Request(path,"POST",payload)));}
 public Task<byte[]> Download(string path){return Request(path,"GET",null);}
 public async Task Stop(){
  var child=process; if(child==null)return;
  var stop=Running?Post("/api/desktop-stop",new Dictionary<string,object>()):null;
  if(stop!=null){await Task.WhenAny(stop,Task.Delay(700));if(stop.IsFaulted){var observed=stop.Exception;}}
  root=null;key=null;process=null;
  await Task.Run(()=>{try{if(Alive(child)&&!child.WaitForExit(2500)){child.Kill();child.WaitForExit(2500);}}catch(InvalidOperationException){}finally{child.Dispose();}});
 }
 public void Dispose(){
  var value=process;if(value!=null){try{if(Alive(value))value.Kill();}catch(InvalidOperationException){}finally{value.Dispose();process=null;}}client.Dispose();
 }
 public static IDictionary<string,object> AsMap(object value){return value as IDictionary<string,object>??new Dictionary<string,object>();}
 public static object At(IDictionary<string,object> value,string key){object found;return value.TryGetValue(key,out found)?found:null;}
 public static object[] Seq(object x){var a=x as object[]; if(a!=null)return a;var q=x as ArrayList;return q==null?new object[0]:q.ToArray();}
 public static string Text(IDictionary<string,object> map,string key,string fallback=""){var x=At(map,key);return x==null?fallback:Convert.ToString(x,System.Globalization.CultureInfo.InvariantCulture);}
 public static bool Yes(IDictionary<string,object> map,string key){return Object.Equals(At(map,key),true);}
 public static Dictionary<string,object> Data(params object[] pair){var d=new Dictionary<string,object>();for(int i=0;i<pair.Length;i+=2)d[(string)pair[i]]=pair[i+1];return d;}
 public static string Date(IDictionary<string,object> x,string name){
  try{var v=At(x,name);if(v!=null)return DateTimeOffset.FromUnixTimeMilliseconds(Convert.ToInt64(v)).LocalDateTime.ToString("MM-dd HH:mm:ss");}catch{}
  return "—";
 }
}
