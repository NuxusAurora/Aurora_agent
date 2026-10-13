"use strict";
const $=id=>document.getElementById(id),nf=new Intl.NumberFormat("zh-CN");let csrf="";
async function api(path,method="GET"){
 const abort=new AbortController(),timer=setTimeout(()=>abort.abort(),15000);
 try{
  const response=await fetch("/client/"+path,{method,credentials:"same-origin",cache:"no-store",signal:abort.signal,headers:method==="GET"?{}:{"X-CSRF-Token":csrf}});
  if(response.status===401){location.replace("/auth/login");throw new Error("请重新登录。");}
  if(response.status===204)return;
  const value=await response.json();if(!response.ok)throw new Error(value.message||"请求失败，请重试。");return value;
 }finally{clearTimeout(timer);}
}
function notice(message,error=false){$("status").textContent=message;$("status").className=error?"error":"";$("status").hidden=!message;}
function errorText(error){return error.name==="AbortError"?"连接超时，请重试。":error instanceof TypeError?"无法连接服务器，请检查网络后重试。":error.message;}
async function load(){
 $("refresh").disabled=$("retry").disabled=true;
 try{
  const profile=await api("session"),q=profile.quota;csrf=profile.csrf;$("username").textContent=profile.username;
  const remaining=Math.max(0,q.token_limit-q.used_tokens-q.reserved_tokens);
  $("remaining").textContent=nf.format(remaining);$("limit").textContent=nf.format(q.token_limit);$("used").textContent=nf.format(q.used_tokens);$("reserved").textContent=nf.format(q.reserved_tokens);
  $("variants").textContent=q.variants.map(v=>v==="light"?"Aurora-light":"Aurora-pro").join("、");$("expiry").textContent=new Date(q.expires_at).toLocaleDateString("zh-CN");
  $("quota-note").textContent=remaining===0?"当前没有可用额度。可先连接客户端，由管理员调整额度后使用。":"此额度由管理员设置，用量在请求完成后更新。";
  $("account").hidden=false;$("logout").disabled=false;$("retry").hidden=true;notice("");
 }catch(error){notice(errorText(error),true);$("retry").hidden=false;}
 finally{$("refresh").disabled=$("retry").disabled=false;}
}
$("refresh").addEventListener("click",load);$("retry").addEventListener("click",load);
$("logout").addEventListener("click",async()=>{if($("logout").disabled)return;$("logout").disabled=true;try{await api("logout","POST");csrf="";location.replace("/auth/login");}catch(error){notice(errorText(error),true);$("logout").disabled=false;}});
$("connect").addEventListener("click",()=>{const expanded=$("connect").getAttribute("aria-expanded")!=="true";$("connect").setAttribute("aria-expanded",String(expanded));$("desktop-help").hidden=!expanded;});
load();
