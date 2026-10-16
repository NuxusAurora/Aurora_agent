"""Deploy additive version reports under the shared lock, restore code on failure."""
from pathlib import Path
import fcntl
import hashlib
import json
import os
import subprocess
import time
import urllib.request
import uuid
from patch_versions import patch_api

assert os.geteuid() == 0
source = Path(__file__).resolve().parent
lock = open('/var/lock/aurora-release.lock', 'a')
fcntl.flock(lock, fcntl.LOCK_EX | fcntl.LOCK_NB)
root = Path('/var/www/nuxus-homepage/cn-current').resolve()
assert root.parent == Path('/var/www/nuxus-homepage/releases')
api = Path('/opt/nuxus-portal/portal/api.py')
assert 'install_version_reports' not in api.read_text(), 'Already installed; inspect receipt instead of redeploying.'
changes = {api: patch_api(api.read_text()),
           api.with_name('portal_versions.py'): (source/'portal_versions.py').read_text()}
for name in ('manage.html', 'manage.js'):
    changes[root/'portal'/name] = (source/name).read_text()
for path, text in changes.items():
    if path.suffix == '.py':
        compile(text, str(path), 'exec')
subprocess.run(['/opt/nuxus-portal/.venv/bin/python', str(source/'check_candidate.py')], check=True)
backup = Path('/var/backups/nuxus-homepage')/('portal-versions-' + uuid.uuid4().hex)
backup.mkdir(mode=0o700)
original = {p: p.read_bytes() if p.exists() else None for p in changes}
for n, data in enumerate(original.values()):
    if data is not None:
        (backup/str(n)).write_bytes(data)
(backup/'paths.json').write_text(json.dumps([str(p) for p in changes]))


def write(path, data):
    pending = path.with_name(path.name+'.version-pending')
    pending.write_bytes(data)
    pending.chmod(0o644)
    os.replace(pending, path)


def ready():
    for attempt in range(20):
        try:
            with urllib.request.urlopen('http://127.0.0.1:8787/api/v1/health/ready', timeout=3) as r:
                assert r.status == 200
            return
        except Exception:
            if attempt == 19:
                raise
            time.sleep(1)


try:
    for path, text in changes.items():
        write(path, text.encode())
    subprocess.run(['systemctl', 'restart', 'nuxus-portal-api'], check=True)
    ready()
    receipt = dict(status='verified', backup=str(backup), portal='ready', database='no migration or synthetic events',
                   files={str(p): hashlib.sha256(p.read_bytes()).hexdigest() for p in changes})
    (backup/'receipt.json').write_text(json.dumps(receipt, indent=2))
    print(json.dumps(receipt))
except BaseException:
    for path, data in original.items():
        if data is None:
            path.unlink(missing_ok=True)
        else:
            write(path, data)
    subprocess.run(['systemctl', 'restart', 'nuxus-portal-api'], check=False)
    print('Portal source restored; user data retained.')
    raise
