const nf = new Intl.NumberFormat("zh-CN");
const palette = ["#ff650b", "#76b9e6", "#b89cdb", "#d9ba6c", "#71baa4", "#dc92a6", "#8f9ed6", "#c9ca91"];
const modelName = value => typeof value === "string" && value.trim() && value !== "unknown" ? value.trim() : "未确认模型";
const dayKey = value => { const d = new Date(value); return `${d.getFullYear()}-${d.getMonth() + 1}-${d.getDate()}`; };
const dateLabel = date => `${date.getFullYear()}-${String(date.getMonth() + 1).padStart(2, "0")}-${String(date.getDate()).padStart(2, "0")}`;

// Pure aggregation. The full model domain keeps colors stable across filters.
export function aggregateUsage(records, start, days, modelDomain = records.map(record => record.model)) {
 const names = [...new Set(modelDomain.map(modelName))].sort();
 const series = names.map((name, i) => ({name, color:palette[i] || `hsl(${Math.round(i * 137.508) % 360} 48% 68%)`}));
 const buckets = [], byDay = new Map();
 for (let i = 0; i < days; i++) {
  const date = new Date(start); date.setDate(date.getDate() + i); date.setHours(0, 0, 0, 0);
  const bucket = {date, charge:0, count:0, input:0, output:0, unknownInput:false, unknownOutput:false, estimated:false, models:new Map()};
  buckets.push(bucket); byDay.set(dayKey(date), bucket);
 }
 for (const record of records) {
  const bucket = byDay.get(dayKey(record.at)); if (!bucket) continue;
  bucket.charge += record.charged_tokens; bucket.count++;
  bucket.input += record.input_tokens ?? 0; bucket.output += record.output_tokens ?? 0;
  bucket.unknownInput ||= record.input_tokens == null; bucket.unknownOutput ||= record.output_tokens == null; bucket.estimated ||= record.estimated;
  const name = modelName(record.model), model = bucket.models.get(name) || {charge:0, count:0};
  model.charge += record.charged_tokens; model.count++; bucket.models.set(name, model);
 }
 return {buckets, series};
}
function svgNode(name, attrs = {}, text) {
 const node = document.createElementNS("http://www.w3.org/2000/svg", name);
 for (const [key, value] of Object.entries(attrs)) node.setAttribute(key, String(value));
 if (text !== undefined) node.textContent = text; return node;
}
function textNode(tag, className, text) { const node = document.createElement(tag); node.className = className; node.textContent = text; return node; }
function total(bucket, kind) { return kind === "requests" ? bucket.count : kind === "io" ? bucket.input + bucket.output : bucket.charge; }
function rows(bucket, series, kind) {
 if (kind === "io") return [
  {name:"输入", color:"#a9c9e4", value:bucket.input, unknown:bucket.unknownInput},
  {name:"输出", color:"#638bbe", value:bucket.output, unknown:bucket.unknownOutput}
 ];
 return series.filter(item => bucket.models.has(item.name)).map(item => ({...item, value:bucket.models.get(item.name)[kind === "requests" ? "count" : "charge"]}));
}

// Each instance owns only its SVG/tooltip listeners. No account or network state.
export function drawUsageChart(host, data, kind) {
 const {buckets, series} = data, width = Math.max(200, host.clientWidth), height = host.clientHeight || 252;
 const left = width < 300 ? 38 : 48, right = width - 10, top = 18, bottom = height - 32;
 const step = (right - left) / buckets.length, barWidth = Math.max(1.5, Math.min(24, step * .6));
 const rawMax = Math.max(1, ...buckets.map(bucket => total(bucket, kind)));
 const power = 10 ** Math.floor(Math.log10(rawMax)), max = Math.ceil(rawMax / power) * power;
 const svg = svgNode("svg", {viewBox:`0 0 ${width} ${height}`, role:"group", tabindex:0, "aria-label":host.getAttribute("aria-label"), "aria-describedby":host.id + "-tooltip"});
 const tooltip = textNode("div", "chart-tooltip", ""); tooltip.id = host.id + "-tooltip"; tooltip.role = "tooltip"; tooltip.hidden = true;
 const guide = svgNode("line", {y1:top, y2:bottom, class:"hover-guide", visibility:"hidden", "pointer-events":"none"});
 const marker = svgNode("circle", {r:4, class:"hover-dot", visibility:"hidden", "pointer-events":"none"});
 for (let i = 0; i <= 2; i++) {
  const value = max * i / 2, y = bottom - i * (bottom - top) / 2;
  svg.append(svgNode("line", {x1:left, x2:right, y1:y, y2:y, class:"grid-line"}));
  svg.append(svgNode("text", {x:left - 9, y:y + 4, "text-anchor":"end", class:"axis-label"}, value >= 1e6 ? (value / 1e6) + "M" : value >= 1000 ? (value / 1000) + "K" : nf.format(value)));
 }
 const linePoints = [];
 buckets.forEach((bucket, i) => {
  const x = left + step * (i + .5); let y = bottom;
  if (kind === "requests") { linePoints.push([x, bottom - bucket.count / max * (bottom - top)]); return; }
  const day = svgNode("g", {"data-day":dateLabel(bucket.date)});
  for (const row of rows(bucket, series, kind)) {
   if (!row.value) continue;
   const h = row.value / max * (bottom - top); y -= h;
   day.append(svgNode("rect", {x:x - barWidth / 2, y, width:barWidth, height:h, fill:row.color, "data-series":row.name}));
  }
  svg.append(day);
 });
 if (kind === "requests") svg.append(svgNode("polyline", {points:linePoints.map(p => p.join(",")).join(" "), class:"request-line"}));
 for (const i of [...new Set([0, Math.floor((buckets.length - 1) / 2), buckets.length - 1])]) {
  const date = buckets[i].date;
  svg.append(svgNode("text", {x:left + step * (i + .5), y:height - 6, "text-anchor":i === 0 ? "start" : i === buckets.length - 1 ? "end" : "middle", class:"axis-label"}, (date.getMonth() + 1) + "/" + date.getDate()));
 }
 svg.append(guide, marker); host.replaceChildren(svg, tooltip);
 let index = Math.max(0, buckets.findLastIndex(bucket => bucket.count > 0)), disposed = false;
 function hide() { tooltip.hidden = true; guide.setAttribute("visibility", "hidden"); marker.setAttribute("visibility", "hidden"); }
 function show(nextIndex) {
  if (disposed) return; index = Math.max(0, Math.min(buckets.length - 1, nextIndex));
  const bucket = buckets[index], value = total(bucket, kind), unit = kind === "requests" ? "次" : "Token";
  const unknown = kind === "io" && (bucket.unknownInput || bucket.unknownOutput);
  const heading = textNode("div", "tooltip-heading", "");
  heading.append(textNode("strong", "", dateLabel(bucket.date)), textNode("strong", "", nf.format(value) + (unknown ? "+" : "") + " " + unit));
  const content = [heading];
  for (const row of rows(bucket, series, kind)) {
   const line = textNode("div", "tooltip-row", ""), swatch = textNode("span", "tooltip-swatch", ""); swatch.style.backgroundColor = row.color;
   line.append(swatch, textNode("span", "tooltip-name", row.name), textNode("span", "tooltip-value", nf.format(row.value) + (row.unknown ? "+" : "") + " " + unit)); content.push(line);
  }
  if (!bucket.count) content.push(textNode("p", "tooltip-note", "暂无用量"));
  else if (unknown) content.push(textNode("p", "tooltip-note", "含未确认用量"));
  else if (kind === "charge" && bucket.estimated) content.push(textNode("p", "tooltip-note", "含估算扣额"));
  tooltip.replaceChildren(...content); tooltip.hidden = false;
  const x = left + step * (index + .5), y = bottom - value / max * (bottom - top);
  guide.setAttribute("x1", x); guide.setAttribute("x2", x); guide.setAttribute("visibility", "visible");
  if (kind === "requests") { marker.setAttribute("cx", x); marker.setAttribute("cy", y); marker.setAttribute("visibility", "visible"); }
  const sx = x * host.clientWidth / width, sy = y * host.clientHeight / height;
  const tipWidth = tooltip.offsetWidth, tipHeight = tooltip.offsetHeight;
  const tipX = sx > host.clientWidth / 2 ? sx - tipWidth - 14 : sx + 14;
  tooltip.style.left = Math.max(4, Math.min(host.clientWidth - tipWidth - 4, tipX)) + "px";
  tooltip.style.top = Math.max(4, Math.min(host.clientHeight - tipHeight - 4, sy - tipHeight / 2)) + "px";
 }
 function pointer(event) {
  const bounds = svg.getBoundingClientRect(), x = (event.clientX - bounds.left) / bounds.width * width, y = (event.clientY - bounds.top) / bounds.height * height;
  if (x < left || x > right || y < top || y > bottom) { hide(); return; }
  show(Math.floor((x - left) / step));
 }
 function key(event) {
  if (event.key === "Escape") { hide(); return; }
  if (!["ArrowLeft", "ArrowRight", "Home", "End"].includes(event.key)) return;
  event.preventDefault(); show(event.key === "Home" ? 0 : event.key === "End" ? buckets.length - 1 : index + (event.key === "ArrowLeft" ? -1 : 1));
 }
 function focus() { show(index); }
 const bindings = [["pointermove",pointer],["pointerdown",pointer],["pointerleave",hide],["focus",focus],["blur",hide],["keydown",key]];
 for (const [event, handler] of bindings) svg.addEventListener(event, handler);
 if (!buckets.some(bucket => bucket.count)) host.append(textNode("p", "chart-empty", "暂无用量"));
 return {hide, destroy() { disposed = true; hide(); for (const [event, handler] of bindings) svg.removeEventListener(event, handler); host.replaceChildren(); }};
}

export function drawModelLegend(host, series) {
 host.replaceChildren();
 for (const item of series) { const label = textNode("span", "model-label", ""), swatch = textNode("i", "tooltip-swatch", ""); swatch.style.backgroundColor = item.color; label.append(swatch, document.createTextNode(item.name)); host.append(label); }
}
