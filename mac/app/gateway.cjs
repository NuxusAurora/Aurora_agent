'use strict';
const http = require('node:http');
const crypto = require('node:crypto');
const secret = () => crypto.randomBytes(32).toString('base64url');
const validSecret = v => typeof v === 'string' && /^[A-Za-z0-9_-]{43}$/.test(v);
const {readStream}=require('./streaming.cjs');
function endpoint(value) {
  const u = new URL(value);
  if (!(u.protocol === 'https:' || u.protocol === 'http:' && ['127.0.0.1', 'localhost', '[::1]'].includes(u.hostname)) || u.username || u.password || u.search || u.hash) throw Error('服务器需要 HTTPS；本机回环可使用 HTTP。');
  return u.href.replace(/\/+$/, '') + '/';
}
function quotaValid(q) { return q && !q.revoked && Date.parse(q.expires_at) > Date.now() && ['token_limit', 'used_tokens', 'reserved_tokens'].every(k => Number.isSafeInteger(q[k]) && q[k] >= 0) && Array.isArray(q.variants) && q.variants.length > 0 && q.variants.length <= 2 && q.variants.every(v => ['light', 'pro'].includes(v)); }
function loginValid(v) { return v && /^aurora_session_[A-Za-z0-9_-]{43}$/.test(v.access_token) && /^[a-z0-9_.-]{3,32}$/.test(v.username) && Date.parse(v.expires_at) > Date.now() && Date.parse(v.expires_at) <= Date.now() + 31 * 86400000 && quotaValid(v.quota) && Date.parse(v.quota.expires_at) >= Date.parse(v.expires_at); }
function connectionValid(v) { return v && (v.kind==='key' ? /^aurora_key_[A-Za-z0-9_-]{43}$/.test(v.access_token) && quotaValid(v.quota) : loginValid(v)); }
class Gateway {
  constructor(url, token, fetcher = fetch) { this.url = endpoint(url); this.token = token; this.fetch = fetcher; }
  async call(route, data, signal, limit = Infinity, progress) {
    signal=signal?AbortSignal.any([signal,AbortSignal.timeout(360000)]):AbortSignal.timeout(360000);
    signal?.throwIfAborted();
    const response = await this.fetch(new URL(route, this.url), { method: data === undefined ? 'GET' : 'POST', headers: { 'Content-Type': 'application/json', ...(progress?{Accept:'application/x-ndjson'}:{}), ...(this.token ? { Authorization: 'Bearer ' + this.token } : {}) }, ...(data === undefined ? {} : { body: JSON.stringify(data) }), signal, redirect: 'error', credentials: 'omit' });
    if (!response.ok) throw Error(({ 400: '服务器拒绝请求，请确认使用新版独立 Mac 网关。', 401: '登录已失效，请重新登录。', 402: '账号额度不足，请联系管理员调整。', 403: '账号或密码无效，或没有当前档位权限。', 404: '服务器未提供所需接口。', 413: '当前对话超出模型窗口；记录与记忆保留，请开始新对话。', 429: '请求过于频繁，请稍后重试。', 503: 'AI 服务尚未配置或暂时不可用。', 504: 'AI 请求超时，未执行剩余计划。' })[response.status] || '服务器暂时不可用。');
    if (Number(response.headers.get('content-length')) > limit) throw Error('响应过大');
    if (!response.body) { signal?.throwIfAborted(); return null; }
    if(response.headers.get('content-type')?.split(';')[0]==='application/x-ndjson')return readStream(response.body,signal,progress);
    const chunks = []; let length = 0;
    for await (const chunk of response.body) { length += chunk.length; if (length > limit) { await response.body.cancel().catch(() => {}); throw Error('响应过大'); } chunks.push(chunk); }
    signal?.throwIfAborted(); return length ? JSON.parse(Buffer.concat(chunks).toString('utf8')) : null;
  }
  async inspect(signal) { const q = await this.call('v1/token', undefined, signal, 8192); if (!quotaValid(q)) throw Error('无效账号额度'); return q; }
  async logout(signal) { await this.call('v1/logout', {}, signal, 8192).catch(e => { if (!e.message.includes('登录已失效')) throw e; }); }
  async reminder(signal) { const v=await this.call('v1/token-reminder',undefined,signal,8192);if(!quotaValid(v.quota)||!Number.isSafeInteger(v.reminder_threshold)||v.reminder_threshold<0||v.reminder_threshold>1e12)throw Error('无效额度提醒');return v; }
  async verifyPassword(password, signal) { await this.call('v1/recovery/verify-password',{password},signal,8192); }
  async ready(signal) { const health = await this.call('health', undefined, signal, 8192); if (health.platform !== 'macos') throw Error('请连接 Mac 版网关（默认 5285），这个地址不是 Mac 服务。'); }
}
async function browserLogin(url, openBrowser, signal, fetcher = fetch) {
  const gateway = new Gateway(url, null, fetcher), state = secret(), verifier = secret();
  const controller = new AbortController();
  const combined = signal ? AbortSignal.any([signal, controller.signal]) : controller.signal;
  const timer = setTimeout(() => controller.abort(Error('网页登录等待超时')), 300000); timer.unref?.();
  let complete, reject;
  const result = new Promise((resolve, fail) => { complete = resolve; reject = fail; });
  // Attach a handler immediately: cancellation can arrive during Start HTTP or browser launch.
  result.catch(() => {});
  let port, consumed = false;
  const server = http.createServer({ maxHeaderSize: 8192 }, (req, res) => {
    res.setHeader('Content-Type', 'text/plain; charset=utf-8'); res.setHeader('Cache-Control', 'no-store');
    if (req.method !== 'GET' || req.headers.host !== '127.0.0.1:' + port || req.url.length > 2048) { res.writeHead(400).end('Invalid callback'); return; }
    const u = new URL(req.url, 'http://127.0.0.1:' + port);
    const code = u.searchParams.get('code'), incoming = u.searchParams.get('state');
    if (u.pathname !== '/aurora/callback/' || consumed || u.searchParams.getAll('state').length !== 1 || u.searchParams.getAll('code').length !== 1 || !validSecret(incoming) || !validSecret(code) || !crypto.timingSafeEqual(Buffer.from(state), Buffer.from(incoming))) { res.writeHead(400).end('Invalid callback'); return; }
    consumed = true; res.end('已收到授权，请返回 Aurora 查看实际保存结果。'); complete(code);
  });
  const abort = () => reject(combined.reason || Error('已取消登录'));
  combined.addEventListener('abort', abort, { once: true });
  server.on('error', reject);
  try {
    combined.throwIfAborted();
    await new Promise((resolve, fail) => { server.once('error', fail); server.listen(0, '127.0.0.1', resolve); });
    port = server.address().port; combined.throwIfAborted();
    const started = await gateway.call('v1/browser-login/start', { redirect_uri: `http://127.0.0.1:${port}/aurora/callback/`, state, code_challenge: crypto.createHash('sha256').update(verifier).digest('base64url') }, combined, 8192);
    if (!validSecret(started.request_id) || Date.parse(started.expires_at) <= Date.now() || Date.parse(started.expires_at) > Date.now() + 360000) throw Error('无效授权请求');
    await openBrowser(new URL('client/?request=' + started.request_id, gateway.url).href);
    const code = await result; combined.throwIfAborted();
    const login = await gateway.call('v1/browser-login/exchange', { request_id: started.request_id, code, code_verifier: verifier }, combined, 8192);
    if (!loginValid(login)) throw Error('服务器返回了无效登录结果');
    combined.throwIfAborted(); return { ...login, endpoint: gateway.url };
  } finally { clearTimeout(timer); combined.removeEventListener('abort', abort); server.closeAllConnections(); await new Promise(resolve => server.close(() => resolve())); }
}
async function planRequest(gateway, input, tools, conversation, signal, tasks) {
  await gateway.ready(signal); await conversation.begin(input.request);
  const history = [], ids = new Set(); tools.begin();
  try {
    for (;;) {
      signal?.throwIfAborted();
      const reply = await gateway.call('v1/plan', { ...input, ...tools.planningSnapshot?.(), tool_history: history.length ? history : null }, signal, Infinity, tools.progress);
      tools.modelTurnCompleted?.();
      if (!Number.isSafeInteger(reply.used_tokens) || reply.used_tokens < 0 || !reply.plan) throw Error('无效计划或用量');
      if (!reply.tool_calls?.length) {
        if (tasks?.current?.needsObservation || tools.pendingVerification) throw Error('实际操作仍待重新观察或验证，不能报告任务完成');
        return {...reply.plan,task_complete:reply.task_complete ?? true,memory_changes:reply.memory_changes||[]};
      }
      if (reply.tool_calls.length > 4 || reply.plan.reply !== '' || reply.plan.actions.length) throw Error('工具回路或混合计划无效');
      // Validate the whole batch before any operation, including every ID and parameter.
      for (const call of reply.tool_calls) { tools.validate(call); if (ids.has(call.id)) throw Error('重复工具请求，未重放'); ids.add(call.id); }
      const results = [];
      for (const call of reply.tool_calls) {
        signal?.throwIfAborted();tools.progress?.(({
          list_files:'正在查看文件…',read_file:'正在读取文件…',write_file:'正在写入文件…',edit_file:'正在修改文件…',run_shell:'正在执行命令…',fetch_url:'正在读取网页…',view_image:'正在处理图片…',set_wallpaper:'正在设置壁纸…',read_recent_apps:'正在读取最近软件…',pin_recent_apps:'正在更新软件底栏…'
        })[call.name]||(call.name.startsWith('browser_')?'正在操作网页…':'正在执行当前操作…'));await tasks?.before(call,tools.workspace);
        const value = await tools.execute(input.request, call, signal);results.push(value);await tasks?.after(value,tools.pendingVerification||'');
        if (!value.success) throw Error(value.output + '\n剩余操作未执行；已完成的系统效果可能保留。');
      }
      history.push({ calls: reply.tool_calls, results, ...(reply.provider_continuation?{provider_continuation:reply.provider_continuation}:{}) });
    }
  } finally { tools.end(); }
}
module.exports = { Gateway, endpoint, browserLogin, planRequest, validSecret, loginValid, connectionValid, quotaValid };
