// Browser UI fixture: all account/bridge requests are simulated, never production writes.
const fs=require('node:fs'),path=require('node:path'),assert=require('node:assert/strict');
const {chromium}=require(process.env.AURORA_PLAYWRIGHT||'playwright');
(async()=>{
 const cache=process.argv[2],source=__dirname;
 const browser=await chromium.launch({channel:'msedge',headless:true});
 try{
 const page=await browser.newPage({viewport:{width:1440,height:1000},reducedMotion:'reduce'});
 let user=null,bound=true,administrator=false,lastTarget=null;
 const errors=[];page.on('pageerror',error=>errors.push(error.message));
 await page.route('https://nuxusaurora.cn/**',async route=>{
  const url=new URL(route.request().url()),p=url.pathname;
  if(p.startsWith('/api/v1/')){
   let value={};
   if(p==='/api/v1/session')value={user,csrfToken:'fixture',capabilities:{configured:true,signup:true,emailDelivery:true,matrixApplications:false,matrixRedemption:false}};
   else if(p==='/api/v1/aurora/status')value={bound,administrator,username:'fixture_aurora'};
   else if(p==='/api/v1/aurora/bind'){bound=true;value={bound:true,administrator};}
   else if(p==='/api/v1/aurora/enter'){lastTarget=route.request().postDataJSON().target;value={redirect:'/aurora/sso?code='+'C'.repeat(43)};}
   return route.fulfill({contentType:'application/json',body:JSON.stringify(value)});
  }
  if(p==='/aurora/sso')return route.fulfill({contentType:'text/html',body:'<h1>Fixture SSO complete</h1>'});
  if(p==='/portal/aurora-nav.js')return route.fulfill({path:path.join(source,'aurora-nav.js'),contentType:'text/javascript'});
  if(process.argv.includes('--live'))return route.continue();
  const fixtures={'/':'index.html','/portal/app.js':'app.js','/portal/tools-view.js':'tools-view.js'};
  if(fixtures[p])return route.fulfill({path:path.join(cache,fixtures[p]),contentType:p==='/'?'text/html':'text/javascript'});
  if(p==='/portal/aurora-nav.js'||p==='/portal/aurora-nav.css')return route.fulfill({path:path.join(source,path.basename(p)),contentType:p.endsWith('.css')?'text/css':'text/javascript'});
  return route.continue();
 });
 await page.goto('https://nuxusaurora.cn/');await page.locator('#guest-enter').click();
 await page.locator('[data-page="tools"]').click();
 assert(await page.getByRole('button',{name:'管理你的Aurora',exact:true}).isDisabled());
 assert(await page.getByRole('button',{name:'Aurora后台',exact:true}).isHidden());
 const download=page.locator('.aurora-tool-action a').first();await download.waitFor({state:'visible'});
 assert.equal(await download.getAttribute('aria-disabled'),'true');await download.click({force:true});
 assert(!page.url().includes('/downloads/'));
 user={id:'00000000-0000-0000-0000-000000000001',nickname:'测试用户',email:'fixture@example.test',emailVerified:true,role:'member'};
 await page.goto('https://nuxusaurora.cn/');await page.locator('#enter-site').click();
 assert.equal(await page.locator('#aurora-binding-form').count(),0);
 await page.getByRole('button',{name:'管理你的Aurora',exact:true}).click();await page.waitForURL('**/aurora/sso?**');assert.equal(lastTarget,'client');
 administrator=true;user.role='owner';await page.goto('https://nuxusaurora.cn/');await page.locator('#enter-site').click();
 await page.getByRole('button',{name:'Aurora后台',exact:true}).waitFor({state:'visible'});
 await page.screenshot({path:path.join(cache,'navigation-desktop.png'),fullPage:true});
 await page.setViewportSize({width:390,height:844});await page.locator('#sidebar-open').click();await page.screenshot({path:path.join(cache,'navigation-mobile.png'),fullPage:true});
 await page.getByRole('button',{name:'Aurora后台',exact:true}).click();await page.waitForURL('**/aurora/sso?**');assert.equal(lastTarget,'admin');
 await page.goto('https://nuxusaurora.cn/?aurora_target=client');
 await page.locator('#enter-site').click();await page.waitForURL('**/aurora/sso?**');
 await page.goBack();await page.waitForURL('https://nuxusaurora.cn/#showcase');
 await page.reload();assert(!page.url().includes('aurora_target'));
 await page.locator('#enter-site').click();await page.locator('#dashboard').waitFor({state:'visible'});
 assert(!page.url().includes('/aurora/sso'));
 assert.deepEqual(errors,[]);
 console.log('PASS browser: guest read-only, space-only SSO without binding, admin-only entry, desktop/mobile render, no page errors. Simulated account APIs.');
 }finally{await browser.close();}
})().catch(error=>{console.error(error);process.exitCode=1;});
