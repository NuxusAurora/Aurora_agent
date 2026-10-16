"""Backed-up portal-only deployment under the shared release lock."""
from pathlib import Path
import fcntl
import hashlib
import json
import os
import shutil
import subprocess
import time
import urllib.request
import uuid
from patch_admin import patch_api, patch_sso, patch_app

assert os.geteuid() == 0
source = Path(__file__).resolve().parent
lock = open('/var/lock/aurora-release.lock', 'a')
fcntl.flock(lock, fcntl.LOCK_EX | fcntl.LOCK_NB)
root = Path('/var/www/nuxus-homepage/cn-current').resolve()
assert root.parent == Path('/var/www/nuxus-homepage/releases')
api = Path('/opt/nuxus-portal/portal/api.py')
sso = api.with_name('aurora_sso.py')
app = root/'portal/app.js'
index = root/'index.html'
import re
html, count = re.subn(r'src="/portal/app\.js(?:\?[^\"]*)?"',
                     'src="/portal/app.js?v=20261015-admin1"', index.read_text())
assert count == 1
changes = {api: patch_api(api.read_text()), sso: patch_sso(sso.read_text()),
           app: patch_app(app.read_text()), index: html,
           api.with_name('portal_admin.py'): (source/'portal_admin.py').read_text()}
for name in ('manage.html', 'manage.css', 'manage.js'):
    changes[root/'portal'/name] = (source/name).read_text()
for path, text in changes.items():
    if path.suffix == '.py':
        compile(text, str(path), 'exec')
backup = Path('/var/backups/nuxus-homepage/portal-admin-20261015')
backup.mkdir(mode=0o700)
backup.chmod(0o700)
original = {p: p.read_bytes() if p.exists() else None for p in changes}
for n, (p, data) in enumerate(original.items()):
    if data is not None:
        (backup/str(n)).write_bytes(data)
(backup/'paths.json').write_text(json.dumps([str(p) for p in changes]))

def write(path, data):
    pending = path.with_name(path.name+'.portal-admin-pending')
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
    # Run production-source integration against explicit temporary SQLite fixtures first.
    subprocess.run(['/opt/nuxus-portal/.venv/bin/python', str(source/'check_candidate.py')], check=True)
    for p, text in changes.items():
        write(p, text.encode())
    subprocess.run(['systemctl', 'restart', 'nuxus-portal-api'], check=True)
    ready()
    # Only a non-PII audit marker is added. No account rows, passwords or roles change.
    import sys
    sys.path.insert(0, '/opt/nuxus-portal')
    from portal.config import Settings
    from portal.db import Database
    # Read service environment without exposing it in output or argv.
    pid = subprocess.check_output(['systemctl', 'show', '-p', 'MainPID', '--value', 'nuxus-portal-api']).decode().strip()
    for entry in Path('/proc/'+pid+'/environ').read_bytes().split(b'\0'):
        if b'=' in entry:
            key, value = entry.split(b'=', 1)
            os.environ[key.decode()] = value.decode()
    db = Database(Settings.from_env().database_url)
    with db.transaction() as c:
        if not c.one('SELECT id FROM audit_log WHERE event=?', ('download.tracking_enabled',)):
            c.execute('INSERT INTO audit_log(id,actor_id,event,target_id,created_at) VALUES(?,NULL,?,?,?)',
                      (str(uuid.uuid4()), 'download.tracking_enabled', 'portal-admin-v1', int(time.time())))
    receipt = dict(status='verified', backup=str(backup), portal='ready', gateway='unchanged',
                   url='https://nuxusaurora.cn/portal/manage.html',
                   statistics='authenticated download response requests; not completed transfers',
                   files={str(p): hashlib.sha256(p.read_bytes()).hexdigest() for p in changes})
    (backup/'receipt.json').write_text(json.dumps(receipt, indent=2))
    print(json.dumps(receipt))
except BaseException:
    for p, data in original.items():
        if data is None:
            p.unlink(missing_ok=True)
        else:
            write(p, data)
    subprocess.run(['systemctl', 'restart', 'nuxus-portal-api'], check=False)
    print('Portal source restored; accounts and Gateway unchanged.')
    raise
