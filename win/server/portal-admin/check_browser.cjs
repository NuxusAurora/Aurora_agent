// All account APIs are fixtures; never register a production user or send email.
const fs=require('node:fs'),path=require('node:path'),assert=require('node:assert/strict');
const {chromium}=require(process.env.AURORA_PLAYWRIGHT||'playwright');
(async()=>{
 const output=process.argv[2],live=process.argv.includes('--live');fs.mkdirSync(output,{recursive:true});
 const browser=await chromium.launch({channel:'msedge',headless:true});
 try{
  const page=await browser.newPage({viewport:{width:1440,height:1000}});const errors=[];page.on('pageerror',e=>errors.push(e.message));
  let mode='owner',lastQuery='',fail=false;
  await page.route('https://nuxusaurora.cn/**',async route=>{
   const url=new URL(route.request().url()),p=url.pathname;
   if(p.startsWith('/api/v1/')){
    if(p==='/api/v1/session')return route.fulfill({json:{user:mode==='anonymous'?null:{role:mode,emailVerified:true,email:'owner@example.test'}}});
    if(mode!=='owner')return route.fulfill({status:mode==='anonymous'?401:403,json:{error:{code:'OWNER_REQUIRED'}}});
    if(fail)return route.fulfill({status:503,json:{error:{code:'UNAVAILABLE'}}});
    lastQuery=url.search;
    const base={totalUsers:28,verifiedUsers:26,pendingUsers:2,downloadUsers:5,downloadRequests:12,trackingSince:1800000000};
    let json=base;
    if(p.endsWith('/users')){const offset=Number(url.searchParams.get('offset')||0),filtered=url.searchParams.get('q');json={total:filtered?1:28,users:[{id:'1',nickname:filtered?'<img src=x onerror=alert(1)>':'示例用户',email:'sample@example.test',created_at:1800000000,verified_at:1800000001,downloads:2,last_download:1800000002}]};}
    if(p.endsWith('/downloads'))json={total:1,downloads:[{nickname:'示例用户',email:'sample@example.test',path:'aurora/windows/1.0.9/Aurora-win-x64.exe',created_at:1800000000}]};
    if(p.endsWith('/updates'))json={total:2,updates:[{nickname:'示例用户',email:'sample@example.test',version:'2.0.10',previousVersion:'2.0.9',status:'updated',created_at:1800000001},{nickname:'首次用户',email:'first@example.test',version:'2.0.9',previousVersion:null,status:'first',created_at:1800000000}]};
    return route.fulfill({json});
   }
   if(!live&&p.startsWith('/portal/manage.')){const file=path.join(__dirname,path.basename(p));return route.fulfill({path:file,contentType:p.endsWith('.html')?'text/html':p.endsWith('.css')?'text/css':'text/javascript'});}
   return route.continue();
  });
  await page.goto('https://nuxusaurora.cn/portal/manage.html');await page.locator('#count').filter({hasText:'共 28 条'}).waitFor();
  await page.screenshot({path:path.join(output,'admin-desktop.png'),fullPage:true});
  await page.locator('#next').click();await page.waitForFunction(()=>document.getElementById('count').textContent.includes('26–28'));assert(lastQuery.includes('offset=25'));
  await page.locator('#search').fill('%测试');await page.locator('#filters button').click();await page.locator('#rows').filter({hasText:'<img src=x onerror=alert(1)>'}).waitFor();assert.equal(await page.locator('#rows img').count(),0);
  await page.locator('#downloads-tab').click();await page.locator('#rows').filter({hasText:'Aurora-win-x64.exe'}).waitFor();
  await page.locator('#product').selectOption('aurora');await page.locator('#filters button').click();await page.waitForTimeout(200);assert(lastQuery.includes('product=aurora'));
  await page.locator('#updates-tab').click();await page.locator('#rows').filter({hasText:'新版已运行'}).waitFor();assert(await page.locator('#rows').innerText().then(t=>t.includes('首次确认')&&t.includes('2.0.10')&&t.includes('2.0.9')));assert(await page.locator('#product-label').isHidden());
  await page.screenshot({path:path.join(output,'updates-desktop.png'),fullPage:true});
  await page.setViewportSize({width:390,height:844});await page.screenshot({path:path.join(output,'admin-mobile.png'),fullPage:true});assert(await page.evaluate(()=>document.documentElement.scrollWidth<=innerWidth));
  fail=true;await page.locator('#refresh').click();await page.locator('#message').filter({hasText:'加载失败'}).waitFor();assert.equal(await page.locator('#rows tr').count(),0);fail=false;
  mode='member';await page.reload();await page.locator('#access').filter({hasText:'仅站主'}).waitFor();assert(await page.locator('#reports').isHidden());
  mode='anonymous';await page.reload();await page.locator('#access').filter({hasText:'请使用站主账号'}).waitFor();assert(await page.locator('#reports').isHidden());
  assert.deepEqual(errors,[]);console.log('Browser checks passed: owner reports, pagination, search/XSS, filters, mobile width, failures, member/anonymous denial.');
 }finally{await browser.close();}
})().catch(error=>{console.error(error);process.exitCode=1;});
