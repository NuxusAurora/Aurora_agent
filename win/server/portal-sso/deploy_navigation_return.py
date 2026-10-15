"""Targeted, locked portal navigation fix and explicit verified owner assignment."""
from pathlib import Path
import fcntl,json,os,re,shutil,subprocess,tempfile,time,urllib.request

assert os.geteuid()==0
lock=open('/var/lock/aurora-release.lock','a');fcntl.flock(lock,fcntl.LOCK_EX|fcntl.LOCK_NB)
source=Path(__file__).resolve().parent
owner=subprocess.check_output(['sudo','-u','postgres','psql','-d','nuxus_portal','-tAc',
 "SELECT id FROM users WHERE lower(email)='nuxusaurora@gmail.com' AND verified_at IS NOT NULL AND password_hash IS NOT NULL;"],text=True).strip()
assert re.fullmatch(r'[0-9a-f-]{36}',owner),'Exactly one verified owner required'
site=Path('/var/www/nuxus-homepage/cn-current').resolve()
assert site.parent==Path('/var/www/nuxus-homepage/releases')
env=Path('/etc/nuxus-portal.env');env_text=env.read_text()
assert len(re.findall(r'^PORTAL_OWNER_USER_ID=.*$',env_text,re.M))==1
changes={env:re.sub(r'^PORTAL_OWNER_USER_ID=.*$',f'PORTAL_OWNER_USER_ID={owner}',env_text,flags=re.M).encode(),
 Path('/opt/nuxus-portal/portal/aurora_sso.py'):(source/'aurora_sso.py').read_bytes(),
 site/'portal/aurora-nav.js':(source/'aurora-nav.js').read_bytes()}
app=site/'portal/app.js';index=site/'index.html'
app_text,count=re.subn(r'aurora-nav\.js\?v=[^\x27\x22]+','aurora-nav.js?v=20261015-return2',app.read_text());assert count==1
index_text,count=re.subn(r'/portal/app\.js\?[^\x22]+','/portal/app.js?v=20261015-return2',index.read_text());assert count==1
changes[app]=app_text.encode();changes[index]=index_text.encode()
with tempfile.TemporaryDirectory(prefix='aurora-return-tests-') as directory:
 testroot=Path(directory)
 for name in ('portal','tests','migrations'):shutil.copytree(Path('/opt/nuxus-portal')/name,testroot/name)
 shutil.copy2(source/'aurora_sso.py',testroot/'portal/aurora_sso.py')
 for name in ('test_portal_sso.py','test_space_identity.py'):shutil.copy2(source/name,testroot/name)
 subprocess.run(['/opt/nuxus-portal/.venv/bin/python','-m','unittest','test_portal_sso.SsoTests','test_space_identity.SpaceTests','-q'],cwd=testroot,check=True)
backup=Path('/var/backups/nuxus-homepage')/('space-return-owner-'+str(time.time_ns()))
backup.mkdir(mode=0o700)
original={p:p.read_bytes() for p in changes}
for i,(p,data) in enumerate(original.items()):
 (backup/str(i)).write_bytes(data);(backup/str(i)).chmod(0o600)
(backup/'paths.json').write_text(json.dumps([str(p) for p in changes]))
def write(p,data):
 stat=p.stat();tmp=p.with_name(p.name+'.return-new');tmp.write_bytes(data)
 os.chown(tmp,stat.st_uid,stat.st_gid);tmp.chmod(stat.st_mode&0o777);os.replace(tmp,p)
def ready():
 for attempt in range(20):
  try:
   with urllib.request.urlopen('http://127.0.0.1:8787/api/v1/health/ready',timeout=2) as r:assert r.status==200
   return
  except Exception:
   if attempt==19:raise
   time.sleep(1)
try:
 for p,data in changes.items():write(p,data)
 subprocess.run(['systemctl','restart','nuxus-portal-api'],check=True);ready()
except BaseException:
 for p,data in original.items():write(p,data)
 subprocess.run(['systemctl','restart','nuxus-portal-api'],check=True);raise
receipt={'owner_email':'nuxusaurora@gmail.com','owner_id':owner,'portal':'ready','backup':str(backup),'account_data':'unchanged'}
(backup/'receipt.json').write_text(json.dumps(receipt));print(json.dumps(receipt))
