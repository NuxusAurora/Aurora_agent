const assert = require('node:assert/strict');
const { spawnSync } = require('node:child_process');

(async () => {
  const base = 'https://nuxusaurora.cn';
  const page = await fetch(base, { signal: AbortSignal.timeout(15000) });
  assert.equal(page.status, 200);
  const html = await page.text();
  const entry = html.match(/src="(\/portal\/app\.js\?[^\"]+)"/);
  assert.ok(entry, 'Versioned app entry exists');
  assert.ok(entry[1].includes('no-foldcastle-launch1'));
  const response = await fetch(new URL(entry[1], base), { signal: AbortSignal.timeout(15000) });
  assert.equal(response.status, 200);
  const app = await response.text();
  const syntax = spawnSync(process.execPath, ['--input-type=module', '--check'], { input: app, encoding: 'utf8' });
  assert.equal(syntax.status, 0, syntax.stderr);
  assert.ok(!app.includes('https://slapjam-play.jacky2007a.chatgpt.site/rts.html'));
  assert.ok(!app.includes('${GAME}'));
  const card = app.match(/<article[^>]+id="project-slapjam"[\s\S]*?<\/article>/)?.[0];
  assert.ok(card, 'Fold-Castle card remains');
  assert.ok(card.includes('<h3 id="project-slapjam-title"'));
  assert.ok(card.includes("video('slapjam', 'Fold-Castle'"), 'Existing video remains');
  assert.ok(!card.includes('<a '), 'No game launch link in card');
  assert.ok(!card.includes('showcase-project-actions'), 'No empty actions wrapper');
  assert.ok(!card.includes('showcase-project-note'), 'No obsolete access note');
  console.log('PASS: public homepage/module HTTP 200, module syntax, launch removed, card/video retained.');
})().catch(error => { console.error(error); process.exitCode = 1; });
