'use strict';

const test = require('node:test');
const assert = require('node:assert/strict');
const { artifactNames, createDmg } = require('../scripts/dmg.cjs');

test('DMG artifact names are architecture-specific and stable', () => {
  assert.deepEqual(artifactNames('1.1.0', 'arm64'), {
    zip: 'Aurora-mac-arm64.zip',
    dmg: 'Aurora-mac-arm64.dmg',
    volume: 'Aurora 1.1.0',
  });
  assert.throws(() => artifactNames('1.1', 'arm64'), /Invalid package version/);
  assert.throws(() => artifactNames('1.1.0', 'universal'), /Unsupported architecture/);
});

test('DMG creation refuses non-macOS hosts before changing artifacts', async () => {
  if (process.platform === 'darwin') return;
  await assert.rejects(
    createDmg({ root: __dirname, output: __dirname, arch: 'arm64' }),
    /must run on macOS/,
  );
});
