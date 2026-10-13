#!/usr/bin/env bash
set -euo pipefail
# Run as root after uploading a tested release and these scripts. Only owns Aurora paths.
release="${1:?absolute uploaded release directory is required}"
case "$release" in /home/ubuntu/aurora-gateway-upload-*) ;; *) echo 'Invalid release directory'; exit 1;; esac
test -f "$release/Aurora.Gateway"
getent passwd aurora-gateway >/dev/null || useradd --system --home-dir /var/lib/aurora-gateway --shell /usr/sbin/nologin aurora-gateway
install -d -m 755 /opt/aurora-gateway /opt/aurora-gateway/releases
install -d -m 700 /etc/aurora-gateway
install -d -m 700 -o aurora-gateway -g aurora-gateway /var/lib/aurora-gateway
version="$(basename "$release")"
test ! -e "/opt/aurora-gateway/releases/$version"
cp -a "$release" "/opt/aurora-gateway/releases/$version"
chown -R root:root "/opt/aurora-gateway/releases/$version"
chmod -R go-w "/opt/aurora-gateway/releases/$version"
chmod 755 "/opt/aurora-gateway/releases/$version"
chmod 755 "/opt/aurora-gateway/releases/$version/Aurora.Gateway"
if test ! -e /etc/aurora-gateway/credentials.env; then
    umask 077
    printf 'AURORA_GATEWAY_ADMIN_KEY=%s\n' "$(openssl rand -hex 32)" > /etc/aurora-gateway/credentials.env
fi
test -f "$release/aurora-gateway.service"
install -m 644 "$release/aurora-gateway.service" /etc/systemd/system/aurora-gateway.service
install -m 700 "$release/set-provider-key.py" /opt/aurora-gateway/set-provider-key.py
ln -sfn "/opt/aurora-gateway/releases/$version" /opt/aurora-gateway/current
systemctl daemon-reload
systemctl enable --now aurora-gateway.service
systemctl restart aurora-gateway.service
sleep 1
systemctl is-active --quiet aurora-gateway.service
curl --fail --silent http://127.0.0.1:5284/health
printf '\n'
