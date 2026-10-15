"""Activate the verified unified identity release and clear authorized test data once."""
from pathlib import Path
import fcntl,hashlib,json,os,re,shutil,subprocess,time,urllib.request

assert os.geteuid()==0
source=Path(__file__).resolve().parent
lock=open('/var/lock/aurora-release.lock','a');fcntl.flock(lock,fcntl.LOCK_EX|fcntl.LOCK_NB)
backup=Path('/var/backups/nuxus-homepage/unified-space-20261015');backup.mkdir(mode=0o700)
root=Path('/var/www/nuxus-homepage/cn-current').resolve()
assert root.parent==Path('/var/www/nuxus-homepage/releases')
api=Path('/opt/nuxus-portal/portal/aurora_sso.py');nav=root/'portal/aurora-nav.js';app=root/'portal/app.js';index=root/'index.html'
config=Path('/etc/nuxus-portal.env')
gateway_dropin=Path('/etc/systemd/system/aurora-gateway.service.d/95-unified-space.conf')
proxy=Path('/etc/nginx/sites-available/aurora-domain.conf')
paths=[api,nav,app,index,config,gateway_dropin,proxy]
for n,p in enumerate(paths):
    if p.exists():shutil.copy2(p,backup/str(n))
(backup/'paths.json').write_text(json.dumps([str(p) for p in paths]))
compile((source/'aurora_sso.py').read_text(),'aurora_sso.py','exec')
changes={api:(source/'aurora_sso.py').read_text(),nav:(source/'aurora-nav.js').read_text()}
assert "#primary-nav" in changes[nav] and 'aurora-binding-form' not in changes[nav]
text=app.read_text();text,n=re.subn(r"aurora-nav\.js\?v=[^'\"]+",'aurora-nav.js?v=20261015-unified1',text);assert n==1;changes[app]=text
text=index.read_text();text,n=re.subn(r'src="/portal/app\.js(?:\?[^\"]*)?"','src="/portal/app.js?v=20261015-unified1"',text);assert n==1;changes[index]=text
text=config.read_text();text,n=re.subn(r'^PORTAL_OWNER_USER_ID=.*$', 'PORTAL_OWNER_USER_ID=',text,flags=re.M)
if n==0:text+='\nPORTAL_OWNER_USER_ID=\n'
changes[config]=text
changes[gateway_dropin]='[Service]\nEnvironment=AURORA_UNIFIED_SPACE=true\n'
text=proxy.read_text();anchor='    location ^~ /api/ {';assert text.count(anchor)==1
changes[proxy]=text.replace(anchor,'    location ^~ /api/v1/internal/ { return 404; }\n'+anchor)
def run(*args):subprocess.run(args,check=True)
def ready(url):
    for attempt in range(20):
        try:
            with urllib.request.urlopen(url,timeout=5) as r:assert r.status==200
            return
        except Exception:
            if attempt==19:raise
            time.sleep(1)
gateway=Path('/var/lib/aurora-gateway')
assert gateway.resolve()==gateway
provider_before=hashlib.sha256((gateway/'provider.json').read_bytes()).hexdigest()
reset_done=False
try:
    # Pause both account writers and the email worker before snapshot/reset.
    run('systemctl','stop','nuxus-portal-mail.service','nuxus-portal-api.service','aurora-gateway.service')
    for path,text in changes.items():
        path.write_text(text);path.chmod(0o600 if path==config else 0o644)
    run('nginx','-t')
    run('systemd-run','--quiet','--wait','--pipe','--collect','--unit=aurora-unified-space-reset',
        '-p','EnvironmentFile=/etc/nuxus-portal.env','-p','WorkingDirectory=/opt/nuxus-portal',
        '/opt/nuxus-portal/.venv/bin/python',str(source/'reset_test_accounts.py'),str(backup))
    reset_done=True
    removed=[]
    for name in ('accounts.json','tokens.json','api-keys.json','portal-bindings.json'):
        path=gateway/name
        if path.exists():shutil.move(path,backup/name);removed.append(name)
    assert hashlib.sha256((gateway/'provider.json').read_bytes()).hexdigest()==provider_before
    run('systemctl','daemon-reload')
    run('systemctl','start','nuxus-portal-api.service');ready('http://127.0.0.1:8787/api/v1/health/ready')
    run('systemctl','start','aurora-gateway.service');ready('http://127.0.0.1:5286/health')
    run('systemctl','start','nuxus-portal-mail.service');run('systemctl','reload','nginx')
    receipt={'policy':'space-only','portal_reset':True,'gateway_test_files_removed':removed,'provider_preserved':True,
        'services':'ready','backup':str(backup),'owner':'unset; assign verified space UUID explicitly'}
    (backup/'receipt.json').write_text(json.dumps(receipt,indent=2));print(json.dumps(receipt))
except BaseException:
    # Never silently restore deleted test credentials or roll back a committed reset.
    (backup/'failure.json').write_text(json.dumps({'portal_reset_committed':reset_done,'action':'inspect stopped services; no automatic data restore'}))
    raise
