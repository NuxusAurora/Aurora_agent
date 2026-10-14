'use strict';
// Real Kestrel processes; isolated accounts/data and a local model fixture. No production keys.
const http=require('node:http'),fs=require('node:fs/promises'),path=require('node:path'),crypto=require('node:crypto'),assert=require('node:assert/strict'),{spawn}=require('node:child_process');
const base=process.env.AURORA_SHARED_TEST_ROOT,winDll=process.env.AURORA_WIN_TEST_DLL,macDll=process.env.AURORA_MAC_TEST_DLL;
if(!base||!winDll||!macDll)throw Error('Specify isolated test root and both candidate DLLs');
const root=path.join(base,'run-'+Date.now()),children=[],servers=[];let passed=0,requests=0,dropSettle=true,dropReserve=true,reserveAttempts=0,settleAttempts=0,releaseHold,holdNext=false,lastSystem='',errors='';
const key=()=>crypto.randomBytes(32).toString('base64url'),maintenance=key(),macMaintenance=key(),federation=key();
function check(value,name){assert.ok(value,name);passed++;process.stdout.write('PASS '+name+'\n');}
async function body(req){const chunks=[];for await(const c of req)chunks.push(c);return Buffer.concat(chunks);}
async function listen(server){servers.push(server);await new Promise(r=>server.listen(0,'127.0.0.1',r));return 'http://127.0.0.1:'+server.address().port+'/';}
async function freePort(){const s=http.createServer();await new Promise(r=>s.listen(0,'127.0.0.1',r));const p=s.address().port;await new Promise(r=>s.close(r));return p;}
async function wait(fn){const end=Date.now()+30000;while(Date.now()<end){if(await fn())return;await new Promise(r=>setTimeout(r,40));}throw Error('Fixture timeout: '+errors);}
function start(dll,env){const child=spawn('dotnet',[dll],{windowsHide:true,env:{...process.env,...env},stdio:['ignore','ignore','pipe']});children.push(child);child.stderr.on('data',b=>errors+=b.toString());return child;}
async function send(url,route,{method='GET',token,headers={},data,signal}={}){const r=await fetch(new URL(route,url),{method,headers:{...(data?{'Content-Type':'application/json'}:{}),...(token?{Authorization:'Bearer '+token}:{}),...headers},...(data?{body:JSON.stringify(data)}:{}),signal});const text=await r.text();let result;try{result=JSON.parse(text);}catch{result=text;}return {status:r.status,data:result,cookie:r.headers.get('set-cookie')?.split(';')[0],headers:r.headers};}
(async()=>{
 await fs.mkdir(root,{recursive:true});
 const provider=await listen(http.createServer(async(req,res)=>{res.setHeader('Content-Type','application/json');if(req.url==='/models'){res.end(JSON.stringify({data:[{id:'deepseek-flash',context_window:1000000,max_output_tokens:65536}]}));return;}const input=JSON.parse((await body(req)).toString());requests++;lastSystem=input.messages[0].content;if(holdNext){holdNext=false;await new Promise(r=>releaseHold=r);}res.end(JSON.stringify({choices:[{finish_reason:'stop',message:{role:'assistant',content:JSON.stringify({reply:'fixture answer',actions:[]})}}],usage:{prompt_tokens:20,completion_tokens:17,total_tokens:37}}));}));
 const winPort=await freePort(),win='http://127.0.0.1:'+winPort+'/';
 start(winDll,{AURORA_GATEWAY_URLS:win,AURORA_GATEWAY_DATA:path.join(root,'win'),AURORA_GATEWAY_ADMIN_KEY:maintenance,AURORA_MAC_FEDERATION_KEY:federation,DEEPSEEK_API_KEY:'fixture-key-only-123456789',AURORA_DEEPSEEK_URL:provider});
 await wait(async()=>{try{return (await send(win,'health')).status===200;}catch{return false;}});
 const authority=await listen(http.createServer(async(req,res)=>{try{const bytes=await body(req),headers=Object.fromEntries(Object.entries(req.headers).filter(([k])=>!['content-length','transfer-encoding','connection'].includes(k)));const r=await new Promise((resolve,reject)=>{const call=http.request(new URL(req.url,win),{method:req.method,headers:{...headers,'Content-Length':bytes.length}},resolve);call.on('error',reject);call.end(bytes);});const result=await body(r);if(req.url==='/internal/mac/reserve'){reserveAttempts++;if(dropReserve){dropReserve=false;res.destroy();return;}}if(req.url==='/internal/mac/settle'){settleAttempts++;if(dropSettle){dropSettle=false;res.destroy();return;}}res.writeHead(r.statusCode,Object.fromEntries(Object.entries(r.headers).filter(([k])=>!['content-length','transfer-encoding','connection'].includes(k))));res.end(result);}catch{res.writeHead(503);res.end('{}');}}));
 const mac='http://127.0.0.1:'+await freePort()+'/';
 start(macDll,{AURORA_GATEWAY_URLS:mac,AURORA_GATEWAY_DATA:path.join(root,'mac'),AURORA_GATEWAY_ADMIN_KEY:macMaintenance,AURORA_IDENTITY_URL:authority,AURORA_MAC_FEDERATION_KEY:federation,DEEPSEEK_API_KEY:'fixture-key-only-123456789',AURORA_DEEPSEEK_URL:provider});
 await wait(async()=>{try{return (await send(mac,'health')).status===200;}catch{return false;}});
 check((await send(mac,'health')).data.identity_mode==='shared','Mac starts in shared identity mode');
 check(!(await fs.readdir(path.join(root,'mac'))).some(n=>['accounts.json','tokens.json','ledger.lock','api-keys.json'].includes(n)),'Mac does not open an independent account or quota file');
 check((await send(win,'internal/mac/resolve',{method:'POST',data:{}})).status===401,'internal identity rejects missing federation credential');
 const issued=(await send(win,'admin/tokens',{method:'POST',token:maintenance,data:{label:'shared fixture',token_limit:1000000,valid_days:30,variants:['light','pro']}})).data;
 await send(win,'admin/accounts',{method:'POST',token:maintenance,data:{username:'shared_user',password:'SharedFixture!234',token_id:issued.info.id,administrator:true}});
 const login=await send(mac,'v1/login',{method:'POST',data:{username:'shared_user',password:'SharedFixture!234'}});check(login.status===200,'Mac login authenticates the existing Windows account');
 const session=login.data.access_token;check((await send(win,'v1/token',{token:session})).data.id===issued.info.id,'Mac-issued desktop credential also works at Windows endpoint');
 check((await send(mac,'v1/token-reminder',{token:session})).data.quota.id===issued.info.id,'Mac reminder reads the same authoritative quota');
 const browser=await send(mac,'auth/login',{method:'POST',headers:{Origin:mac.slice(0,-1)},data:{username:'shared_user',password:'SharedFixture!234'}});check(browser.status===200&&browser.cookie,'shared browser login survives the Mac proxy; HTTP '+browser.status+' '+(browser.data?.code||''));
 const profile=await send(mac,'client/session',{headers:{Cookie:browser.cookie}});const api=await send(mac,'client/keys',{method:'POST',headers:{Cookie:browser.cookie,Origin:mac.slice(0,-1),'X-CSRF-Token':profile.data.csrf},data:{name:'both platforms'}});const apiKey=api.data.key;
 const verifier=key(),state=key(),startLogin=await send(mac,'v1/browser-login/start',{method:'POST',data:{redirect_uri:'http://127.0.0.1:54321/aurora/callback/',state,code_challenge:crypto.createHash('sha256').update(verifier).digest('base64url')}});
 const authorize=await send(mac,'client/desktop',{method:'POST',headers:{Cookie:browser.cookie,Origin:mac.slice(0,-1),'X-CSRF-Token':profile.data.csrf},data:{request_id:startLogin.data.request_id}});
 const callback=new URL(authorize.data.redirect_uri),exchange={request_id:startLogin.data.request_id,code:callback.searchParams.get('code'),code_verifier:verifier};
 const desktopExchange=await send(mac,'v1/browser-login/exchange',{method:'POST',data:exchange});
 check(callback.searchParams.get('state')===state&&desktopExchange.status===200&&(await send(win,'v1/token',{token:desktopExchange.data.access_token})).data.id===issued.info.id,'Mac S256 browser callback issues a shared Windows-valid desktop credential');
 check((await send(mac,'v1/browser-login/exchange',{method:'POST',data:exchange})).status!==200,'shared desktop authorization code remains single-use');
 check(api.status===200&&(await send(win,'v1/token',{token:apiKey})).data.id===issued.info.id,'one API key works on both platforms');
 check((await send(mac,'client/keys',{method:'POST',headers:{Cookie:browser.cookie,Origin:'https://evil.invalid','X-CSRF-Token':profile.data.csrf},data:{name:'wrong origin'}})).status===403,'shared account proxy preserves cross-origin rejection');
 const admin=await send(mac,'admin/login',{method:'POST',headers:{Origin:mac.slice(0,-1)},data:{username:'shared_user',password:'SharedFixture!234'}});
 check(admin.status===200&&(await send(mac,'admin/accounts',{headers:{Cookie:admin.cookie}})).data.some(a=>a.username==='shared_user'),'one admin page manages the common accounts');
 const adminSession=await send(mac,'admin/session',{headers:{Cookie:admin.cookie}});
 check((await send(mac,'admin/provider',{headers:{Cookie:admin.cookie}})).data.configured,'common admin identity can view independent Mac provider configuration');
 check((await send(mac,'admin/provider',{method:'PUT',headers:{Cookie:admin.cookie,Origin:mac.slice(0,-1),'X-Aurora-CSRF':'invalid'},data:{clear_key:true}})).status===403,'Mac provider command preserves shared admin CSRF validation');
 const routeUpdate=await send(mac,'admin/provider',{method:'PUT',headers:{Cookie:admin.cookie,Origin:mac.slice(0,-1),'X-Aurora-CSRF':adminSession.data.csrf},data:{light_model:'deepseek-flash',pro_model:'deepseek-flash',expected_revision:0}});
 check(routeUpdate.status===200&&(await send(win,'admin/provider',{token:maintenance})).data.revision===0,'editing independent Mac models cannot modify Windows configuration');
 check((await send(mac,'admin/overview',{headers:{Cookie:admin.cookie}})).data.provider.revision===1,'Mac overview combines shared quotas with its own provider snapshot');
 const request={request:'读取当前目录',variant:'light',state:{version:1,revision:0,widgets:[]},screen:{x:0,y:0,width:1440,height:900},conversation:'[]',icon_configuration:'Finder',look_configuration:'',dock_item_ids:[],local_tools_available:true,native_tools_available:true};
 const plan=await send(mac,'v1/plan',{method:'POST',token:apiKey,data:request});check(plan.status===200&&plan.data.plan.reply==='fixture answer','Mac plans through its own actual Kestrel engine');
 check(lastSystem.includes('macOS桌面助手')&&lastSystem.includes('/bin/zsh')&&!lastSystem.includes('Windows桌面助手'),'shared identity never replaces the Mac system prompt');
 check(settleAttempts>=2&&(await send(win,'v1/token',{token:apiKey})).data.used_tokens===37,'lost settlement reply retries without double charging');
 check(reserveAttempts>=2&&requests===1,'lost reservation reply cannot duplicate upstream execution');
 await send(win,'v1/plan',{method:'POST',token:apiKey,data:{...request,icon_configuration:'Windows'}});
 check((await send(mac,'v1/token',{token:apiKey})).data.used_tokens===74,'Windows and Mac actual HTTP requests charge one counter');
 holdNext=true;const busy=send(mac,'v1/plan',{method:'POST',token:apiKey,data:request});await wait(()=>!!releaseHold);
 check((await send(win,'v1/plan',{method:'POST',token:apiKey,data:request})).status===429,'concurrent Windows request cannot race a Mac reservation');
 releaseHold();releaseHold=null;await busy;
 check((await send(mac,'v1/recovery/verify-password',{method:'POST',token:session,data:{password:'SharedFixture!234'}})).status===204,'Mac recovery verifies the shared account password');
 await send(mac,'client/keys/'+api.data.info.id,{method:'DELETE',headers:{Cookie:browser.cookie,Origin:mac.slice(0,-1),'X-CSRF-Token':profile.data.csrf}});
 check((await send(mac,'v1/token',{token:apiKey})).status===401&&(await send(win,'v1/token',{token:apiKey})).status===401,'one revocation applies to both platforms');
 check((await send(mac,'admin/tokens',{headers:{Cookie:admin.cookie}})).data.some(t=>t.id===issued.info.id&&t.used_tokens===111),'one management page shows combined actual usage');
 await send(mac,'v1/logout',{method:'POST',token:session,data:{}});check((await send(win,'v1/token',{token:session})).status===401,'shared logout invalidates the same desktop credential at both ports');
 const serialized=JSON.stringify(await send(mac,'admin/overview',{headers:{Cookie:admin.cookie}}));check(!serialized.includes(federation)&&!serialized.includes('fixture-key')&&!serialized.includes(apiKey),'management snapshots never expose federation, provider or user keys');
 const cancelQuota=(await send(win,'admin/tokens',{method:'POST',token:maintenance,data:{label:'cancellation fixture',token_limit:1000000,valid_days:30,variants:['light','pro']}})).data;
 holdNext=true;const control=new AbortController(),cancelled=send(mac,'v1/plan',{method:'POST',token:cancelQuota.token,data:request,signal:control.signal}).catch(()=>{});await wait(()=>!!releaseHold);control.abort();await cancelled;
 await wait(async()=>(await send(win,'v1/token',{token:cancelQuota.token})).data.reserved_tokens===0);
 check((await send(win,'v1/token',{token:cancelQuota.token})).data.reserved_tokens===0,'client cancellation settles through the authority without leaving the account busy');releaseHold();releaseHold=null;
 const record={passed,requests,real_kestrel_processes:2,fixture_provider:true,fixture_accounts:true,production_called:false};await fs.writeFile(path.join(root,'result.json'),JSON.stringify(record,null,2));process.stdout.write(JSON.stringify(record)+'\n');
})().catch(e=>{process.stderr.write(e.stack+'\n');process.exitCode=1;}).finally(async()=>{releaseHold?.();for(const child of children)child.kill();await Promise.all(servers.map(s=>new Promise(r=>{s.closeAllConnections();s.close(r);})));});
