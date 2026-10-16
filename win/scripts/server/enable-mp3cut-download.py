"""Extend the existing authenticated download allowlist without changing identity."""
import ast
import fcntl
from pathlib import Path
import shutil
import subprocess

lock = open('/var/lock/aurora-release.lock', 'a')
fcntl.flock(lock, fcntl.LOCK_EX | fcntl.LOCK_NB)
source = Path('/opt/nuxus-portal/portal/aurora_sso.py')
backup = Path('/var/backups/nuxus-homepage/mp3cut-20261015')
shutil.copyfile(source, backup / 'aurora_sso.py')
text = source.read_text()
old = "'xiaobai/20261014/Xiaobai-Linux.deb':'Xiaobai-Linux.deb'}"
new = "'xiaobai/20261014/Xiaobai-Linux.deb':'Xiaobai-Linux.deb', 'mp3cut/20261015/MP3Cut-Windows-x64-portable.zip':'MP3Cut-Windows-x64-portable.zip'}"
assert text.count(old) == 1
updated = text.replace(old, new)
ast.parse(updated)
source.write_text(updated)
try:
    subprocess.run(['systemctl', 'restart', 'nuxus-portal-api'], check=True)
    subprocess.run(['systemctl', 'is-active', '--quiet', 'nuxus-portal-api'], check=True)
except Exception:
    shutil.copyfile(backup / 'aurora_sso.py', source)
    subprocess.run(['systemctl', 'restart', 'nuxus-portal-api'], check=True)
    raise
print('MP3Cut authenticated download enabled; portal active')
