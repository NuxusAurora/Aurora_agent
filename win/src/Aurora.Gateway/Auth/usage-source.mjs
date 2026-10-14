// Display labels come only from authenticated settlement metadata, never quota IDs.
export function usageSource(event) {
 if (event.credential_kind === "account") return "登录使用";
 if (event.credential_kind === "api_key" && typeof event.api_key_id === "string" && event.api_key_id) {
  return (event.api_key_name || "API key") + " · " + event.api_key_id.slice(0, 8);
 }
 return event.credential_kind === "legacy" ? "旧令牌" : "未确认来源";
}
export function csvCell(value) {
 const text = String(value), safe = /^\s*[=+\-@]/.test(text) ? "'" + text : text;
 return '"' + safe.replaceAll('"', '""') + '"';
}
