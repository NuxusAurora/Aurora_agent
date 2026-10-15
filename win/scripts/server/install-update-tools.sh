#!/usr/bin/env bash
# One-time migration of the fixed deployment entry; no publication or service restart.
set -euo pipefail
upload="${1:?upload directory required}"
commit="${2:?source commit required}"
[[ "$upload" =~ ^/home/ubuntu/aurora-update-tools-[a-f0-9]+$ ]]
[[ "$commit" =~ ^[a-f0-9]{40}$ ]]
test "$(id -u)" = 0
exec 9>/var/lock/aurora-release.lock
flock -n 9 || { echo 'Another publication is active' >&2; exit 1; }
test "$(find "$upload" -mindepth 1 -maxdepth 1 -type f | wc -l)" = 5
test -z "$(find "$upload" -mindepth 1 -maxdepth 1 ! -type f -print)"
python3 - "$upload" <<'PY'
import hashlib
from pathlib import Path
import re
import sys
root = Path(sys.argv[1])
expected = {'deploy-client-updates.sh', 'validate-client-package.py', 'prune-releases.py', 'install-update-tools.sh'}
lines = (root / 'package.sha256').read_text().splitlines()
seen = set()
for line in lines:
    match = re.fullmatch(r'([a-f0-9]{64})  ([a-z.-]+)', line)
    assert match and match[2] in expected and match[2] not in seen
    seen.add(match[2])
    assert hashlib.sha256((root / match[2]).read_bytes()).hexdigest() == match[1]
assert seen == expected
PY
current="$(readlink -f /opt/aurora-deploy/current)"
[[ "$current" =~ ^/opt/aurora-deploy/[a-f0-9]+$ ]]
test -d "$current"
# Keep the gateway deployment and shared retention implementation byte-identical.
cmp "$upload/prune-releases.py" "$current/prune-releases.py"
bash -n "$upload/deploy-client-updates.sh"
python3 -c 'import ast,sys;ast.parse(open(sys.argv[1]).read())' "$upload/validate-client-package.py"
destination="/opt/aurora-deploy/$commit"
test ! -e "$destination"
install -d -m 755 "$destination"
cp -a "$current/." "$destination/"
install -m 755 "$upload/deploy-client-updates.sh" "$destination/deploy-client-updates.sh"
install -m 644 "$upload/validate-client-package.py" "$destination/validate-client-package.py"
cmp "$current/deploy-release.sh" "$destination/deploy-release.sh"
(cd "$destination" && sha256sum deploy-client-updates.sh deploy-release.sh prune-releases.py validate-client-package.py > SHA256SUMS)
ln -s "$destination" "/opt/aurora-deploy/current.pending-$commit"
mv -Tf -- "/opt/aurora-deploy/current.pending-$commit" /opt/aurora-deploy/current
echo "update_tools_source=$commit"
echo "previous_tools=$current"
echo 'gateway_deploy_script_unchanged=true'
