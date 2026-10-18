"""Remove only Aurora's login-age policy; preserve the deployed portal's other hooks."""
import argparse
import ast
import fcntl
import hashlib
import json
import os
from pathlib import Path
import re
import shutil
import subprocess
import tempfile
import time
import urllib.request

ROOT = Path('/opt/nuxus-portal')
TARGET = ROOT / 'portal/aurora_sso.py'
SOURCE = Path(__file__).resolve().parent


def candidate_source(original):
    text = original.decode()
    replacements = (
        ('def identity(request, csrf=False, verified=True, recent=False):',
         'def identity(request, csrf=False, verified=True):'),
        ('            row, user = session(request, c, csrf=csrf, required=True, verified=verified)',
         '            _, user = session(request, c, csrf=csrf, required=True, verified=verified)'),
        ("        if recent and (row['authenticated_at'] or 0) + 900 <= clock():\n"
         "            raise Problem(403, 'RECENT_LOGIN_REQUIRED', '请重新登录后继续。')\n", ''),
        ('async def status_for(request, csrf=False, recent=False):',
         'async def status_for(request, csrf=False):'),
        ('current = identity(request, csrf=csrf, recent=recent)',
         'current = identity(request, csrf=csrf)'),
        ("current, state = await status_for(request, csrf=True, recent=value.target == 'admin')",
         'current, state = await status_for(request, csrf=True)'),
    )
    for before, after in replacements:
        if text.count(before) != 1:
            raise RuntimeError('Portal source changed; policy anchor is not unique.')
        text = text.replace(before, after, 1)
    return text.encode()


def checks(candidate):
    with tempfile.TemporaryDirectory(prefix='aurora-admin-session-') as directory:
        testroot = Path(directory)
        for name in ('portal', 'tests', 'migrations'):
            shutil.copytree(ROOT / name, testroot / name)
        (testroot / 'portal/aurora_sso.py').write_bytes(candidate)
        for name in ('test_portal_sso.py', 'test_space_identity.py'):
            shutil.copy2(SOURCE / name, testroot / name)
        subprocess.run([str(ROOT / '.venv/bin/python'), '-m', 'unittest',
            'test_portal_sso.SsoTests', 'test_space_identity.SpaceTests',
            'tests.test_portal.PortalTests', 'tests.test_registration.RegistrationTests',
            'tests.test_providers.ProviderTests', '-q'], cwd=testroot, check=True)


def verify_policy(candidate):
    def policies(source):
        return {node.name: ast.dump(node) for node in ast.walk(ast.parse(source))
            if isinstance(node, (ast.FunctionDef, ast.AsyncFunctionDef))
            and node.name in ('identity', 'status_for', 'enter')}
    if policies(candidate) != policies((SOURCE / 'aurora_sso.py').read_bytes()):
        raise RuntimeError('Deployed candidate differs from the committed identity policy.')


def write(data):
    metadata = TARGET.stat()
    descriptor, temporary = tempfile.mkstemp(prefix='.aurora-sso-', dir=TARGET.parent)
    try:
        with os.fdopen(descriptor, 'wb') as output:
            output.write(data)
            output.flush()
            os.fsync(output.fileno())
        os.chown(temporary, metadata.st_uid, metadata.st_gid)
        os.chmod(temporary, metadata.st_mode & 0o777)
        os.replace(temporary, TARGET)
    finally:
        if os.path.exists(temporary):
            os.unlink(temporary)


def ready():
    for attempt in range(20):
        try:
            with urllib.request.urlopen('http://127.0.0.1:8787/api/v1/health/ready', timeout=2) as result:
                if result.status == 200:
                    return
        except OSError:
            pass
        time.sleep(1)
    raise RuntimeError('Portal readiness check failed.')


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument('--expected-sha256', required=True)
    parser.add_argument('--commit')
    parser.add_argument('--check-only', action='store_true')
    parser.add_argument('--baseline', action='store_true')
    args = parser.parse_args()
    if args.baseline and not args.check_only:
        parser.error('--baseline requires --check-only')
    if not args.check_only and not re.fullmatch(r'[0-9a-f]{40}', args.commit or ''):
        parser.error('Deployment requires a full source commit.')
    if os.geteuid() != 0:
        raise RuntimeError('Run through the existing sudo maintenance connection.')
    with open('/var/lock/aurora-release.lock', 'a') as lock:
        fcntl.flock(lock, fcntl.LOCK_EX | fcntl.LOCK_NB)
        original = TARGET.read_bytes()
        if hashlib.sha256(original).hexdigest() != args.expected_sha256:
            raise RuntimeError('Deployed source changed; inspect before retrying.')
        candidate = original if args.baseline else candidate_source(original)
        if not args.baseline:
            verify_policy(candidate)
        checks(candidate)
        if TARGET.read_bytes() != original:
            raise RuntimeError('Deployed source changed during verification.')
        if args.check_only:
            print(json.dumps({'status': 'verified', 'candidate_sha256': hashlib.sha256(candidate).hexdigest()}))
            return
        backup = Path('/var/backups/nuxus-homepage') / ('aurora-admin-session-' + str(time.time_ns()))
        backup.mkdir(mode=0o700)
        saved = backup / 'aurora_sso.py'
        saved.write_bytes(original)
        saved.chmod(0o600)
        receipt = {'source_commit': args.commit, 'backup': str(backup),
            'previous_sha256': args.expected_sha256, 'candidate_sha256': hashlib.sha256(candidate).hexdigest()}
        try:
            write(candidate)
            subprocess.run(['systemctl', 'restart', 'nuxus-portal-api'], check=True)
            ready()
            if TARGET.read_bytes() != candidate:
                raise RuntimeError('Installed policy does not match the tested candidate.')
            receipt['status'] = 'verified'
        except BaseException:
            write(original)
            subprocess.run(['systemctl', 'restart', 'nuxus-portal-api'], check=True)
            ready()
            receipt['status'] = 'rolled_back'
            (backup / 'receipt.json').write_text(json.dumps(receipt))
            raise
        (backup / 'receipt.json').write_text(json.dumps(receipt))
        print(json.dumps(receipt))


if __name__ == '__main__':
    main()
