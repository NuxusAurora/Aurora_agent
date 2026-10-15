"""Deploy the guarded portal integration after the compatible gateway release."""
from pathlib import Path
import fcntl
import json
import os
import shutil
import subprocess
import urllib.request
from patch_site import portal_api, website_app, website_index, website_tools, nginx

assert os.geteuid() == 0
lock=open('/var/lock/aurora-release.lock','a')
fcntl.flock(lock,fcntl.LOCK_EX|fcntl.LOCK_NB)
source=Path(__file__).resolve().parent
root=Path('/var/www/nuxus-homepage/cn-current').resolve()
assert root.parent==Path('/var/www/nuxus-homepage/releases')
api=Path('/opt/nuxus-portal/portal/api.py')
proxy=Path('/etc/nginx/sites-available/aurora-domain.conf')
changes={api:portal_api(api.read_text()), proxy:nginx(proxy.read_text()),
    root/'index.html':website_index((root/'index.html').read_text()),
    root/'portal/app.js':website_app((root/'portal/app.js').read_text()),
    root/'portal/tools-view.js':website_tools((root/'portal/tools-view.js').read_text()),
    Path('/opt/nuxus-portal/portal/aurora_sso.py'):(source/'aurora_sso.py').read_text(),
    root/'portal/aurora-nav.js':(source/'aurora-nav.js').read_text(),
    root/'portal/aurora-nav.css':(source/'aurora-nav.css').read_text()}
compile(changes[api],str(api),'exec')
compile(changes[Path('/opt/nuxus-portal/portal/aurora_sso.py')],'aurora_sso.py','exec')
backup=Path('/var/backups/nuxus-homepage/portal-sso-20261015')
backup.mkdir(mode=0o700)
original={p:p.read_bytes() if p.exists() else None for p in changes}
for i,(path,data) in enumerate(original.items()):
    if data is not None: (backup/str(i)).write_bytes(data)
(backup/'paths.json').write_text(json.dumps([str(p) for p in changes]))

def write(path,content):
    temp=path.with_name(path.name+'.portal-sso-new')
    temp.write_bytes(content)
    temp.chmod(0o644)
    os.replace(temp,path)

try:
    for path,text in changes.items(): write(path,text.encode())
    subprocess.run(['nginx','-t'],check=True)
    subprocess.run(['systemctl','restart','nuxus-portal-api'],check=True)
    import time
    for attempt in range(20):
        try:
            with urllib.request.urlopen('http://127.0.0.1:8787/api/v1/health/ready',timeout=3) as response:
                assert response.status==200
            break
        except Exception:
            if attempt==19: raise
            time.sleep(1)
    subprocess.run(['systemctl','reload','nginx'],check=True)
except BaseException:
    for path,data in original.items():
        if data is None: path.unlink(missing_ok=True)
        else: write(path,data)
    subprocess.run(['systemctl','restart','nuxus-portal-api'],check=False)
    subprocess.run(['nginx','-t'],check=False)
    subprocess.run(['systemctl','reload','nginx'],check=False)
    print('Portal deployment failed; previous source/site/proxy restored. No account data restored or overwritten.')
    raise
receipt={'site':str(root),'backup':str(backup),'portal':'active','nginx':'reloaded','gateway':'separate compatible release','data':'not modified by deployment'}
(backup/'receipt.json').write_text(json.dumps(receipt,indent=2))
print(json.dumps(receipt))
