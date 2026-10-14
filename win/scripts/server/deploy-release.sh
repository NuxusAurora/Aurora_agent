#!/usr/bin/env bash
# Deploy a verified complete package. Never print credentials or data contents.
set -euo pipefail
release="${1:?absolute uploaded directory required}"
case "$release" in /home/ubuntu/aurora-gateway-upload-*) ;; *) echo 'Invalid upload path'; exit 1;; esac
test "$(id -u)" = 0
exec 9>/var/lock/aurora-release.lock
flock -n 9 || { echo 'Another publication is active' >&2; exit 1; }
test -f "$release/prune-releases.py"
test -f "$release/Aurora.Gateway"
test -f "$release/Aurora.Gateway.dll"
test -f "$release/aurora-gateway.service"
test -f "$release/package.sha256"
grep -Eq '^[a-fA-F0-9]{64}  prune-releases\.py$' "$release/package.sha256"
(cd "$release" && sha256sum --check --quiet package.sha256)
version="$(basename "$release")"
destination="/opt/aurora-gateway/releases/$version"
backup="/var/backups/aurora-gateway/$version"
previous="$(readlink -f /opt/aurora-gateway/current)"
case "$previous" in /opt/aurora-gateway/releases/*) ;; *) echo 'Unexpected current release'; exit 1;; esac
test -d "$previous"
test ! -e "$destination"
test ! -e "$backup"
install -d -m 700 /var/backups/aurora-gateway "$backup"
printf '%s\n' "$previous" > "$backup/previous-release.txt"
cp -a /etc/systemd/system/aurora-gateway.service "$backup/aurora-gateway.service"
cp -a /etc/aurora-gateway "$backup/config"
cp -a "$release" "$destination"
chown -R root:root "$destination"
chmod -R go-w "$destination"
chmod 755 "$destination" "$destination/Aurora.Gateway"
snapshot_ready=false
rollback() {
  code=$?
  trap - ERR
  systemctl stop aurora-gateway.service || true
  if test "$snapshot_ready" = true; then cp -a "$backup/data/." /var/lib/aurora-gateway/; fi
  cp -a "$backup/aurora-gateway.service" /etc/systemd/system/aurora-gateway.service
  ln -sfn "$previous" /opt/aurora-gateway/current
  systemctl daemon-reload
  systemctl start aurora-gateway.service
  echo "Deployment failed; previous release restored: $previous" >&2
  exit "$code"
}
trap rollback ERR
systemctl stop aurora-gateway.service
cp -a /var/lib/aurora-gateway "$backup/data"
(cd /var/lib/aurora-gateway && find . -maxdepth 1 -type f ! -name ledger.lock -exec sha256sum '{}' +) > "$backup/data-before.sha256"
chmod 600 "$backup/data-before.sha256" "$backup/previous-release.txt"
snapshot_ready=true
install -m 644 "$destination/aurora-gateway.service" /etc/systemd/system/aurora-gateway.service
ln -sfn "$destination" /opt/aurora-gateway/current
systemctl daemon-reload
systemctl start aurora-gateway.service
healthy=false
for attempt in $(seq 1 20); do
  if curl --fail --silent http://127.0.0.1:5284/health > "$backup/health.json"; then healthy=true; break; fi
  sleep 1
done
test "$healthy" = true
systemctl is-active --quiet aurora-gateway.service
(cd /var/lib/aurora-gateway && sha256sum --check --quiet "$backup/data-before.sha256")
trap - ERR
echo "release=$destination"
echo "rollback=$previous"
echo "protected_backup=$backup"
echo 'existing_data_hashes_preserved=true'
cat "$backup/health.json"
printf '\n'
if ! python3 "$destination/prune-releases.py" /opt/aurora-gateway/releases "$destination" "$previous" "$backup/cleanup.json" 'aurora-gateway-[A-Za-z0-9._-]+'; then
  echo 'Publication succeeded; release cleanup failed. See protected backup; do not redeploy.' >&2
  exit 2
fi
