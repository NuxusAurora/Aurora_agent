// Run with the patched gate-reveal module path; no browser credentials required.
import assert from 'node:assert/strict';
import {pathToFileURL} from 'node:url';
const {createGateReveal} = await import(pathToFileURL(process.argv[2]));
let frames = new Map(), frameId = 0, time = 0;
globalThis.requestAnimationFrame = cb => {frames.set(++frameId, cb);return frameId;};
globalThis.cancelAnimationFrame = id => frames.delete(id);
const listeners = new Map();
globalThis.document = {hidden:false,activeElement:null,
  addEventListener:(name,fn)=>listeners.set(name,fn),
  removeEventListener:name=>listeners.delete(name)};
globalThis.window = {addEventListener(){},removeEventListener(){}};
let reduced = false;
globalThis.matchMedia = () => ({get matches(){return reduced;},addEventListener(){},removeEventListener(){}});
let naturalHeight = 420;
const root = {dataset:{},style:{setProperty(){}},focus(){document.activeElement=root;}};
const title = {focus(){document.activeElement=title;}};
const content = {style:{height:'0px'},querySelector:()=>({getBoundingClientRect:()=>({height:naturalHeight})}),
  getBoundingClientRect:()=>({height:parseFloat(content.style.height)}),
  contains:()=>false,setAttribute(){},removeAttribute(){}};
const gate = createGateReveal(root,content,title);
function step(){time+=16;const callbacks=[...frames.values()];frames.clear();callbacks.forEach(fn=>fn(time));}
function settle(){for(let i=0;i<600&&frames.size;i++)step();assert.equal(frames.size,0);}
gate.open();settle();assert.equal(root.dataset.reveal,'open');
let calls=0;
gate.replaceContent(()=>{assert.equal(parseFloat(content.style.height),0);calls++;naturalHeight=260;},{focus:true});
assert.equal(calls,0);assert.equal(content.inert,true);
for(let i=0;i<12;i++)step();
assert(parseFloat(content.style.height)>0&&parseFloat(content.style.height)<420);
assert.equal(calls,0);
document.hidden=true;listeners.get('visibilitychange')();
const paused=content.style.height;step();assert.equal(content.style.height,paused);
document.hidden=false;listeners.get('visibilitychange')();settle();
assert.equal(calls,1);assert.equal(root.dataset.reveal,'open');assert.equal(content.inert,false);
assert.equal(parseFloat(content.style.height),260);assert.equal(document.activeElement,title);
gate.replaceContent(()=>calls++);
const stale=[...frames.values()];gate.close();stale.forEach(fn=>fn(time+16));settle();
assert.equal(calls,1);assert.equal(root.dataset.reveal,'closed');
reduced=true;gate.open();gate.replaceContent(()=>calls++);
assert.equal(calls,2);assert.equal(root.dataset.reveal,'open');
reduced=false;gate.replaceContent(()=>calls++);gate.destroy();settle();assert.equal(calls,2);
assert.equal(listeners.size,0);
console.log('PASS: close before replacement, reopen, focus, pause/resume, cancellation, reduced motion, destroy.');
