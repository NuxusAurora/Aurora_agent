'use strict';
const crypto = require('node:crypto');
const safeText = text => typeof text === 'string' && !!text.trim() && !/```|<\/?[a-z][^>]*>|(?:^|\n)\s*(?:using\s+\w+\s*;|import\s|def\s|function\s|class\s|const\s|let\s|var\s|public\s|SELECT\s)|\b(?:print|console\.log)\s*\(|[{};]|(?:password|passwd|api[_ -]?key|secret|bearer|密码|密钥|凭据)\s*(?:[:=：]|是|为)|(?:sk-|aurora_)[A-Za-z0-9_-]{12,}/i.test(text);
const valid = entries => Array.isArray(entries) && new Set(entries.map(e => e.id)).size === entries.length && entries.every(e => /^[a-f0-9]{32}$/.test(e.id) && ['instruction','preference'].includes(e.kind) && safeText(e.text));
function format(entries) {
  if (!valid(entries)) throw Error('记忆条目无效');
  return '# Aurora 长期记忆\n' + entries.map(e => `\n## ${e.kind === 'instruction' ? '指令' : '喜好'} · ${e.id}\n<!-- updated-at: ${e.updated_at} -->\n\n${e.text.split('\n').map(line => '> '+line).join('\n')}\n`).join('');
}
function parse(markdown) {
  if (!markdown.trim()) return [];
  const lines = markdown.replace(/\r\n/g,'\n').split('\n');
  if (lines.shift().trim() !== '# Aurora 长期记忆') throw Error('记忆文件标题无效');
  const entries = []; let current, body = [];
  function finish() {
    const text = body.join('\n').replace(/^\n+|\n+$/g,''); body = [];
    if (!current) { if(text) throw Error('记忆需要指令或喜好标题'); return; }
    current.text = text.split('\n').every(l=>l.startsWith('> ')) ? text.split('\n').map(l=>l.slice(2)).join('\n') : text;
    current.id ||= crypto.createHash('sha256').update(current.kind+'\0'+current.text).digest('hex').slice(0,32);
    entries.push(current);
  }
  for (const line of lines) {
    if (line.startsWith('## ')) {
      finish(); const m = /^## (指令|喜好)(?: · ([a-f0-9]{32}))?\s*$/i.exec(line);
      if (!m) throw Error('记忆标题无效');
      current = {kind:m[1]==='指令'?'instruction':'preference',id:m[2]?.toLowerCase(),updated_at:new Date(0).toISOString()};
    } else if (line.startsWith('<!-- updated-at:') && current && !body.join('').trim()) {
      const m = /^<!-- updated-at: (.+) -->$/.exec(line);
      if (!m || !Number.isFinite(Date.parse(m[1]))) throw Error('记忆时间无效');
      current.updated_at = m[1];
    } else body.push(line);
  }
  finish(); if (!valid(entries)) throw Error('记忆不能包含代码、凭据、空条目或重复身份'); return entries;
}
class Memory {
  constructor(store) { this.store = store; }
  async snapshot() { return parse(await this.store.text('memory.md','# Aurora 长期记忆\n')); }
  async soul() {
    const fallback = '# Aurora 人格设定\n\n你叫Aurora，是用户的macOS桌面助手，默认称呼用户“指挥官”。\n默认中文，自然、温和、直接；简洁、结果在先，不追加能力介绍或任务建议。用户当前要求优先。\n';
    const value = await this.store.text('soul.md',null,v=>!v.includes('\0'));
    if (value !== null) return value;
    await this.store.writeText('soul.md',fallback); return fallback;
  }
  async apply(request, changes) {
    if (!changes?.length) return;
    const entries = await this.snapshot(), seen = new Set();
    for (const c of changes) {
      if (!c || !['upsert','delete'].includes(c.operation) || !['instruction','preference'].includes(c.kind) || !safeText(c.text) || !request.includes(c.text) || c.id != null && (!entries.some(e=>e.id===c.id) || seen.has(c.id))) throw Error('记忆候选必须引用本句用户原话，不能含代码、凭据或未知身份');
      if (c.id) seen.add(c.id);
      if (c.operation==='upsert' && c.kind==='instruction' && !/记住|记下|长期|以后|每次|总是|永远|remember|always|from now on/i.test(request)) throw Error('长期指令需要明确要求');
      if (c.operation==='delete' && (!c.id || !/忘记|删除.*记忆|不.*记住|forget|remove.*memory|delete.*memory/i.test(c.text))) throw Error('删除记忆需要明确遗忘要求');
    }
    const next = structuredClone(entries);
    for (const c of changes) {
      const index = next.findIndex(e=>e.id===c.id);
      if (c.operation==='delete') { next.splice(index,1); continue; }
      if (next.some(e=>e.kind===c.kind && e.text===c.text && e.id!==c.id)) { if(index>=0) next.splice(index,1); continue; }
      const e = {id:c.id||crypto.randomUUID().replaceAll('-',''),kind:c.kind,text:c.text,updated_at:new Date().toISOString()};
      if(index<0) next.push(e); else next[index]=e;
    }
    await this.store.writeText('memory.md',format(next));
  }
}
module.exports = {Memory,parse,format,safeText};
