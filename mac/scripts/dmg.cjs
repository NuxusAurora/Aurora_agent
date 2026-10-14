'use strict';

const { spawnSync } = require('node:child_process');
const crypto = require('node:crypto');
const fsp = require('node:fs/promises');
const os = require('node:os');
const path = require('node:path');

function artifactNames(version, arch) {
  if (!/^\d+\.\d+\.\d+$/.test(version)) throw new Error('Invalid package version');
  if (!['arm64', 'x64'].includes(arch)) throw new Error('Unsupported architecture');
  return {
    zip: `Aurora-mac-${arch}.zip`,
    dmg: `Aurora-mac-${arch}.dmg`,
    volume: `Aurora ${version}`,
  };
}

function run(command, args) {
  const result = spawnSync(command, args, { stdio: 'inherit' });
  if (result.status !== 0) throw new Error(`${path.basename(command)} failed`);
}

async function createDmg({ root, output, arch }) {
  if (process.platform !== 'darwin') throw new Error('DMG packaging must run on macOS');
  const version = require(path.join(root, 'package.json')).version;
  const names = artifactNames(version, arch);
  const zip = path.join(output, names.zip);
  const dmg = path.join(output, names.dmg);
  await fsp.access(zip);
  const stage = await fsp.mkdtemp(path.join(os.tmpdir(), 'aurora-dmg-'));
  try {
    run('/usr/bin/ditto', ['-x', '-k', zip, stage]);
    const app = path.join(stage, 'Aurora.app');
    await fsp.access(path.join(app, 'Contents', 'Info.plist'));
    run('/usr/bin/codesign', ['--force', '--deep', '--sign', '-', app]);
    run('/usr/bin/codesign', ['--verify', '--deep', '--strict', app]);
    await fsp.rm(path.join(stage, '安装 Aurora.command'), { force: true });
    await fsp.rm(path.join(stage, '使用说明.txt'), { force: true });
    await fsp.symlink('/Applications', path.join(stage, 'Applications'));
    await fsp.rm(dmg, { force: true });
    run('/usr/bin/hdiutil', ['create', '-volname', names.volume, '-srcfolder', stage, '-ov', '-format', 'UDZO', dmg]);
    run('/usr/bin/hdiutil', ['verify', dmg]);
    const digest = crypto.createHash('sha256').update(await fsp.readFile(dmg)).digest('hex');
    await fsp.writeFile(`${dmg}.sha256`, `${digest}  ${names.dmg}\n`);
    return { file: dmg, bytes: (await fsp.stat(dmg)).size, sha256: digest, architecture: arch, dmgVerified: true, signingIdentity: 'ad-hoc' };
  } finally {
    await fsp.rm(stage, { recursive: true, force: true });
  }
}

async function main() {
  const root = path.join(__dirname, '..');
  const output = process.env.AURORA_PACKAGE_OUTPUT || path.join(root, 'artifacts', require('../package.json').version);
  const architectures = (process.env.AURORA_PACKAGE_ARCH || os.arch()).split(',');
  const results = [];
  for (const arch of architectures) results.push(await createDmg({ root, output, arch }));
  for (const result of results) console.log(JSON.stringify(result));
}

module.exports = { artifactNames, createDmg };

if (require.main === module) main().catch((error) => {
  console.error(error.message);
  process.exitCode = 1;
});
