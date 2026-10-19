// Real homepage UI with simulated auth and password-manager APIs only.
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const {spawnSync} = require('node:child_process');
const {chromium} = require(process.env.AURORA_PLAYWRIGHT || 'playwright');

(async () => {
  const [source, evidence] = process.argv.slice(2);
  assert.ok(source && evidence, 'Usage: node check-remember-login-password.cjs <candidate-dir> <evidence-dir> [--live]');
  const live = process.argv.includes('--live');
  fs.mkdirSync(evidence, {recursive: true});
  const app = fs.readFileSync(path.join(source, 'app.js'), 'utf8');
  const html = fs.readFileSync(path.join(source, 'index.html'), 'utf8');
  const syntax = spawnSync(process.execPath, ['--input-type=module', '--check'], {input: app, encoding: 'utf8'});
  assert.equal(syntax.status, 0, syntax.stderr);
  const browser = await chromium.launch({channel: 'msedge', headless: true});
  const staticCache = new Map();
  const results = [];
  const email = 'fixture@example.test', password = ' fixture-password 8 ';
  try {
    for (const scenario of [
      {name: 'desktop-success', width: 1440}, {name: 'mobile-success', width: 390},
      {name: 'login-failed', failure: 'login'}, {name: 'session-failed', failure: 'session'},
      {name: 'save-refused', manager: 'reject'}, {name: 'save-throws', manager: 'throw'},
      {name: 'save-pending', manager: 'pending'}, {name: 'constructor-throws', manager: 'constructor'},
      {name: 'unsupported-browser', manager: 'unsupported'}, {name: 'missing-store', manager: 'missing-store'},
      {name: 'signup', action: 'signup'}, {name: 'guest', action: 'guest'}
    ]) {
      const page = await browser.newPage({viewport: {width: scenario.width || 1280, height: 1000}, reducedMotion: 'reduce'});
      const errors = [], requests = [];
      let authenticated = false;
      page.on('pageerror', error => errors.push(error.message));
      await page.addInitScript(({mode}) => {
        window.__passwordOffers = [];
        window.__passwordConstructionCount = 0;
        Object.defineProperty(window, 'PasswordCredential', {configurable: true, value:
          mode === 'unsupported' ? undefined : class {
            constructor(input) {
              window.__passwordConstructionCount++;
              if (mode === 'constructor') throw new Error('Not supported');
              Object.assign(this, input);
            }
          }});
        Object.defineProperty(navigator, 'credentials', {configurable: true, value: mode === 'missing-store' ? {} : {
          store(credential) {
            window.__passwordOffers.push({id: credential.id, password: credential.password,
              formPresent: !!document.querySelector('#auth-form'),
              passwordPresent: !!document.querySelector('#password')?.value});
            if (mode === 'throw') throw new Error('Browser policy');
            if (mode === 'reject') return Promise.reject(new DOMException('Denied', 'NotAllowedError'));
            if (mode === 'pending') return new Promise(() => {});
            return Promise.resolve(credential);
          }
        }});
      }, {mode: scenario.manager || 'success'});
      await page.route('https://nuxusaurora.cn/**', async route => {
        const request = route.request(), url = new URL(request.url());
        if (url.pathname.startsWith('/api/')) {
          const p = url.pathname;
          let body = {};
          if (request.method() !== 'GET') requests.push({path: p, body: request.postDataJSON(), url: request.url()});
          if (p === '/api/v1/auth/login') {
            if (scenario.failure === 'login') return route.fulfill({status: 401, contentType: 'application/json',
              body: JSON.stringify({error: {code: 'INVALID_CREDENTIALS', message: '登录失败'}})});
            authenticated = true;
            body = {ok: true};
          } else if (p === '/api/v1/auth/logout') {
            authenticated = false;
            body = {ok: true};
          } else if (p === '/api/v1/auth/signup') body = {ok: true, delivery: 'queued_if_eligible'};
          else if (p === '/api/v1/session') body = {
            user: authenticated && scenario.failure !== 'session' ? {
              id: 'fixture-user', email, nickname: 'Fixture', role: 'member', emailVerified: true
            } : null,
            csrfToken: 'fixture', capabilities: {configured: true, signup: true, emailDelivery: true}
          };
          return route.fulfill({contentType: 'application/json', body: JSON.stringify(body)});
        }
        assert.equal(request.method(), 'GET', 'No production writes');
        if (!live && url.pathname === '/') return route.fulfill({contentType: 'text/html', body: html});
        if (!live && url.pathname === '/portal/app.js') return route.fulfill({contentType: 'text/javascript', body: app});
        if (!staticCache.has(request.url())) {
          const response = await route.fetch();
          staticCache.set(request.url(), {status: response.status(), headers: response.headers(), body: await response.body()});
        }
        return route.fulfill(staticCache.get(request.url()));
      });
      await page.goto('https://nuxusaurora.cn/');
      await page.locator('#auth-form').waitFor({state: 'visible'});
      assert.equal(await page.locator('#auth-form').getAttribute('method'), 'post');
      assert.equal(await page.locator('#auth-form').getAttribute('action'), '/api/v1/auth/login');
      assert.equal(await page.locator('#email').getAttribute('autocomplete'), 'username');
      assert.equal(await page.locator('#password').getAttribute('autocomplete'), 'current-password');
      if (scenario.action === 'signup') {
        await page.locator('#signup-tab').click();
        assert.equal(await page.locator('#auth-form').getAttribute('action'), '/api/v1/auth/signup');
        assert.equal(await page.locator('#email').getAttribute('autocomplete'), 'email');
        assert.equal(await page.locator('#auth-form input[type=password]').count(), 0);
        await page.locator('#nickname').fill('Fixture');
        await page.locator('#email').fill(email);
        await page.locator('#auth-form button[type=submit]').click();
        await page.getByText('请查看确认邮件，设置密码后完成注册。', {exact: true}).waitFor();
        assert.deepEqual(requests.map(r => r.body), [{email, nickname: 'Fixture'}]);
      } else {
        await page.locator('#email').fill(' ' + email + ' ');
        await page.locator('#password').fill(password);
        if (scenario.name.endsWith('success')) await page.screenshot({path: path.join(evidence, scenario.name + '.png')});
        if (scenario.action === 'guest') {
          await page.locator('#guest-enter').click();
          await page.locator('#dashboard').waitFor({state: 'visible'});
          assert.equal(await page.locator('#password').inputValue(), '');
          assert.deepEqual(requests, []);
        } else {
          // Retain the old DOM node to prove cleanup after replacing the form.
          const oldForm = await page.locator('#auth-form').elementHandle();
          await page.locator('#auth-form button[type=submit]').click();
          if (scenario.failure) {
            await page.locator('#auth-form [data-message]:not([hidden])').waitFor();
            assert.equal(await page.locator('#auth-form button[type=submit]').isEnabled(), true);
          } else {
            await page.locator('#enter-site').waitFor({state: 'visible', timeout: 8000});
            assert.equal(await oldForm.evaluate(form => form.elements.password.value), '');
          }
          assert.deepEqual(requests[0].body, {email, password});
          assert.equal(requests[0].url, 'https://nuxusaurora.cn/api/v1/auth/login');
          const offers = await page.evaluate(() => window.__passwordOffers);
          const offered = !scenario.failure && !['unsupported', 'missing-store', 'constructor'].includes(scenario.manager);
          assert.equal(offers.length, offered ? 1 : 0, scenario.name);
          if (offered) assert.deepEqual(offers[0], {id: email, password, formPresent: true, passwordPresent: true});
          if (scenario.name === 'desktop-success') {
            await page.locator('#logout').click();
            await page.locator('#auth-form').waitFor({state: 'visible'});
            assert.equal(await page.locator('#password').getAttribute('autocomplete'), 'current-password');
            assert.equal(await page.locator('#password').inputValue(), '');
            assert.equal(await page.evaluate(() => window.__passwordOffers.length), 1);
            await page.reload();
            await page.locator('#auth-form').waitFor({state: 'visible'});
            assert.equal(await page.evaluate(() => window.__passwordConstructionCount), 0, 'No silent credential retrieval on reload');
          }
        }
      }
      if (scenario.action || scenario.failure) assert.equal(await page.evaluate(() => window.__passwordOffers.length), 0);
      const storage = await page.evaluate(() => JSON.stringify([Object.entries(localStorage), Object.entries(sessionStorage)]));
      assert.ok(!storage.includes(password) && !storage.includes(email), 'No credentials in web storage');
      assert.ok(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth), 'No horizontal overflow');
      assert.deepEqual(errors, []);
      results.push(scenario.name);
      await page.unrouteAll({behavior: 'wait'});
      await page.close();
    }
    fs.writeFileSync(path.join(evidence, 'results.json'), JSON.stringify({status: 'passed', live, scenarios: results}, null, 2));
    console.log('PASS ' + results.length + ' browser scenarios: ' + results.join(', ') + '. Auth and password manager APIs simulated; native save prompt acceptance not tested.');
  } finally {
    await browser.close();
  }
})().catch(error => {console.error(error); process.exitCode = 1;});
