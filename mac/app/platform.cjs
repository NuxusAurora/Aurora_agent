'use strict';
const path=require('node:path'),fs=require('node:fs/promises'),crypto=require('node:crypto');
const {run}=require('./process.cjs');
class MacPlatform{
 constructor(root,openURL,runner=run){this.root=root;this.openURL=openURL;this.run=runner;this.windows=new Map();this.elements=new Map();}
 begin(){this.windows.clear();this.elements.clear();}end(){this.begin();}
 async jxa(action,args,signal){const result=await this.run('/usr/bin/osascript',['-l','JavaScript',path.join(__dirname,'native.js'),JSON.stringify({action,...args})],{signal,timeout:20000,maximum:262144});if(result.code!==0)throw Error('macOS 操作未完成。请检查「隐私与安全性」中的辅助功能、自动化或屏幕录制权限。');return JSON.parse(result.stdout);}
 shell(script,cwd,timeout,signal){return this.run('/bin/zsh',['-f','-s'],{input:script,cwd,timeout,signal});}
 async tool(name,a,signal){
  if(name==='list_windows'){this.begin();const observed=await this.jxa('windows',{},signal);let id=0;for(const w of observed)this.windows.set(++id,{...w,expires:Date.now()+120000});return JSON.stringify([...this.windows].map(([id,w])=>({window:id,application:w.app,title:w.title})));}
  if(name==='inspect_window'){const w=this.window(a.window);const rows=await this.jxa('inspect',{window:w,depth:a.max_depth||5},signal);const output=[];for(const row of rows){const id=crypto.randomBytes(12).toString('hex');this.elements.set(id,{window:w,row,expires:Date.now()+120000});output.push({...row,path:undefined,element:id});}return JSON.stringify(output);}
  if(name==='invoke_control'||name==='set_control_value'){const e=this.elements.get(a.element);if(!e||e.expires<Date.now())throw Error('控件身份已过期，请重新检查');return JSON.stringify(await this.jxa(name==='invoke_control'?'press':'set',{window:e.window,element:e.row,value:a.value},signal));}
  if(name==='capture_window'){const w=this.window(a.window),current=await this.jxa('bounds',{window:w},signal);const [x,y,width,height]=current.bounds;if(![x,y,width,height].every(Number.isFinite)||width<=0||height<=0)throw Error('窗口范围不可用');const dir=path.join(this.root,'captures');await fs.mkdir(dir,{recursive:true});const file=path.join(dir,crypto.randomUUID()+'.png');const result=await this.run('/usr/sbin/screencapture',['-x','-R'+[x,y,width,height].map(Math.round).join(','),file],{signal,timeout:20000});if(result.code!==0)throw Error('截图失败，请检查屏幕录制权限');const data=await fs.readFile(file);if(data.length<24||data.subarray(0,8).toString('hex')!=='89504e470d0a1a0a')throw Error('未获得 PNG');return `本地截图：${file}\n${data.readUInt32BE(16)}×${data.readUInt32BE(20)}；这是屏幕矩形，可能包含遮挡。文字模型不能查看内容。`;}
  throw Error('工具未接入');
 }
 window(id){const w=this.windows.get(id);if(!w||w.expires<Date.now())throw Error('窗口身份已过期，请先列出窗口');return w;}
 async song(signal){return this.jxa('song',{},signal);}
 async media(target,signal){return this.jxa('media',{target},signal);}
 async icons(positions,signal){return this.jxa(positions?'setIcons':'icons',{positions},signal);}
 async visible(enabled,signal){const previous=await this.run('/usr/bin/defaults',['read','com.apple.finder','CreateDesktop'],{signal});const value=previous.code===0?previous.stdout.trim()!=='0':true;
  try{const write=await this.run('/usr/bin/defaults',['write','com.apple.finder','CreateDesktop','-bool',String(enabled)],{signal});if(write.code!==0)throw Error('无法更新 Finder');const restart=await this.run('/usr/bin/killall',['Finder'],{signal});if(restart.code!==0)throw Error('Finder 未刷新');const read=await this.run('/usr/bin/defaults',['read','com.apple.finder','CreateDesktop'],{signal});if(read.code!==0||(read.stdout.trim()!=='0')!==enabled)throw Error('Finder 设置读回失败');return 'Finder 图标显示设置已读回；Finder 会重新加载，桌面像素仍需观察。';}
  catch(error){await this.run('/usr/bin/defaults',['write','com.apple.finder','CreateDesktop','-bool',String(value)]).catch(()=>{});await this.run('/usr/bin/killall',['Finder']).catch(()=>{});throw error;}
 }
 async openApp(id,signal){const names={cloudmusic:'NeteaseMusic',vscode:'Visual Studio Code',word:'Microsoft Word',codex:'Codex'};if(!names[id])throw Error('软件未接入');const r=await this.run('/usr/bin/open',['-a',names[id]],{signal});if(r.code!==0)throw Error('没有找到该软件，请先安装');return '已向 macOS 发起打开 '+names[id]+'；窗口结果未确认。';}
}
module.exports={MacPlatform};
