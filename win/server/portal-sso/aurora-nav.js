// Portal UI owns no Aurora credentials. Each entry exchanges a one-use server code.
export function createAuroraNavigation({api,getSession,showToast}) {
 const rail=document.createElement('aside');rail.className='aurora-right-nav';rail.setAttribute('aria-label','Aurora导航');
 const manage=document.createElement('button');manage.type='button';manage.textContent='管理你的Aurora';
 const admin=document.createElement('button');admin.type='button';admin.textContent='Aurora后台';admin.hidden=true;
 rail.append(manage,admin);document.querySelector('#page-content').before(rail);
 const dialog=document.createElement('dialog');dialog.className='aurora-binding';dialog.setAttribute('aria-labelledby','aurora-binding-title');
 dialog.innerHTML=`<form id="aurora-binding-form"><div class="aurora-binding-heading"><h2 id="aurora-binding-title">绑定 Aurora 账号</h2><button type="button" data-close aria-label="关闭">×</button></div><label for="aurora-username">Aurora 用户名</label><input id="aurora-username" name="username" autocomplete="username" required maxlength="64"><label for="aurora-password">Aurora 密码</label><input id="aurora-password" name="password" type="password" autocomplete="current-password" required maxlength="128"><p role="status" data-status></p><button type="submit">验证并绑定</button></form>`;
 document.body.append(dialog);
 const form=dialog.querySelector('form'),note=dialog.querySelector('[data-status]'),submit=form.querySelector('[type=submit]');
 let epoch=0,bound=false,isAdmin=false,busy=false,currentTarget='client',disposed=false,pendingConsumed=false;
 const params=new URLSearchParams(location.search);let desktopRequest=params.get('aurora_request');
 if(!/^[A-Za-z0-9_-]{43}$/.test(desktopRequest||''))desktopRequest=null;
 const entryTarget=params.get('aurora_target');
 function clear(){form.reset();note.textContent='';}
 function close(){dialog.close();clear();}
 dialog.querySelector('[data-close]').onclick=close;dialog.addEventListener('close',clear);
 function message(error){return error?.message||'请求未完成，请重试。';}
 async function refresh(){
  const mine=++epoch;bound=false;isAdmin=false;admin.hidden=true;manage.title='';
  const user=getSession()?.user;manage.disabled=!user;manage.setAttribute('aria-disabled',String(!user));
  if(!user){if(dialog.open)close();return;}
  try{const result=await api.request('/aurora/status');if(mine!==epoch)return;bound=result.bound===true;isAdmin=bound&&result.administrator===true;admin.hidden=!isAdmin;}
  catch(error){if(mine===epoch&&error?.code==='EMAIL_UNVERIFIED')manage.title='请先验证邮箱';}
 }
 async function enter(target){
  if(!getSession()?.user){showToast('请先登录');return;}
  if(busy)return;
  currentTarget=target;
  if(!getSession().user.emailVerified){showToast('请先验证邮箱');return;}
  if(!bound){note.textContent='';dialog.showModal();form.elements.username.focus();return;}
  const mine=epoch;busy=true;manage.disabled=admin.disabled=true;
  try{const payload={target};if(target==='client'&&desktopRequest)payload.request=desktopRequest;const result=await api.post('/aurora/enter',payload);
   if(mine!==epoch||disposed)return;
   if(!/^\/aurora\/sso\?code=[A-Za-z0-9_-]{43}$/.test(result.redirect))throw Error('授权地址无效');location.assign(result.redirect);
  }catch(error){if(mine!==epoch||disposed)return;showToast(message(error));if(error?.code==='portal_binding'){bound=false;if(!dialog.open)dialog.showModal();}}
  finally{busy=false;manage.disabled=!getSession()?.user;admin.disabled=false;}
 }
 manage.onclick=()=>enter('client');admin.onclick=()=>enter('admin');
 form.onsubmit=async event=>{event.preventDefault();if(!form.reportValidity()||busy)return;busy=true;submit.disabled=true;note.textContent='正在验证…';
  const mine=epoch,username=form.elements.username.value,password=form.elements.password.value;
  let proceed=false;
  try{const result=await api.post('/aurora/bind',{username,password});if(mine!==epoch||disposed)return;bound=result.bound===true;isAdmin=bound&&result.administrator===true;admin.hidden=!isAdmin;proceed=bound&&dialog.open;close();}
  catch(error){if(mine===epoch&&!disposed)note.textContent=message(error);}
  finally{form.elements.password.value='';busy=false;submit.disabled=false;}
  if(proceed)await enter(currentTarget);
 };
 function guardGuest(event){
  if(getSession()?.user)return;
  const action=event.target.closest('a[href],#launch-hall,[data-route]');if(!action)return;
  if(action.matches('[data-page],.brand,.skip-link,[data-route]'))return;
  event.preventDefault();event.stopImmediatePropagation();showToast('请先登录');
 }
 document.addEventListener('click',guardGuest,true);
 function restrict(root=document){const guest=!getSession()?.user;root.querySelectorAll('[data-aurora-download],.aurora-tool-action a,.showcase-watch[href],#launch-hall').forEach(item=>{item.classList.toggle('guest-read-only',guest);item.setAttribute('aria-disabled',String(guest));if(item.tagName==='BUTTON')item.disabled=guest;});}
 const observer=new MutationObserver(records=>{if(records.some(r=>r.addedNodes.length))restrict();});observer.observe(document.querySelector('#page-content'),{childList:true,subtree:true});
 async function sync(){restrict();await refresh();}
 async function consumePending(){if(!pendingConsumed&&entryTarget&&getSession()?.user){pendingConsumed=true;await refresh();if(disposed||!getSession()?.user)return;currentTarget=entryTarget==='admin'?'admin':'client';return enter(currentTarget);}}
 return {sync,consumePending,dispose(){disposed=true;++epoch;observer.disconnect();document.removeEventListener('click',guardGuest,true);clear();rail.remove();dialog.remove();}};
}
