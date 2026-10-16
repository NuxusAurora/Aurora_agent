"""Publish the verified Setup without changing the client's EXE update contract."""
import argparse
import fcntl
import hashlib
import json
import os
from pathlib import Path
import shutil
import subprocess
import tempfile
import time
import urllib.error
import urllib.request
import uuid


def patch_download(text):
    replacements = {
        "file = base/version/'Aurora-win-x64.exe'": "file = base/version/f'Aurora-Setup-{version}-win-x64.exe'",
        "f'aurora/windows/{version}/Aurora-win-x64.exe'": "f'aurora/windows/{version}/{file.name}'",
        "return FileResponse(file, filename='Aurora-win-x64.exe')": "return FileResponse(file, filename=file.name)",
    }
    for old, new in replacements.items():
        if text.count(old) != 1:
            raise RuntimeError('Unexpected portal download source: ' + old)
        text = text.replace(old, new)
    compile(text, 'aurora_sso.py', 'exec')
    return text


def digest(path):
    with path.open('rb') as stream:
        return hashlib.file_digest(stream, 'sha256').hexdigest()


def check(source, changed):
    with tempfile.TemporaryDirectory(prefix='aurora-installer-check-') as directory:
        root = Path(directory)
        for name in ('portal', 'tests', 'migrations'):
            shutil.copytree(Path('/opt/nuxus-portal')/name, root/name,
                            ignore=shutil.ignore_patterns('__pycache__', '*.pyc'))
        (root/'portal/aurora_sso.py').write_text(changed)
        shutil.copyfile(source/'test_portal_sso.py', root/'tests/test_portal_sso.py')
        environment = dict(os.environ, PYTHONPATH=str(root), PYTHONDONTWRITEBYTECODE='1')
        subprocess.run(['/opt/nuxus-portal/.venv/bin/python', '-m', 'unittest',
                        'tests.test_portal_sso', 'tests.test_portal', 'tests.test_registration'],
                       cwd=root, env=environment, check=True)


def write(path, data):
    temporary = path.with_name(path.name + '.installer-' + uuid.uuid4().hex)
    try:
        temporary.write_bytes(data)
        temporary.chmod(0o644)
        os.replace(temporary, path)
    finally:
        temporary.unlink(missing_ok=True)


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument('--deploy', action='store_true')
    parser.add_argument('--expected-source', required=True)
    args = parser.parse_args()
    source = Path(__file__).resolve().parent
    live = Path('/opt/nuxus-portal/portal/aurora_sso.py')
    if digest(live) != args.expected_source:
        raise RuntimeError('Portal source changed; inspect before publishing')
    original = live.read_bytes()
    changed = patch_download(original.decode()).encode()
    check(source, changed.decode())
    if not args.deploy:
        print('Isolated portal installer checks passed; production unchanged')
        return
    if os.geteuid() != 0:
        raise RuntimeError('Deployment requires the configured sudo entry')
    with open('/var/lock/aurora-release.lock', 'a') as lock:
        fcntl.flock(lock, fcntl.LOCK_EX | fcntl.LOCK_NB)
        if digest(live) != args.expected_source:
            raise RuntimeError('Portal source changed during verification')
        metadata = json.loads((source/'installer.json').read_text())
        version = metadata['version']
        import re
        if not re.fullmatch(r'\d+\.\d+\.\d+', version):
            raise RuntimeError('Invalid version')
        base = Path('/opt/aurora-updates/windows')
        latest = json.loads((base/'latest.json').read_text())
        if latest['tag_name'] != 'v' + version:
            raise RuntimeError('Verified client release must be published first')
        name = f'Aurora-Setup-{version}-win-x64.exe'
        package = source/name
        target = base/version/name
        if target.exists() or digest(package) != metadata['sha256'] or package.stat().st_size != metadata['size']:
            raise RuntimeError('Installer exists or differs from validated package')
        backup = Path('/var/backups/aurora-updates')/('installer-' + uuid.uuid4().hex)
        backup.mkdir(mode=0o700)
        (backup/'aurora_sso.py').write_bytes(original)
        try:
            shutil.copyfile(package, target)
            target.chmod(0o644)
            if digest(target) != metadata['sha256']:
                raise RuntimeError('Installed Setup digest mismatch')
            write(live, changed)
            subprocess.run(['systemctl', 'restart', 'nuxus-portal-api'], check=True)
            for attempt in range(20):
                try:
                    with urllib.request.urlopen('http://127.0.0.1:8787/api/v1/health/ready', timeout=3) as response:
                        assert response.status == 200
                    break
                except Exception:
                    if attempt == 19:
                        raise
                    time.sleep(1)
            try:
                urllib.request.urlopen('http://127.0.0.1:8787/downloads/aurora/windows', timeout=5)
                raise RuntimeError('Anonymous download unexpectedly accepted')
            except urllib.error.HTTPError as error:
                if error.code != 401:
                    raise
        except BaseException:
            write(live, original)
            target.unlink(missing_ok=True)
            subprocess.run(['systemctl', 'restart', 'nuxus-portal-api'], check=False)
            raise
        receipt = dict(metadata, installer=str(target), backup=str(backup),
                       portal='active', anonymous_download=401, source_sha256=digest(live),
                       download='https://nuxusaurora.cn/downloads/aurora/windows')
        (backup/'receipt.json').write_text(json.dumps(receipt, indent=2))
        print(json.dumps(receipt))


if __name__ == '__main__':
    main()
