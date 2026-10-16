const $=id=>document.getElementById(id);
const stamp=value=>value?new Date(value*1000).toLocaleString('zh-CN',{hour12:false}):'—';
let view='users',offset=0,total=0,busy=false,epoch=0,controller;
function clearRows(){ $('rows').replaceChildren();$('count').textContent='';$('previous').disabled=true;$('next').disabled=true; }
function deny(status){controller?.abort();epoch++;clearRows();$('reports').hidden=true;$('refresh').disabled=true;$('access').textContent=status===403?'仅站主管理员可查看。':'请使用站主账号登录。';$('login').hidden=false;}
async function get(path,signal){const response=await fetch('/api/v1/owner/'+path,{credentials:'same-origin',cache:'no-store',signal,headers:{Accept:'application/json'}});if(response.status===401||response.status===403){deny(response.status);throw Error('access');}if(!response.ok)throw Error('request');return response.json();}
function cell(row,value,className){const td=document.createElement('td');td.textContent=String(value??'—');if(className)td.className=className;row.append(td);}
function render(rows){
 $('caption').textContent=view==='users'?'注册用户':view==='updates'?'Aurora 更新':'下载记录';
 $('columns').replaceChildren();const heading=document.createElement('tr');
 const labels=view==='users'?['昵称','邮箱','注册状态','提交时间','完成注册时间','下载请求','最近下载']:view==='updates'?['昵称','邮箱','平台','运行版本','此前最高版本','状态','确认时间']:['昵称','邮箱','软件 / 平台','文件','请求时间'];
 for(const label of labels){const th=document.createElement('th');th.scope='col';th.textContent=label;heading.append(th);}$('columns').append(heading);
 for(const item of rows){const tr=document.createElement('tr');cell(tr,item.nickname);cell(tr,item.email);if(view==='users'){cell(tr,item.verified_at?'已完成注册':'待邮箱确认',item.verified_at?'verified':'pending');cell(tr,stamp(item.created_at));cell(tr,stamp(item.verified_at));cell(tr,item.downloads);cell(tr,stamp(item.last_download));}else if(view==='updates'){cell(tr,'Windows');cell(tr,item.version);cell(tr,item.previousVersion);cell(tr,({first:'首次确认',updated:'新版已运行',observed:'版本已运行'})[item.status]||'—');cell(tr,stamp(item.created_at));}else{const p=item.path||'';cell(tr,p.startsWith('aurora/')?'Aurora · Windows':p.startsWith('mp3cut/')?'MP3 轻剪 · Windows':p.endsWith('.deb')?'小白桌宠 · Linux':'小白桌宠 · Windows');cell(tr,p.split('/').at(-1));cell(tr,stamp(item.created_at));}$('rows').append(tr);}
}
async function load(){
 controller?.abort();controller=new AbortController();const signal=controller.signal,version=++epoch;busy=true;clearRows();$('message').textContent='正在加载…';$('refresh').disabled=true;
 const params=new URLSearchParams({q:$('search').value,limit:'25',offset:String(offset),...(view==='users'?{status:$('status').value}:view==='downloads'?{product:$('product').value}:{})});
 try{const [summary,result]=await Promise.all([get('overview',signal),get(view+'?'+params,signal)]);if(version!==epoch)return;
  if(!Array.isArray(result[view])||!Number.isSafeInteger(result.total)||!Number.isSafeInteger(summary.verifiedUsers))throw Error('invalid');
  $('verified').textContent=summary.verifiedUsers;$('pending').textContent=summary.pendingUsers;$('people').textContent=summary.downloadUsers;$('requests').textContent=summary.downloadRequests;
  $('since').textContent=view==='updates'?'新版客户端登录后确认运行版本；首次确认不代表升级，历史记录无法补录。':`统计起始：${stamp(summary.trackingSince)}。下载请求不代表文件传输完成，重复下载分别计数。`;
  total=result.total;render(result[view]);$('message').textContent=total?'':'暂无符合条件的记录';$('count').textContent=`共 ${total} 条${total?' · '+(offset+1)+'–'+Math.min(offset+25,total):''}`;$('previous').disabled=offset===0;$('next').disabled=offset+25>=total;
 }catch(error){if(version!==epoch||error.name==='AbortError')return;clearRows();$('message').textContent='加载失败，请刷新重试。';}
 finally{if(version===epoch){busy=false;$('refresh').disabled=false;}}
}
function select(next){view=next;offset=0;for(const name of ['users','downloads','updates'])$(name+'-tab').setAttribute('aria-pressed',String(view===name));$('status-label').hidden=view!=='users';$('product-label').hidden=view!=='downloads';load();}
$('users-tab').onclick=()=>select('users');$('downloads-tab').onclick=()=>select('downloads');$('updates-tab').onclick=()=>select('updates');$('filters').onsubmit=e=>{e.preventDefault();offset=0;load();};$('refresh').onclick=()=>load();$('previous').onclick=()=>{if(!busy){offset=Math.max(0,offset-25);load();}};$('next').onclick=()=>{if(!busy&&offset+25<total){offset+=25;load();}};
window.addEventListener('pagehide',()=>{controller?.abort();epoch++;clearRows();$('reports').hidden=true;});
window.addEventListener('pageshow',event=>{if(event.persisted)location.reload();});
try{const response=await fetch('/api/v1/session',{credentials:'same-origin',cache:'no-store'});if(!response.ok)throw Error();const session=await response.json();if(session.user?.role!=='owner'||!session.user.emailVerified)deny(session.user?403:401);else{$('access').textContent=session.user.email;$('reports').hidden=false;await load();}}catch{$('access').textContent='暂时无法验证管理员身份，请刷新重试。';$('login').hidden=false;}
