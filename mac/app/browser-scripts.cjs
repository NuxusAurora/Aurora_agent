'use strict';
// Fixed programs in a CDP isolated world. Model parameters are JSON data only.
const target=`const entry=globalThis.__auroraElements?.get(args.element);
if(!entry||entry.epoch!==observerEpoch||entry.expires<Date.now()||!entry.node.isConnected)throw Error('页面元素已过期，请重新读取');
const e=entry.node,r=e.getBoundingClientRect(),s=getComputedStyle(e);
const signature=[e.tagName,e.id,e.getAttribute('type'),e.getAttribute('href'),e.getAttribute('aria-label'),(e.innerText||'').slice(0,180),e.disabled].join('|');
if(signature!==entry.signature||e.disabled||r.width<=0||r.height<=0||r.bottom<=0||r.top>=innerHeight||s.visibility==='hidden')throw Error('页面目标已改变');
const hit=document.elementFromPoint(Math.max(0,Math.min(innerWidth-1,r.x+r.width/2)),Math.max(0,Math.min(innerHeight-1,r.y+r.height/2)));
if(hit!==e&&!e.contains(hit))throw Error('页面目标被遮挡');`;
const inspect=`globalThis.__auroraObserver?.disconnect();globalThis.observerEpoch=(globalThis.observerEpoch||0)+1;
globalThis.__auroraElements=new Map();globalThis.__auroraObserver=new MutationObserver(()=>{globalThis.observerEpoch++;});
globalThis.__auroraObserver.observe(document,{childList:true,subtree:true,attributes:true,characterData:true});
const elements=[];let truncated=false,budget=0;
for(const e of document.querySelectorAll('a,button,input,textarea,select,[role="button"],[contenteditable="true"]')){
 const r=e.getBoundingClientRect(),s=getComputedStyle(e);
 if(r.width<=0||r.height<=0||r.bottom<=0||r.right<=0||r.top>=innerHeight||r.left>=innerWidth||s.visibility==='hidden'||s.display==='none')continue;
 if(elements.length>=60){truncated=true;break;}
 const id=[...crypto.getRandomValues(new Uint8Array(16))].map(x=>x.toString(16).padStart(2,'0')).join('');
 const password=e.type==='password',entry={element:id,tag:e.tagName,type:e.type||'',label:(e.getAttribute('aria-label')||e.labels?.[0]?.innerText||e.innerText||e.getAttribute('placeholder')||e.id||e.tagName).slice(0,100),disabled:!!e.disabled,password,checked:!!e.checked,value:password?'':String(e.value||'').slice(0,160)};
 if(e.tagName==='SELECT')entry.options=[...e.options].slice(0,12).map(o=>({value:o.value.slice(0,80),text:o.text.slice(0,80)}));
 budget+=JSON.stringify(entry).length;if(budget>8000){truncated=true;break;}
 __auroraElements.set(id,{node:e,signature:[e.tagName,e.id,e.getAttribute('type'),e.getAttribute('href'),e.getAttribute('aria-label'),(e.innerText||'').slice(0,180),e.disabled].join('|'),expires:Date.now()+120000,epoch:observerEpoch});elements.push(entry);
}
return {title:document.title.slice(0,200),url:location.href,text:(document.body?.innerText||'').slice(0,4000),elements,truncated,viewport:{width:innerWidth,height:innerHeight,scroll_x:scrollX,scroll_y:scrollY}};`;
const click=target+`globalThis.__auroraElements.delete(args.element);e.click();return {invoked:true};`;
const type=target+`if(e.type==='password'||e.type==='file'||e.readOnly||!['INPUT','TEXTAREA'].includes(e.tagName))throw Error('只允许非密码文本输入');
if(e.tagName==='INPUT'&&!['text','email','search','url','tel','number'].includes(e.type))throw Error('输入类型不支持');
const setter=Object.getOwnPropertyDescriptor(e.tagName==='TEXTAREA'?HTMLTextAreaElement.prototype:HTMLInputElement.prototype,'value').set;
e.focus();setter.call(e,args.value);e.dispatchEvent(new Event('input',{bubbles:true}));e.dispatchEvent(new Event('change',{bubbles:true}));
if(e.value!==args.value)throw Error('输入读回不一致');__auroraElements.delete(args.element);return {value:e.value,verified:true};`;
const select=target+`if(e.tagName!=='SELECT'||![...e.options].some(o=>o.value===args.value&&!o.disabled))throw Error('没有这个选项');
e.value=args.value;e.dispatchEvent(new Event('input',{bubbles:true}));e.dispatchEvent(new Event('change',{bubbles:true}));if(e.value!==args.value)throw Error('选项读回失败');__auroraElements.delete(args.element);return {value:e.value,verified:true};`;
const verify=`const text=document.body?.innerText||'';let matched=!!args.expected_text&&text.includes(args.expected_text)&&(!args.expected_url||location.href===args.expected_url);
if(args.element){${target}if(e.type==='password')throw Error('密码不能读取');if(args.expected_value!==undefined)matched=matched&&e.value===args.expected_value;if(args.expected_checked!==undefined)matched=matched&&e.checked===args.expected_checked;}
else if(args.expected_value!==undefined||args.expected_checked!==undefined)throw Error('验证值需要元素身份');
return {matched,url:location.href,evidence:args.expected_text};`;
module.exports={target,inspect,click,type,select,verify};
