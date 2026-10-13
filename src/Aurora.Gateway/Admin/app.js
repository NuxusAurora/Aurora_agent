'use strict';
const $ = id => document.getElementById(id);
const titles = {overview:'使用概览',provider:'模型与密钥',accounts:'用户账号',tokens:'访问令牌',activity:'请求记录'};
const nf = new Intl.NumberFormat('zh-CN');
const time = value => new Date(value).toLocaleString('zh-CN',{hour12:false});
let csrf = '', data = null, accounts = [], passwordAccount = null, pendingConfirm = null, refreshing = false;
function node(tag,text,cls) {const n=document.createElement(tag);if(text!=null)n.textContent=text;if(cls)n.className=cls;return n;}
function notice(text,error=false){$('notice').textContent=text;$('notice').classList.toggle('error',error);$('notice').hidden=!text;}
function locked(){csrf='';data=null;accounts=[];passwordAccount=null;$('issued-secret').value='';$('provider-key').value='';$('account-password').value='';$('account-new-password').value='';document.querySelectorAll('dialog[open]').forEach(d=>d.close());$('shell').hidden=true;$('login').hidden=false;}
async function api(path,method='GET',body){
  const headers={};if(method!=='GET'){headers['Content-Type']='application/json';headers['X-Aurora-CSRF']=csrf;}
  const response=await fetch('/admin/'+path,{method,headers,credentials:'same-origin',cache:'no-store',body:body===undefined?undefined:JSON.stringify(body)});
  if(!response.ok){if(response.status===401){locked();throw new Error('登录已过期，请重新打开管理入口。');}let message='请求失败，请稍后重试。';try{message=(await response.json()).message||message;}catch{}throw new Error(message);}
  return response.status===204?null:response.json();
}
function showPage(page){if(!titles[page])page='overview';Object.keys(titles).forEach(id=>$(id).hidden=id!==page);document.querySelectorAll('[data-page]').forEach(b=>{if(b.dataset.page===page)b.setAttribute('aria-current','page');else b.removeAttribute('aria-current');});$('page-title').textContent=titles[page];history.replaceState(null,'','#'+page);notice('');}
function table(host,heads,rows){const wrap=$(host);wrap.replaceChildren();if(!rows.length){wrap.append(node('p','暂无记录','empty'));return;}const t=node('table'),head=node('thead'),hr=node('tr');heads.forEach((h,i)=>hr.append(node('th',h,i>=heads.length-2?'number':'')));head.append(hr);t.append(head);const b=node('tbody');rows.forEach(r=>{const tr=node('tr');r.forEach((value,i)=>{const td=node('td',null,i>=heads.length-2?'number':'');td.append(value instanceof Node?value:node('span',value));tr.append(td);});b.append(tr);});t.append(b);wrap.append(t);}
const outcomes={success:'成功',failed:'失败',cancelled:'已取消',timeout:'超时',interrupted:'重启中断',upstream_failed:'服务失败',invalid_usage:'用量无效',incomplete_plan:'回复不完整',settled:'已结算'};
function activityRows(items){const labels=new Map(data.tokens.map(t=>[t.id,t.label]));return items.map(a=>{const label=node('div',labels.get(a.token_id)||'未知令牌');label.append(node('small',a.model));const status=node('span',outcomes[a.outcome]||'失败','status'+(a.outcome==='success'?' good':''));const usage=node('div',nf.format(a.charged_tokens));usage.append(node('small',a.estimated?'保守扣额':'已确认'));return [time(a.at),label,a.variant==='unknown'?'未知':a.variant,status,a.input_tokens==null?'—':nf.format(a.input_tokens),a.output_tokens==null?'—':nf.format(a.output_tokens),usage];});}
function renderActivity(){const items=data.activity.filter(a=>$('variant-filter').value==='all'||a.variant===$('variant-filter').value);table('activity-table',['时间','令牌 / 模型','档位','结果','输入','输出','扣额'],activityRows(items));}
function render(){
  const now=Date.now(),active=data.tokens.filter(t=>!t.revoked&&new Date(t.expires_at).getTime()>now);
  $('total').textContent=nf.format(data.tokens.reduce((s,t)=>s+t.used_tokens,0));$('active').textContent=nf.format(active.length);
  $('remaining').textContent=nf.format(active.reduce((s,t)=>s+Math.max(0,t.token_limit-t.used_tokens-t.reserved_tokens),0));$('reserved').textContent=nf.format(data.tokens.reduce((s,t)=>s+t.reserved_tokens,0));
  const p=data.provider;$('provider-status').textContent=p.configured?'密钥已配置':'尚未配置密钥';$('provider-status').className='status'+(p.configured?' good':'');
  $('model-summary').textContent='Light · '+p.light_model+'   /   Pro · '+p.pro_model;$('key-status').textContent=p.configured?'服务器已保存密钥'+(p.updated_at?' · '+time(p.updated_at):''):'尚未保存密钥';$('clear-key').disabled=!p.configured;
  if(!document.querySelector('#provider-form:focus-within')){$('light-model').value=p.light_model;$('pro-model').value=p.pro_model;}
  $('updated').textContent='更新于 '+new Date(data.at).toLocaleTimeString('zh-CN',{hour12:false});
  const dates=Array.from({length:7},(_,i)=>new Date(Date.now()-(6-i)*86400000).toISOString().slice(0,10));
  const sums=dates.map(day=>data.activity.filter(a=>a.at.slice(0,10)===day).reduce((s,a)=>s+a.charged_tokens,0));const maximum=Math.max(...sums,1);$('chart').replaceChildren();
  dates.forEach((day,i)=>{const d=node('div',null,'day');const svg=document.createElementNS('http://www.w3.org/2000/svg','svg');svg.setAttribute('viewBox','0 0 100 82');svg.setAttribute('aria-hidden','true');const rect=document.createElementNS(svg.namespaceURI,'rect');const height=Math.max(2,sums[i]/maximum*78);rect.setAttribute('x','29');rect.setAttribute('y',String(82-height));rect.setAttribute('width','42');rect.setAttribute('height',String(height));rect.setAttribute('rx','2');svg.append(rect);d.append(svg,node('span',day.slice(5)));d.title=day+' · '+nf.format(sums[i])+' tokens';$('chart').append(d);});
  $('chart').setAttribute('aria-label',dates.map((d,i)=>d+': '+sums[i]+' tokens').join('；'));$('chart-note').textContent=sums.every(s=>s===0)?'这段时间还没有已结算的请求。':'图表显示当前保留记录中的扣额，包含保守结算。';
  table('recent',['时间','令牌 / 模型','档位','结果','输入','输出','扣额'],activityRows(data.activity.slice(0,5)));renderActivity();
  table('token-table',['名称','档位','状态','到期时间','已用 / 额度','操作'],data.tokens.map(t=>{const label=node('div',t.label);label.append(node('small',t.id));const expired=new Date(t.expires_at).getTime()<=now;
    const status=node('span',t.revoked?'已撤销':expired?'已到期':t.used_tokens+t.reserved_tokens>=t.token_limit?'额度用尽':'有效','status'+(!t.revoked&&!expired?' good':''));
    const quota=node('div',nf.format(t.used_tokens)+' / '+nf.format(t.token_limit));const meter=node('meter');meter.min=0;meter.max=t.token_limit;meter.value=Math.min(t.used_tokens+t.reserved_tokens,t.token_limit);meter.setAttribute('aria-label','已用与预留额度');quota.append(meter);if(t.reserved_tokens)quota.append(node('small','预留 '+nf.format(t.reserved_tokens)));
    const button=node('button',t.revoked?'已撤销':'撤销','text-button danger');button.disabled=t.revoked;button.addEventListener('click',()=>confirmAction('撤销令牌','撤销「'+t.label+'」后，该令牌无法发起新请求。',async()=>{await api('tokens/'+t.id,'DELETE');await refresh();notice('令牌已撤销。');}));return [label,t.variants.join(' / '),status,time(t.expires_at),quota,button];}));
}
function renderAccounts(){
  const quotas=new Map(data.tokens.map(t=>[t.id,t]));
  table('account-table',['用户名','关联额度','状态','创建时间','操作'],accounts.map(a=>{
    const quota=quotas.get(a.token_id),detail=node('div',quota?quota.label:'额度不可用');if(quota)detail.append(node('small',nf.format(quota.used_tokens)+' / '+nf.format(quota.token_limit)+' tokens'));
    const unavailable=!quota||quota.revoked||new Date(quota.expires_at).getTime()<=Date.now();
    const status=node('span',!a.enabled?'已停用':unavailable?'额度已失效':'可登录','status'+(a.enabled&&!unavailable?' good':''));
    const actions=node('div',null,'account-actions');const reset=node('button','重置密码','text-button');reset.addEventListener('click',()=>{passwordAccount=a.id;$('password-title').textContent='重置「'+a.username+'」密码';$('account-new-password').value='';$('password-error').hidden=true;$('password-dialog').showModal();});
    const enable=node('button',a.enabled?'停用':'启用','text-button'+(a.enabled?' danger':''));enable.addEventListener('click',()=>confirmAction(a.enabled?'停用账号':'启用账号',a.enabled?'停用「'+a.username+'」后，现有登录状态全部失效。':'允许「'+a.username+'」重新登录，原用量保持。',async()=>{await api('accounts/'+a.id,'PUT',{enabled:!a.enabled});await refresh();notice('账号状态已更新。');}));actions.append(reset,enable);
    return [a.username,detail,status,time(a.created_at),actions];
  }));
}
async function refresh(){if(refreshing)return;refreshing=true;$('refresh').disabled=true;try{const overview=await api('overview');const values=await api('accounts');data=overview;accounts=values;render();renderAccounts();}finally{refreshing=false;$('refresh').disabled=false;}}
async function action(button,operation){button.disabled=true;try{await operation();}catch(e){notice(e.message,true);}finally{button.disabled=false;}}
function confirmAction(title,message,operation){pendingConfirm=operation;$('confirm-error').hidden=true;$('confirm-title').textContent=title;$('confirm-message').textContent=message;$('confirm-dialog').showModal();}
async function initialize(){try{const ticket=location.hash.startsWith('#ticket=')?location.hash.slice(8):null;const page=ticket?'overview':location.hash.slice(1);history.replaceState(null,'','/admin/'+(titles[page]?'#'+page:''));const session=ticket?await api('login','POST',{ticket}):await api('session');csrf=session.csrf;if(!csrf)throw new Error('请重新运行管理入口脚本。');$('login').hidden=true;$('shell').hidden=false;showPage(page);await refresh();}catch(e){if(!csrf)locked();$('login-message').textContent=e.message;if(csrf)notice(e.message,true);}}
document.querySelectorAll('[data-page]').forEach(b=>b.addEventListener('click',()=>showPage(b.dataset.page)));
document.querySelectorAll('[data-go]').forEach(b=>b.addEventListener('click',()=>showPage(b.dataset.go)));
document.querySelectorAll('[data-close]').forEach(b=>b.addEventListener('click',()=>$(b.dataset.close).close()));
$('secret-dialog').addEventListener('close',()=>{$('issued-secret').value='';$('copy-token').textContent='复制令牌';});
$('account-dialog').addEventListener('close',()=>{$('account-password').value='';});
$('password-dialog').addEventListener('close',()=>{$('account-new-password').value='';passwordAccount=null;});
$('new-account').addEventListener('click',()=>{
  $('account-form').reset();$('account-error').hidden=true;$('account-quota').replaceChildren();
  const assigned=new Set(accounts.map(a=>a.token_id));const available=data.tokens.filter(t=>!t.revoked&&new Date(t.expires_at).getTime()>Date.now()&&!assigned.has(t.id));
  available.forEach(t=>{const option=node('option',t.label+' · 剩余 '+nf.format(Math.max(0,t.token_limit-t.used_tokens-t.reserved_tokens)));option.value=t.id;$('account-quota').append(option);});
  $('account-save').disabled=!available.length;$('account-quota-hint').textContent=available.length?'关联额度的档位、有效期与历史用量保持。':'没有可关联的额度，请先在「访问令牌」创建一份。';$('account-dialog').showModal();
});
$('account-form').addEventListener('submit',async event=>{
  event.preventDefault();event.submitter.disabled=true;
  try{await api('accounts','POST',{username:$('account-username').value,password:$('account-password').value,token_id:$('account-quota').value});$('account-password').value='';$('account-dialog').close();await refresh();notice('账号已创建，可在Aurora桌面客户端登录。');}
  catch(e){$('account-error').textContent=e.message;$('account-error').hidden=false;}
  finally{$('account-password').value='';event.submitter.disabled=false;}
});
$('password-form').addEventListener('submit',async event=>{
  event.preventDefault();event.submitter.disabled=true;const id=passwordAccount;
  try{await api('accounts/'+id,'PUT',{password:$('account-new-password').value});$('account-new-password').value='';$('password-dialog').close();await refresh();notice('密码已重置，该账号需重新登录。');}
  catch(e){$('password-error').textContent=e.message;$('password-error').hidden=false;}
  finally{$('account-new-password').value='';event.submitter.disabled=false;}
});
$('refresh').addEventListener('click',()=>action($('refresh'),async()=>{await refresh();notice('已更新最新数据。');}));
$('login-retry').addEventListener('click',initialize);
$('logout').addEventListener('click',()=>action($('logout'),async()=>{await api('logout','POST');locked();$('login-message').textContent='已退出登录。请重新运行管理入口脚本。';}));
$('provider-form').addEventListener('submit',event=>{event.preventDefault();action(event.submitter,async()=>{await api('provider','PUT',{key:$('provider-key').value||null,light_model:$('light-model').value,pro_model:$('pro-model').value});$('provider-key').value='';await refresh();notice('配置已保存，新请求将使用此配置。');});});
$('clear-key').addEventListener('click',()=>confirmAction('清除 DeepSeek 密钥','清除后，新请求将提示尚未配置密钥。访问令牌及用量记录会保留。',async()=>{await api('provider','PUT',{key:null,light_model:data.provider.light_model,pro_model:data.provider.pro_model,clear_key:true});$('provider-key').value='';await refresh();notice('密钥已清除。');}));
$('confirm-form').addEventListener('submit',async event=>{event.preventDefault();event.submitter.disabled=true;try{await pendingConfirm();$('confirm-dialog').close();pendingConfirm=null;}catch(e){$('confirm-error').textContent=e.message;$('confirm-error').hidden=false;}finally{event.submitter.disabled=false;}});
$('new-token').addEventListener('click',()=>{$('issue-error').hidden=true;$('issue-dialog').showModal();});
$('issue-form').addEventListener('submit',async event=>{event.preventDefault();const variants=[$('allow-light').checked?'light':null,$('allow-pro').checked?'pro':null].filter(Boolean);if(!variants.length){$('issue-error').textContent='至少选择一个档位。';$('issue-error').hidden=false;return;}event.submitter.disabled=true;try{const issued=await api('tokens','POST',{label:$('token-label').value,token_limit:Number($('token-quota').value),valid_days:Number($('token-days').value),variants});$('issued-secret').value=issued.token;$('issue-dialog').close();$('secret-dialog').showModal();$('issue-form').reset();await refresh();}catch(e){$('issue-error').textContent=e.message;$('issue-error').hidden=false;}finally{event.submitter.disabled=false;}});
$('copy-token').addEventListener('click',()=>action($('copy-token'),async()=>{try{await navigator.clipboard.writeText($('issued-secret').value);$('copy-token').textContent='已复制';}catch{$('issued-secret').focus();$('issued-secret').select();$('copy-token').textContent='请手动复制选中文字';}}));
$('variant-filter').addEventListener('change',()=>{if(data)renderActivity();});
setInterval(()=>{if(csrf&&!document.hidden&&!document.querySelector('dialog[open]'))refresh().catch(e=>notice(e.message,true));},20000);
initialize();
