"""Apply the user-authorized eight-character homepage password minimum."""
import fcntl
from pathlib import Path
import shutil
import subprocess

lock = open('/var/lock/aurora-release.lock', 'a')
fcntl.flock(lock, fcntl.LOCK_EX | fcntl.LOCK_NB)
backup = Path('/var/backups/nuxus-homepage/password-eight-20261014')
backup.mkdir(mode=0o700)
api = Path('/opt/nuxus-portal/portal/api.py')
root = Path('/var/www/nuxus-homepage/cn-current').resolve()
js = root / 'portal/app.js'
old_api, old_js = api.read_bytes(), js.read_bytes()
(backup / 'api.py').write_bytes(old_api)
(backup / 'app.js').write_bytes(old_js)
text = old_api.decode()
assert text.count('len(value) < 12') == 1
assert text.count('min_length=12,max_length=128') == 2
text = text.replace('len(value) < 12', 'len(value) < 8').replace('Use at least 12 characters', 'Use at least 8 characters').replace('min_length=12,max_length=128', 'min_length=8,max_length=128')
frontend = old_js.decode()
assert 'minlength="12"' in frontend
frontend = frontend.replace('minlength="12"', 'minlength="8"').replace('至少 12 个字符', '至少 8 个字符')
test = '''from portal.api import Signup, Verification, ResetPassword
from pydantic import ValidationError
for model,extra in [(Signup,dict(email="policy@example.test",nickname="policy")),(Verification,dict(token="x"*32)),(ResetPassword,dict(token="x"*32))]:
 for size in (8,12,128): model(password="a"*size,**extra)
 for size in (7,129):
  try: model(password="a"*size,**extra)
  except ValidationError: pass
  else: raise AssertionError((model,size))
print("15 password boundary checks passed")
'''
try:
    api.write_text(text)
    subprocess.run(['/opt/nuxus-portal/.venv/bin/python', '-c', test], cwd='/opt/nuxus-portal', check=True)
    js.write_text(frontend)
    subprocess.run(['systemctl', 'restart', 'nuxus-portal-api.service'], check=True)
    subprocess.run(['systemctl', 'is-active', '--quiet', 'nuxus-portal-api.service'], check=True)
    print('homepage_password_minimum=8; backup=' + str(backup))
except BaseException:
    api.write_bytes(old_api)
    js.write_bytes(old_js)
    subprocess.run(['systemctl', 'restart', 'nuxus-portal-api.service'], check=True)
    raise
