"""Read-only production probes; no signup, password submission or account creation."""
import json,uuid,urllib.request,urllib.error
from pathlib import Path

class NoRedirect(urllib.request.HTTPRedirectHandler):
    def redirect_request(self,*args,**kwargs):return None
opener=urllib.request.build_opener(NoRedirect)
checks=[]
def probe(path,status,method='GET',data=None,headers=None,base='https://nuxusaurora.cn'):
    request=urllib.request.Request(base+path,method=method,data=data,headers=headers or {})
    try:r=opener.open(request,timeout=15)
    except urllib.error.HTTPError as e:r=e
    with r:
        assert r.code==status,(path,r.code,status)
        checks.append({'path':path,'status':r.code});return r.read()

for path in ['/api/v1/aurora/status','/admin/session','/client/session','/downloads/aurora/windows']:
    probe(path,401)
for path in ['/admin/','/client/','/auth/login']:probe(path,303)
probe('/api/v1/internal/aurora/identity',404)
probe('/internal/portal-sso/status',404)
html=probe('/',200).decode();assert '20261015-unified1' in html
nav=probe('/portal/aurora-nav.js?v=20261015-unified1',200).decode()
assert 'aurora-binding-form' not in nav and '#primary-nav' in nav
probe('/v1/login',410,'POST',b'{"username":"old-test","password":"InvalidFixtureOnly"}',{'Content-Type':'application/json'})
key=Path('/etc/aurora-portal-sso.env').read_text().strip().split('=',1)[1]
probe('/internal/portal-sso/status',401,'POST',json.dumps({'subject':str(uuid.uuid4()),'session':'S'*43}).encode(),
    {'Content-Type':'application/json','X-Aurora-Portal-Bridge':key},'http://127.0.0.1:5286')
manifest=json.loads(probe('/updates/windows/latest.json',200));probe('/'+manifest['assets'][0]['download_path'],200,'HEAD')
data=Path('/var/lib/aurora-gateway')
assert not (data/'accounts.json').exists() and not (data/'api-keys.json').exists() and not (data/'portal-bindings.json').exists()
if (data/'tokens.json').exists():assert not json.loads((data/'tokens.json').read_text())['entries']
receipt={'passed':len(checks),'checks':checks,'account_data':'empty; no production account created','update':manifest['tag_name']}
Path('/var/backups/nuxus-homepage/unified-space-20261015/verification.json').write_text(json.dumps(receipt,indent=2))
print(json.dumps(receipt))
