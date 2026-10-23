const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const {chromium} = require(process.env.AURORA_PLAYWRIGHT || 'playwright');
(async () => {
  const [source, evidence] = process.argv.slice(2);
  fs.mkdirSync(evidence, {recursive:true});
  const browser = await chromium.launch({channel:'msedge',headless:true});
  try {
    for (const width of [1440,390]) {
      const page = await browser.newPage({viewport:{width,height:1000},reducedMotion:'reduce'});
      const errors=[];
      page.on('pageerror', e=>errors.push(e.message));
      await page.route('https://nuxusaurora.cn/**', async route=>{
        const url=new URL(route.request().url());
        if(route.request().method()!=='GET') return route.abort();
        const file={'/':'index.html','/portal/app.js':'app.js','/portal/tools-view.js':'tools-view.js','/projects/yuanqi/updates/':'announcement.html'}[url.pathname];
        if(file && !process.argv.includes('--live')) return route.fulfill({contentType:file.endsWith('.js')?'text/javascript':'text/html',body:fs.readFileSync(path.join(source,file))});
        if(url.pathname.startsWith('/api/')) return route.fulfill({contentType:'application/json',body:JSON.stringify({user:{id:'fixture',nickname:'Fixture',email:'fixture@example.test',role:'member',emailVerified:true},csrfToken:'fixture',bound:false,capabilities:{configured:true}})});
        return route.continue();
      });
      await page.goto('https://nuxusaurora.cn/',{waitUntil:'domcontentloaded'});
      await page.locator('#enter-site').click();
      const button=page.locator('#project-yuanqi [data-route="tools"]');
      assert.equal(await button.textContent(),'前往下载');
      await page.locator('#project-yuanqi').screenshot({path:path.join(evidence,`${width}-game.png`)});
      await button.focus(); await page.keyboard.press('Enter');
      assert.equal(new URL(page.url()).hash,'#tools');
      const card=page.locator('#yuanqi-download');
      assert.match(await card.innerText(),/1\.0\.1023/);
      assert.equal(await card.locator('a[download]').getAttribute('href'),'/downloads/yuanqi/1.0.1023/YuanQi-Setup-1.0.1023-x64.msi');
      await card.screenshot({path:path.join(evidence,`${width}-download.png`)});
      assert.ok(await page.evaluate(()=>document.documentElement.scrollWidth<=innerWidth));
      await page.goto('https://nuxusaurora.cn/projects/yuanqi/updates/',{waitUntil:'domcontentloaded'});
      assert.match(await page.locator('#windows-1-0-1023').innerText(),/双刀/);
      assert.equal(await page.locator('#windows-1-0-1023 a').getAttribute('href'),'/downloads/yuanqi/1.0.1023/YuanQi-Setup-1.0.1023-x64.msi');
      await page.screenshot({path:path.join(evidence,`${width}-announcement.png`)});
      assert.deepEqual(errors,[]);
      await page.close();
    }
    console.log('PASS: desktop/mobile game button, keyboard navigation, installer, announcement, overflow and runtime errors');
  } finally {await browser.close();}
})().catch(e=>{console.error(e);process.exitCode=1;});
