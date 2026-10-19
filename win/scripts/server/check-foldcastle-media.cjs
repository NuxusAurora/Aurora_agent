// Inspect the real homepage with fixture-only account responses; no API writes.
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const { spawnSync } = require('node:child_process');
const { chromium } = require(process.env.AURORA_PLAYWRIGHT || 'playwright');

(async () => {
  const [candidate, evidence, mode] = process.argv.slice(2);
  assert.ok(candidate && evidence, 'Usage: check-foldcastle-media.cjs <candidate> <evidence> [--live]');
  const manifest = JSON.parse(fs.readFileSync(path.join(candidate, 'manifest.json')));
  const files = [...Object.keys(manifest.changes), ...Object.keys(manifest.payload)];
  for (const relative of files.filter(name => name.endsWith('.js'))) {
    const syntax = spawnSync(process.execPath, ['--input-type=module', '--check'], {
      input: fs.readFileSync(path.join(candidate, relative)), encoding: 'utf8'
    });
    assert.equal(syntax.status, 0, syntax.stderr);
  }
  const movie = Object.keys(manifest.payload).find(name => name.endsWith('.mp4'));
  const poster = Object.keys(manifest.payload).find(name => name.endsWith('.jpg'));
  fs.mkdirSync(evidence, { recursive: true });
  const browser = await chromium.launch({ channel: 'msedge', headless: true });
  const results = [];
  try {
    for (const width of [1440, 390]) {
      const page = await browser.newPage({ viewport: { width, height: 1000 }, reducedMotion: 'reduce' });
      page.setDefaultTimeout(20000);
      const errors = [];
      page.on('pageerror', error => errors.push(error.message));
      await page.route('https://nuxusaurora.cn/**', async route => {
        const request = route.request();
        const url = new URL(request.url());
        if (request.method() !== 'GET') return route.abort();
        if (url.pathname.startsWith('/api/')) return route.fulfill({
          contentType: 'application/json', body: JSON.stringify({user: null, csrfToken: 'fixture', bound: false,
            capabilities: { configured: true, signup: true, emailDelivery: true }})
        });
        const relative = url.pathname === '/' ? 'index.html' : url.pathname.slice(1);
        if (mode !== '--live' && files.includes(relative)) {
          const body = fs.readFileSync(path.join(candidate, relative));
          const type = relative.endsWith('.mp4') ? 'video/mp4' : relative.endsWith('.jpg') ? 'image/jpeg' :
            relative.endsWith('.js') ? 'text/javascript' : relative.endsWith('.json') ? 'application/json' : 'text/html';
          const range = request.headers().range?.match(/^bytes=(\d+)-(\d*)$/);
          if (range) {
            const start = Number(range[1]);
            const end = range[2] ? Math.min(Number(range[2]), body.length - 1) : body.length - 1;
            return route.fulfill({ status: 206, contentType: type,
              headers: { 'accept-ranges': 'bytes', 'content-range': `bytes ${start}-${end}/${body.length}` },
              body: body.subarray(start, end + 1) });
          }
          return route.fulfill({contentType: type, body});
        }
        return route.continue();
      });
      await page.goto('https://nuxusaurora.cn/', { waitUntil: 'networkidle' });
      console.log(`${width}px: homepage loaded`);
      await page.locator('#guest-enter').click();
      const video = page.locator('#showcase-video-slapjam');
      await video.scrollIntoViewIfNeeded();
      console.log(`${width}px: Fold-Castle visible`);
      assert.ok((await video.getAttribute('poster')).includes(poster.split('/').pop()));
      await video.evaluate(async element => {
        const image = new Image(); image.src = element.poster;
        await Promise.race([image.decode(), new Promise((_, reject) => setTimeout(() => reject(new Error('Poster decode timeout')), 15000))]);
        element.muted = true;
      });
      await page.locator("[data-inline-video=slapjam] [data-inline-video-trigger]").click();
      console.log(`${width}px: play clicked`);
      await page.waitForFunction(() => document.querySelector('#showcase-video-slapjam').currentTime > 0.2);
      const state = await video.evaluate(element => ({source: element.currentSrc, duration: element.duration,
        width: element.videoWidth, height: element.videoHeight, error: element.error?.message || null}));
      assert.ok(state.source.includes(movie));
      assert.ok(Math.abs(state.duration - 92.543867) < 0.1);
      assert.equal(state.width, 1280); assert.equal(state.height, 720); assert.equal(state.error, null);
      console.log(`${width}px: playback metadata verified`);
      for (const time of [45, 89, 2]) {
        await video.evaluate((element, target) => new Promise((resolve, reject) => {
          const timeout = setTimeout(() => reject(new Error('Seek timeout at ' + target)), 15000);
          element.addEventListener('seeked', () => { clearTimeout(timeout); resolve(); }, {once: true});
          element.currentTime = target;
        }), time);
      }
      await video.evaluate(element => element.pause());
      assert.ok(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth));
      await page.locator('#project-slapjam').screenshot({path: path.join(evidence, `${width}-${mode === '--live' ? 'live' : 'candidate'}.png`)});
      assert.deepEqual(errors, []);
      results.push({viewportWidth: width, ...state, playback: 'passed', seek: [45, 89, 2], runtimeErrors: errors});
      await page.close();
    }
  } finally { await browser.close(); }
  fs.writeFileSync(path.join(evidence, mode === '--live' ? 'live.json' : 'candidate.json'), JSON.stringify(results, null, 2));
  console.log(JSON.stringify(results));
})().catch(error => { console.error(error); process.exitCode = 1; });
