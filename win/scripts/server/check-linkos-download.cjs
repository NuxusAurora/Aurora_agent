// Render real homepage sources with simulated account APIs; never write to production APIs.
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const { chromium } = require(process.env.AURORA_PLAYWRIGHT || 'playwright');

(async () => {
  const [source, evidence] = process.argv.slice(2);
  const live = process.argv.includes('--live');
  assert.ok(source && evidence, 'Usage: node check-isolated-showcase.cjs <source-dir> <evidence-dir>');
  fs.mkdirSync(evidence, { recursive: true });
  const html = fs.readFileSync(path.join(source, 'index.html'), 'utf8');
  const app = fs.readFileSync(path.join(source, 'app.js'), 'utf8');
  const toolsPath = path.join(source, 'tools-view.js');
  const toolCopy = fs.existsSync(toolsPath) ? fs.readFileSync(toolsPath, 'utf8') : null;
  const syntax = require('node:child_process').spawnSync(process.execPath,
    ['--input-type=module', '--check'], { input: app, encoding: 'utf8' });
  assert.equal(syntax.status, 0, syntax.stderr);
  const browser = await chromium.launch({ channel: 'msedge', headless: true });
  const results = [];
  try {
    for (const width of [1440, 390]) {
      const page = await browser.newPage({ viewport: { width, height: 1000 }, reducedMotion: 'reduce' });
      let guest = false;
      const errors = [];
      page.on('pageerror', error => errors.push(error.message));
      await page.route('https://nuxusaurora.cn/**', async route => {
        const request = route.request();
        const url = new URL(request.url());
        if (request.method() !== 'GET') return route.abort();
        if (!live && url.pathname === '/') return route.fulfill({ contentType: 'text/html', body: html });
        if (!live && url.pathname === '/portal/app.js') return route.fulfill({ contentType: 'text/javascript', body: app });
        if (!live && toolCopy && url.pathname === '/portal/tools-view.js') return route.fulfill({ contentType: 'text/javascript', body: toolCopy });
        if (url.pathname.startsWith('/api/')) return route.fulfill({
          contentType: 'application/json', body: JSON.stringify({
            user: guest ? null : { id: 'fixture-user', nickname: 'Fixture', email: 'fixture@example.test', role: 'member', emailVerified: true }, csrfToken: 'fixture', bound: false,
            capabilities: { configured: true, signup: true, emailDelivery: true }
          })
        });
        return route.continue();
      });
      await page.goto('https://nuxusaurora.cn/', { waitUntil: 'networkidle' });
      await page.locator('#enter-site').click();
      const expected = {
        games: ['project-yuanqi', 'project-slapjam'],
        tools: ['project-aurora', 'project-linkos', 'project-mp3cut'],
        widgets: ['project-xiaobai']
      };
      async function check(category) {
        const visible = await page.locator('[data-project-category]:visible').evaluateAll(nodes => nodes.map(n => n.id));
        assert.deepEqual(visible, expected[category], `${width}px: only ${category} cards are visible`);
        const links = await page.locator('[data-showcase-jump]:visible').evaluateAll(nodes => nodes.map(n => n.dataset.showcaseJump));
        assert.deepEqual(links, expected[category], 'Visible quick jumps match visible cards');
        assert.equal(await page.locator('[data-showcase-category][aria-pressed="true"]').getAttribute('data-showcase-category'), category);
        assert.equal(await page.locator('.showcase-small-projects').isVisible(), category !== 'games');
        assert.ok(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth), 'No horizontal overflow');
        assert.equal(new URL(page.url()).hash, '#showcase');
      }
      await check('games');
      await page.locator('#showcase-video-yuanqi').evaluate(video => {
        window.showcasePauseCalls = 0;
        const original = video.pause.bind(video);
        video.pause = () => { window.showcasePauseCalls++; return original(); };
      });
      const captured = new Set();
      for (const category of ['tools', 'widgets', 'games', 'widgets', 'tools', 'games']) {
        await page.locator(`[data-showcase-category="${category}"]`).click();
        await check(category);
        if (!captured.has(category)) {
          if (category === 'tools') {
            assert.notEqual(await page.locator('#project-aurora .showcase-media-pending svg').evaluate(svg => getComputedStyle(svg).fill), 'none');
            await page.locator('#project-mp3cut img').scrollIntoViewIfNeeded();
            await page.locator('#project-mp3cut img').evaluate(img => img.decode());
            await page.locator('#showcase-title').scrollIntoViewIfNeeded();
          }
          await page.screenshot({ path: path.join(evidence, `${width}-${category}.png`), fullPage: true });
          captured.add(category);
        }
        if (category === 'widgets') {
          await page.locator('[data-showcase-jump="project-xiaobai"]').focus();
          await page.keyboard.press('Enter');
          await check('widgets');
          assert.equal(await page.evaluate(() => document.activeElement.id), 'project-xiaobai-title');
        }
      }
      assert.ok(await page.evaluate(() => window.showcasePauseCalls > 0), 'Leaving games pauses its video');
      assert.equal(await page.locator('#showcase-video-yuanqi').evaluate(video => video.paused), true);
      // Remount via existing download route; default selection and cleanup stay coherent.
      await page.locator('[data-showcase-category="tools"]').click();
      assert.equal(await page.locator('#project-linkos .showcase-description').textContent(), '将Android与Windows的体验与iphone和mac比肩');
      await page.locator('[data-showcase-jump="project-aurora"]').focus();
      await page.keyboard.press('Enter');
      assert.equal(await page.evaluate(() => document.activeElement.id), 'project-aurora-title');
      assert.equal(await page.locator('#project-linkos').innerText().then(text => text.includes('开发中')), false);
      const button = page.locator('#project-linkos [data-route="tools"]');
      assert.equal(await button.textContent(), '前往下载');
      await button.scrollIntoViewIfNeeded();
      await page.locator('#project-linkos').screenshot({ path: path.join(evidence, `${width}-linkos.png`) });
      await button.focus();
      await page.keyboard.press('Enter');
      assert.equal(new URL(page.url()).hash, '#tools');
      const downloads = await page.locator('#linkos-download a[download]').evaluateAll(nodes => nodes.map(node => node.getAttribute('href')));
      assert.equal(downloads.length, 2);
      assert.match(downloads[0], /^\/updates\/linkos\/windows\//);
      assert.match(downloads[1], /^\/updates\/linkos\/android\//);
      assert.equal(await page.locator('#showcase-video-linkos').count(), 0);
      assert.equal(await page.locator('.aurora-tool-copy h3').first().textContent(), 'Aurora');
      assert.equal(await page.locator('#linkos-download p').textContent(), '手机与电脑互联');
      if (width <= 700) await page.locator('#sidebar-open').click();
      await page.locator('.brand').click();
      await check('games');
      guest = true;
      await page.reload({ waitUntil: 'networkidle' });
      await page.locator('#guest-enter').click();
      await check('games');
      for (const category of ['tools', 'widgets', 'games']) {
        await page.locator(`[data-showcase-category="${category}"]`).click();
        await check(category);
      }
      assert.deepEqual(errors, [], 'No page runtime errors');
      results.push({ width, status: 'passed', categories: expected, runtimeErrors: errors });
      await page.close();
    }
  } finally {
    await browser.close();
  }
  fs.writeFileSync(path.join(evidence, 'checks.json'), JSON.stringify(results, null, 2) + '\n');
  console.log('PASS: desktop/mobile category isolation for members/guests, links, keyboard focus, video pause, remount, no overflow/runtime errors.');
})().catch(error => { console.error(error); process.exitCode = 1; });
