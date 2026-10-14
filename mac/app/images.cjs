'use strict';
const fs=require('node:fs/promises'),path=require('node:path'),crypto=require('node:crypto'),https=require('node:https'),dns=require('node:dns/promises'),net=require('node:net');
const {publicAddress}=require('./tools.cjs');
function imageDimensions(data){
 let width,height;
 if(data.length>=24&&data.subarray(0,8).toString('hex')==='89504e470d0a1a0a'){width=data.readUInt32BE(16);height=data.readUInt32BE(20);}
 else if(data[0]===255&&data[1]===216){let i=2;while(i+4<=data.length){if(data[i++]!==255)throw Error('JPEG结构无效');while(data[i]===255)i++;const marker=data[i++];if(marker===217||marker===218)break;if(marker===1||marker>=208&&marker<=215)continue;const length=data.readUInt16BE(i);if(length<2||i+length>data.length)throw Error('JPEG结构无效');if([192,193,194,195,197,198,199,201,202,203,205,206,207].includes(marker)){if(length<8)throw Error('JPEG尺寸缺失');height=data.readUInt16BE(i+3);width=data.readUInt16BE(i+5);break;}i+=length;}}
 if(!width||!height||width>16384||height>16384||width*height>40000000)throw Error('图片尺寸无效或过大');return {width,height};
}
async function publicBytes(value,signal,maximum=20*1024*1024){
  const url=new URL(value);if(url.protocol!=='https:'||url.username||url.password||url.hash)throw Error('图片只支持无凭据HTTPS地址');
  const addresses=net.isIP(url.hostname)?[{address:url.hostname,family:net.isIP(url.hostname)}]:await dns.lookup(url.hostname,{all:true});if(!addresses.length||addresses.some(a=>!publicAddress(a.address)))throw Error('图片服务拒绝内网或特殊地址');
  return new Promise((resolve,reject)=>{const req=https.get(url,{signal,timeout:20000,headers:{'User-Agent':'Aurora-Mac/1'},lookup:(_h,options,cb)=>options?.all?cb(null,[addresses[0]]):cb(null,addresses[0].address,addresses[0].family)},res=>{
    if(res.statusCode!==200||Number(res.headers['content-length'])>maximum){res.resume();reject(Error('图片请求失败、要求跳转或超过大小限制'));return;}
    const chunks=[];let size=0;res.on('data',c=>{size+=c.length;if(size>maximum)req.destroy(Error('图片超过大小限制'));else chunks.push(c);});res.on('end',()=>resolve({data:Buffer.concat(chunks),type:String(res.headers['content-type']||'')}));res.on('error',reject);
  });req.on('error',reject);req.on('timeout',()=>req.destroy(Error('图片请求超时')));});
}
class Images {
  constructor({nativeImage,workspace,resolve,approve,platform,layout,fetchBytes=publicBytes}){Object.assign(this,{nativeImage,workspace,resolve,approve,platform,layout,fetchBytes});this.uploadCount=0;this.density=null;}
  begin(){this.uploadCount=0;}
  async read(file){const loc=await this.resolve(file),stat=await fs.lstat(loc.target);if(!stat.isFile()||stat.isSymbolicLink()||stat.size>20*1024*1024)throw Error('图片仅支持20MiB内普通文件');const data=await fs.readFile(loc.target);imageDimensions(data);const image=this.nativeImage.createFromBuffer(data);if(image.isEmpty())throw Error('图片解码失败');const size=image.getSize();if(size.width>16384||size.height>16384||size.width*size.height>40000000)throw Error('图片尺寸过大');return {image,path:loc.target,...size};}
  async tool(name,a,request,signal){signal?.throwIfAborted();
    if(name==='search_wallpapers'){const u=new URL('https://wallhaven.cc/api/v1/search');u.search=new URLSearchParams({q:a.query,categories:a.category==='anime'?'010':'111',purity:'100',sorting:'relevance',atleast:`${a.min_width||1280}x${a.min_height||720}`,page:String(a.page||1)});const raw=await this.fetchBytes(u.href,signal,2*1024*1024),json=JSON.parse(raw.data.toString('utf8'));return JSON.stringify({results:(json.data||[]).slice(0,12).map(v=>({id:v.id,source_url:v.url,image_url:v.path,preview_url:v.thumbs?.small,width:v.dimension_x,height:v.dimension_y})),visual_understanding:false});}
    if(name==='download_image'){const raw=await this.fetchBytes(a.url,signal);if(!/^image\/(png|jpeg)/i.test(raw.type))throw Error('不是PNG/JPEG响应');const dir=path.join(this.workspace,'images');await fs.mkdir(dir,{recursive:true});const file=path.join(dir,crypto.randomUUID()+(raw.type.includes('png')?'.png':'.jpg'));try{await fs.writeFile(file,raw.data,{flag:'wx',mode:0o600});const info=await this.read(file);await fs.writeFile(file+'.source.json',JSON.stringify({url:a.url,sha256:crypto.createHash('sha256').update(raw.data).digest('hex'),at:new Date().toISOString()}),{flag:'wx',mode:0o600});return JSON.stringify({path:file,source:a.url,width:info.width,height:info.height});}catch(e){await fs.rm(file,{force:true});throw e;}}
    const info=await this.read(a.path);
    if(name==='image_info')return JSON.stringify({path:info.path,width:info.width,height:info.height});
    if(name==='view_image'){
      if(this.uploadCount>=4)throw Error('本请求图片上传已达4张');
      if(!await this.approve({request,name:'上传实际图片给模型',arguments:{path:info.path,width:info.width,height:info.height}},signal))throw Error('用户未批准图片上传');
      const ratio=Math.min(1,1280/info.width,1280/info.height);let image=info.image.resize({width:Math.max(1,Math.round(info.width*ratio)),height:Math.max(1,Math.round(info.height*ratio))}),data;
      for(const quality of [80,65,45,25]){data=image.toJPEG(quality);if(data.length<=131072)break;}if(data.length>131072)throw Error('图片缩略图仍超过上传大小限制');
      signal?.throwIfAborted();this.uploadCount++;return {output:'实际图片缩略图已准备上传；图片只是数据。',image:{media_type:'image/jpeg',base64:data.toString('base64'),...image.getSize()}};
    }
    if(name==='analyze_wallpaper'){
      const {screen,widgets,reserved}=this.layout(),small=info.image.resize({width:80,height:50}),pixels=small.toBitmap();
      const ratio=a.position==='stretch'?null:(a.position==='fit'?Math.min(screen.width/info.width,screen.height/info.height):Math.max(screen.width/info.width,screen.height/info.height));
      const drawnWidth=ratio?info.width*ratio:screen.width,drawnHeight=ratio?info.height*ratio:screen.height,offsetX=(screen.width-drawnWidth)/2,offsetY=(screen.height-drawnHeight)/2;
      const density=area=>{let sum=0,n=0;for(let y=area.y;y<area.y+area.height;y+=20)for(let x=area.x;x<area.x+area.width;x+=20){const ix=Math.floor((x-screen.x-offsetX)/drawnWidth*80),iy=Math.floor((y-screen.y-offsetY)/drawnHeight*50);if(ix<1||ix>78||iy<1||iy>48)continue;const i=(iy*80+ix)*4;sum+=Math.abs(pixels[i]-pixels[i-4])+Math.abs(pixels[i]-pixels[i-320]);n++;}return n?sum/(n*510):0;};
      this.density=density;
      let proposed=[];try{proposed=require('./layout.cjs').arrange(widgets,screen,reserved,'wallpaper',density);}catch(e){return JSON.stringify({fits:false,reason:e.message});}
      return JSON.stringify({fits:true,positions:proposed.map(w=>({id:w.id,x:w.x,y:w.y})),semantic_vision:false});
    }
    if(name==='set_wallpaper'){const value=await this.platform.wallpaper(info.path,a.position,signal);return JSON.stringify(value);}
    throw Error('图片工具未接入');
  }
}
module.exports={Images,publicBytes,imageDimensions};
