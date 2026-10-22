"""Prepare and deploy only the Aurora trial notice, preserving live site hooks."""
import argparse
import ast
import hashlib
import json
import os
from pathlib import Path
import re
import subprocess
import time
import urllib.request

VERSION = '20261021-token-trial1'
SITE = Path('/var/www/nuxus-homepage/cn-current')
PORTAL = Path('/opt/nuxus-portal/portal/aurora_sso.py')
FILES = {'app.js': 'portal/app.js', 'tools-view.js': 'portal/tools-view.js', 'index.html': 'index.html'}
NOTICE = '目前暂未开放 Token 购买。如需试用，请联系 <a href="mailto:jacky2007a@outlook.com">jacky2007a@outlook.com</a>。'


def sha(data):
    return hashlib.sha256(data).hexdigest()


def once(text, old, new):
    if text.count(old) != 1:
        raise ValueError('Expected unique notice anchor: ' + old[:80])
    return text.replace(old, new, 1)


def patch(original, proxy_source):
    app = original['app.js'].decode()
    pattern = r'(<article\b[^>]*\bid="project-aurora"[^>]*>)(.*?)(</article>)'
    matches = list(re.finditer(pattern, app, re.S))
    if len(matches) != 1:
        raise ValueError('Expected one Aurora showcase card')
    card = matches[0]
    body = once(card[2], '<p class="showcase-description">个人终端AI助手</p>',
                '<p class="showcase-description">个人终端AI助手</p><p class="showcase-description" data-aurora-trial>' + NOTICE + '</p>')
    app = app[:card.start(2)] + body + app[card.end(2):]
    app, count = re.subn(r'(tools-view\.js)(?:\?[^\x27\"]*)?([\x27\"])', r'\1?v=' + VERSION + r'\2', app)
    if count != 1:
        raise ValueError('Expected one tools module import')
    tools = once(original['tools-view.js'].decode(), '<h3>Aurora</h3><p>个人终端AI助手</p>',
                 '<h3>Aurora</h3><p>个人终端AI助手</p><p data-aurora-trial>' + NOTICE + '</p>')
    html, count = re.subn(r'src="/portal/app\.js(?:\?[^\"]*)?"', 'src="/portal/app.js?v=' + VERSION + '"', original['index.html'].decode())
    if count != 1:
        raise ValueError('Expected one app entry')
    proxy = original['aurora_sso.py'].decode()
    # Copy only the reviewed client HTML adaptation; preserve all deployed identity/download hooks.
    start = "        if area == 'client' and path == '' and result.status_code == 200:\n"
    end = "        if area in ('client', 'admin') and path == '' and result.status_code == 200:\n"
    block = proxy_source.split(start, 1)[1].split(end, 1)[0]
    old = proxy.split(start, 1)[1].split(end, 1)[0]
    if 'mailto:jacky2007a@outlook.com' in old:
        raise ValueError('Trial notice already installed')
    proxy = once(proxy, start + old + end, start + block + end)
    ast.parse(proxy)
    return {name: value.encode() for name, value in zip(
        ('app.js', 'tools-view.js', 'index.html', 'aurora_sso.py'), (app, tools, html, proxy))}


def atomic(target, data):
    metadata = target.stat()
    temporary = target.with_name(target.name + '.' + VERSION + '.tmp')
    try:
        with temporary.open('xb') as output:
            output.write(data)
            output.flush()
            os.fsync(output.fileno())
        os.chmod(temporary, metadata.st_mode & 0o777)
        os.chown(temporary, metadata.st_uid, metadata.st_gid)
        os.replace(temporary, target)
    finally:
        temporary.unlink(missing_ok=True)


def ready():
    for _ in range(20):
        try:
            with urllib.request.urlopen('http://127.0.0.1:8787/api/v1/health/ready', timeout=2) as result:
                if result.status == 200:
                    return
        except OSError:
            pass
        time.sleep(1)
    raise RuntimeError('Portal readiness failed')


def deploy(package):
    import fcntl
    manifest = json.loads((package / 'manifest.json').read_text())
    names = {*FILES, 'aurora_sso.py'}
    if set(manifest['before']) != names or set(manifest['after']) != names:
        raise ValueError('Unexpected manifest')
    with open('/var/lock/aurora-release.lock', 'a') as lock:
        fcntl.flock(lock, fcntl.LOCK_EX | fcntl.LOCK_NB)
        root = SITE.resolve(strict=True)
        if root.parent != Path('/var/www/nuxus-homepage/releases'):
            raise ValueError('Unexpected current site')
        targets = {name: root / relative for name, relative in FILES.items()}
        targets['aurora_sso.py'] = PORTAL
        original = {name: target.read_bytes() for name, target in targets.items()}
        changed = {name: (package / name).read_bytes() for name in names}
        if {n: sha(d) for n, d in original.items()} != manifest['before']:
            raise ValueError('Live baseline changed; no files written')
        if {n: sha(d) for n, d in changed.items()} != manifest['after']:
            raise ValueError('Candidate changed; no files written')
        backup = package / 'rollback'
        backup.mkdir(mode=0o700)
        for name, data in original.items():
            (backup / name).write_bytes(data)
        try:
            for name, target in targets.items():
                atomic(target, changed[name])
            subprocess.run(['systemctl', 'restart', 'nuxus-portal-api'], check=True)
            ready()
            for name, relative in FILES.items():
                with urllib.request.urlopen('https://nuxusaurora.cn/' + relative + '?v=' + VERSION, timeout=30) as response:
                    if sha(response.read()) != manifest['after'][name]:
                        raise RuntimeError('Public file differs: ' + name)
        except BaseException:
            for name, target in targets.items():
                atomic(target, original[name])
            subprocess.run(['systemctl', 'restart', 'nuxus-portal-api'], check=True)
            ready()
            raise
        print(json.dumps({'status': 'installed', 'version': VERSION, 'sha256': manifest['after']}))


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--prepare', type=Path)
    parser.add_argument('--output', type=Path)
    parser.add_argument('--proxy-source', type=Path)
    parser.add_argument('--deploy', type=Path)
    args = parser.parse_args()
    if args.prepare and args.output and args.proxy_source and not args.deploy:
        original = {name: (args.prepare / name).read_bytes() for name in (*FILES, 'aurora_sso.py')}
        changed = patch(original, args.proxy_source.read_text(encoding='utf-8'))
        args.output.mkdir(parents=True, exist_ok=False)
        for name, data in changed.items():
            (args.output / name).write_bytes(data)
        manifest = {'before': {n: sha(d) for n, d in original.items()}, 'after': {n: sha(d) for n, d in changed.items()}}
        (args.output / 'manifest.json').write_text(json.dumps(manifest, indent=2))
        print(json.dumps(manifest))
    elif args.deploy and not any((args.prepare, args.output, args.proxy_source)):
        deploy(args.deploy)
    else:
        parser.error('Use --prepare/--output/--proxy-source or --deploy')
