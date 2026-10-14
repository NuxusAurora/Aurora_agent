'use strict';
// Actual main composition + real hidden Electron windows; cipher/network/dialog are fixtures.
const electron=require('electron'),Module=require('node:module'),fs=require('node:fs/promises'),path=require('node:path'),assert=require('node:assert/strict');
const fixtureRoot=process.env.AURORA_MAC_TEST_DATA;if(!fixtureRoot)throw Error('独立测试目录必需');const root=path.join(fixtureRoot,'run-'+Date.now());process.env.AURORA_MAC_TEST_DATA=root;
const {app,BrowserWindow}=electron;app.setPath('userData',path.join(root,'profile'));app.disableHardwareAcceleration();process.argv.push('--ui-check');
const fixtureWindows=[];class Hidden extends BrowserWindow{constructor(o){super({...o,show:false});fixtureWindows.push(this);}show(){}showInactive(){}}
const handlers=new Map();let menu=[],plans=[],aborted=0,passed=0;
const cipher={isEncryptionAvailable:()=>true,encryptString:s=>Buffer.from(s),decryptString:b=>b.toString()};
const fake={...electron,BrowserWindow:Hidden,ipcMain:{handle:(name,fn)=>{handlers.set(name,fn);electron.ipcMain.handle(name,fn);}},safeStorage:cipher,Tray:class{setToolTip(){}setContextMenu(){}on(){}},Menu:{setApplicationMenu(){},buildFromTemplate:t=>({popup:()=>{menu=t;}})},dialog:{showErrorBox:(_t,m)=>{throw Error(m);},showMessageBox:async()=>({response:1})},shell:{openExternal:async()=>{},openPath:async()=>''}};
const load=Module._load;Module._load=function(name,parent,isMain){return name==='electron'?fake:load.call(this,name,parent,isMain);};
const quota={revoked:false,expires_at:new Date(Date.now()+86400000).toISOString(),token_limit:1000000,used_tokens:1,reserved_tokens:0,variants:['light','pro']};
global.fetch=async(url,options={})=>{const u=new URL(url);if(u.pathname==='/health')return new Response('{"platform":"macos"}');if(u.pathname==='/v1/token-reminder')return new Response(JSON.stringify({quota,reminder_threshold:0}));if(u.pathname==='/v1/plan'){
 const input=JSON.parse(options.body);plans.push(input.request);
 await new Promise((resolve,reject)=>{const timer=setTimeout(resolve,plans.length===1?1000:10);options.signal.addEventListener('abort',()=>{clearTimeout(timer);aborted++;reject(options.signal.reason);},{once:true});});options.signal.throwIfAborted();
 return new Response(JSON.stringify({type:'progress',activity:'checking'})+'\n'+JSON.stringify({type:'result',reply:{used_tokens:1,plan:{reply:'已收到最新方向',actions:[]},task_complete:true,memory_changes:[]}})+'\n',{headers:{'content-type':'application/x-ndjson'}});
 }throw Error('Unexpected fixture route '+u.pathname);};
function check(value,name){assert.ok(value,name);passed++;process.stdout.write('PASS '+name+'\n');}
async function waitFor(fn){const end=Date.now()+10000;while(Date.now()<end){if(await fn())return;await new Promise(r=>setTimeout(r,20));}throw Error('fixture readiness timeout; plans='+plans.length+'; windows='+JSON.stringify(BrowserWindow.getAllWindows().map(w=>w.webContents.getURL())));}
const syncFs=require('node:fs');syncFs.mkdirSync(root,{recursive:true});syncFs.writeFileSync(path.join(root,'connection.json'),JSON.stringify({version:1,encrypted:cipher.encryptString(JSON.stringify({kind:'key',username:'API key',endpoint:'http://127.0.0.1:5285/',access_token:'aurora_key_'+'a'.repeat(43),quota})).toString('base64')}));require('../app/main.cjs');
(async()=>{await app.whenReady();
 await waitFor(()=>fixtureWindows.some(w=>!w.isDestroyed()&&w.webContents.getURL().includes('mode=chat')));const chat=fixtureWindows.find(w=>!w.isDestroyed()&&w.webContents.getURL().includes('mode=chat')),event={sender:chat.webContents,senderFrame:chat.webContents.mainFrame};const invoke=(name,...args)=>handlers.get(name)(event,...args);
 let readinessError='';await waitFor(async()=>{try{return (await invoke('snapshot','chat')).history!=null;}catch(e){if(readinessError!==e.message){readinessError=e.message;process.stderr.write('snapshot fixture: '+e.message+' ; frame='+event.senderFrame.url+'\n');}return false;}});
 const first=invoke('submit','写一份报告');await waitFor(()=>plans.length===1);check((await invoke('snapshot','chat')).busy,'main publishes active request');await invoke('submit','改成中文');await first;await waitFor(async()=>plans.length===2&&!(await invoke('snapshot','chat')).busy);
 check(aborted===1,'in-flight steering aborts old request');check(plans[1].includes('写一份报告')&&plans[1].includes('最新用户补充：改成中文'),'steering retains original goal and latest user wording');
 const data=await invoke('snapshot','chat');check(data.history.filter(r=>r.role==='assistant'&&r.text==='已收到最新方向').length===1,'only the latest complete response is published');check(!data.busy&&!data.activity,'activity and busy state settle after cleanup');
 await invoke('more');await menu.find(item=>item.label==='一键批准').click();check((await invoke('snapshot','chat')).one_click,'human menu action enables session-only approval');check(!(await fs.readFile(path.join(root,'preferences.json'),'utf8')).includes('one_click'),'approval is not persisted');
 const before=data.history.length;await invoke('new-chat');check((await invoke('snapshot','chat')).history.length===0&&before>0,'new conversation resets visible history after archive');
 const archive=await fs.readdir(path.join(root,'archive'));check(archive.length===1,'new conversation has a durable independent archive');
 process.stdout.write(JSON.stringify({passed,electron:process.versions.electron,platform:process.platform,fixture_cipher:true,fixture_network:true,mac_hardware_verified:false})+'\n');app.quit();
})().catch(e=>{process.stderr.write(e.stack+'\n');app.exit(1);});
