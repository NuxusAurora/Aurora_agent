"use strict";
const $ = id => document.getElementById(id), nf = new Intl.NumberFormat("zh-CN");
const request = new URLSearchParams(location.search).get("request");
const validRequest = request !== null && /^[A-Za-z0-9_-]{43}$/.test(request);
const loginPage = validRequest ? "/auth/desktop?request=" + encodeURIComponent(request) : "/auth/login";
const pageNames = {usage:"用量信息", keys:"API keys", recharge:"充值", bills:"账单", help:"帮助"};
let csrf = "", loading = false, connecting = false, usageLoading = false, events = null, asOf = null, selected = [];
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
}
document.querySelectorAll("[data-page],[data-go]").forEach(button => button.addEventListener("click", () => showPage(button.dataset.page || button.dataset.go)));
$("help-button").addEventListener("click", () => showPage("help"));
window.addEventListener("hashchange", () => showPage(location.hash.slice(1), false));
function revealConnection() {
 $("desktop-banner").hidden = false;
 if (!validRequest) { $("desktop-help").hidden = false; $("connect").setAttribute("aria-expanded", "true"); }
 $("desktop-banner").scrollIntoView({block:"start"}); $("connect").focus();
}
$("keys-connect").addEventListener("click", revealConnection); $("help-connect").addEventListener("click", revealConnection);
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
  if (request !== null && !validRequest) notice("连接入口无效，请在 Aurora 中重新点击「账号」。", true);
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
 for (const id of ["token-chart", "request-chart", "io-chart", "usage-rows"]) $(id).replaceChildren();
 $("records-empty").hidden = $("chart-empty").hidden = true; $("record-count").textContent = "";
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
 const buckets = [], byDay = new Map();
 for (let i = 0; i < days; i++) { const date = new Date(start); date.setDate(start.getDate() + i); const bucket = {date, light:0, pro:0, other:0, count:0, input:0, output:0}; buckets.push(bucket); byDay.set(localDay(date), bucket); }
 for (const e of selected) { const b = byDay.get(localDay(e.at)); if (!b) continue; b[e.variant === "light" || e.variant === "pro" ? e.variant : "other"] += e.charged_tokens; b.count++; b.input += e.input_tokens ?? 0; b.output += e.output_tokens ?? 0; }
 drawChart("token-chart", buckets, ["light", "pro", "other"]); drawChart("request-chart", buckets, ["count"], true); drawChart("io-chart", buckets, ["input", "output"]);
 $("chart-empty").hidden = selected.length !== 0; $("records-empty").hidden = selected.length !== 0;
 $("record-count").textContent = nf.format(selected.length) + " 条"; $("usage-rows").replaceChildren();
 for (const e of selected) {
  const row = document.createElement("tr");
  const values = [new Date(e.at).toLocaleString("zh-CN", {hour12:false}), variantName(e.variant), outcomeNames[e.outcome] || "其他结果", e.input_tokens === null ? "未确认" : nf.format(e.input_tokens), e.output_tokens === null ? "未确认" : nf.format(e.output_tokens), nf.format(e.charged_tokens)];
  for (let i = 0; i < values.length; i++) {
   const cell = document.createElement("td");
   if (i === 2) { const state = document.createElement("span"); state.className = "row-status" + (e.outcome === "success" ? "" : " failure"); state.textContent = values[i]; cell.append(state); }
   else cell.textContent = values[i];
   if (i === 5 && e.estimated) { const label = document.createElement("span"); label.className = "estimate"; label.textContent = "估算"; cell.append(label); }
   row.append(cell);
  }
  $("usage-rows").append(row);
 }
 $("export").disabled = selected.length === 0 || usageLoading;
}
function svgNode(name, attrs = {}, text) {
 const node = document.createElementNS("http://www.w3.org/2000/svg", name);
 for (const [key, value] of Object.entries(attrs)) node.setAttribute(key, String(value));
 if (text !== undefined) node.textContent = text; return node;
}
function drawChart(id, buckets, fields, line = false) {
 const host = $(id), width = Math.max(270, host.clientWidth), height = host.clientHeight || 252;
 const left = 48, right = width - 10, top = 16, bottom = height - 32, plotWidth = right - left;
 const rawMax = Math.max(1, ...buckets.map(b => fields.reduce((total, field) => total + b[field], 0)));
 const power = Math.pow(10, Math.floor(Math.log10(rawMax))), max = Math.ceil(rawMax / power) * power;
 const svg = svgNode("svg", {viewBox:`0 0 ${width} ${height}`, role:"img", "aria-label":host.getAttribute("aria-label")});
 svg.append(svgNode("title", {}, host.getAttribute("aria-label") + "；详细数值见下方请求明细"));
 for (let i = 0; i <= 2; i++) {
  const value = max * i / 2, y = bottom - i * (bottom - top) / 2;
  svg.append(svgNode("line", {x1:left, x2:right, y1:y, y2:y, class:"grid-line"}));
  svg.append(svgNode("text", {x:left - 10, y:y + 4, "text-anchor":"end", class:"axis-label"}, value >= 1000000 ? (value / 1000000) + "M" : value >= 1000 ? (value / 1000) + "K" : nf.format(value)));
 }
 const step = plotWidth / buckets.length, barWidth = Math.max(2, Math.min(22, step * .6)), points = [];
 const hasOther = fields.includes("other") && buckets.some(b => b.other > 0);
 if (hasOther) svg.append(svgNode("text", {x:right, y:12, "text-anchor":"end", class:"axis-label"}, "灰色：未确认档位"));
 buckets.forEach((b, i) => {
  const x = left + step * (i + .5); let y = bottom;
  for (let f = 0; f < fields.length; f++) {
   const value = b[fields[f]], h = value / max * (bottom - top); y -= h;
   if (line) { points.push([x, y]); continue; } if (value === 0) continue;
   const rect = svgNode("rect", {x:x - barWidth / 2, y, width:barWidth, height:h, rx:1, class:fields[f] === "other" ? "bar-other" : f === 0 ? "bar-light" : "bar-pro"});
   rect.append(svgNode("title", {}, b.date.toLocaleDateString("zh-CN") + " · " + ({light:"Aurora-light", pro:"Aurora-pro", other:"未确认档位", input:"输入", output:"输出"}[fields[f]]) + " " + nf.format(value))); svg.append(rect);
  }
 });
 if (line) svg.append(svgNode("polyline", {points:points.map(p => p.join(",")).join(" "), class:"request-line"}));
 for (const i of [...new Set([0, Math.floor((buckets.length - 1) / 2), buckets.length - 1])]) {
  const d = buckets[i].date; svg.append(svgNode("text", {x:left + step * (i + .5), y:height - 6, "text-anchor":i === 0 ? "start" : i === buckets.length - 1 ? "end" : "middle", class:"axis-label"}, (d.getMonth() + 1) + "/" + d.getDate()));
 }
 host.replaceChildren(svg);
}
$("period").addEventListener("change", renderUsage); $("variant").addEventListener("change", renderUsage);
$("refresh").addEventListener("click", load); $("retry").addEventListener("click", load); $("usage-retry").addEventListener("click", loadUsage);
$("export").addEventListener("click", () => {
 if (!selected.length || usageLoading) return;
 const quote = value => '"' + String(value).replaceAll('"', '""') + '"';
 const rows = [["请求时间", "档位", "状态", "输入Token", "输出Token", "已扣Token", "估算"]];
 for (const e of selected) rows.push([new Date(e.at).toLocaleString("zh-CN", {hour12:false}), variantName(e.variant), outcomeNames[e.outcome] || "其他结果", e.input_tokens ?? "未确认", e.output_tokens ?? "未确认", e.charged_tokens, e.estimated ? "是" : "否"]);
 const url = URL.createObjectURL(new Blob(["\uFEFF" + rows.map(row => row.map(quote).join(",")).join("\r\n")], {type:"text/csv;charset=utf-8"}));
 const link = document.createElement("a"); link.href = url; link.download = "Aurora-用量.csv"; link.click(); URL.revokeObjectURL(url);
});
$("logout").addEventListener("click", async () => {
 if ($("logout").disabled || loading || connecting) return; $("logout").disabled = true;
 try { await api("logout", "POST"); csrf = ""; location.replace(loginPage); }
 catch (error) { notice(errorText(error), true); $("logout").disabled = false; }
});
$("connect").addEventListener("click", async () => {
 if ($("connect").disabled) return;
 if (!validRequest) { const expanded = $("connect").getAttribute("aria-expanded") !== "true"; $("connect").setAttribute("aria-expanded", String(expanded)); $("desktop-help").hidden = !expanded; return; }
 if (loading || usageLoading) return; connecting = true; $("connect").disabled = $("refresh").disabled = $("logout").disabled = true; notice("正在连接 Aurora…");
 try {
  const result = await api("desktop", "POST", {request_id:request}), target = new URL(result.redirect_uri);
  if (target.protocol !== "http:" || target.hostname !== "127.0.0.1" || target.pathname !== "/aurora/callback/" || !target.port) throw new Error("登录返回地址无效，请在 Aurora 中重新点击「账号」。");
  location.replace(target.href);
 } catch (error) { connecting = false; notice(errorText(error), true); $("connect").disabled = $("refresh").disabled = $("logout").disabled = false; }
});
const resize = new ResizeObserver(() => { if (!$("page-usage").hidden && events !== null) renderUsage(); }); resize.observe($("token-chart"));
window.addEventListener("pagehide", () => { resize.disconnect(); for (const abort of requests) abort.abort(); });
window.addEventListener("pageshow", event => { if (event.persisted) { resize.observe($("token-chart")); load(); } });
showPage(location.hash.slice(1), false); load();
