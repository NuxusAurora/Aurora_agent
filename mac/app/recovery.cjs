'use strict';
const fs=require('node:fs/promises'),path=require('node:path'),crypto=require('node:crypto');
const {Store}=require('./storage.cjs');const {canonical}=require('./tools.cjs');
const digest=data=>crypto.createHash('sha256').update(data).digest('hex');
class Recovery {
  constructor({root,verifyPassword,readSetting,applySetting}){this.store=new Store(path.join(root,'recovery'));Object.assign(this,{verifyPassword,readSetting,applySetting});this.entries=[];}
  async load(){this.entries=await this.store.read('index.json',[],v=>Array.isArray(v)&&v.every(e=>/^[a-f0-9-]{36}$/.test(e.id)&&['file','setting'].includes(e.kind)&&typeof e.target==='string'));}
  async commit(next){await this.store.write('index.json',next);this.entries=next;}
  async fileBefore(target){if(this.entries.some(e=>e.kind==='file'&&e.target===target))return;let data=null,mode=0o600;try{const stat=await fs.lstat(target);if(!stat.isFile()||stat.isSymbolicLink()||stat.size>1048576)throw Error('恢复只支持1MiB内普通文件');data=await fs.readFile(target);mode=stat.mode&0o777;}catch(e){if(e.code!=='ENOENT')throw e;}
    const id=crypto.randomUUID();await this.store.write(id+'.json',{content:data?.toString('base64')??null,mode});await this.commit([...this.entries,{id,kind:'file',target,after:null,at:new Date().toISOString()}]);
  }
  async fileAfter(target){const data=await fs.readFile(target);await this.commit(this.entries.map(e=>e.kind==='file'&&e.target===target?{...e,after:digest(data)}:e));}
  async settingBefore(target){if(this.entries.some(e=>e.kind==='setting'&&e.target===target))return;const value=await this.readSetting(target),id=crypto.randomUUID();await this.store.write(id+'.json',{value});await this.commit([...this.entries,{id,kind:'setting',target,at:new Date().toISOString()}]);}
  choices(){return this.entries.map(e=>({id:e.id,kind:e.kind,name:e.kind==='file'?e.target:({desktop:'组件与软件底栏',icons:'桌面图标',dock:'系统Dock',wallpaper:'桌面壁纸',positions:'桌面图标位置'})[e.target]||e.target}));}
  async restore(ids,password,signal){
    if(!Array.isArray(ids)||!ids.length||new Set(ids).size!==ids.length||ids.some(id=>!this.entries.some(e=>e.id===id)))throw Error('请选择有效恢复目标');
    await this.verifyPassword(password,signal);signal?.throwIfAborted();
    const results=[];
    for(const id of ids){signal?.throwIfAborted();const e=this.entries.find(e=>e.id===id),saved=await this.store.read(id+'.json',null);if(!saved)throw Error('恢复备份缺失');
      if(e.kind==='file'){
        if(await canonical(e.target)!==e.target)throw Error('恢复目标路径已改变');let current;try{const stat=await fs.lstat(e.target);if(!stat.isFile()||stat.isSymbolicLink())throw Error('恢复目标不是普通文件');current=await fs.readFile(e.target);}catch(error){if(error.code!=='ENOENT')throw error;}
        if(!e.after||current&&digest(current)!==e.after)throw Error('文件在操作后被修改或结果未确认，原文件和备份均保留：'+e.target);
        if(saved.content===null){if(current)await fs.unlink(e.target);}else{const temp=e.target+'.aurora-restore-'+crypto.randomUUID();try{await fs.writeFile(temp,Buffer.from(saved.content,'base64'),{flag:'wx',mode:saved.mode});signal?.throwIfAborted();await fs.rename(temp,e.target);if(digest(await fs.readFile(e.target))!==digest(Buffer.from(saved.content,'base64')))throw Error('恢复读回失败');}finally{await fs.rm(temp,{force:true});}}
      }else await this.applySetting(e.target,saved.value,signal);
      await this.commit(this.entries.filter(v=>v.id!==id));results.push(e.target);
    }
    return results;
  }
}
module.exports={Recovery};
