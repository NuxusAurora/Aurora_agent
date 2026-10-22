// Real site assets with simulated account responses; never submit production account changes.
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const { chromium } = require(process.env.AURORA_PLAYWRIGHT || 'playwright');
(async () => {
  const [source, evidence] = process.argv.slice(2);
  const live = process.argv.includes('--live');
  fs.mkdirSync(evidence, {recursive:true});
  const browser = await chromium.launch({channel:'msedge', headless:true});
  try {
    for (const width of [1440,390]) {
      const page = await browser.newPage({viewport:{width,height:1000}, reducedMotion:'reduce'});
      const errors=[];
      page.on('pageerror', e=>errors.push(e.message));
      await page.route('https://nuxusaurora.cn/**', async route=>{
        const req=route.request(), url=new URL(req.url());
        if(req.method()!=='GET') return route.abort();
        if(url.pathname==='/client/') return route.fulfill({contentType:'text/html',body:fs.readFileSync(path.join(source,'client-rendered.html'))});
        if(url.pathname==='/client/session') return route.fulfill({json:{username:'Fixture',csrf:'fixture',quota:{token_limit:10000,used_tokens:0,reserved_tokens:0,variants:['light'],expires_at:'2027-01-01T00:00:00Z'}}});
        if(url.pathname==='/client/usage') return route.fulfill({json:{events:[],as_of:new Date().toISOString()}});
        if(url.pathname.startsWith('/api/')) return route.fulfill({json:{user:{id:'fixture',nickname:'Fixture',email:'fixture@example.test',role:'member',emailVerified:true},csrfToken:'fixture',capabilities:{configured:true}}});
        const files={'/':'index.html','/portal/app.js':'app.js','/portal/tools-view.js':'tools-view.js'};
        if(!live && files[url.pathname]) return route.fulfill({contentType:url.pathname==='/'?'text/html':'text/javascript',body:fs.readFileSync(path.join(source,files[url.pathname]))});
        return route.continue();
      });
      async function verify(root,name){
        const link=root.locator('a[href="mailto:jacky2007a@outlook.com"]');
        await link.waitFor({state:'visible'});
        assert.match(await root.innerText(),/暂未开放 Token 购买/);
        assert.equal(await link.count(),1);
        await link.focus();
        assert.equal(await link.evaluate(el=>el===document.activeElement),true);
        assert.equal(await page.evaluate(()=>document.documentElement.scrollWidth<=innerWidth),true,'No horizontal overflow');
        await root.screenshot({path:path.join(evidence,`${width}-${name}.png`)});
      }
      await page.goto('https://nuxusaurora.cn/',{waitUntil:'networkidle'});
      await page.locator('#enter-site').click();
      await page.locator('[data-showcase-category="tools"]').click();
      await verify(page.locator('#project-aurora'),'showcase');
      await page.locator('#project-aurora [data-route="tools"]').click();
      await verify(page.locator('.aurora-tool').first(),'download');
      await page.locator('[data-aurora-download]:visible').waitFor();
      assert.equal(await page.locator('[data-aurora-download]').getAttribute('href'),'/downloads/aurora/windows');
      await page.goto('https://nuxusaurora.cn/client/#recharge',{waitUntil:'networkidle'});
      await verify(page.locator('#page-recharge'),'recharge');
      assert.equal(await page.locator('#page-recharge button.primary').isDisabled(),true);
      assert.deepEqual(errors,[]);
      console.log(JSON.stringify({width,site:live?'live':'candidate',showcase:'passed',download:'passed',recharge:'passed',account:'simulated'}));
      await page.close();
    }
  } finally {await browser.close();}
})().catch(e=>{console.error(e);process.exitCode=1;});
