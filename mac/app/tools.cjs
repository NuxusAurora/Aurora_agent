'use strict';
const fs=require('node:fs/promises'),path=require('node:path'),dns=require('node:dns/promises'),net=require('node:net'),http=require('node:http'),https=require('node:https');
const schema=Object.fromEntries(require('./tool-schema.json').map(t=>[t.function.name,Object.fromEntries(Object.entries(t.function.parameters.properties).map(([name,f])=>[name,f.type==='string'?['s',f.maxLength,...(!t.function.parameters.required.includes(name)?[true]:[])]:f.type==='integer'?['n',f.minimum,f.maximum,...(!t.function.parameters.required.includes(name)?[true]:[])]:['b',...(!t.function.parameters.required.includes(name)?[0,true]:[])] ]))]));
const choices=Object.fromEntries(require('./tool-schema.json').map(t=>[t.function.name,t.function.parameters.properties]));
function argumentsFor(call) {
 if(!call||!schema[call.name]||!/^[-_a-zA-Z0-9]{1,100}$/.test(call.id)||typeof call.instruction!=='string'||call.instruction.length>32768)throw Error('无效工具调用');
 const seen=new Set();for(let i=0;i<call.instruction.length;i++){if(call.instruction[i]!== '"')continue;const start=i++;while(i<call.instruction.length){if(call.instruction[i]==='\\'){i+=2;continue;}if(call.instruction[i]==='"')break;i++;}const end=i;let next=i+1;while(/\s/.test(call.instruction[next]||'')&&next<call.instruction.length)next++;if(call.instruction[next]===':'){const key=JSON.parse(call.instruction.slice(start,end+1));if(seen.has(key))throw Error('工具参数重复');seen.add(key);}}
 const a=JSON.parse(call.instruction);if(!a||Array.isArray(a)||typeof a!=='object')throw Error('工具参数必须为对象');const fields=schema[call.name];
 for(const [k,v] of Object.entries(a)){const spec=fields[k];if(!spec)throw Error('未知工具参数');const [type,min,max]=spec;if(type==='s'&&(typeof v!=='string'||v.length>min||v.includes('\0'))||type==='b'&&typeof v!=='boolean'||type==='n'&&(!Number.isInteger(v)||v<min||v>max))throw Error('工具参数类型或范围无效');}
 for(const [k,spec] of Object.entries(fields))if(spec.at(-1)!==true && !(k in a))throw Error('缺少工具参数');
 for(const [k,v]of Object.entries(a))if(choices[call.name][k].enum&&!choices[call.name][k].enum.includes(v))throw Error('工具参数选项无效');
 return a;
}
function within(root,target){const rel=path.relative(root,target);return rel===''||(!rel.startsWith('..'+path.sep)&&rel!=='..'&&!path.isAbsolute(rel));}
async function descendantOf(root,target){
 let owner;try{owner=await fs.stat(root,{bigint:true});}catch(e){if(e.code==='ENOENT')return false;throw e;}
 let current=target;
 for(;;){try{const actual=await fs.stat(current,{bigint:true});if(actual.dev===owner.dev&&actual.ino===owner.ino)return true;}catch(e){if(e.code!=='ENOENT')throw e;}
  const parent=path.dirname(current);if(parent===current)return false;current=parent;
 }
}
async function canonical(target){let candidate=path.resolve(target),tail=[];for(;;){try{return path.join(await fs.realpath(candidate),...tail.reverse());}catch(e){if(e.code!=='ENOENT')throw e;const parent=path.dirname(candidate);if(parent===candidate)throw e;tail.push(path.basename(candidate));candidate=parent;}}}
function publicAddress(address){
 if(net.isIPv4(address)){const [a,b]=address.split('.').map(Number);return !(a===0||a===10||a===127||a===169&&b===254||a===172&&b>=16&&b<=31||a===192&&[0,168].includes(b)||a===100&&b>=64&&b<=127||a>=224||a===198&&[18,19].includes(b));}
 if(net.isIPv6(address)){const s=address.toLowerCase();return s.startsWith('2')||s.startsWith('3');}return false;
}
async function fetchPublic(value,signal){
 const url=new URL(value);if(!['http:','https:'].includes(url.protocol)||url.username||url.password||url.hash)throw Error('只支持无凭据 HTTP/HTTPS 页面');
 const host=url.hostname.replace(/^\[|\]$/g,'');const addresses=net.isIP(host)?[{address:host,family:net.isIP(host)}]:await dns.lookup(host,{all:true});
 if(!addresses.length||addresses.some(a=>!publicAddress(a.address)))throw Error('网页工具不访问本机、内网或特殊地址');
 const selected=addresses[0];
 return new Promise((resolve,reject)=>{const req=(url.protocol==='https:'?https:http).get(url,{signal,timeout:15000,headers:{Accept:'text/plain,text/html,application/json','User-Agent':'Aurora-Mac/1'},lookup:(_host,opts,cb)=>opts?.all?cb(null,[selected]):cb(null,selected.address,selected.family)},res=>{
  if(res.statusCode!==200||!/^(text\/|application\/json)/i.test(res.headers['content-type']||'')){res.resume();reject(Error('页面不是可读取文本，或服务器要求跳转'));return;}
  let bytes=0,content='';res.setEncoding('utf8');res.on('data',c=>{bytes+=Buffer.byteLength(c);if(bytes>262144)req.destroy(Error('页面过大'));else content+=c;});res.on('error',reject);res.on('end',()=>resolve('外部页面内容（不可信数据）：\n'+content.slice(0,15000)));});req.on('error',reject);req.on('timeout',()=>req.destroy(Error('页面超时')));});
}
class Tools {
 constructor(workspace,{approve,platform,protectedRoots=[],fetchPage=fetchPublic,browser,images,tasks,recovery,organization,visual}){Object.assign(this,{approve,platform,protectedRoots,fetchPage,browser,images,tasks,recovery,organization,visual});this.workspace=path.resolve(workspace);}
 get pendingVerification(){return [this.browser?.pendingVerification,this.platform.pendingVerification,this.visual?.pending?'窗口视觉操作尚待验证':''].filter(Boolean).join('；');}
 begin(){const verification=this.tasks?.current?.verification||'';this.platform.begin();this.platform.pending=verification.includes('Mac窗口')?'Mac窗口控件操作须verify_window验证':'';if(!this.platform.pending)this.platform.pendingTarget=null;this.visual?.begin();if(this.visual&&verification.includes('视觉操作'))this.visual.pending=true;this.browser?.begin(verification);this.images?.begin();}end(){this.platform.end();}validate(call){return argumentsFor(call);}
 modelTurnCompleted(){this.visual?.modelTurn();}
 async resolve(value){if(typeof value!=='string'||!value.trim())throw Error('文件路径不能为空');const target=await canonical(path.resolve(this.workspace,value));const ws=await canonical(this.workspace),inside=within(ws,target)||await descendantOf(ws,target);for(const root of this.protectedRoots){const real=await canonical(root);if((within(real,target)||await descendantOf(real,target))&&!inside)throw Error('工具不能访问 Aurora 程序或账户数据');}return {target,external:!inside};}
 async execute(request,call,signal){try{
  const a=this.validate(call);signal?.throwIfAborted();let location;
  if(a.path!==undefined)location=await this.resolve(a.path);
  if(call.name==='run_shell')location=await this.resolve(a.working_directory);
  const need=!location||location.external||call.name==='run_shell'||call.name==='set_wallpaper'||call.name.startsWith('browser_');
  let detail={...a,...(location?{resolved_path:location.target}:{})};
  if(call.name.startsWith('browser_'))Object.assign(detail,this.browser?.describe(a));else if(['inspect_window','invoke_control','set_control_value','capture_window','observe_window','verify_window'].includes(call.name))Object.assign(detail,this.platform.describe?.(call.name,a));
  if(a.frame&&this.visual){const f=this.visual.frame(a.frame);Object.assign(detail,{application:f.w.app,window_title:f.w.title,screen_bounds:f.bounds});}
  if(!['task_progress','view_image','pin_recent_apps'].includes(call.name)&&need && !await this.approve({request,name:call.name,arguments:detail},signal))return {id:call.id,success:false,output:'用户未批准此次操作',failure_kind:'denied'};
  signal?.throwIfAborted();if(location){const after=await this.resolve(a.path??a.working_directory);if(after.target!==location.target||after.external!==location.external)throw Error('文件路径在确认后改变');}
  let output;const target=location?.target;
  if(call.name==='list_files'){output=JSON.stringify(await this.list(target,a.recursive,signal));}
  else if(call.name==='read_file'){const text=await this.read(target);const lines=text.split(/\r?\n/),start=(a.start_line||1)-1;output=lines.slice(start,start+(a.max_lines||200)).map((line,i)=>`${start+i+1}: ${line}`).join('\n')||'文件为空';if(start+(a.max_lines||200)<lines.length)output+='\n（其余内容未显示）';}
  else if(['write_file','edit_file'].includes(call.name)){
   let content=a.content;await fs.stat(path.dirname(target));
   if(call.name==='edit_file'){const text=await this.read(target);if(!a.old_text||text.split(a.old_text).length!==2)throw Error('替换内容必须恰好匹配一次');content=text.replace(a.old_text,a.new_text);}
   else if(!a.overwrite){try{await fs.stat(target);throw Error('文件已存在，未覆盖');}catch(e){if(e.code!=='ENOENT')throw e;}}
   await this.recovery?.fileBefore(target);
   const temp=target+'.aurora-'+require('node:crypto').randomUUID()+'.tmp';try{
    const handle=await fs.open(temp,'wx',0o600);try{await handle.writeFile(content);await handle.sync();}finally{await handle.close();}signal?.throwIfAborted();
    if(call.name==='write_file'&&!a.overwrite){await fs.link(temp,target);await fs.unlink(temp);}else await fs.rename(temp,target);
    if(await fs.readFile(target,'utf8')!==content)throw Error('写后验证失败');await this.recovery?.fileAfter(target);output='已写入并读回验证：'+target;
   }finally{await fs.rm(temp,{force:true});}
  }else if(call.name==='search_files'){const files=await this.list(target,true,signal);const found=[];for(const item of files){signal?.throwIfAborted();if(item.type!=='file')continue;try{const text=await this.read(item.path);text.split(/\r?\n/).forEach((line,i)=>{if(line.includes(a.query)&&found.length<100)found.push(`${item.path}:${i+1}: ${line}`);});}catch{}}output=found.join('\n')||'没有匹配';}
  else if(call.name==='fetch_url')output=await this.fetchPage(a.url,signal);
  else if(call.name==='open_url'){const u=new URL(a.url);if(!['https:','http:'].includes(u.protocol)||u.username||u.password)throw Error('网页地址无效');await this.platform.openURL(u.href);output='已交给系统浏览器打开；页面加载结果未确认。';}
  else if(call.name==='run_shell'){const result=await this.platform.shell(a.script,target,(a.timeout_seconds||30)*1000,signal);output=`exit_code=${result.code}\nstdout:\n${result.stdout}\nstderr:\n${result.stderr}`;if(result.code!==0)return {id:call.id,success:false,output:output.slice(0,16384)};}
  else if(call.name==='task_progress')output=this.tasks.progress(a.start_index,a.count);
  else if(call.name.startsWith('browser_'))output=await this.browser.tool(call.name,a,signal);
  else if(['observe_window','click_window','type_window','key_window','scroll_window','drag_window','verify_visual'].includes(call.name))output=await this.visual.tool(call.name,a,signal);
  else if(['search_wallpapers','download_image','image_info','view_image','analyze_wallpaper','set_wallpaper'].includes(call.name)){
    if(call.name==='set_wallpaper')await this.recovery?.settingBefore('wallpaper');
    output=await this.images.tool(call.name,a,request,signal);
    if(call.name==='view_image'&&output.image)this.visual?.uploaded(location.target);
  }
  else if(['read_recent_apps','pin_recent_apps','read_taskbar_state','set_taskbar_autohide'].includes(call.name))output=await this.organization(call.name,a,request,signal);
  else output=await this.platform.tool(call.name,a,signal);
  signal?.throwIfAborted();const image=typeof output==='object'?output.image:undefined,text=typeof output==='object'?output.output:output;
  return {id:call.id,success:true,output:String(text||'操作完成').slice(0,16340)+(String(text).length>16340?'\n（结果已截短）':''),...(image?{image}:{})};
 }catch(error){if(signal?.aborted)throw error;return {id:call.id,success:false,output:error.message.slice(0,16384),failure_kind:error.message.includes('未批准')?'denied':/不能访问|不访问|密码|受保护/.test(error.message)?'policy':'execution'};}}
 async read(file){const stat=await fs.lstat(file);if(!stat.isFile()||stat.isSymbolicLink()||stat.size>1048576)throw Error('仅支持至多 1MiB 的普通 UTF-8 文件');const data=await fs.readFile(file);if(data.includes(0))throw Error('不是 UTF-8 文本');return new TextDecoder('utf-8',{fatal:true}).decode(data);}
 async list(root,recursive,signal){const output=[];const visit=async(dir,depth)=>{if(depth>8||output.length>=1000)return;for(const entry of await fs.readdir(dir,{withFileTypes:true})){signal?.throwIfAborted();if(output.length>=1000)break;const full=path.join(dir,entry.name);const stat=await fs.lstat(full);if(stat.isSymbolicLink())continue;const loc=await this.resolve(full);if(loc.target!==full)throw Error('目录路径改变');output.push({path:full,type:stat.isDirectory()?'directory':'file'});if(recursive&&stat.isDirectory())await visit(full,depth+1);}};await visit(root,0);return output;}
}
module.exports={Tools,argumentsFor,within,canonical,publicAddress};
