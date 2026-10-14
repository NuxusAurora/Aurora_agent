#!/usr/bin/env bash
set -euo pipefail
upload="${1:?absolute upload directory required}"
case "$upload" in /home/ubuntu/aurora-shared-gateway-upload-*) ;; *) exit 1;; esac
test "$(id -u)" = 0
test "$(readlink -f "$upload")" = "$upload"
exec 9>/var/lock/aurora-release.lock
flock -n 9 || { echo 'Another publication is active' >&2; exit 1; }
(cd "$upload" && sha256sum --check --quiet package.sha256)
python3 "$upload/deploy-shared.py" "$upload"
