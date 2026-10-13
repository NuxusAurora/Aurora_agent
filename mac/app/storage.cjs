'use strict';
const fs = require('node:fs/promises');
const path = require('node:path');
const crypto = require('node:crypto');

class Store {
  constructor(root, cipher) { this.root = root; this.cipher = cipher; this.damaged = new Set(); }
  file(name) { if (!/^[a-z-]+\.json$/.test(name)) throw Error('Invalid store name'); return path.join(this.root, name); }
  async read(name, fallback, validate = () => true) {
    const file = this.file(name);
    let missing = false;
    try { const value = JSON.parse(await fs.readFile(file, 'utf8')); if (!validate(value)) throw Error('Invalid data'); return value; }
    catch (error) { missing = error.code === 'ENOENT'; if (!missing) {
      try { const backup = JSON.parse(await fs.readFile(file + '.bak', 'utf8')); if (!validate(backup)) throw Error(); this.damaged.add(name); this.warning = '数据文件损坏，已读取备份；原文件保留。'; return backup; }
      catch { throw Error('本地数据损坏，原文件已保留：' + name); }
    } }
    return structuredClone(fallback);
  }
  async write(name, value) {
    await fs.mkdir(this.root, { recursive: true, mode: 0o700 });
    const file = this.file(name), temp = file + '.' + crypto.randomUUID() + '.tmp';
    let handle;
    try {
      handle = await fs.open(temp, 'wx', 0o600); await handle.writeFile(JSON.stringify(value)); await handle.sync(); await handle.close(); handle = null;
      // Backup is written atomically as well; the previous valid version stays usable on failures.
      try { const previous = await fs.readFile(file); if (this.damaged.has(name)) { await fs.writeFile(file + '.corrupt', previous, { flag: 'wx', mode: 0o600 }).catch(e => { if(e.code!=='EEXIST')throw e; }); } else { const bt = temp + '.bak'; await fs.writeFile(bt, previous, { mode: 0o600 }); await fs.rename(bt, file + '.bak'); } }
      catch (error) { if (error.code !== 'ENOENT') throw error; }
      await fs.rename(temp, file); this.damaged.delete(name);
    } finally { if (handle) await handle.close(); await fs.rm(temp, { force: true }); await fs.rm(temp + '.bak', { force: true }); }
  }
  async credentials() {
    const data = await this.read('connection.json', null, v => v === null || v.version === 1 && typeof v.encrypted === 'string');
    if (!data) return null;
    if (!this.cipher?.isEncryptionAvailable()) throw Error('钥匙串不可用，无法读取账号。');
    return JSON.parse(this.cipher.decryptString(Buffer.from(data.encrypted, 'base64')));
  }
  async saveCredentials(value) {
    if (!this.cipher?.isEncryptionAvailable()) throw Error('钥匙串不可用，账号未保存。');
    await this.write('connection.json', { version: 1, encrypted: this.cipher.encryptString(JSON.stringify(value)).toString('base64') });
  }
  async forgetCredentials() { for (const suffix of ['', '.bak']) await fs.rm(this.file('connection.json') + suffix, { force: true }); }
}
class Conversation {
  constructor(store) { this.store = store; this.turns = []; }
  async load() {
    this.turns = await this.store.read('planner-context.json', [], v => Array.isArray(v) && v.length <= 12 && v.every(t => typeof t.request === 'string' && typeof t.outcome === 'string'));
    this.turns = this.turns.map(t => t.pending ? { ...t, pending: false, outcome: '上次请求被中断，实际结果未确认；不得重放。' } : t);
  }
  describe() { return JSON.stringify(this.turns).slice(-32768); }
  async begin(request) { this.turns.push({ request, outcome: '结果未确认', pending: true }); await this.save(); }
  async finish(outcome) { if (this.turns.at(-1)?.pending) { Object.assign(this.turns.at(-1), { outcome: outcome.slice(0, 8000), pending: false }); await this.save(); } }
  async save() { this.turns = this.turns.slice(-12).map(t => ({ ...t, request: t.request.slice(0, 4000), outcome: t.outcome.slice(0, 8000) })); while (JSON.stringify(this.turns).length > 32768) this.turns.shift(); await this.store.write('planner-context.json', this.turns); }
}
module.exports = { Store, Conversation };
