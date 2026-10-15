"""Read-only release preflight; output counts/paths, never account material."""
from pathlib import Path
import json
import os

assert os.geteuid()==0
data=Path('/var/lib/aurora-gateway')
entries=json.loads((data/'tokens.json').read_text())
reservations=sum(len(entry.get('reservations',{})) for entry in entries)
assert reservations==0, 'Active billing reservations; do not restart.'
print(json.dumps({'active_reservations':reservations,'gateway':str(Path('/opt/aurora-gateway/current').resolve()),
    'portal_source':Path('/opt/nuxus-portal/portal/api.py').exists(),
    'bridge_environment_exists':Path('/etc/aurora-portal-sso.env').exists()}))
