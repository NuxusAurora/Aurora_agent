"""Remove download actions only from the six existing project announcement pages."""
import argparse
import fcntl
import hashlib
import json
import os
from pathlib import Path
import re

PROJECTS = ('aurora', 'fold-castle', 'linkos', 'mp3cut', 'xiaobai', 'yuanqi')
ROOT = Path('/var/www/nuxus-homepage/cn-current')


def patch(data):
    text = data.decode('utf-8')
    result, count = re.subn(r'<div class="actions">(?:(?!</div>).)*</div>', '', text, flags=re.S)
    if count > 1 or ' download' in result:
        raise ValueError('Expected at most one download action group and no remaining downloads')
    return result.encode('utf-8')


def sha(data):
    return hashlib.sha256(data).hexdigest()


def atomic(path, data):
    metadata = path.stat()
    temporary = path.with_suffix('.remove-download.tmp')
    try:
        with temporary.open('xb') as output:
            output.write(data)
            output.flush()
            os.fsync(output.fileno())
        os.chmod(temporary, metadata.st_mode & 0o777)
        os.chown(temporary, metadata.st_uid, metadata.st_gid)
        os.replace(temporary, path)
    finally:
        temporary.unlink(missing_ok=True)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--deploy', help='Expected SHA256 of the before manifest from a dry run')
    args = parser.parse_args()
    with open('/var/lock/aurora-release.lock', 'a') as lock:
        fcntl.flock(lock, fcntl.LOCK_EX | fcntl.LOCK_NB)
        root = ROOT.resolve(strict=True)
        if root.parent != Path('/var/www/nuxus-homepage/releases'):
            raise ValueError('Unexpected site root')
        paths = {name: root / 'projects' / name / 'updates/index.html' for name in PROJECTS}
        original = {name: path.read_bytes() for name, path in paths.items()}
        changed = {name: patch(data) for name, data in original.items()}
        if not any(changed[name] != original[name] for name in PROJECTS):
            raise ValueError('No download actions to remove')
        before = {name: sha(data) for name, data in original.items()}
        baseline = sha(json.dumps(before, sort_keys=True).encode())
        if args.deploy:
            if args.deploy != baseline:
                raise ValueError('Live baseline changed; nothing written')
            try:
                for name, path in paths.items():
                    atomic(path, changed[name])
                assert all(path.read_bytes() == changed[name] for name, path in paths.items())
            except BaseException:
                for name, path in paths.items():
                    atomic(path, original[name])
                raise
        print(json.dumps({'status': 'installed' if args.deploy else 'prepared',
                          'baseline': baseline, 'before': before,
                          'after': {name: sha(data) for name, data in changed.items()}}))


if __name__ == '__main__':
    main()
