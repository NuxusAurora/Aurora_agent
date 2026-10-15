"""Deploy email-first registration without schema/data rewrites or Gateway restart."""
from pathlib import Path
import fcntl
import json
import os
import re
import subprocess
import time
import urllib.request
from patch_registration import patch_api,patch_app
from patch_tests import patch_tests

assert os.geteuid()==0
lock=open('/var/lock/aurora-release.lock','a');fcntl.flock(lock,fcntl.LOCK_EX|fcntl.LOCK_NB)
source=Path(__file__).resolve().parent
root=Path('/var/www/nuxus-homepage/cn-current').resolve()
assert root.parent==Path('/var/www/nuxus-homepage/releases')
api=Path('/opt/nuxus-portal/portal/api.py');app=root/'portal/app.js';index=root/'index.html'
oldtests=Path('/opt/nuxus-portal/tests/test_portal.py')
newtests=Path('/opt/nuxus-portal/tests/test_registration.py')
html,count=re.subn(r'src="/portal/app\.js(?:\?[^\"]*)?"','src="/portal/app.js?v=20261015-registration1"',index.read_text());assert count==1
changes={api:patch_api(api.read_text()),app:patch_app(app.read_text()),index:html,
    oldtests:patch_tests(oldtests.read_text()),newtests:(source/'test_registration.py').read_text()}
compile(changes[api],str(api),'exec')
backup=Path('/var/backups/nuxus-homepage/registration-confirm-20261015');backup.mkdir(mode=0o700)
original={p:p.read_bytes() if p.exists() else None for p in changes}
for i,(p,data) in enumerate(original.items()):
    if data is not None:(backup/str(i)).write_bytes(data)
(backup/'paths.json').write_text(json.dumps([str(p) for p in changes]))
def write(p,data):
    temp=p.with_name(p.name+'.registration-new');temp.write_bytes(data);temp.chmod(0o644);os.replace(temp,p)
try:
    for p,content in changes.items():write(p,content.encode())
    subprocess.run(['systemctl','restart','nuxus-portal-api'],check=True)
    for attempt in range(20):
        try:
            with urllib.request.urlopen('http://127.0.0.1:8787/api/v1/health/ready',timeout=3) as response:assert response.status==200
            break
        except Exception:
            if attempt==19:raise
            time.sleep(1)
except BaseException:
    for p,data in original.items():
        if data is None:p.unlink(missing_ok=True)
        else:write(p,data)
    subprocess.run(['systemctl','restart','nuxus-portal-api'],check=False)
    print('Registration source rollback completed; database and Gateway untouched.')
    raise
receipt={'portal':'active','backup':str(backup),'database':'no schema/data rewrite','gateway':'unchanged','flow':'email -> first password -> verified login'}
(backup/'receipt.json').write_text(json.dumps(receipt,indent=2));print(json.dumps(receipt))
