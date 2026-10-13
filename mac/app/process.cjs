'use strict';
const { spawn } = require('node:child_process');
function run(file,args=[],{input,cwd,signal,timeout=20000,maximum=65536}={}) {
  return new Promise((resolve,reject)=> {
    signal?.throwIfAborted();
    const child=spawn(file,args,{cwd,detached:process.platform!=='win32',windowsHide:true,stdio:['pipe','pipe','pipe']});
    let stdout='',stderr='',count=0,failure,settled=false;
    const kill=()=>{try{if(process.platform!=='win32') process.kill(-child.pid,'SIGKILL'); else child.kill();}catch{}};
    const abort=()=>{failure=signal.reason||Error('已取消');kill();};
    const timer=setTimeout(()=>{failure=Error('系统操作超时，已停止进程组；已完成效果可能保留。');kill();},timeout);
    const add=(chunk,error)=>{count+=chunk.length;if(count>maximum){failure=Error('系统输出超出限制');kill();return;}if(error)stderr+=chunk;else stdout+=chunk;};
    child.stdout.on('data',c=>add(c,false));child.stderr.on('data',c=>add(c,true));
    signal?.addEventListener('abort',abort,{once:true});
    function finish(error,code){if(settled)return;settled=true;clearTimeout(timer);signal?.removeEventListener('abort',abort);kill();if(error||failure)reject(error||failure);else resolve({code,stdout,stderr});}
    child.on('error',e=>finish(e));child.on('close',code=>finish(null,code));
    child.stdin.on('error',()=>{});child.stdin.end(input||'');
  });
}
module.exports={run};
