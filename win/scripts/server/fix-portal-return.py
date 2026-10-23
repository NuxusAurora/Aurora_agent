"""Restore existing homepage hash routes without changing authentication or permissions."""
import argparse
import hashlib
import json
import os
from pathlib import Path
import re

VERSION = '20261023-return-routes1'
FILES = ('portal/app.js', 'index.html', 'credits.html')


def once(text, old, new):
    if text.count(old) != 1:
        raise ValueError('Unexpected source anchor: ' + old)
    return text.replace(old, new, 1)


def patch_app(text):
    text = once(text, 'function enterDashboard(){', "function enterDashboard(page='showcase'){")
    text = once(text, "particles.refresh();navigate('showcase',true);", 'particles.refresh();navigate(page,true);')
    text = once(text,
        "window.addEventListener('hashchange',()=>{if(inDashboard&&pageTitles[location.hash.slice(1)])navigate(location.hash.slice(1),false);});",
        """// Only existing public pages may bypass the account entrance. APIs retain authorization.
function restorePageRoute(){
 if(location.pathname!=='/'||verificationToken)return false;
 const page=location.hash.slice(1);
 if(!Object.hasOwn(pageTitles,page))return false;
 if(inDashboard)navigate(page,false);else enterDashboard(page);
 return true;
}
window.addEventListener('hashchange',restorePageRoute);""")
    text = once(text, "if(!pageTitles[page])page='showcase';", "if(!Object.hasOwn(pageTitles,page))page='showcase';")
    return once(text, 'gateReveal.open();\nawait refreshSession();renderAccount();',
        'await refreshSession();renderAccount();\nif(!restorePageRoute())gateReveal.open();')


def patch_index(text):
    result, count = re.subn(r'src="/portal/app\.js(?:\?[^\"]*)?"',
                            f'src="/portal/app.js?v={VERSION}"', text)
    if count != 1:
        raise ValueError('Expected one homepage app module')
    return result


def patch_credits(text):
    return once(text, '<a href="./">返回导览</a>', '<a href="/#metaverse">返回导览</a>')


def sha(data):
    return hashlib.sha256(data).hexdigest()


def atomic(path, data):
    metadata = path.stat()
    temporary = path.with_name(path.name + '.return-routes.tmp')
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
    parser.add_argument('--snapshot', type=Path, help='Local snapshot containing app.js, index.html and credits.html')
    parser.add_argument('--output', type=Path)
    parser.add_argument('--deploy', help='Exact baseline digest from the verified candidate')
    args = parser.parse_args()
    if args.snapshot:
        if args.deploy or not args.output:
            parser.error('Local preparation requires --output and forbids --deploy')
        root = args.snapshot
        paths = {name: root / Path(name).name for name in FILES}
        lock = None
    else:
        import fcntl
        lock = open('/var/lock/aurora-release.lock', 'a')
        fcntl.flock(lock, fcntl.LOCK_EX | fcntl.LOCK_NB)
        root = Path('/var/www/nuxus-homepage/cn-current').resolve(strict=True)
        if root.parent != Path('/var/www/nuxus-homepage/releases'):
            raise ValueError('Unexpected live site root')
        paths = {name: root / name for name in FILES}
    try:
        original = {name: path.read_bytes() for name, path in paths.items()}
        changed = {
            'portal/app.js': patch_app(original['portal/app.js'].decode('utf-8')).encode('utf-8'),
            'index.html': patch_index(original['index.html'].decode('utf-8')).encode('utf-8'),
            'credits.html': patch_credits(original['credits.html'].decode('utf-8')).encode('utf-8'),
        }
        before = {name: sha(data) for name, data in original.items()}
        baseline = sha(json.dumps(before, sort_keys=True).encode())
        if args.output:
            args.output.mkdir(parents=True, exist_ok=True)
            for name, data in changed.items():
                (args.output / Path(name).name).write_bytes(data)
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
        print(json.dumps({'status': 'installed' if args.deploy else 'prepared', 'version': VERSION,
                          'baseline': baseline, 'before': before,
                          'after': {name: sha(data) for name, data in changed.items()}}))
    finally:
        if lock:
            lock.close()


if __name__ == '__main__':
    main()
