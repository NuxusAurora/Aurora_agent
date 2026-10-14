'use strict';
const crypto=require('node:crypto');
const {documentValid}=require('./layout.cjs');
const CSP="default-src 'none'; script-src 'unsafe-inline'; style-src 'unsafe-inline'; img-src data:; connect-src 'none'; object-src 'none'; base-uri 'none'; form-action 'none'; frame-src 'none'; worker-src 'none'";
class CustomWidgets {
  constructor({BrowserWindow,session}){Object.assign(this,{BrowserWindow,session});this.windows=new Map();}
  async apply(w){documentValid(w.document);const identity=crypto.createHash('sha256').update(w.id+'\0'+w.document.title).digest('hex'),url='aurora-widget://'+identity+'/index.html';let item=this.windows.get(w.id);
    if(item&&item.identity!==identity){item.win.destroy();this.windows.delete(w.id);item=null;}
    if(!item){const ses=this.session.fromPartition('persist:aurora-widget-'+identity);ses.setPermissionRequestHandler((_w,_p,cb)=>cb(false));ses.on('will-download',e=>e.preventDefault());
      item={identity,html:w.document.html};await ses.protocol.handle('aurora-widget',req=>req.url===url?new Response(item.html,{headers:{'content-type':'text/html; charset=utf-8','Content-Security-Policy':CSP}}):new Response('',{status:403}));
      ses.webRequest.onBeforeRequest((details,cb)=>cb({cancel:details.url!==url&&!details.url.startsWith('data:image/')}));
      const win=new this.BrowserWindow({width:Math.round(w.document.width),height:Math.round(w.document.height),x:Math.round(w.x),y:Math.round(w.y),frame:false,show:false,transparent:true,resizable:false,hasShadow:false,skipTaskbar:true,webPreferences:{session:ses,nodeIntegration:false,contextIsolation:true,sandbox:true,webSecurity:true}});
      item.win=win;this.windows.set(w.id,item);win.webContents.setWindowOpenHandler(()=>({action:'deny'}));win.webContents.on('will-navigate',e=>e.preventDefault());win.webContents.on('will-attach-webview',e=>e.preventDefault());
      if(process.platform==='darwin'){win.setVisibleOnAllWorkspaces(true);win.setAlwaysOnTop(false);}win.once('ready-to-show',()=>win.show());win.on('closed',()=>{if(this.windows.get(w.id)===item)this.windows.delete(w.id);ses.protocol.unhandle('aurora-widget');});await win.loadURL(url);
    }else if(item.html!==w.document.html){item.html=w.document.html;await item.win.loadURL(url);}
    item.win.setBounds({x:Math.round(w.x),y:Math.round(w.y),width:Math.round(w.document.width),height:Math.round(w.document.height)});
  }
  prune(ids){for(const [id,item]of this.windows)if(!ids.has(id))item.win.destroy();}
  close(){this.prune(new Set());}
}
module.exports={CustomWidgets,CSP};
