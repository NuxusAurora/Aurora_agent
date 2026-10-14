'use strict';
const crypto=require('node:crypto'),fs=require('node:fs/promises'),path=require('node:path');
const scripts=require('./browser-scripts.cjs');
function browserURL(value){const u=new URL(value);if(!['http:','https:'].includes(u.protocol)||u.username||u.password)throw Error('浏览器只支持无凭据HTTP/HTTPS地址');return u.href;}
class Browser {
  constructor({BrowserWindow,session,store,workspace,resolve}) {Object.assign(this,{BrowserWindow,store,workspace,resolve});this.tabs=new Map();this.saved=[];this.pending=new Set();this.download=null;this.session=session.fromPartition('persist:aurora-browser');this.session.setPermissionRequestHandler((_w,_p,callback)=>callback(false));this.session.on('will-download',(event,item,wc)=>this.onDownload(event,item,wc));}
  get pendingVerification(){return [...this.pending].map(id=>'浏览器 '+id+' 的操作后验证').join('；');}
  begin(verification=''){this.pending=new Set([...verification.matchAll(/浏览器 ([a-f0-9-]+) 的操作后验证/g)].map(m=>m[1]));}
  async load(){this.saved=await this.store.read('browser-tabs.json',[],v=>Array.isArray(v)&&v.every(t=>typeof t.id==='string'&&typeof t.url==='string'));}
  async persist(){const all=new Map(this.saved.map(t=>[t.id,t]));for(const [id,t]of this.tabs)all.set(id,{id,url:t.win.webContents.getURL()});this.saved=[...all.values()].filter(t=>/^https?:/.test(t.url));await this.store.write('browser-tabs.json',this.saved);}
  async open(url,id=crypto.randomUUID(),signal){
    url=browserURL(url);const win=new this.BrowserWindow({width:1080,height:760,show:true,title:'Aurora 浏览器',webPreferences:{partition:'persist:aurora-browser',nodeIntegration:false,contextIsolation:true,sandbox:true,webSecurity:true}});
    const t={win,frame:'',context:null};this.tabs.set(id,t);
    win.webContents.setWindowOpenHandler(()=>({action:'deny'}));win.webContents.on('will-attach-webview',e=>e.preventDefault());
    win.webContents.on('will-navigate',(e,u)=>{try{browserURL(u);}catch{e.preventDefault();}});
    win.webContents.on('did-navigate',()=>{t.context=null;t.frame='';this.persist().catch(()=>{});});
    win.on('closed',()=>{this.tabs.delete(id);t.context=null;});
    const abort=()=>{if(this.tabs.get(id)===t)this.tabs.delete(id);if(!win.isDestroyed())win.destroy();};signal?.addEventListener('abort',abort,{once:true});
    try{signal?.throwIfAborted();win.webContents.debugger.attach('1.3');await win.loadURL(url);signal?.throwIfAborted();await this.persist();return {tab:id,url:win.webContents.getURL()};}catch(e){if(!win.isDestroyed())win.close();throw e;}finally{signal?.removeEventListener('abort',abort);}
  }
  tab(id){const t=this.tabs.get(id);if(!t||t.win.isDestroyed())throw Error('浏览器标签不存在；请重新打开或恢复');return t;}
  describe(a){if(!a.tab)return {};const t=this.tab(a.tab);const element=a.element?t.descriptors?.get(a.element):null;return {page_url:t.win.webContents.getURL(),...(element?{control:element.label,control_type:element.type}:{}),...(a.frame_id?{frame_id:a.frame_id}:{})};}
  async frames(t){const tree=await t.win.webContents.debugger.sendCommand('Page.getFrameTree');const out=[];function walk(node){out.push({frame_id:node.frame.id,url:node.frame.url,name:node.frame.name||''});for(const child of node.childFrames||[])walk(child);}walk(tree.frameTree);return out;}
  async context(t){if(t.context)return t.context;const frames=await this.frames(t),id=t.frame||frames[0].frame_id;if(!frames.some(f=>f.frame_id===id))throw Error('页面框架已经失效');const world=await t.win.webContents.debugger.sendCommand('Page.createIsolatedWorld',{frameId:id,worldName:'AuroraObservation',grantUniveralAccess:false});t.context=world.executionContextId;return t.context;}
  async evaluate(t,code,args={},byValue=true){const contextId=await this.context(t);const result=await t.win.webContents.debugger.sendCommand('Runtime.evaluate',{expression:`(()=>{const args=${JSON.stringify(args)};${code}})()`,contextId,returnByValue:byValue,awaitPromise:true,userGesture:true});if(result.exceptionDetails)throw Error(result.exceptionDetails.exception?.description||'页面操作失败');return byValue?result.result.value:result.result.objectId;}
  async tool(name,a,signal){
    const timed=AbortSignal.timeout(30000),combined=signal?AbortSignal.any([signal,timed]):timed;combined.throwIfAborted();
    let abort;const cancelled=new Promise((_r,reject)=>{abort=()=>{const t=a.tab?this.tabs.get(a.tab):null;if(t&&!t.win.isDestroyed()){t.win.webContents.stop();t.win.webContents.debugger.sendCommand('Runtime.terminateExecution').catch(()=>{});}reject(combined.reason||Error('浏览器操作已取消'));};combined.addEventListener('abort',abort,{once:true});});
    try{return await Promise.race([this.dispatch(name,a,combined),cancelled]);}finally{combined.removeEventListener('abort',abort);}
  }
  async dispatch(name,a,signal){signal?.throwIfAborted();
    if(name==='browser_tabs')return JSON.stringify({tabs:[...this.tabs].map(([id,t])=>({tab:id,url:t.win.webContents.getURL()})),saved:this.saved});
    if(name==='browser_open')return JSON.stringify(await this.open(a.url,undefined,signal));
    if(name==='browser_restore'){if(this.tabs.has(a.tab))return this.tool('browser_inspect',a,signal);const old=this.saved.find(t=>t.id===a.tab);if(!old)throw Error('没有此保存标签');return JSON.stringify(await this.open(old.url,old.id,signal));}
    const t=this.tab(a.tab),wc=t.win.webContents;
    if(name==='browser_frame'){const frames=await this.frames(t);if(a.frame_id&&!frames.some(f=>f.frame_id===a.frame_id))throw Error('框架身份无效');t.frame=a.frame_id;t.context=null;return JSON.stringify({selected:a.frame_id||frames[0].frame_id});}
    if(name==='browser_navigate'){t.context=null;t.frame='';await wc.loadURL(browserURL(a.url));return this.tool('browser_inspect',a,signal);}
    if(name==='browser_inspect'){const value=await this.evaluate(t,scripts.inspect);t.descriptors=new Map(value.elements.map(e=>[e.element,e]));value.frames=await this.frames(t);return JSON.stringify(value);}
    if(['browser_click','browser_type','browser_select','browser_upload','browser_download'].includes(name)){
      if(name==='browser_upload'){
        const location=await this.resolve(a.path),stat=await fs.lstat(location.target);if(!stat.isFile()||stat.size>20*1024*1024)throw Error('上传仅支持20MiB内普通文件');
        const objectId=await this.evaluate(t,scripts.target+`if(e.tagName!=='INPUT'||e.type!=='file')throw Error('不是文件输入框');return e;`,a,false);
        try{await wc.debugger.sendCommand('DOM.setFileInputFiles',{files:[location.target],objectId});}finally{await wc.debugger.sendCommand('Runtime.releaseObject',{objectId}).catch(()=>{});}
      }else if(name==='browser_download'){
        if(this.download)throw Error('已有下载进行中');
        const completed=new Promise((resolve,reject)=>{this.download={wc,resolve,reject,signal};});completed.catch(()=>{});
        const abort=()=>{this.download?.item?.cancel();this.download?.reject(signal.reason||Error('下载取消'));};signal?.addEventListener('abort',abort,{once:true});
        const timer=setTimeout(()=>{this.download?.item?.cancel();this.download?.reject(Error('下载超时'));},30000);
        try{await this.evaluate(t,scripts.click,a);const value=await completed;this.pending.add(a.tab);return JSON.stringify(value);}finally{clearTimeout(timer);signal?.removeEventListener('abort',abort);this.download=null;}
      }else await this.evaluate(t,scripts[name==='browser_click'?'click':name==='browser_type'?'type':'select'],a);
      signal?.throwIfAborted();this.pending.add(a.tab);return '已执行网页操作，必须 browser_verify 读回目标结果';
    }
    if(name==='browser_verify'){const result=await this.evaluate(t,scripts.verify,a);if(!result.matched)throw Error('网页结果验证未通过');this.pending.delete(a.tab);return JSON.stringify(result);}
    if(name==='browser_capture'){await fs.mkdir(path.join(this.workspace,'captures'),{recursive:true});const image=await wc.capturePage(undefined,{stayHidden:!t.win.isVisible(),stayAwake:true});signal?.throwIfAborted();if(image.isEmpty())throw Error('浏览器未产生可用像素');const file=path.join(this.workspace,'captures',crypto.randomUUID()+'.png');await fs.writeFile(file,image.toPNG(),{flag:'wx',mode:0o600});return JSON.stringify({path:file,...image.getSize()});}
    if(name==='browser_key'){
      await this.evaluate(t,`if(document.activeElement?.type==='password')throw Error('密码必须手动输入');return true;`);
      const key=a.key==='Control+A'?'A':a.key,modifiers=a.key==='Control+A'?['meta']:[];wc.sendInputEvent({type:'keyDown',keyCode:key,modifiers});wc.sendInputEvent({type:'keyUp',keyCode:key,modifiers});this.pending.add(a.tab);return '已发送按键，须验证结果';
    }
    if(name==='browser_scroll'){await this.evaluate(t,`scrollBy(0,args.delta);return true;`,a);return this.tool('browser_inspect',a,signal);}
    if(name==='browser_history'){t.context=null;t.frame='';if(a.direction==='reload')wc.reload();else if(a.direction==='back'&&wc.navigationHistory.canGoBack())wc.navigationHistory.goBack();else if(a.direction==='forward'&&wc.navigationHistory.canGoForward())wc.navigationHistory.goForward();else throw Error('没有相应浏览记录');return '已发起页面导航，请重新读取';}
    if(name==='browser_wait'){const until=Date.now()+(a.timeout_seconds||10)*1000;while(Date.now()<until){signal?.throwIfAborted();const value=JSON.parse(await this.tool('browser_inspect',a,signal));if(value.text.includes(a.text))return JSON.stringify(value);await new Promise(r=>setTimeout(r,250));}throw Error('等待页面文字超时');}
    if(name==='browser_close'){if(this.pending.has(a.tab))throw Error('此标签仍有操作待验证');t.win.close();this.saved=this.saved.filter(s=>s.id!==a.tab);await this.store.write('browser-tabs.json',this.saved);return '已关闭此标签';}
    throw Error('浏览器工具未接入');
  }
  onDownload(event,item,wc){const current=this.download;if(!current||current.wc!==wc||current.item){event.preventDefault();return;}current.item=item;
    const ext=path.extname(item.getFilename()).slice(0,12).replace(/[^.a-z0-9]/gi,''),target=path.join(this.workspace,crypto.randomUUID()+ext);item.setSavePath(target);
    item.on('updated',()=>{if(item.getReceivedBytes()>20*1024*1024||item.getTotalBytes()>20*1024*1024)item.cancel();});
    item.once('done',async(_e,state)=>{try{if(state!=='completed'||item.getReceivedBytes()>20*1024*1024)throw Error('下载失败或超出20MiB');const data=await fs.readFile(target);current.resolve({path:target,bytes:data.length,sha256:crypto.createHash('sha256').update(data).digest('hex')});}catch(e){await fs.rm(target,{force:true}).catch(()=>{});current.reject(e);}});
  }
  close(){this.download?.item?.cancel();this.download?.reject(Error('浏览器已关闭'));for(const t of this.tabs.values())t.win.destroy();this.tabs.clear();}
}
module.exports={Browser,browserURL};
