'use strict';
const {contextBridge,ipcRenderer,webUtils}=require('electron');
contextBridge.exposeInMainWorld('aurora',{
 snapshot:mode=>ipcRenderer.invoke('snapshot',mode),submit:text=>ipcRenderer.invoke('submit',text),cancel:()=>ipcRenderer.invoke('cancel'),
 variant:value=>ipcRenderer.invoke('variant',value),expand:value=>ipcRenderer.invoke('expand',value),account:()=>ipcRenderer.invoke('account'),
 connect:(url,key)=>ipcRenderer.invoke('connect',url,key),disconnect:()=>ipcRenderer.invoke('disconnect'),cancelLogin:()=>ipcRenderer.invoke('cancel-login'),
 more:()=>ipcRenderer.invoke('more'),newChat:()=>ipcRenderer.invoke('new-chat'),hideNotice:()=>ipcRenderer.invoke('notice-hide'),activity:()=>ipcRenderer.invoke('activity'),
 restore:(ids,password)=>ipcRenderer.invoke('restore',ids,password),update:action=>ipcRenderer.invoke('update-action',action),
 openDock:id=>ipcRenderer.invoke('dock-open',id),drop:files=>ipcRenderer.invoke('dock-drop',Array.from(files).map(file=>webUtils.getPathForFile(file))),order:items=>ipcRenderer.invoke('dock-order',items),
 onChange:callback=>{const listener=(_e,value)=>callback(value);ipcRenderer.on('changed',listener);return()=>ipcRenderer.removeListener('changed',listener);}
});
