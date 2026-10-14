'use strict';
const crypto=require('node:crypto'),fs=require('node:fs/promises'),path=require('node:path');
class Visual {
  constructor(platform,nativeImage,workspace){Object.assign(this,{platform,nativeImage,workspace});this.frames=new Map();this.turn=0;this.revision=0;this.pending=false;}
  begin(){this.frames.clear();this.turn=0;this.revision=0;this.pending=false;}
  modelTurn(){this.turn++;}
  uploaded(file){for(const f of this.frames.values())if(f.path===file)f.uploaded=this.turn;}
  async capture(window,signal,reference){const w=reference||this.platform.window(window);const actual=await this.platform.jxa('focusBounds',{window:w},signal),bounds=actual.bounds;
    if(!Array.isArray(bounds)||bounds.length!==4||!bounds.every(Number.isFinite)||bounds[2]<=0||bounds[3]<=0)throw Error('窗口范围无效');
    const dir=path.join(this.workspace,'captures');await fs.mkdir(dir,{recursive:true});const file=path.join(dir,crypto.randomUUID()+'.png');const r=await this.platform.run('/usr/sbin/screencapture',['-x','-R'+bounds.map(Math.round).join(','),file],{signal,timeout:20000});if(r.code!==0)throw Error('截图失败，请检查屏幕录制权限');const image=this.nativeImage.createFromBuffer(await fs.readFile(file));if(image.isEmpty())throw Error('截图像素无效');return {path:file,image,bounds,w};
  }
  frame(id){const f=this.frames.get(id);if(!f||f.expires<Date.now()||f.uploaded==null||f.uploaded>=this.turn)throw Error('需要先上传真实窗口帧，并等待下一轮模型读取');return f;}
  async tool(name,a,signal){
    if(name==='observe_window'){
      const value=await this.capture(a.window,signal),id=crypto.randomBytes(16).toString('hex');this.frames.set(id,{...value,window:a.window,expires:Date.now()+120000,revision:this.revision,uploaded:null});return JSON.stringify({frame:id,path:value.path,...value.image.getSize(),coordinates:'normalized 0..1000',revision:this.revision});
    }
    const f=this.frame(a.frame);
    if(name==='verify_visual'){
      if(!this.pending||f.revision!==this.revision||!a.expected.trim()||!a.observed.trim())throw Error('视觉验证必须使用操作后的新截图与实际证据');this.pending=false;return JSON.stringify({verified:true,expected:a.expected,observed:a.observed,frame:a.frame});
    }
    if(f.revision!==this.revision)throw Error('旧帧已在操作后失效，请重新观察');
    const actual=await this.platform.jxa('focusBounds',{window:f.w},signal);if(actual.bounds.some((v,i)=>Math.abs(v-f.bounds[i])>1))throw Error('窗口几何已改变，请重新观察');
    const current=await this.capture(f.window,signal,f.w);
    const sample=(image,x,y)=>crypto.createHash('sha256').update(image.crop({x:Math.max(0,Math.round(x)-8),y:Math.max(0,Math.round(y)-8),width:16,height:16}).toBitmap()).digest('hex');
    if(a.x!==undefined){const size=f.image.getSize(),x=a.x/1000*(size.width-1),y=a.y/1000*(size.height-1);if(sample(f.image,x,y)!==sample(current.image,x,y))throw Error('操作目标像素已改变，请重新观察');}
    signal?.throwIfAborted();this.revision++;this.pending=true;
    try{await this.platform.jxa('visualInput',{window:f.w,bounds:f.bounds,input:name,args:a},signal);}finally{if(name==='drag_window')await this.platform.jxa('releasePointer',{bounds:f.bounds,args:a}).catch(()=>{});}
    return '已发起窗口操作；必须新截图、上传并在后续模型轮次验证实际效果';
  }
}
module.exports={Visual};
