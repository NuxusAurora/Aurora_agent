#!/usr/bin/env bash
set -euo pipefail
upload="${1:?upload directory required}"
case "$upload" in /home/ubuntu/aurora-client-update-*) ;; *) echo 'Unexpected upload directory'; exit 1;; esac
test "$(id -u)" = 0
exec 9>/var/lock/aurora-release.lock
flock -n 9 || { echo 'Another publication is active' >&2; exit 1; }
test -f "$upload/prune-releases.py"
version="$(python3 -c 'import json,sys; print(json.load(open(sys.argv[1]))["tag_name"].removeprefix("v"))' "$upload/latest.json")"
[[ "$version" =~ ^[0-9]+\.[0-9]+\.[0-9]+$ ]]
grep -Eq '^[a-fA-F0-9]{64}  prune-releases\.py$' "$upload/package.sha256"
(cd "$upload" && sha256sum --check --quiet package.sha256)
root=/opt/aurora-updates/windows
previous_version=''
if test -f "$root/latest.json"; then
  previous_version="$(python3 -c 'import json,sys; print(json.load(open(sys.argv[1]))["tag_name"].removeprefix("v"))' "$root/latest.json")"
  [[ "$previous_version" =~ ^[0-9]+\.[0-9]+\.[0-9]+$ ]]
  test -f "$root/$previous_version/Aurora-win-x64.exe"
fi
conf=/etc/nginx/conf.d/aurora-updates.conf
dropin=/etc/systemd/system/aurora-gateway.service.d/aurora-update-host.conf
backup="/var/backups/aurora-updates/$(basename "$upload")"
test ! -e "$backup"
install -d -m 700 "$backup"
find /etc/nginx -type f ! -path "$conf" -exec sha256sum '{}' + > "$backup/nginx-before.sha256"
find /var/lib/aurora-gateway -maxdepth 1 -type f ! -name ledger.lock -exec sha256sum '{}' + > "$backup/data-before.sha256"
test ! -e "$conf" || grep -q '^# Aurora update host:' "$conf"
test ! -e "$dropin" || grep -q '^# Aurora update host' "$dropin"
for path in "$conf" "$dropin" "$root/latest.json"; do
  if test -f "$path"; then cp -a "$path" "$backup/$(basename "$path")"; fi
done
backend_changed=false
backend_restarted=false
rollback() {
  code=$?; trap - ERR
  for path in "$conf" "$dropin"; do
    if test -f "$backup/$(basename "$path")"; then cp -a "$backup/$(basename "$path")" "$path"; else rm -f -- "$path"; fi
  done
  if test -f "$backup/latest.json"; then cp -a "$backup/latest.json" "$root/latest.json"; else rm -f -- "$root/latest.json"; fi
  nginx -t && systemctl reload nginx || true
  if test "$backend_changed" = true; then systemctl daemon-reload; fi
  if test "$backend_restarted" = true; then systemctl restart aurora-gateway.service; fi
  echo "Update hosting failed; configuration restored; user data was not overwritten." >&2
  exit "$code"
}
trap rollback ERR
install -d -m 755 "$root" "$root/$version"
test ! -e "$root/$version/Aurora-win-x64.exe"
install -m 644 "$upload/Aurora-win-x64.exe" "$root/$version/Aurora-win-x64.exe"
expected="$(python3 -c 'import json,sys;print(json.load(open(sys.argv[1]))["assets"][0]["digest"].split(":")[1])' "$upload/latest.json")"
test "$(sha256sum "$root/$version/Aurora-win-x64.exe" | cut -d ' ' -f 1)" = "$expected"
if test ! -e "$dropin"; then
  test -z "$(ss -H -ltn 'sport = :5286')"
  install -d -m 755 "$(dirname "$dropin")"
  printf '# Aurora update host\n[Service]\nEnvironment=AURORA_GATEWAY_URLS=http://127.0.0.1:5286\n' > "$dropin"
  backend_changed=true
fi
install -m 644 "$upload/aurora-updates.conf" "$conf"
nginx -t
if test "$backend_changed" = true; then
  python3 -c 'import json;assert all(not e["reservations"] for e in json.load(open("/var/lib/aurora-gateway/tokens.json"))),"Active AI requests prevent gateway restart"'
  systemctl daemon-reload
  backend_restarted=true
  systemctl restart aurora-gateway.service
fi
ready=false
for attempt in $(seq 1 20); do
  if curl --fail --silent http://127.0.0.1:5286/health > "$backup/backend-health.json"; then ready=true; break; fi
  sleep 1
done
test "$ready" = true
install -m 644 "$upload/latest.json" "$root/latest.json.pending"
mv -f -- "$root/latest.json.pending" "$root/latest.json"
systemctl reload nginx
ready=false
for attempt in $(seq 1 20); do
  if curl --fail --silent http://127.0.0.1:5284/health > "$backup/health.json"; then ready=true; break; fi
  sleep 1
done
test "$ready" = true
curl --fail --silent http://127.0.0.1:5284/updates/windows/latest.json > "$backup/published.json"
cmp "$upload/latest.json" "$backup/published.json"
systemctl is-active --quiet nginx
systemctl is-active --quiet aurora-gateway.service
sha256sum --check --quiet "$backup/nginx-before.sha256"
sha256sum --check --quiet "$backup/data-before.sha256"
trap - ERR
echo "published_version=$version"
echo "download_entry=http://127.0.0.1:5284/updates/windows/latest.json"
echo "backup=$backup"
echo 'gateway_business_binary_unchanged=true'
echo 'existing_nginx_configuration_hashes_preserved=true'
echo 'gateway_data_hashes_preserved=true'
previous_path=''
if test -n "$previous_version"; then previous_path="$root/$previous_version"; fi
if ! python3 "$upload/prune-releases.py" "$root" "$root/$version" "$previous_path" "$backup/cleanup.json" '[0-9]+\.[0-9]+\.[0-9]+'; then
  echo 'Publication succeeded; release cleanup failed. See protected backup; do not redeploy.' >&2
  exit 2
fi
