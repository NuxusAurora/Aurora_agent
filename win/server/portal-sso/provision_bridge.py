"""Install a server-only secret for both services; never print its value."""
from pathlib import Path
import fcntl
import os
import secrets
import subprocess

assert os.geteuid() == 0
lock = open('/var/lock/aurora-release.lock','a')
fcntl.flock(lock,fcntl.LOCK_EX|fcntl.LOCK_NB)
env = Path('/etc/aurora-portal-sso.env')
assert not env.exists(), 'Bridge already provisioned; inspect before continuing.'
with env.open('x') as file:
    os.chmod(env,0o600)
    file.write('AURORA_PORTAL_BRIDGE_KEY='+secrets.token_urlsafe(32)+'\n')
for service in ('aurora-gateway','nuxus-portal-api'):
    directory = Path('/etc/systemd/system')/(service+'.service.d')
    directory.mkdir(exist_ok=True)
    target = directory/'90-portal-sso.conf'
    assert not target.exists()
    target.write_text('[Service]\nEnvironmentFile=/etc/aurora-portal-sso.env\n')
    target.chmod(0o644)
subprocess.run(['systemctl','daemon-reload'],check=True)
print('Protected bridge environment installed. Services have not been restarted.')
