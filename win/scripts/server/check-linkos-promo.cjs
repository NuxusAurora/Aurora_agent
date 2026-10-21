// Exercise candidate/live media with read-only requests and fixture account data.
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const { spawnSync } = require('node:child_process');
const { chromium } = require(process.env.AURORA_PLAYWRIGHT || 'playwright');

(async () => {
  const [candidate, evidence, mode] = process.argv.slice(2);
  assert.ok(candidate && evidence, 'Usage: check-linkos-promo.cjs <candidate> <evidence> [--live]');
  const manifest = JSON.parse(fs.readFileSync(path.join(candidate, 'manifest.json')));
  const files = [...Object.keys(manifest.changes), ...Object.keys(manifest.payload)];
  const movie = Object.keys(manifest.payload).find(name => name.endsWith('.mp4'));
  const poster = Object.keys(manifest.payload).find(name => name.endsWith('.jpg'));
  const syntax = spawnSync(process.execPath, ['--input-type=module', '--check'], {
    input: fs.readFileSync(path.join(candidate, 'portal/app.js')), encoding: 'utf8'
  });
  assert.equal(syntax.status, 0, syntax.stderr);
  fs.mkdirSync(evidence, { recursive: true });
  const browser = await chromium.launch({ channel: 'msedge', headless: true });
  const results = [];
  try {
    for (const width of [1440, 390]) {
      const page = await browser.newPage({ viewport: { width, height: 1000 }, reducedMotion: 'reduce' });
      page.setDefaultTimeout(25000);
      const errors = [];
      page.on('pageerror', error => errors.push(error.message));
      await page.route('https://nuxusaurora.cn/**', async route => {
        const request = route.request();
        const url = new URL(request.url());
        if (request.method() !== 'GET') return route.abort();
        if (url.pathname.startsWith('/api/')) return route.fulfill({
          contentType: 'application/json', body: JSON.stringify({ user: null, csrfToken: 'fixture', bound: false,
            capabilities: { configured: true, signup: true, emailDelivery: true } })
        });
        const relative = url.pathname === '/' ? 'index.html' : url.pathname.slice(1);
        if (mode !== '--live' && files.includes(relative)) {
          const body = fs.readFileSync(path.join(candidate, relative));
          const type = relative.endsWith('.mp4') ? 'video/mp4' : relative.endsWith('.jpg') ? 'image/jpeg' :
            relative.endsWith('.js') ? 'text/javascript' : 'text/html';
          const range = request.headers().range?.match(/^bytes=(\d+)-(\d*)$/);
          if (range) {
            const start = Number(range[1]);
            const end = range[2] ? Math.min(Number(range[2]), body.length - 1) : body.length - 1;
            return route.fulfill({ status: 206, contentType: type,
              headers: { 'accept-ranges': 'bytes', 'content-range': `bytes ${start}-${end}/${body.length}` },
              body: body.subarray(start, end + 1) });
          }
          return route.fulfill({ contentType: type, body });
        }
        return route.continue();
      });
      await page.goto('https://nuxusaurora.cn/', { waitUntil: 'networkidle' });
      await page.locator('#guest-enter').click();
      assert.equal(await page.locator('#project-linkos').isVisible(), false);
      await page.locator('[data-showcase-category="tools"]').click();
      const video = page.locator('#showcase-video-linkos');
      await video.scrollIntoViewIfNeeded();
      assert.equal(await page.locator('#project-linkos .showcase-media-pending').count(), 0);
      assert.ok((await video.getAttribute('poster')).endsWith(poster));
      assert.deepEqual(await video.evaluate(element => ({ paused: element.paused, source: element.getAttribute('src'),
        muted: element.muted, autoplay: element.autoplay, controls: element.controls })),
      { paused: true, source: null, muted: false, autoplay: false, controls: true });
      await video.evaluate(async element => {
        const image = new Image(); image.src = element.poster;
        await image.decode();
      });
      const trigger = page.locator('[data-inline-video="linkos"] [data-inline-video-trigger]');
      const bounds = await trigger.boundingBox();
      assert.ok(bounds.width >= 44 && bounds.height >= 44, 'Usable touch target');
      await page.locator('#project-linkos').screenshot({ path: path.join(evidence, `${width}-poster.png`) });
      await trigger.focus();
      await page.keyboard.press('Enter');
      await page.waitForFunction(() => document.querySelector('#showcase-video-linkos').currentTime > 0.2);
      const state = await video.evaluate(element => ({ source: element.currentSrc, duration: element.duration,
        width: element.videoWidth, height: element.videoHeight, muted: element.muted,
        error: element.error?.message || null, decodedFrames: element.getVideoPlaybackQuality().totalVideoFrames }));
      assert.ok(state.source.includes(movie));
      assert.ok(Math.abs(state.duration - 48.019002) < 0.1);
      assert.equal(state.width, 1920); assert.equal(state.height, 1080);
      assert.equal(state.muted, false); assert.equal(state.error, null); assert.ok(state.decodedFrames > 0);
      for (const time of [24, 46, 2]) {
        await video.evaluate((element, target) => new Promise((resolve, reject) => {
          const timeout = setTimeout(() => reject(new Error('Seek timeout at ' + target)), 20000);
          element.addEventListener('seeked', () => { clearTimeout(timeout); resolve(); }, { once: true });
          element.currentTime = target;
        }), time);
      }
      await page.locator('[data-showcase-category="games"]').click();
      assert.equal(await video.evaluate(element => element.paused), true, 'Leaving tools pauses LinkOS');
      await page.locator('[data-showcase-category="tools"]').click();
      assert.equal(await video.evaluate(element => element.paused), true, 'Returning does not autoplay');
      await video.evaluate(element => element.play());
      await page.waitForFunction(() => !document.querySelector('#showcase-video-linkos').paused);
      const detached = await video.elementHandle();
      await page.locator('#project-aurora [data-route="tools"]').click();
      assert.equal(await detached.evaluate(element => element.paused && !element.hasAttribute('src')), true,
        'Route exit pauses and releases media');
      assert.equal(await page.locator('#linkos-download h3').textContent(), 'LinkOS');
      const downloads = await page.locator('#linkos-download a[download]').evaluateAll(nodes => nodes.map(node => node.getAttribute('href')));
      assert.equal(downloads.length, 2);
      assert.match(downloads[0], /^\/updates\/linkos\/windows\//);
      assert.match(downloads[1], /^\/updates\/linkos\/android\//);
      if (width <= 700) await page.locator('#sidebar-open').click();
      await page.locator('.brand').click();
      await page.locator('[data-showcase-category="tools"]').click();
      assert.equal(await video.evaluate(element => element.paused && !element.hasAttribute('src')), true,
        'Fresh player after remount');
      assert.ok(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth));
      assert.deepEqual(errors, []);
      results.push({ viewportWidth: width, ...state, keyboardPlay: 'passed', seek: [24, 46, 2],
        categoryPause: 'passed', routeCleanup: 'passed', runtimeErrors: errors });
      console.log(`${width}px: poster, keyboard playback, seek, category pause and route cleanup passed`);
      await page.close();
    }
  } finally { await browser.close(); }
  fs.writeFileSync(path.join(evidence, mode === '--live' ? 'live.json' : 'candidate.json'), JSON.stringify(results, null, 2));
  console.log(JSON.stringify(results));
})().catch(error => { console.error(error); process.exitCode = 1; });
