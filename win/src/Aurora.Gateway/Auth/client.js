"use strict";
import {aggregateUsage, drawUsageChart, drawModelLegend} from "./charts.mjs";
import {usageSource, csvCell} from "./usage-source.mjs";
const $ = id => document.getElementById(id), nf = new Intl.NumberFormat("zh-CN");
const request = new URLSearchParams(location.search).get("request");
const validRequest = request !== null && /^[A-Za-z0-9_-]{43}$/.test(request);
const loginPage = validRequest ? "/auth/desktop?request=" + encodeURIComponent(request) : "/auth/login";
const pageNames = {usage:"用量信息", keys:"API keys", recharge:"充值", bills:"账单", help:"帮助"};
let csrf = "", loading = false, connecting = false, usageLoading = false, events = null, asOf = null, selected = [], grouping = "model";
let charts = [];
let keysLoading = false, keyMutation = false, pendingRevoke = null;
let reminderSaving = false, reminderDirty = false;
$("reminder-value").addEventListener("input", () => { reminderDirty = true; $("reminder-status").textContent = ""; });
$("reminder-form").addEventListener("submit", async event => {
 event.preventDefault(); if (reminderSaving || !csrf) return;
 const threshold = Number($("reminder-value").value);
 if (!$("reminder-form").reportValidity() || !Number.isSafeInteger(threshold)) return;
 reminderSaving = true; $("reminder-save").disabled = $("reminder-value").disabled = true;
 $("reminder-status").textContent = "正在保存…";
 try {
  const quota = await api("reminder", "PUT", {reminder_threshold:threshold});
  $("reminder-value").value = quota.reminder_threshold; reminderDirty = false;
  $("reminder-status").textContent = threshold === 0 ? "提醒已关闭" : "已保存";
 } catch (error) { $("reminder-status").textContent = errorText(error); }
 finally { reminderSaving = false; $("reminder-save").disabled = $("reminder-value").disabled = !csrf; }
});
function clearKeySecret() { $("key-secret").value = ""; $("key-result").hidden = true; $("key-copy").textContent = "复制"; }
function destroyCharts() { for (const chart of charts) chart.destroy(); charts = []; }
const requests = new Set();
function notice(message, error = false) {
 $("status").textContent = message; $("status").className = error ? "status error" : "status"; $("status").hidden = !message;
}
function errorText(error) {
 return error.name === "AbortError" ? "连接超时，请重试。" : error instanceof TypeError ? "无法连接服务器，请检查网络后重试。" : error.message;
}
async function api(path, method = "GET", body) {
 const abort = new AbortController(), timer = setTimeout(() => abort.abort(), 15000); requests.add(abort);
 try {
  const response = await fetch("/client/" + path, {method, credentials:"same-origin", cache:"no-store", signal:abort.signal,
   headers:method === "GET" ? {} : {"X-CSRF-Token":csrf, "Content-Type":"application/json"}, body:body === undefined ? undefined : JSON.stringify(body)});
  if (response.status === 401) { location.replace(loginPage); throw new Error("请重新登录。"); }
  if (response.status === 204) return;
  const value = await response.json(); if (!response.ok) throw new Error(value.message || "请求失败，请重试。"); return value;
 } finally { clearTimeout(timer); requests.delete(abort); }
}
function showPage(name, focus = true) {
 clearKeySecret(); $("key-form").hidden = true; $("key-name").value = "";
 for (const chart of charts) chart.hide();
 if (!Object.hasOwn(pageNames, name)) name = "usage";
 for (const page of Object.keys(pageNames)) $("page-" + page).hidden = page !== name;
 document.querySelectorAll("[data-page]").forEach(button => {
  const active = button.dataset.page === name; button.classList.toggle("selected", active);
  if (active) button.setAttribute("aria-current", "page"); else button.removeAttribute("aria-current");
 });
 $("help-button").classList.toggle("selected", name === "help");
 if (name === "help") $("help-button").setAttribute("aria-current", "page"); else $("help-button").removeAttribute("aria-current");
 document.title = "Aurora · " + pageNames[name];
 history.replaceState(null, "", location.pathname + location.search + "#" + name);
 if (focus) $(name + "-title").focus();
 if (name === "usage" && events !== null) renderUsage();
 if (name === "keys" && csrf) loadKeys();
}
document.querySelectorAll("[data-page],[data-go]").forEach(button => button.addEventListener("click", () => showPage(button.dataset.page || button.dataset.go)));
$("help-button").addEventListener("click", () => showPage("help"));
window.addEventListener("hashchange", () => showPage(location.hash.slice(1), false));
function revealConnection() {
 $("desktop-banner").hidden = false;
 if (!validRequest) { $("desktop-help").hidden = false; $("connect").setAttribute("aria-expanded", "true"); }
 $("desktop-banner").scrollIntoView({block:"start"}); $("connect").focus();
}
$("help-connect").addEventListener("click", revealConnection);
if (request !== null) $("desktop-banner").hidden = false;
if (validRequest) {
 $("connect").textContent = "使用此账号连接 Aurora"; $("connect").disabled = true;
 $("connect").removeAttribute("aria-expanded"); $("connect").removeAttribute("aria-controls");
}
async function load() {
 if (loading || connecting || usageLoading) return;
 loading = true; $("connect").disabled = $("refresh").disabled = $("retry").disabled = $("logout").disabled = true;
 try {
  const profile = await api("session"), q = profile.quota; csrf = profile.csrf;
  if (!reminderDirty && !reminderSaving) $("reminder-value").value = profile.reminder_threshold ?? 10000;
  if (!reminderSaving) $("reminder-save").disabled = $("reminder-value").disabled = false;
  $("username").textContent = profile.username; $("username").title = profile.username; $("avatar").textContent = profile.username[0].toUpperCase();
  $("recharge-username").textContent = profile.username;
  const remaining = Math.max(0, q.token_limit - q.used_tokens - q.reserved_tokens);
  $("remaining").textContent = $("recharge-remaining").textContent = nf.format(remaining);
  for (const [id, value] of [["limit", q.token_limit], ["used", q.used_tokens], ["reserved", q.reserved_tokens]]) $(id).textContent = nf.format(value);
  $("variants").textContent = q.variants.map(v => v === "light" ? "Aurora-light" : "Aurora-pro").join("、");
  $("expiry").textContent = new Date(q.expires_at).toLocaleDateString("zh-CN");
  $("quota-note").textContent = remaining === 0 ? "额度不足" : "";
  $("account").hidden = false; $("retry").hidden = true; notice("");
  $("updated").textContent = "更新于 " + new Date().toLocaleTimeString("zh-CN");
  await loadUsage();
  if (!$("page-keys").hidden) await loadKeys();
  $("key-create").disabled = false;
  if (request !== null && !validRequest) notice("连接入口无效，请在 Aurora 中重新点击「登录」。", true);
 } catch (error) { notice(errorText(error), true); $("retry").hidden = false; }
 finally {
  loading = false; $("refresh").disabled = $("retry").disabled = false;
  $("logout").disabled = !csrf; $("connect").disabled = !csrf || (request !== null && !validRequest);
 }
}
async function loadUsage() {
 if (usageLoading || connecting) return; usageLoading = true;
 $("export").disabled = $("usage-retry").disabled = true;
 $("history-note").textContent = "正在读取用量记录…"; $("history-note").className = "history-note";
 try {
  const result = await api("usage"); events = result.events; asOf = new Date(result.as_of);
  $("usage-retry").hidden = true; renderUsage();
 } catch (error) {
  // Never let an old chart appear to be a fresh or empty successful response.
  events = null; clearUsage(); $("history-note").textContent = errorText(error); $("history-note").className = "history-note error"; $("usage-retry").hidden = false;
 } finally { usageLoading = false; $("usage-retry").disabled = false; $("export").disabled = events === null || selected.length === 0; }
}
function clearUsage() {
 selected = []; $("export").disabled = true;
 for (const id of ["period-tokens", "period-count", "period-input", "period-output"]) $(id).textContent = "—";
 destroyCharts();
 for (const id of ["token-chart", "request-chart", "io-chart", "model-legend"]) $(id).replaceChildren();
 $("chart-total").textContent = "—";
}
function localDay(value) { const d = new Date(value); return d.getFullYear() + "-" + (d.getMonth() + 1) + "-" + d.getDate(); }
function variantName(value) { return value === "light" ? "Aurora-light" : value === "pro" ? "Aurora-pro" : "未确认档位"; }
const outcomeNames = {success:"成功", cancelled:"已取消", canceled:"已取消", interrupted:"已中断", error:"失败", failed:"失败", invalid_plan:"计划无效", upstream_error:"请求失败", timeout:"超时"};
function renderUsage() {
 if (events === null) return;
 const days = Number($("period").value), variant = $("variant").value;
 const end = new Date(asOf); end.setHours(23, 59, 59, 999);
 const start = new Date(end); start.setDate(start.getDate() - days + 1); start.setHours(0, 0, 0, 0);
 selected = events.filter(e => new Date(e.at) >= start && new Date(e.at) <= end && (variant === "all" || e.variant === variant));
 const sum = field => selected.reduce((total, e) => total + (e[field] ?? 0), 0);
 $("period-tokens").textContent = nf.format(sum("charged_tokens")); $("period-count").textContent = nf.format(selected.length);
 const unknownInput = selected.some(e => e.input_tokens === null), unknownOutput = selected.some(e => e.output_tokens === null);
 $("period-input").textContent = nf.format(sum("input_tokens")) + (unknownInput ? "+" : "");
 $("period-output").textContent = nf.format(sum("output_tokens")) + (unknownOutput ? "+" : "");
 $("history-note").textContent = "最近 500 条记录 · 本地时区" + ((unknownInput || unknownOutput) ? " · 输入 / 输出含未确认用量" : "");
 $("history-note").className = "history-note";
 const display = records => grouping === "key" ? records.map(event => ({...event, model:usageSource(event)})) : records;
 const data = aggregateUsage(display(selected), start, days, display(events).map(event => event.model));
 destroyCharts(); $("chart-total").textContent = nf.format(sum("charged_tokens"));
 $("group-model").setAttribute("aria-pressed", String(grouping === "model"));
 $("group-key").setAttribute("aria-pressed", String(grouping === "key"));
 $("model-legend").hidden = false;
 charts.push(drawUsageChart($("token-chart"), data, "charge"));
 drawModelLegend($("model-legend"), data.series.filter(item => data.buckets.some(bucket => bucket.models.has(item.name))));
 charts.push(drawUsageChart($("request-chart"), data, "requests"), drawUsageChart($("io-chart"), data, "io"));
 $("export").disabled = selected.length === 0 || usageLoading;
}
for (const [id, mode] of [["group-model", "model"], ["group-key", "key"]]) {
 $(id).addEventListener("click", () => { grouping = mode; renderUsage(); });
}
$("period").addEventListener("change", renderUsage); $("variant").addEventListener("change", renderUsage);
$("refresh").addEventListener("click", load); $("retry").addEventListener("click", load); $("usage-retry").addEventListener("click", loadUsage);
$("export").addEventListener("click", () => {
 if (!selected.length || usageLoading) return;
 const rows = [["请求时间", "使用方式", "档位", "状态", "输入Token", "输出Token", "已扣Token", "估算"]];
 for (const e of selected) rows.push([new Date(e.at).toLocaleString("zh-CN", {hour12:false}), usageSource(e), variantName(e.variant), outcomeNames[e.outcome] || "其他结果", e.input_tokens ?? "未确认", e.output_tokens ?? "未确认", e.charged_tokens, e.estimated ? "是" : "否"]);
 const url = URL.createObjectURL(new Blob(["\uFEFF" + rows.map(row => row.map(csvCell).join(",")).join("\r\n")], {type:"text/csv;charset=utf-8"}));
 const link = document.createElement("a"); link.href = url; link.download = "Aurora-用量.csv"; link.click(); URL.revokeObjectURL(url);
});
$("logout").addEventListener("click", async () => {
 if ($("logout").disabled || loading || connecting) return; $("logout").disabled = true;
 try { clearKeySecret(); await api("logout", "POST"); csrf = ""; location.replace(loginPage); }
 catch (error) { notice(errorText(error), true); $("logout").disabled = false; }
});
$("connect").addEventListener("click", async () => {
 if ($("connect").disabled) return;
 if (!validRequest) { const expanded = $("connect").getAttribute("aria-expanded") !== "true"; $("connect").setAttribute("aria-expanded", String(expanded)); $("desktop-help").hidden = !expanded; return; }
 if (loading || usageLoading) return; connecting = true; $("connect").disabled = $("refresh").disabled = $("logout").disabled = true; notice("正在连接 Aurora…");
 try {
  const result = await api("desktop", "POST", {request_id:request}), target = new URL(result.redirect_uri);
  if (target.protocol !== "http:" || target.hostname !== "127.0.0.1" || target.pathname !== "/aurora/callback/" || !target.port) throw new Error("登录返回地址无效，请在 Aurora 中重新点击「登录」。");
  location.replace(target.href);
 } catch (error) { connecting = false; notice(errorText(error), true); $("connect").disabled = $("refresh").disabled = $("logout").disabled = false; }
});
const resize = new ResizeObserver(() => { if (!$("page-usage").hidden && events !== null) renderUsage(); }); resize.observe($("token-chart"));
function keyBusy() {
 $("key-create").disabled = $("keys-refresh").disabled = $("key-submit").disabled = $("key-name").disabled = $("key-cancel").disabled = keysLoading || keyMutation || !csrf;
 for (const button of $("key-rows").querySelectorAll("button")) button.disabled = keyMutation || keysLoading;
}
async function loadKeys() {
 if (keysLoading || keyMutation || !csrf) return;
 keysLoading = true; keyBusy(); $("keys-status").textContent = "正在读取 API keys…";
 try {
  const keys = await api("keys"); $("key-rows").replaceChildren();
  for (const key of keys) {
   const row = document.createElement("tr");
   const date = value => value ? new Date(value).toLocaleString("zh-CN", {hour12:false}) : "—";
   for (const [index, value] of [key.name, key.id.slice(0, 12) + "…", key.masked_key, date(key.created_at), date(key.last_used_at), key.revoked ? "已失效" : "可用"].entries()) {
    const cell = document.createElement("td"); cell.textContent = value; if (index === 1) cell.title = key.id; row.append(cell);
   }
   const action = document.createElement("td"), button = document.createElement("button");
   button.className = "small-link"; button.textContent = "撤销"; button.setAttribute("aria-label", "撤销 " + key.name);
   button.addEventListener("click", () => {
    if (keyMutation || keysLoading) return;
    pendingRevoke = key.id; $("key-revoke-name").textContent = key.name; $("key-revoke-dialog").returnValue = "cancel"; $("key-revoke-dialog").showModal();
   });
   if (!key.revoked) action.append(button); else action.textContent = "—";
   row.append(action); $("key-rows").append(row);
  }
  $("keys-empty").hidden = keys.length !== 0; $("keys-status").textContent = "";
 } catch (error) {
  $("key-rows").replaceChildren(); $("keys-empty").hidden = true; $("keys-status").textContent = errorText(error);
 } finally { keysLoading = false; keyBusy(); }
}
$("keys-refresh").addEventListener("click", loadKeys);
$("key-create").addEventListener("click", () => { clearKeySecret(); $("key-form").hidden = false; $("key-name").focus(); });
$("key-cancel").addEventListener("click", () => { $("key-form").hidden = true; $("key-name").value = ""; $("key-create").focus(); });
$("key-close").addEventListener("click", () => { clearKeySecret(); $("key-create").focus(); });
$("key-copy").addEventListener("click", async () => {
 if (!$("key-secret").value) return;
 try { await navigator.clipboard.writeText($("key-secret").value); $("key-copy").textContent = "已复制"; }
 catch { $("key-secret").focus(); $("key-secret").select(); $("keys-status").textContent = "请选择并复制 API key。"; }
});
$("key-form").addEventListener("submit", async event => {
 event.preventDefault(); if (keyMutation || keysLoading || !csrf) return;
 const name = $("key-name").value.trim(); if (!name) { $("key-name").focus(); return; }
 keyMutation = true; keyBusy(); clearKeySecret(); $("keys-status").textContent = "正在创建…";
 try {
  const result = await api("keys", "POST", {name});
  $("key-form").hidden = true; $("key-name").value = "";
  if (!$("page-keys").hidden) { $("key-secret").value = result.key; $("key-result").hidden = false; $("key-secret").focus(); }
 } catch (error) { $("keys-status").textContent = errorText(error); keyMutation = false; keyBusy(); return; }
 keyMutation = false; await loadKeys(); keyBusy();
});
$("key-revoke-dialog").addEventListener("close", async () => {
 const id = pendingRevoke; pendingRevoke = null;
 if (!id || $("key-revoke-dialog").returnValue !== "revoke" || keyMutation || keysLoading) return;
 keyMutation = true; keyBusy(); clearKeySecret(); $("keys-status").textContent = "正在撤销…";
 try { await api("keys/" + encodeURIComponent(id), "DELETE"); }
 catch (error) { $("keys-status").textContent = errorText(error); keyMutation = false; keyBusy(); return; }
 keyMutation = false; await loadKeys(); keyBusy();
});
window.addEventListener("pagehide", () => { clearKeySecret(); $("key-name").value = ""; resize.disconnect(); destroyCharts(); for (const abort of requests) abort.abort(); });
window.addEventListener("pageshow", event => { if (event.persisted) { resize.observe($("token-chart")); load(); } });
showPage(location.hash.slice(1), false); load();
