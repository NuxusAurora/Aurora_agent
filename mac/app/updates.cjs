'use strict';
const fs=require('node:fs/promises'),path=require('node:path'),crypto=require('node:crypto');
const {run}=require('./process.cjs');
function version(v){if(typeof v!=='string'||!/^\d{1,8}\.\d{1,8}\.\d{1,8}$/.test(v))throw Error('更新版本无效');return v.split('.').map(Number);}
function newer(a,b){const left=version(a),right=version(b);for(let i=0;i<3;i++)if(left[i]!==right[i])return left[i]>right[i];return false;}
function manifest(data,base,arch){
  const url=new URL(base);if(url.protocol!=='https:'||url.username||url.password)throw Error('更新入口需要HTTPS');
  version(data?.version);const p=data?.packages?.[arch];
  if(!['arm64','x64'].includes(arch)||!p||!Number.isSafeInteger(p.size)||p.size<1||p.size>600*1024*1024||!/^[a-f0-9]{64}$/.test(p.sha256)||typeof p.path!=='string'||!/^\.\/[A-Za-z0-9][A-Za-z0-9._/-]*\.zip$/.test(p.path)||p.path.includes('..'))throw Error('Mac更新清单无效');
  const download=new URL(p.path,url);if(download.origin!==url.origin||download.username||download.password||download.search||download.hash)throw Error('更新包地址无效');return {...p,url:download.href,version:data.version};
}
class Updates {
  constructor({root,currentVersion,arch,appPath,runner=run,fetcher=fetch,url='https://111.229.103.70/updates/macos/latest.json'}){Object.assign(this,{root,currentVersion,arch,appPath,runner,fetcher,url});this.state={status:'idle',version:currentVersion};}
  async check(signal){this.state={status:'checking',version:this.currentVersion};try{const response=await this.fetcher(this.url,{signal,redirect:'error',credentials:'omit'});if(!response.ok)throw Error('Mac更新尚未发布或暂时不可用');if(Number(response.headers.get('content-length'))>32768)throw Error('更新清单过大');let raw='',size=0;for await(const c of response.body){size+=c.length;if(size>32768)throw Error('更新清单过大');raw+=Buffer.from(c).toString('utf8');}const candidate=manifest(JSON.parse(raw),this.url,this.arch);this.candidate=newer(candidate.version,this.currentVersion)?candidate:null;this.state={status:this.candidate?'available':'current',version:this.candidate?.version||this.currentVersion};return this.state;}catch(e){this.state={status:'failed',message:e.message};throw e;}}
  async download(signal){if(!this.candidate)throw Error('请先检查更新');const p=this.candidate,dir=path.join(this.root,'updates',p.version+'-'+crypto.randomUUID());await fs.mkdir(dir,{recursive:true,mode:0o700});const file=path.join(dir,'Aurora.zip');let handle;
    this.state={status:'downloading',version:p.version};try{const response=await this.fetcher(p.url,{signal,redirect:'error',credentials:'omit'});if(!response.ok)throw Error('更新包下载失败');handle=await fs.open(file,'wx',0o600);const hash=crypto.createHash('sha256');let bytes=0;for await(const chunk of response.body){signal?.throwIfAborted();bytes+=chunk.length;if(bytes>p.size)throw Error('更新包大小不符');hash.update(chunk);await handle.write(chunk);}await handle.sync();await handle.close();handle=null;if(bytes!==p.size||hash.digest('hex')!==p.sha256)throw Error('更新包大小或SHA-256校验失败');
      await this.command('/usr/bin/ditto',['-x','-k',file,dir],signal);const candidate=path.join(dir,'Aurora.app');
      const identifier=await this.command('/usr/libexec/PlistBuddy',['-c','Print :CFBundleIdentifier',path.join(candidate,'Contents/Info.plist')],signal),build=await this.command('/usr/libexec/PlistBuddy',['-c','Print :CFBundleShortVersionString',path.join(candidate,'Contents/Info.plist')],signal);
      if(identifier.trim()!=='com.aurora.mac'||build.trim()!==p.version)throw Error('应用身份或版本不符');
      const headerHandle=await fs.open(path.join(candidate,'Contents/MacOS/Electron'),'r');const header=Buffer.alloc(8);try{await headerHandle.read(header,0,8,0);}finally{await headerHandle.close();}
      if(header.readUInt32LE(0)!==0xfeedfacf||header.readUInt32LE(4)!==(this.arch==='arm64'?0x100000c:0x1000007))throw Error('更新应用架构不符');
      await this.command('/usr/bin/codesign',['--force','--deep','--preserve-metadata=entitlements','--sign','-',candidate],signal);await this.command('/usr/bin/codesign',['--verify','--deep',candidate],signal);
      this.staged={candidate,dir,version:p.version};this.state={status:'ready',version:p.version};return this.state;
    }catch(e){this.state={status:'failed',message:e.message};throw e;}finally{if(handle)await handle.close();}}
  async command(exe,args,signal){const r=await this.runner(exe,args,{signal,timeout:120000});if(r.code!==0)throw Error('Mac更新应用校验失败');return r.stdout;}
  install(){if(!this.staged)throw Error('没有已校验更新包');if(!this.appPath.endsWith('.app')||!path.isAbsolute(this.appPath))throw Error('请从已安装的Aurora.app更新');return {helper:path.join(__dirname,'update-helper.sh'),args:[String(process.pid),this.appPath,this.staged.candidate,this.staged.version]};}
}
module.exports={Updates,manifest,newer};
