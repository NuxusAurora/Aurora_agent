'use strict';
// Hidden Electron fixture. Never connects to a production gateway or macOS adapters.
const {app,BrowserWindow,session,protocol,nativeImage}=require('electron');
const fs=require('node:fs/promises'),path=require('node:path'),http=require('node:http'),assert=require('node:assert/strict');
const {Browser}=require('../app/browser.cjs'),{CustomWidgets}=require('../app/widgets.cjs'),{Store}=require('../app/storage.cjs'),{Images}=require('../app/images.cjs');
const root=process.env.AURORA_MAC_TEST_DATA;if(!root)throw Error('请用AURORA_MAC_TEST_DATA指定独立空测试目录');
app.setPath('userData',path.join(root,'profile'));
app.disableHardwareAcceleration(); // Deterministic hidden fixture, independent of the user's GPU compositor.
app.on('window-all-closed',()=>{}); // Keep fixture assertions alive after the last hidden window closes.
protocol.registerSchemesAsPrivileged([{scheme:'aurora-widget',privileges:{standard:true,secure:true}}]);
class HiddenWindow extends BrowserWindow{constructor(options){super({...options,show:false,webPreferences:{...options.webPreferences,offscreen:true,backgroundThrottling:false}});}show(){}showInactive(){}}
let browser,widgets,server;let passed=0;
function check(ok,label){assert.ok(ok,label);passed++;process.stdout.write('PASS '+label+'\n');}
app.whenReady().then(async()=>{
 await fs.mkdir(root,{recursive:true});const store=new Store(root),workspace=path.join(root,'workspace');await fs.mkdir(workspace,{recursive:true});let unwanted=0;
 server=http.createServer((req,res)=>{if(req.url==='/slow')return;if(req.url==='/blocked'){unwanted++;res.end('blocked');return;}res.setHeader('Content-Type','text/html; charset=utf-8');res.end('<body><input id="name" aria-label="Name"><input type="password" aria-label="Password" value="fixture-only-private"><select aria-label="Choice"><option value="one">One</option><option value="two">Two</option></select><input type="file" aria-label="Upload"><button onclick="document.getElementById(\'result\').textContent=\'已保存\'">保存</button><p id="result">待保存</p></body>');});
 await new Promise(r=>server.listen(0,'127.0.0.1',r));const url='http://127.0.0.1:'+server.address().port;
 browser=new Browser({BrowserWindow:HiddenWindow,session,store,workspace,resolve:async p=>({target:path.resolve(workspace,p),external:false})});await browser.load();const opened=await browser.tool('browser_open',{url},new AbortController().signal),tab=JSON.parse(opened).tab;
 const inspect=()=>browser.tool('browser_inspect',{tab}).then(JSON.parse);let page=await inspect();
 check(!JSON.stringify(page).includes('fixture-only-private'),'password value absent from page inspection');
 const password=page.elements.find(e=>e.password);await assert.rejects(browser.tool('browser_type',{tab,element:password.element,value:'forbidden'}));passed++;process.stdout.write('PASS protected password input rejected\n');
 const name=page.elements.find(e=>e.label==='Name');await browser.tool('browser_type',{tab,element:name.element,value:'真实输入'});
 await assert.rejects(browser.tool('browser_click',{tab,element:name.element}));passed++;process.stdout.write('PASS stale observed identity rejected\n');
 page=await inspect();check(page.elements.find(e=>e.label==='Name').value==='真实输入','text input is read back from actual DOM');
 const select=page.elements.find(e=>e.tag==='SELECT');await browser.tool('browser_select',{tab,element:select.element,value:'two'});page=await inspect();check(page.elements.find(e=>e.tag==='SELECT').value==='two','select operation read back');
 await fs.writeFile(path.join(workspace,'upload.txt'),'fixture-only-upload');const upload=page.elements.find(e=>e.type==='file');await browser.tool('browser_upload',{tab,element:upload.element,path:'upload.txt'});page=await inspect();check(page.elements.find(e=>e.type==='file').value.endsWith('upload.txt'),'CDP file upload targets the observed input');
 const button=page.elements.find(e=>e.label==='保存');await browser.tool('browser_click',{tab,element:button.element});check(!!browser.pendingVerification,'browser changes require post-operation verification');
 await browser.tool('browser_verify',{tab,expected_text:'已保存'});check(!browser.pendingVerification,'fresh actual page verification clears pending result');
 const pixels=JSON.parse(await browser.tool('browser_capture',{tab}));check((await fs.stat(pixels.path)).size>20,'actual browser screenshot saved');
 const imageService=new Images({nativeImage,workspace,resolve:async file=>({target:file}),approve:async()=>true,layout:()=>({screen:{x:0,y:0,width:1280,height:800},widgets:[],reserved:[]})});
 const uploaded=await imageService.tool('view_image',{path:pixels.path},'fixture upload',new AbortController().signal);check(uploaded.image.media_type==='image/jpeg'&&Buffer.from(uploaded.image.base64,'base64').length<=131072,'actual screenshot becomes bounded JPEG pixels');
 const analysis=JSON.parse(await imageService.tool('analyze_wallpaper',{path:pixels.path,position:'fill'},'fixture',new AbortController().signal));check(analysis.fits&&!analysis.semantic_vision,'wallpaper heuristic reports layout without semantic vision claim');
 widgets=new CustomWidgets({BrowserWindow:HiddenWindow,session});const w={id:'custom-1',kind:'custom',x:0,y:0,document:{title:'Fixture',width:300,height:200,html:`<h1>待办</h1><button>添加</button><img src="${url}/blocked"><script>localStorage.setItem('count','7');fetch('${url}/blocked').catch(()=>{});</script>`}};
 await widgets.apply(w);const win=widgets.windows.get(w.id).win;await new Promise(r=>setTimeout(r,250));const isolated=await win.webContents.executeJavaScript('({node:typeof require,process:typeof process,bridge:typeof window.aurora,count:localStorage.getItem("count"),text:document.body.innerText})');
 check(isolated.node==='undefined'&&isolated.process==='undefined'&&isolated.bridge==='undefined','custom widget has no Node or host IPC bridge');check(isolated.count==='7'&&isolated.text.includes('待办'),'inline widget code and isolated storage work');check(unwanted===0,'widget external network and image requests blocked');
 await widgets.apply({...w,document:{...w.document,title:'Other',html:'<p>新的组件</p>'}});const other=await widgets.windows.get(w.id).win.webContents.executeJavaScript('localStorage.getItem("count")');check(other===null,'widget title changes isolate storage origin');
 await browser.persist();await browser.tool('browser_close',{tab});check(browser.tabs.size===0,'browser close releases its window');widgets.close();check(widgets.windows.size===0,'custom widget close releases all windows');
 const control=new AbortController();const timer=setTimeout(()=>control.abort(Error('fixture cancelled')),100);try{await assert.rejects(browser.tool('browser_open',{url:url+'/slow'},control.signal));check(browser.tabs.size===0,'cancelled pending navigation releases its new window');}finally{clearTimeout(timer);}
 process.stdout.write(JSON.stringify({passed,electron:process.versions.electron,platform:process.platform,mac_hardware_verified:false})+'\n');
}).then(()=>{browser?.close();widgets?.close();server?.close();app.exit(0);}).catch(e=>{process.stderr.write(e.stack+'\n');browser?.close();widgets?.close();server?.close();app.exit(1);});
