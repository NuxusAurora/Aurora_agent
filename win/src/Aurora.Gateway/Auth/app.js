"use strict";
const $=id=>document.getElementById(id),form=$("login"),button=$("submit"),statusText=$("status"),password=$("password"),confirmation=$("confirm-password"),desktop=!!form.dataset.request;
let registering=false;
function setMode(value){
 registering=value;password.value=confirmation.value="";confirmation.setCustomValidity("");confirmation.required=value;
 $("confirmation").hidden=$("username-hint").hidden=!value;password.autocomplete=value?"new-password":"current-password";
 $("title").textContent=value?"注册 Aurora":"登录 Aurora";
 document.title=$("title").textContent;$("foot").hidden=value;
 $("description").textContent=desktop?(value?"创建账号后，将连接到发起请求的 Aurora 桌面客户端。":"登录后，账号将连接到发起请求的 Aurora 桌面客户端。"):(value?"创建账号，进入你的个人账号页。":"登录后进入你的个人账号页。");
 button.textContent=value?(desktop?"注册并返回 Aurora":"注册并进入账号页"):(desktop?"登录并返回 Aurora":"登录");
 $("switch-description").textContent=value?"已有账号？":"还没有账号？";$("switch-mode").textContent=value?"返回登录":"注册账号";
 statusText.className="";statusText.textContent=value?"新账号初始额度为 0 Token，可由管理员调整。":"";
}
$("switch-mode").addEventListener("click",()=>{setMode(!registering);$("username").focus();});
confirmation.addEventListener("input",()=>confirmation.setCustomValidity(""));
password.addEventListener("input",()=>confirmation.setCustomValidity(""));
form.addEventListener("submit",async event=>{
 event.preventDefault();if(button.disabled)return;
 if(registering&&password.value!==confirmation.value){confirmation.setCustomValidity("两次输入的密码不一致。");confirmation.reportValidity();return;}
 const username=$("username"),secret=password.value;
 const fields=[button,username,password,confirmation,$("switch-mode")];fields.forEach(el=>el.disabled=true);
 statusText.className="";statusText.textContent=registering?"正在创建账号…":"正在认证…";
 const abort=new AbortController(), timeout=setTimeout(()=>abort.abort(),15000);
 try{
  const input={username:username.value.trim(),password:secret};if(desktop){input.request_id=form.dataset.request;input.csrf=form.dataset.csrf;}
  const response=await fetch("/auth/"+(desktop?"desktop/":"")+(registering?"register":"login"),{method:"POST",headers:{"Content-Type":"application/json"},credentials:"same-origin",cache:"no-store",signal:abort.signal,body:JSON.stringify(input)});
  const result=await response.json();if(!response.ok)throw new Error(result.message||"认证失败，请重试。");
  const target=new URL(result.redirect_uri,location.origin);
  if(desktop?(target.protocol!=="http:"||target.hostname!=="127.0.0.1"||target.pathname!=="/aurora/callback/"||!target.port):(target.origin!==location.origin||target.pathname!=="/client/"))throw new Error("登录返回地址无效，请重新打开网页。");
  password.value=confirmation.value="";statusText.textContent=desktop?"认证通过，正在返回 Aurora…":"正在进入账号页…";window.location.replace(target.href);
 }catch(error){
  statusText.className="error";statusText.textContent=error.name==="AbortError"?"连接超时，请重试。":error instanceof TypeError?"无法连接服务器，请检查网络后重试。":error.message;
  fields.forEach(el=>el.disabled=false);password.value=confirmation.value="";password.focus();
 }finally{clearTimeout(timeout);password.value=confirmation.value="";}
});
setMode(false);
