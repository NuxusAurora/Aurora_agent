// Exercise real site UI with simulated account APIs; no production account writes.
const assert=require('node:assert/strict');
const fs=require('node:fs');
const path=require('node:path');
const {chromium}=require(process.env.AURORA_PLAYWRIGHT||'playwright');
const origin='https://nuxusaurora.cn';
const routes={tools:'下载',showcase:'作品展示',metaverse:'个人小屋'};
(async()=>{
 const [source,evidence]=process.argv.slice(2),live=process.argv.includes('--live');
 fs.mkdirSync(evidence,{recursive:true});
 const app=fs.readFileSync(path.join(source,'app.js'),'utf8');
 const syntax=require('node:child_process').spawnSync(process.execPath,['--input-type=module','--check'],{input:app,encoding:'utf8'});
 assert.equal(syntax.status,0,syntax.stderr);
 const browser=await chromium.launch({channel:'msedge',headless:true});
 let checks=0;
 try{
  for(const width of [1440,390])for(const mode of ['member','guest','unavailable']){
   const context=await browser.newContext({viewport:{width,height:900},reducedMotion:'reduce'});
   const page=await context.newPage(),errors=[];
   page.on('pageerror',error=>errors.push(error.message));
   await page.route('**/*',async route=>{
    const req=route.request(),url=new URL(req.url());
    if(url.origin!==origin)return route.abort();
    if(req.method()!=='GET')return route.abort();
    if(url.pathname.startsWith('/api/')){
     if(mode==='unavailable')return route.fulfill({status:503,json:{error:{code:'UNAVAILABLE'}}});
     const user=mode==='member'?{id:'fixture',nickname:'Fixture',email:'fixture@example.test',role:'member',emailVerified:true}:null;
     return route.fulfill({json:{user,csrfToken:'fixture',capabilities:{configured:true,signup:true},bound:false}});
    }
    if(/personal-house.*\.html$/.test(url.pathname))return route.fulfill({body:'',contentType:'text/html'});
    const file={'/':'index.html','/credits.html':'credits.html','/account/reset':'index.html','/account/verify':'index.html','/portal/app.js':'app.js'}[url.pathname];
    if(!live&&file)return route.fulfill({path:path.join(source,file),contentType:file.endsWith('.js')?'text/javascript':'text/html'});
    return route.continue();
   });
   async function at(target){
    await page.locator('#dashboard').waitFor({state:'visible'});
    assert.equal(await page.locator('#landing').isHidden(),true);
    assert.equal(await page.locator('#page-title').innerText(),routes[target]);
    assert.equal(new URL(page.url()).hash,'#'+target);
    assert.equal(await page.locator(`[data-page="${target}"]`).getAttribute('aria-current'),'page');
    checks++;
   }
   for(const target of Object.keys(routes)){
    await page.goto(origin+'/#'+target);await at(target);
    await page.reload();await at(target);
   }
   await page.goto(origin+'/#tools');await at('tools');
   const download=page.locator('[data-aurora-download]');
   await download.waitFor({state:'visible'});
   assert.equal(await download.getAttribute('aria-disabled'),String(mode!=='member'));
   if(mode!=='member'){
    await download.click({force:true});
    assert.equal(new URL(page.url()).hash,'#tools');
    await page.locator('#toast').waitFor({state:'visible'});
   }
   checks++;
   // Account entrance must stay available, including explicit return from there.
   await page.locator('#top-account').click();
   await page.locator('#landing').waitFor({state:'visible'});
   await page.evaluate(()=>{location.hash='tools';});await at('tools');
   await page.goto(origin+'/credits.html');
   await page.getByRole('link',{name:'返回导览',exact:true}).click();await at('metaverse');
   await page.goto(origin+'/portal/manage.html');
   await page.getByRole('link',{name:'返回主页',exact:true}).click();await at('showcase');
   if(mode==='member'){
    for(const project of ['aurora','fold-castle','linkos','mp3cut','xiaobai','yuanqi','mobilerts']){
     await page.goto(origin+'/projects/'+project+'/updates/');
     const links=await page.locator('a[href^="/#"]').evaluateAll(items=>items.map(a=>({href:a.getAttribute('href'),text:a.textContent})));
     assert(links.length,'Expected return link for '+project);
     for(const link of links){
      const target=link.href.slice(2);assert(Object.hasOwn(routes,target),JSON.stringify(link));
      await page.goto(origin+'/projects/'+project+'/updates/');
      await page.locator(`a[href="${link.href}"]`).filter({hasText:link.text}).first().click();await at(target);
     }
    }
    // Full page return plus browser back/forward must recover the original download route.
    await page.goto(origin+'/#tools');await at('tools');
    await page.locator('a[href="/projects/aurora/updates/"]').first().click();
    await page.waitForURL('**/projects/aurora/updates/');
    await page.goBack();await at('tools');
    await page.goForward();await page.waitForURL('**/projects/aurora/updates/');
    await page.locator('a[href="/#showcase"]').last().click();await at('showcase');
   }
   for(const hash of ['unknown','constructor','__proto__']){
    await page.goto(origin+'/#'+hash);await page.reload();await page.locator('#landing').waitFor({state:'visible'});
    assert(await page.locator('#dashboard').isHidden());checks++;
   }
   await page.goto(origin+'/');await page.locator('#landing').waitFor({state:'visible'});
   assert(await page.locator('#dashboard').isHidden());checks++;
   await page.goto(origin+'/account/reset#tools');await page.locator('#landing').waitFor({state:'visible'});
   assert(await page.locator('#dashboard').isHidden());checks++;
   await page.goto(origin+'/#tools');await at('tools');
   if(mode==='member')await page.screenshot({path:path.join(evidence,`${width}-downloads.png`)});
   assert.deepEqual(errors,[]);
   console.log(JSON.stringify({width,mode,site:live?'live':'candidate',status:'passed'}));
   await context.close();
  }
  console.log('PASS '+checks+' route/permission checks; account APIs simulated; house renderer excluded.');
 }finally{await browser.close();}
})().catch(error=>{console.error(error);process.exitCode=1;});
