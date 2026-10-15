"""Production read-only/anonymous probes and private bridge readiness."""
import json
from pathlib import Path
import urllib.error
import urllib.request

class NoRedirect(urllib.request.HTTPRedirectHandler):
    def redirect_request(self,*args,**kwargs): return None
opener=urllib.request.build_opener(NoRedirect)
checks=[]
def probe(path,expected,method='GET'):
    request=urllib.request.Request('https://nuxusaurora.cn'+path,method=method)
    try: response=opener.open(request,timeout=15)
    except urllib.error.HTTPError as error: response=error
    with response:
        assert response.code==expected,(path,response.code,expected)
        checks.append({'path':path,'status':response.code})
        return response.read() if method=='GET' else b''

for path in ('/api/v1/aurora/status','/admin/session','/client/session','/downloads/aurora/windows','/downloads/xiaobai/20261014/Xiaobai-Windows-Setup.exe'):
    probe(path,401)
probe('/admin/',303)
probe('/client/',303)
probe('/auth/login',303)
probe('/internal/portal-sso/status',404)
probe('/auth/logo.svg',200)
manifest=json.loads(probe('/updates/windows/latest.json',200))
probe('/'+manifest['assets'][0]['download_path'],200,'HEAD')
html=probe('/',200).decode()
assert '20261015-sso1' in html
script=probe('/portal/app.js?v=20261015-sso1',200).decode()
assert 'auroraNavigation.sync()' in script
assert 'gateReveal.replaceContent' in script
tools=probe('/portal/tools-view.js?v=20261015-sso1',200).decode()
assert "link.href='/downloads/aurora/windows'" in tools
assert '个人终端AI助手' in tools
# Use a random non-user subject; this endpoint is a query and creates no binding.
key=Path('/etc/aurora-portal-sso.env').read_text().strip().split('=',1)[1]
import uuid
payload=json.dumps({'subject':str(uuid.uuid4()),'session':'S'*43}).encode()
request=urllib.request.Request('http://127.0.0.1:5286/internal/portal-sso/status',data=payload,
    headers={'Content-Type':'application/json','X-Aurora-Portal-Bridge':key})
with urllib.request.urlopen(request,timeout=10) as response:
    assert json.load(response)=={'bound':False}
checks.append({'private_bridge':'ready','production_accounts':'not used'})
receipt={'passed':len(checks),'checks':checks,'native_update_version':manifest['tag_name']}
Path('/var/backups/nuxus-homepage/portal-sso-20261015/verification.json').write_text(json.dumps(receipt,indent=2))
print(json.dumps(receipt))
