"""Install the supplied v16 static homepage, retaining existing media and backends."""
import fcntl
import hashlib
import json
import os
from pathlib import Path
import re
import shutil
import subprocess
import sys
import tarfile
import time
import urllib.request

upload = Path(sys.argv[1]).resolve()
assert os.geteuid() == 0
assert upload.parent == Path('/home/ubuntu') and re.fullmatch(r'aurora-homepage-v16-20261014(?:-\d+)?', upload.name)
lock = open('/var/lock/aurora-release.lock', 'a')
fcntl.flock(lock, fcntl.LOCK_EX | fcntl.LOCK_NB)
subprocess.run(['sha256sum', '--check', '--quiet', 'package.sha256'], cwd=upload, check=True)
base = Path('/var/www/nuxus-homepage')
release_name = upload.name.replace('aurora-homepage-', '') + '-cn'
release = base / 'releases' / release_name
assert not release.exists()
backup = Path('/var/backups/nuxus-homepage') / release_name
backup.mkdir(parents=True, mode=0o700)
backup.chmod(0o700)
site = Path('/etc/nginx/sites-available/aurora-domain.conf')
env = Path('/etc/nuxus-portal.env')
pointer = base / 'cn-current'
old_pointer = os.readlink(pointer) if pointer.is_symlink() else None
assert not pointer.exists() or pointer.is_symlink()
old_site, old_env = site.read_bytes(), env.read_bytes()
(backup / 'aurora-domain.conf').write_bytes(old_site)
(backup / 'portal.env').write_bytes(old_env)
(backup / 'portal.env').chmod(0o600)
old_assets = (base / 'current/assets').resolve()
assert old_assets.is_relative_to(base / 'releases')
with tarfile.open(upload / 'homepage.tar.gz') as archive:
    assert all(not item.issym() and not item.islnk() and not item.name.startswith('/') and '..' not in Path(item.name).parts for item in archive.getmembers())
    release.mkdir(mode=0o755)
    archive.extractall(release, filter='data')
# The code-only archive omits original media. Reuse their verified server source.
shutil.copytree(old_assets, release / 'assets', dirs_exist_ok=True)
with tarfile.open(upload / 'homepage.tar.gz') as archive:
    archive.extractall(release, filter='data')
for path in release.rglob('*'):
    path.chmod(0o755 if path.is_dir() else 0o644)
assert (release / 'index.html').is_file()
for name in ('slapjam-poster.jpg', 'xiaobai-poster.jpg', 'yuanqi-poster.jpg', 'waterfall-poster.jpg'):
    assert (release / 'assets/video' / name).is_file()
assert (release / 'assets/models/rock-face/rock_face_01.bin').is_file()
changed_origin = False
try:
    pointer.with_name('cn-current.pending').symlink_to(release)
    os.replace(pointer.with_name('cn-current.pending'), pointer)
    text, count = re.subn(rb'^PORTAL_PUBLIC_ORIGIN=.*$', b'PORTAL_PUBLIC_ORIGIN="https://nuxusaurora.cn"', old_env, flags=re.M)
    assert count == 1
    env.write_bytes(text)
    changed_origin = text != old_env
    site.write_bytes((upload / 'aurora-domain.conf').read_bytes())
    subprocess.run(['nginx', '-t'], check=True)
    if changed_origin:
        subprocess.run(['systemctl', 'restart', 'nuxus-portal-api.service', 'nuxus-portal-mail.service'], check=True)
    subprocess.run(['systemctl', 'reload', 'nginx'], check=True)
    for unit in ('nginx', 'nuxus-portal-api.service', 'nuxus-portal-mail.service', 'aurora-gateway.service'):
        subprocess.run(['systemctl', 'is-active', '--quiet', unit], check=True)
    for attempt in range(10):
        result = subprocess.run(['curl', '--connect-timeout', '3', '--max-time', '5', '--fail', '--silent', '-o', str(backup / 'index.html'), 'https://nuxusaurora.cn/'])
        if result.returncode == 0 and (backup / 'index.html').read_bytes() == (release / 'index.html').read_bytes():
            break
        time.sleep(1)
    else:
        raise RuntimeError('New homepage did not become active after nginx reload')
    subprocess.run(['curl', '--fail', '--silent', '-o', str(backup / 'session.json'), 'https://nuxusaurora.cn/api/v1/session'], check=True)
    session = json.loads((backup / 'session.json').read_text())
    assert session['capabilities']['configured'] is True and session['user'] is None
    (backup / 'session.json').unlink()
    receipt = {'status':'verified', 'domain':'https://nuxusaurora.cn/', 'release':str(release), 'backup':str(backup), 'asset_source':str(old_assets), 'index_sha256':hashlib.sha256((release / 'index.html').read_bytes()).hexdigest(), 'portal_origin':'https://nuxusaurora.cn', 'aurora_backend_unchanged':True}
    (backup / 'receipt.json').write_text(json.dumps(receipt, indent=2))
    print(json.dumps(receipt))
except BaseException:
    site.write_bytes(old_site)
    env.write_bytes(old_env)
    if old_pointer is None:
        pointer.unlink(missing_ok=True)
    else:
        pointer.unlink(missing_ok=True)
        pointer.symlink_to(old_pointer)
    subprocess.run(['nginx', '-t'], check=True)
    if changed_origin:
        subprocess.run(['systemctl', 'restart', 'nuxus-portal-api.service', 'nuxus-portal-mail.service'], check=True)
    subprocess.run(['systemctl', 'reload', 'nginx'], check=True)
    raise
