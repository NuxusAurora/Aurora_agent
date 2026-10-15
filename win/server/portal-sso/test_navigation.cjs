const {test}=require('node:test');
const assert=require('node:assert/strict');
const fs=require('node:fs'),vm=require('node:vm');
const source=fs.readFileSync(__dirname+'/aurora-nav.js','utf8').replace('export function','function');
test('handoff is removed before navigation; returning and reloading cannot replay it',async()=>{
 const location=new URL('https://example.test/?keep=yes&aurora_target=admin&aurora_request='+'R'.repeat(43)+'#showcase');
 let target=null;
 const element=()=>({append(){},setAttribute(){},remove(){},classList:{toggle(){}},querySelectorAll(){return []}});
 const context={URLSearchParams,location,history:{state:null,replaceState(state,title,url){location.href=new URL(url,location).href;}},
 document:{createElement:element,querySelector:element,querySelectorAll(){return []},addEventListener(){},removeEventListener(){}},
 MutationObserver:class{observe(){} disconnect(){}}};
 vm.createContext(context);vm.runInContext(source,context);
 location.assign=url=>{target=url;};
 const options={getSession:()=>({user:{emailVerified:true}}),showToast(){},api:{request:async()=>({bound:true,administrator:true}),post:async()=>({redirect:'/aurora/sso?code='+'C'.repeat(43)})}};
 let nav=context.createAuroraNavigation(options);
 assert.equal(location.search,'?keep=yes');assert.equal(location.hash,'#showcase');
 await nav.consumePending();assert(target);nav.dispose();target=null;
 nav=context.createAuroraNavigation(options);await nav.consumePending();assert.equal(target,null);nav.dispose();
});
