'use strict';
const $ = id => document.getElementById(id);
const titles = {overview:'使用概览',provider:'模型与密钥',accounts:'用户账号',tokens:'访问令牌',activity:'请求记录'};
const nf = new Intl.NumberFormat('zh-CN');
const time = value => new Date(value).toLocaleString('zh-CN',{hour12:false});
let csrf = '', data = null, accounts = [], passwordAccount = null, quotaAccount = null, limitToken = null, pendingConfirm = null, refreshing = false, setupMode = false, unifiedSpace = !!document.querySelector('meta[name=aurora-space-only]');
function node(tag,text,cls) {const n=document.createElement(tag);if(text!=null)n.textContent=text;if(cls)n.className=cls;return n;}
function authNotice(text,error=false){$('login-message').textContent=text;$('login-message').classList.toggle('danger',error);$('login-message').setAttribute('role',error?'alert':'status');$('login-message').hidden=!text;}
function notice(text,error=false){if(!$('login').hidden){authNotice(text,error);return;}$('notice').textContent=text;$('notice').classList.toggle('error',error);$('notice').hidden=!text;}
function loginView(setup=false,message=''){setupMode=setup;$('login-title').textContent=setup?'设置首位管理员':'登录 Aurora 管理';$('login-description').textContent=setup?'本机 SSH 已授权首次设置，请创建你的用户名和密码。':'使用有管理员权限的账号登录。';$('login-submit').textContent=setup?'创建管理员并登录':'登录';$('login-password').autocomplete=setup?'new-password':'current-password';$('login-footnote').textContent=setup?'设置授权有效期 10 分钟；不会创建默认密码。':'会话有效期 8 小时；密码不在此页面保存。';$('login-message').textContent=message;$('login-message').hidden=!message;$('login-password').value='';$('shell').hidden=true;$('login').hidden=false;}
function locked(){if(unifiedSpace){location.assign('/?aurora_target=admin');return;}providerDraft=null;providerDirty=false;csrf='';data=null;accounts=[];passwordAccount=null;quotaAccount=null;$('issued-secret').value='';$('provider-key').value='';$('account-password').value='';$('account-new-password').value='';document.querySelectorAll('dialog[open]').forEach(d=>d.close());loginView();}
async function api(path,method='GET',body){
  const headers={};if(method!=='GET'){headers['Content-Type']='application/json';headers['X-Aurora-CSRF']=csrf;}
  const response=await fetch('/admin/'+path,{method,headers,credentials:'same-origin',cache:'no-store',body:body===undefined?undefined:JSON.stringify(body)});
  if(!response.ok){if(response.status===401&&csrf&&!['login','bootstrap','setup'].includes(path)){locked();throw new Error('登录已失效，请使用用户名和密码重新登录。');}let message='请求失败，请稍后重试。';try{message=(await response.json()).message||message;}catch{}throw new Error(message);}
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
  $('model-summary').textContent='Light · '+p.light_model+' · '+p.light_effort+' / Pro · '+p.pro_model+' · '+p.pro_effort;
  if(!providerDirty&&!$('model-dialog').open)loadProviderDraft(p);
  $('updated').textContent='更新于 '+new Date(data.at).toLocaleTimeString('zh-CN',{hour12:false});
  const dates=Array.from({length:7},(_,i)=>new Date(Date.now()-(6-i)*86400000).toISOString().slice(0,10));
  const sums=dates.map(day=>data.activity.filter(a=>a.at.slice(0,10)===day).reduce((s,a)=>s+a.charged_tokens,0));const maximum=Math.max(...sums,1);$('chart').replaceChildren();
  dates.forEach((day,i)=>{const d=node('div',null,'day');const svg=document.createElementNS('http://www.w3.org/2000/svg','svg');svg.setAttribute('viewBox','0 0 100 82');svg.setAttribute('aria-hidden','true');const rect=document.createElementNS(svg.namespaceURI,'rect');const height=Math.max(2,sums[i]/maximum*78);rect.setAttribute('x','29');rect.setAttribute('y',String(82-height));rect.setAttribute('width','42');rect.setAttribute('height',String(height));rect.setAttribute('rx','2');svg.append(rect);d.append(svg,node('span',day.slice(5)));d.title=day+' · '+nf.format(sums[i])+' tokens';$('chart').append(d);});
  $('chart').setAttribute('aria-label',dates.map((d,i)=>d+': '+sums[i]+' tokens').join('；'));$('chart-note').textContent=sums.every(s=>s===0)?'这段时间还没有已结算的请求。':'图表显示当前保留记录中的扣额，包含保守结算。';
  table('recent',['时间','令牌 / 模型','档位','结果','输入','输出','扣额'],activityRows(data.activity.slice(0,5)));renderActivity();
  table('token-table',['名称','档位','状态','到期时间','已用 / 额度','操作'],data.tokens.map(t=>{const label=node('div',t.label);label.append(node('small',t.id));const expired=new Date(t.expires_at).getTime()<=now;
    const status=node('span',t.revoked?'已撤销':expired?'已到期':t.used_tokens+t.reserved_tokens>=t.token_limit?'额度用尽':'有效','status'+(!t.revoked&&!expired?' good':''));
    const quota=node('div',nf.format(t.used_tokens)+' / '+nf.format(t.token_limit));const meter=node('meter');meter.min=0;meter.max=Math.max(1,t.token_limit);meter.value=Math.min(t.used_tokens+t.reserved_tokens,t.token_limit);meter.setAttribute('aria-label','已用与预留额度');quota.append(meter);if(t.reserved_tokens)quota.append(node('small','预留 '+nf.format(t.reserved_tokens)));
    const actions=node('div',null,'account-actions'),adjust=node('button','调整额度','text-button');adjust.disabled=t.revoked||expired;adjust.addEventListener('click',()=>editLimit(t));
    const button=node('button',t.revoked?'已撤销':'撤销','text-button danger');button.disabled=t.revoked;button.addEventListener('click',()=>confirmAction('撤销令牌','撤销「'+t.label+'」后，该令牌无法发起新请求。',async()=>{await api('tokens/'+t.id,'DELETE');await refresh();notice('令牌已撤销。');}));actions.append(adjust,button);return [label,t.variants.join(' / '),status,time(t.expires_at),quota,actions];}));
}
function renderAccounts(){
  const quotas=new Map(data.tokens.map(t=>[t.id,t]));
  table('account-table',['用户名','权限','关联额度','状态','创建时间','操作'],accounts.map(a=>{
    const quota=quotas.get(a.token_id),detail=node('div',quota?quota.label:a.token_id?'额度不可用':'仅管理网站');if(quota)detail.append(node('small',nf.format(quota.used_tokens)+' / '+nf.format(quota.token_limit)+' tokens'));
    const unavailable=!quota||quota.revoked||new Date(quota.expires_at).getTime()<=Date.now();
    const status=node('span',!a.enabled?'已停用':unavailable&&!a.administrator?'额度已失效':'可登录','status'+(a.enabled&&(!unavailable||a.administrator)?' good':''));
    const actions=node('div',null,'account-actions');const reset=node('button','重置密码','text-button');reset.addEventListener('click',()=>{passwordAccount=a.id;$('password-title').textContent='重置「'+a.username+'」密码';$('account-new-password').value='';$('password-error').hidden=true;$('password-dialog').showModal();});
    const enable=node('button',a.enabled?'停用':'启用','text-button'+(a.enabled?' danger':''));enable.addEventListener('click',()=>confirmAction(a.enabled?'停用账号':'启用账号',a.enabled?'停用「'+a.username+'」后，现有登录状态全部失效。':'允许「'+a.username+'」重新登录，原用量保持。',async()=>{await api('accounts/'+a.id,'PUT',{enabled:!a.enabled});await refresh();notice('账号状态已更新。');}));if(!unifiedSpace)actions.append(reset);actions.append(enable);
    const role=node('button',a.administrator?'取消管理员':'设为管理员','text-button');role.disabled=a.administrator&&!a.token_id;role.addEventListener('click',()=>confirmAction(a.administrator?'取消管理员权限':'授予管理员权限',a.administrator?'「'+a.username+'」将只能登录客户端，现有登录状态全部失效。':'「'+a.username+'」将能修改密钥、额度和所有账号，现有登录状态全部失效。',async()=>{await api('accounts/'+a.id,'PUT',{administrator:!a.administrator});await refresh();notice('账号权限已更新。');}));if(!unifiedSpace)actions.append(role);
    if(quota){const adjust=node('button','调整额度','text-button');adjust.disabled=unavailable;adjust.addEventListener('click',()=>editLimit(quota));actions.append(adjust);}
    if(!a.token_id){const link=node('button','关联额度','text-button');link.addEventListener('click',()=>{quotaAccount=a.id;$('quota-title').textContent='为「'+a.username+'」关联桌面额度';$('quota-select').replaceChildren();availableQuotas().forEach(t=>{const option=node('option',t.label+' · 剩余 '+nf.format(Math.max(0,t.token_limit-t.used_tokens-t.reserved_tokens)));option.value=t.id;$('quota-select').append(option);});$('quota-save').disabled=!$('quota-select').options.length;$('quota-error').textContent='暂无可关联额度，请先创建一份。';$('quota-error').hidden=!!$('quota-select').options.length;$('quota-dialog').showModal();});actions.append(link);}
    return [a.username,a.administrator?'管理员':'客户端',detail,status,time(a.created_at),actions];
  }));
}
async function refresh(){if(refreshing)return;refreshing=true;$('refresh').disabled=true;try{const overview=await api('overview');const values=await api('accounts');data=overview;accounts=values;render();renderAccounts();}finally{refreshing=false;$('refresh').disabled=false;}}
async function action(button,operation){button.disabled=true;try{await operation();}catch(e){notice(e.message,true);}finally{button.disabled=false;}}
function confirmAction(title,message,operation){pendingConfirm=operation;$('confirm-error').hidden=true;$('confirm-title').textContent=title;$('confirm-message').textContent=message;$('confirm-dialog').showModal();}
function editLimit(token){limitToken=token.id;$('limit-title').textContent='调整「'+token.label+'」额度';$('limit-value').value=token.token_limit;$('limit-value').min=token.used_tokens+token.reserved_tokens;$('limit-note').textContent='已用 '+nf.format(token.used_tokens)+'，正在预留 '+nf.format(token.reserved_tokens)+'。保存总额度，不重置用量。';$('limit-error').hidden=true;$('limit-dialog').showModal();}
async function initialize(){const ticket=location.hash.startsWith('#setup=')?location.hash.slice(7):null;const page=ticket?'overview':location.hash.slice(1);history.replaceState(null,'','/admin/'+(titles[page]?'#'+page:''));try{const session=ticket?await api('bootstrap','POST',{ticket}):await api('session');unifiedSpace=session.unified_space===true;$('new-account').hidden=unifiedSpace;csrf=session.csrf;if(!csrf)throw new Error('无法恢复登录，请重新登录。');if(session.setup){loginView(true);return;}$('login').hidden=true;$('shell').hidden=false;showPage(page);await refresh();}catch(e){const hadSession=!!csrf;if(!hadSession)locked();if(ticket||hadSession)authNotice(e.message,true);else if(e instanceof TypeError)authNotice('无法连接管理服务，请检查SSH隧道。',true);if(hadSession)notice(e.message,true);}}
$('login-form').addEventListener('submit',async event=>{event.preventDefault();const button=$('login-submit');if(button.disabled)return;const input={username:$('login-username').value,password:$('login-password').value};button.disabled=true;$('login-username').disabled=$('login-password').disabled=true;authNotice('');try{const session=await api(setupMode?'setup':'login','POST',input);csrf=session.csrf;setupMode=false;$('login-password').value='';$('login').hidden=true;$('shell').hidden=false;showPage('overview');await refresh();}catch(e){authNotice(e instanceof TypeError?'无法连接管理服务，请检查SSH隧道。':e.message,true);}finally{$('login-password').value='';button.disabled=false;$('login-username').disabled=$('login-password').disabled=false;button.textContent=setupMode?'创建管理员并登录':'登录';}});
document.querySelectorAll('[data-page]').forEach(b=>b.addEventListener('click',()=>showPage(b.dataset.page)));
document.querySelectorAll('[data-go]').forEach(b=>b.addEventListener('click',()=>showPage(b.dataset.go)));
document.querySelectorAll('[data-close]').forEach(b=>b.addEventListener('click',()=>$(b.dataset.close).close()));
$('secret-dialog').addEventListener('close',()=>{$('issued-secret').value='';$('copy-token').textContent='复制令牌';});
$('account-dialog').addEventListener('close',()=>{$('account-password').value='';});
$('password-dialog').addEventListener('close',()=>{$('account-new-password').value='';passwordAccount=null;});
$('quota-dialog').addEventListener('close',()=>{quotaAccount=null;});
$('limit-dialog').addEventListener('close',()=>{limitToken=null;});
$('limit-form').addEventListener('submit',async event=>{event.preventDefault();event.submitter.disabled=true;const id=limitToken;try{await api('tokens/'+id,'PUT',{token_limit:Number($('limit-value').value)});$('limit-dialog').close();await refresh();notice('额度已更新，原有用量保持。');}catch(e){$('limit-error').textContent=e.message;$('limit-error').hidden=false;}finally{event.submitter.disabled=false;}});
$('quota-form').addEventListener('submit',async event=>{event.preventDefault();event.submitter.disabled=true;const id=quotaAccount;try{await api('accounts/'+id,'PUT',{token_id:$('quota-select').value});$('quota-dialog').close();await refresh();notice('额度已关联，可使用同一账号登录客户端。');}catch(e){$('quota-error').textContent=e.message;$('quota-error').hidden=false;}finally{event.submitter.disabled=false;}});
function availableQuotas(){const assigned=new Set(accounts.map(a=>a.token_id));return data.tokens.filter(t=>!t.revoked&&new Date(t.expires_at).getTime()>Date.now()&&!assigned.has(t.id));}
$('new-account').addEventListener('click',()=>{
  $('account-form').reset();$('account-error').hidden=true;$('account-quota').replaceChildren();
  const available=availableQuotas();
  available.forEach(t=>{const option=node('option',t.label+' · 剩余 '+nf.format(Math.max(0,t.token_limit-t.used_tokens-t.reserved_tokens)));option.value=t.id;$('account-quota').append(option);});
  const standalone=node('option','仅管理网站（不关联桌面额度）');standalone.value='';$('account-quota').append(standalone);updateAccountOptions();$('account-quota-hint').textContent=available.length?'客户端需关联额度；管理员可选择仅管理网站。历史用量保持。':'没有可关联额度；可创建仅管理网站的管理员，或先在「访问令牌」创建额度。';$('account-dialog').showModal();
});
function updateAccountOptions(){$('account-quota').required=!$('account-administrator').checked;$('account-save').disabled=!$('account-administrator').checked&&!Array.from($('account-quota').options).some(o=>o.value);}
$('account-administrator').addEventListener('change',updateAccountOptions);
$('account-form').addEventListener('submit',async event=>{
  event.preventDefault();event.submitter.disabled=true;
  try{await api('accounts','POST',{username:$('account-username').value,password:$('account-password').value,token_id:$('account-quota').value||null,administrator:$('account-administrator').checked});$('account-password').value='';$('account-dialog').close();await refresh();notice('账号已创建。');}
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
$('logout').addEventListener('click',()=>action($('logout'),async()=>{await api('logout','POST');locked();authNotice('已退出登录。');}));
$('confirm-form').addEventListener('submit',async event=>{event.preventDefault();event.submitter.disabled=true;try{await pendingConfirm();$('confirm-dialog').close();pendingConfirm=null;}catch(e){$('confirm-error').textContent=e.message;$('confirm-error').hidden=false;}finally{event.submitter.disabled=false;}});
$('new-token').addEventListener('click',()=>{$('issue-error').hidden=true;$('issue-dialog').showModal();});
$('issue-form').addEventListener('submit',async event=>{event.preventDefault();const variants=[$('allow-light').checked?'light':null,$('allow-pro').checked?'pro':null].filter(Boolean);if(!variants.length){$('issue-error').textContent='至少选择一个档位。';$('issue-error').hidden=false;return;}event.submitter.disabled=true;try{const issued=await api('tokens','POST',{label:$('token-label').value,token_limit:Number($('token-quota').value),valid_days:Number($('token-days').value),variants});$('issued-secret').value=issued.token;$('issue-dialog').close();$('secret-dialog').showModal();$('issue-form').reset();await refresh();}catch(e){$('issue-error').textContent=e.message;$('issue-error').hidden=false;}finally{event.submitter.disabled=false;}});
$('copy-token').addEventListener('click',()=>action($('copy-token'),async()=>{try{await navigator.clipboard.writeText($('issued-secret').value);$('copy-token').textContent='已复制';}catch{$('issued-secret').focus();$('issued-secret').select();$('copy-token').textContent='请手动复制选中文字';}}));
$('variant-filter').addEventListener('change',()=>{if(data)renderActivity();});
setInterval(()=>{if(csrf&&!setupMode&&!document.hidden&&!document.querySelector('dialog[open]'))refresh().catch(e=>notice(e.message,true));},20000);
// The draft lives only in memory; credentials never enter browser storage.
let providerDraft = null, providerDirty = false, providerBusy = false, editingModel = null, modelListGeneration = 0;
const effortLabel = value => value === 'default' ? '默认' : value === 'none' ? 'none · 关闭' : value;
function loadProviderDraft(provider) {
  providerDraft = {connections:provider.connections.map(c=>({...c,key:null,clear_key:false})),light:{...provider.light},pro:{...provider.pro},expected_revision:provider.revision};
  providerDirty = false; renderProvider();
}
function renderProvider() {
  if (!providerDraft) return;
  const d=providerDraft;
  table('model-table',['名称 / 模型','API 地址','密钥','操作'],d.connections.map(c=>{
    const name=node('div',c.name);name.append(node('small',c.model));
    const actions=node('div',null,'account-actions');
    const edit=node('button','编辑','text-button');edit.addEventListener('click',()=>editModel(c.id));
    const remove=node('button','删除','text-button danger');remove.addEventListener('click',()=>{
      if([d.light.connection_id,d.pro.connection_id].includes(c.id)){notice('请先切换使用此接入的档位。',true);return;}
      confirmAction('删除模型接入','删除「'+c.name+'」？',async()=>{d.connections=d.connections.filter(x=>x.id!==c.id);providerDirty=true;renderProvider();});
    });
    actions.append(edit,remove);
    return [name,c.upstream,c.clear_key?'待清除':c.key?'待保存':c.configured?'已配置':'未配置',actions];
  }));
  for(const variant of ['light','pro']){
    const select=$(variant+'-model'),route=d[variant];select.replaceChildren();
    d.connections.forEach(c=>{const option=node('option',c.name+' · '+c.model);option.value=c.id;select.append(option);});
    select.value=route.connection_id;renderEfforts(variant);
  }
  $('provider-state').textContent=providerDirty?'未保存':'已保存';
  $('save-provider').disabled=!providerDirty;$('reset-provider').disabled=!providerDirty;
  $('new-model').disabled=d.connections.length>=32;
  if(providerBusy)document.querySelectorAll('#provider button, #provider select').forEach(c=>c.disabled=true);
}
function renderEfforts(variant){
  const route=providerDraft[variant],c=providerDraft.connections.find(c=>c.id===route.connection_id);
  const select=$(variant+'-effort');select.replaceChildren();
  if(!c)return;
  c.efforts.forEach(e=>{const option=node('option',effortLabel(e));option.value=e;select.append(option);});
  if(!c.efforts.includes(route.effort))route.effort=c.efforts[0];select.value=route.effort;
}
function providerPayload(){
  return {...providerDraft,connections:providerDraft.connections.map(({configured,...c})=>c)};
}
function editModel(id=null){
  editingModel=id;
  const c=providerDraft.connections.find(c=>c.id===id);
  $('model-form').reset();$('model-title').textContent=c?'编辑模型':'添加模型';
  $('model-name').value=c?.name||'';$('model-url').value=c?.upstream||'';$('provider-key').value=c?.key||'';
  $('provider-key').placeholder=c?.configured?'留空保留已保存密钥':'输入 API 密钥';
  $('model-clear-key').checked=c?.clear_key||false;
  $('model-id').value=c?.model||'';$('model-format').value=c?.format||'compatible';
  $('model-efforts').value=(c?.efforts||['default','none','low','medium','high']).join(',');
  $('model-context').value=c?.context_window||'';$('model-output').value=c?.max_output_tokens||'';
  $('model-options').replaceChildren();$('model-list-state').hidden=true;$('model-error').hidden=true;
  $('model-dialog').showModal();
}
function modelCandidate(){
  const old=providerDraft.connections.find(c=>c.id===editingModel);
  return {id:editingModel||'model-'+crypto.randomUUID(),name:$('model-name').value.trim()||'模型',
    upstream:$('model-url').value.trim(),key:$('provider-key').value||null,model:$('model-id').value.trim()||'pending',
    format:$('model-format').value,efforts:$('model-efforts').value.split(',').map(e=>e.trim()).filter(Boolean),
    context_window:$('model-context').value?Number($('model-context').value):null,
    max_output_tokens:$('model-output').value?Number($('model-output').value):null,
    clear_key:$('model-clear-key').checked,configured:old?.configured||false};
}
$('new-model').addEventListener('click',()=>editModel());
$('model-format').addEventListener('change',()=>{$('model-efforts').value=$('model-format').value==='deepseek'?'none,low,high,max':'default,none,low,medium,high,xhigh';});
$('model-dialog').addEventListener('close',()=>{modelListGeneration++;$('provider-key').value='';$('model-options').replaceChildren();editingModel=null;});
for(const field of ['model-url','provider-key'])$(field).addEventListener('input',()=>{modelListGeneration++;$('model-options').replaceChildren();$('model-list-state').hidden=true;});
$('model-id').addEventListener('change',()=>{
  const option=Array.from($('model-options').options).find(o=>o.value===$('model-id').value);
  if(option){$('model-context').value=option.dataset.context||'';$('model-output').value=option.dataset.output||'';}
});
$('model-form').addEventListener('submit',event=>{
  event.preventDefault();const candidate=modelCandidate();
  const allowed=['default','none','minimal','low','medium','high','xhigh','max'];
  if(!candidate.efforts.length||candidate.efforts.some(e=>!allowed.includes(e))||new Set(candidate.efforts).size!==candidate.efforts.length){
    $('model-error').textContent='推理等级可选 default、none、minimal、low、medium、high、xhigh、max。';$('model-error').hidden=false;return;
  }
  if(candidate.clear_key&&candidate.key){$('model-error').textContent='不能同时输入和清除密钥。';$('model-error').hidden=false;return;}
  if((candidate.context_window===null)!==(candidate.max_output_tokens===null)||candidate.max_output_tokens>candidate.context_window){
    $('model-error').textContent='请同时填写上下文与最大输出 Token，输出不可大于上下文。';$('model-error').hidden=false;return;
  }
  const index=providerDraft.connections.findIndex(c=>c.id===editingModel);
  if(index<0)providerDraft.connections.push(candidate);else providerDraft.connections[index]=candidate;
  providerDirty=true;$('provider-key').value='';$('model-dialog').close();renderProvider();
});
$('load-models').addEventListener('click',async()=>{
  const button=$('load-models'),generation=++modelListGeneration,session=csrf;
  const {configured,...candidate}=modelCandidate();
  button.disabled=true;$('model-list-state').textContent='正在读取…';$('model-list-state').hidden=false;
  try{
    const models=await api('provider/models','POST',candidate);
    if(generation!==modelListGeneration||session!==csrf||!$('model-dialog').open)return;
    $('model-options').replaceChildren();
    models.forEach(m=>{const option=node('option',m.id);option.value=m.id;option.dataset.context=m.context_window||'';option.dataset.output=m.max_output_tokens||'';$('model-options').append(option);});
    $('model-list-state').textContent=models.length?'已读取 '+models.length+' 个模型':'暂无模型';
  }catch(e){if(generation===modelListGeneration&&$('model-dialog').open)$('model-list-state').textContent=e.message;}
  finally{button.disabled=false;}
});
for(const variant of ['light','pro']){
  $(variant+'-model').addEventListener('change',()=>{providerDraft[variant].connection_id=$(variant+'-model').value;providerDirty=true;renderProvider();});
  $(variant+'-effort').addEventListener('change',()=>{providerDraft[variant].effort=$(variant+'-effort').value;providerDirty=true;renderProvider();});
}
$('reset-provider').addEventListener('click',()=>loadProviderDraft(data.provider));
$('provider-form').addEventListener('submit',event=>{
  event.preventDefault();if(providerBusy)return;providerBusy=true;renderProvider();
  const session=csrf;
  api('provider','PUT',providerPayload()).then(async saved=>{
    if(csrf!==session)return;data.provider=saved;loadProviderDraft(saved);notice('模型配置已保存。');await refresh();
  }).catch(e=>{if(csrf===session)notice(e.message,true);}).finally(()=>{providerBusy=false;renderProvider();});
});

initialize();
