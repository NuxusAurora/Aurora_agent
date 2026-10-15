"""Read-only live owner authority and public navigation checks; no user session creation."""
from pathlib import Path
import json,urllib.request

values={}
for filename in ('/etc/nuxus-portal.env','/etc/aurora-portal-sso.env'):
 for line in Path(filename).read_text().splitlines():
  if line and not line.startswith('#') and '=' in line:
   k,v=line.split('=',1);values[k]=v.strip().strip('"').strip("'")
req=urllib.request.Request('http://127.0.0.1:8787/api/v1/internal/aurora/identity',
 data=json.dumps({'subject':values['PORTAL_OWNER_USER_ID']}).encode(),
 headers={'Content-Type':'application/json','Origin':'https://nuxusaurora.cn','X-Aurora-Portal-Bridge':values['AURORA_PORTAL_BRIDGE_KEY']})
with urllib.request.urlopen(req,timeout=10) as r:value=json.load(r)
assert value['administrator'] is True
with urllib.request.urlopen('https://nuxusaurora.cn/',timeout=10) as r:assert b'app.js?v=20261015-return2' in r.read()
with urllib.request.urlopen('https://nuxusaurora.cn/portal/aurora-nav.js?v=20261015-return2',timeout=10) as r:assert b"params.delete('aurora_target')" in r.read()
print('PASS live: owner authority administrator=true; public entry and navigation version current; no user sessions or data changed.')
