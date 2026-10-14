#!/usr/bin/env python3
"""Install verified Aurora snippets into the existing IP HTTPS site only."""
import fcntl
import os
from pathlib import Path
import shutil
import subprocess
import sys

upload = Path(sys.argv[1]).resolve()
assert os.geteuid() == 0
assert upload.parent == Path('/home/ubuntu') and upload.name.startswith('aurora-public-https-')
lock = open('/var/lock/aurora-release.lock', 'a')
fcntl.flock(lock, fcntl.LOCK_EX | fcntl.LOCK_NB)
subprocess.run(['sha256sum', '--check', '--quiet', 'package.sha256'], cwd=upload, check=True)
site = Path('/etc/nginx/sites-available/yuanqi-ip.conf')
backup = Path('/var/backups/aurora-updates') / upload.name
backup.mkdir(mode=0o700)
original = site.read_bytes()
shutil.copy2(site, backup / site.name)
targets = [Path('/etc/nginx/snippets') / name for name in ('aurora-public-updates.conf', 'aurora-public-client.conf')]
previous = {path: path.read_bytes() if path.exists() else None for path in targets}
for path, data in previous.items():
    if data is not None:
        (backup / path.name).write_bytes(data)
anchor = '    ssl_protocols TLSv1.2 TLSv1.3;'
text = original.decode()
assert text.count(anchor) == 1
try:
    for path in targets:
        shutil.copyfile(upload / path.name, path)
        path.chmod(0o644)
        include = '    include ' + str(path) + ';'
        if include not in text:
            text = text.replace(anchor, anchor + '\n' + include)
    site.write_text(text)
    subprocess.run(['nginx', '-t'], check=True)
    subprocess.run(['systemctl', 'reload', 'nginx'], check=True)
    # Nginx reload returns before old workers stop serving. Retry reads only.
    for url in ('https://111.229.103.70/updates/windows/latest.json', 'https://111.229.103.70/auth/login', 'http://127.0.0.1:5284/health'):
        subprocess.run(['curl', '--retry', '3', '--retry-all-errors', '--retry-delay', '1', '--fail', '--silent', '--show-error', '-o', '/dev/null', url], check=True)
    print('public_https_verified=true\nbackup=' + str(backup))
except BaseException:
    site.write_bytes(original)
    for path, data in previous.items():
        if data is None:
            path.unlink(missing_ok=True)
        else:
            path.write_bytes(data)
    subprocess.run(['nginx', '-t'], check=True)
    subprocess.run(['systemctl', 'reload', 'nginx'], check=True)
    raise
