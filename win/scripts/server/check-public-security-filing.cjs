const assert = require('node:assert/strict');
const fs = require('node:fs');
const {chromium} = require(process.env.AURORA_PLAYWRIGHT || 'playwright');
(async () => {
  const [candidate, evidence] = process.argv.slice(2);
  const browser = await chromium.launch({channel:'msedge', headless:true});
  try {
    for (const width of [1440,390]) {
      const page = await browser.newPage({viewport:{width,height:1000}});
      await page.route('**/*', route => {
        if (route.request().resourceType() === 'script') return route.abort();
        if (candidate !== '--live' && route.request().url() === 'https://nuxusaurora.cn/')
          return route.fulfill({contentType:'text/html',body:fs.readFileSync(candidate)});
        return route.continue();
      });
      await page.goto('https://nuxusaurora.cn/', {waitUntil:'networkidle'});
      for (const mode of ['landing','dashboard']) {
        await page.evaluate(mode => {
          document.querySelector('#landing').hidden = mode !== 'landing';
          document.querySelector('#dashboard').hidden = mode !== 'dashboard';
        }, mode);
        const filing = page.locator('#'+mode+' .filing-links');
        await filing.scrollIntoViewIfNeeded();
        assert.equal(await filing.locator('a').count(),2);
        const icp = await filing.locator('a').nth(0).boundingBox();
        const psb = filing.locator('a').nth(1);
        assert.equal(await psb.textContent(),'浙公网安备33019202003326号');
        assert.equal(await psb.getAttribute('href'),'https://beian.mps.gov.cn/#/query/webSearch?code=33019202003326');
        assert.equal(await psb.getAttribute('target'),'_blank');
        const box = await psb.boundingBox();
        assert.ok(box.y >= icp.y + icp.height, 'PSB must be below ICP');
        assert.ok(box.x >= 0 && box.x+box.width <= width, 'Filing overflows');
        assert.ok(await psb.locator('img').evaluate(i => i.complete && i.naturalWidth>0),'Icon failed to decode');
        if(evidence){fs.mkdirSync(evidence,{recursive:true});await filing.screenshot({path:evidence+'/'+mode+'-'+width+'.png'});}
      }
      await page.close();
    }
    console.log('PASS: both footers at 1440/390px, order, links, icon decoding, no filing overflow');
  } finally {await browser.close();}
})().catch(e=>{console.error(e);process.exitCode=1});
