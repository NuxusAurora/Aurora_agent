"use strict";
const $=id=>document.getElementById(id),nf=new Intl.NumberFormat("zh-CN");let csrf="",loading=false,connecting=false;
const request=new URLSearchParams(location.search).get("request"),validRequest=request!==null&&/^[A-Za-z0-9_-]{43}$/.test(request);
const loginPage=validRequest?"/auth/desktop?request="+encodeURIComponent(request):"/auth/login";
if(validRequest){$("connect").textContent="使用此账号连接 Aurora";$("connect").disabled=true;$("connect").removeAttribute("aria-expanded");$("connect").removeAttribute("aria-controls");$("desktop-description").textContent="此网页由 Aurora 打开。确认使用上方账号连接桌面客户端。";}
async function api(path,method="GET",body){
 const abort=new AbortController(),timer=setTimeout(()=>abort.abort(),15000);
 try{
  const response=await fetch("/client/"+path,{method,credentials:"same-origin",cache:"no-store",signal:abort.signal,headers:method==="GET"?{}:{"X-CSRF-Token":csrf,"Content-Type":"application/json"},body:body===undefined?undefined:JSON.stringify(body)});
  if(response.status===401){location.replace(loginPage);throw new Error("请重新登录。");}
  if(response.status===204)return;
  const value=await response.json();if(!response.ok)throw new Error(value.message||"请求失败，请重试。");return value;
 }finally{clearTimeout(timer);}
}
function notice(message,error=false){$("status").textContent=message;$("status").className=error?"error":"";$("status").hidden=!message;}
function errorText(error){return error.name==="AbortError"?"连接超时，请重试。":error instanceof TypeError?"无法连接服务器，请检查网络后重试。":error.message;}
async function load(){
 if(loading||connecting)return;loading=true;$("connect").disabled=$("refresh").disabled=$("retry").disabled=$("logout").disabled=true;
 try{
  const profile=await api("session"),q=profile.quota;csrf=profile.csrf;$("username").textContent=profile.username;
  const remaining=Math.max(0,q.token_limit-q.used_tokens-q.reserved_tokens);
  $("remaining").textContent=nf.format(remaining);$("limit").textContent=nf.format(q.token_limit);$("used").textContent=nf.format(q.used_tokens);$("reserved").textContent=nf.format(q.reserved_tokens);
  $("variants").textContent=q.variants.map(v=>v==="light"?"Aurora-light":"Aurora-pro").join("、");$("expiry").textContent=new Date(q.expires_at).toLocaleDateString("zh-CN");
  $("quota-note").textContent=remaining===0?"当前没有可用额度。可先连接客户端，由管理员调整额度后使用。":"此额度由管理员设置，用量在请求完成后更新。";
  $("account").hidden=false;$("logout").disabled=false;$("retry").hidden=true;$("connect").disabled=false;notice("");
  if(request!==null&&!validRequest){$("connect").disabled=true;notice("连接入口无效，请在 Aurora 中重新点击「账号」。",true);}
 }catch(error){notice(errorText(error),true);$("retry").hidden=false;}
 finally{loading=false;$("refresh").disabled=$("retry").disabled=false;}
}
$("refresh").addEventListener("click",load);$("retry").addEventListener("click",load);
$("logout").addEventListener("click",async()=>{if($("logout").disabled)return;$("logout").disabled=true;try{await api("logout","POST");csrf="";location.replace(loginPage);}catch(error){notice(errorText(error),true);$("logout").disabled=false;}});
$("connect").addEventListener("click",async()=>{
 if(!validRequest){const expanded=$("connect").getAttribute("aria-expanded")!=="true";$("connect").setAttribute("aria-expanded",String(expanded));$("desktop-help").hidden=!expanded;return;}
 if($("connect").disabled)return;connecting=true;$("connect").disabled=true;$("refresh").disabled=$("logout").disabled=true;notice("正在连接 Aurora…");
 try{
  const result=await api("desktop","POST",{request_id:request}),target=new URL(result.redirect_uri);
  if(target.protocol!=="http:"||target.hostname!=="127.0.0.1"||target.pathname!=="/aurora/callback/"||!target.port)throw new Error("登录返回地址无效，请在 Aurora 中重新点击「账号」。");
  location.replace(target.href);
 }catch(error){connecting=false;notice(errorText(error),true);$("connect").disabled=$("refresh").disabled=$("logout").disabled=false;}
});
load();
