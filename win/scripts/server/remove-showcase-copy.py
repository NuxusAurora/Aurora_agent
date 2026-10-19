"""Remove requested showcase captions without leaving empty containers."""
import argparse
import hashlib
import json
from pathlib import Path
import re

VERSION = '20261019-showcase-copy-removed1'
HINT_VERSION = '20261019-showcase-hint-removed1'
FILES = {'app.js': 'portal/app.js', 'index.html': 'index.html'}


def patch(original, navigation_hint=False):
    app = original['app.js'].decode('utf-8')
    html = original['index.html'].decode('utf-8')
    captions = (
        '        <p class="showcase-navigation-hint">选择分类，再点击作品跳转 ${glyph(\'chevron\')}</p>\n',
    ) if navigation_hint else (
        '<p>探索我创造的世界，每一个作品都是一次新的尝试。</p>',
        '    <p class="showcase-footnote">作品持续更新中，欢迎慢慢探索。</p>\n',
    )
    for old in captions:
        if app.count(old) != 1:
            raise ValueError('Expected exactly one caption; no files changed')
        app = app.replace(old, '', 1)
    html, count = re.subn(r'src="/portal/app\.js(?:\?[^\"]*)?"',
                          'src="/portal/app.js?v=' + (HINT_VERSION if navigation_hint else VERSION) + '"', html)
    if count != 1:
        raise ValueError('Expected exactly one app entry; no files changed')
    return {'app.js': app.encode('utf-8'), 'index.html': html.encode('utf-8')}


def sha(data):
    return hashlib.sha256(data).hexdigest()


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--prepare', type=Path)
    parser.add_argument('--output', type=Path)
    parser.add_argument('--deploy', type=Path, help='Verified original SHA-256 JSON')
    parser.add_argument('--navigation-hint', action='store_true', help='Remove only the category navigation hint')
    args = parser.parse_args()
    version = HINT_VERSION if args.navigation_hint else VERSION
    if args.prepare and args.output and not args.deploy:
        changed = patch({name: (args.prepare / name).read_bytes() for name in FILES}, args.navigation_hint)
        args.output.mkdir(parents=True, exist_ok=False)
        for name, data in changed.items():
            (args.output / name).write_bytes(data)
        print(json.dumps({name: sha(data) for name, data in changed.items()}))
        return
    if not args.deploy or args.prepare or args.output:
        parser.error('Use --prepare/--output or --deploy <verified-hashes.json>')
    import fcntl
    expected = json.loads(args.deploy.read_text(encoding='utf-8'))
    with open('/var/lock/aurora-release.lock', 'a') as lock:
        fcntl.flock(lock, fcntl.LOCK_EX | fcntl.LOCK_NB)
        root = Path('/var/www/nuxus-homepage/cn-current').resolve(strict=True)
        if root.parent != Path('/var/www/nuxus-homepage/releases'):
            raise ValueError('Unexpected current release path')
        original = {name: (root / path).read_bytes() for name, path in FILES.items()}
        if {name: sha(data) for name, data in original.items()} != expected:
            raise ValueError('Live files changed since validation; no files changed')
        changed = patch(original, args.navigation_hint)
        backup = Path('/var/backups/nuxus-homepage') / version
        backup.mkdir(mode=0o700)
        for name, data in original.items():
            (backup / name).write_bytes(data)
        try:
            for name, data in changed.items():
                target = root / FILES[name]
                temporary = target.with_name(target.name + '.' + version + '.tmp')
                temporary.write_bytes(data)
                temporary.chmod(target.stat().st_mode)
                temporary.replace(target)
            if any((root / FILES[name]).read_bytes() != data for name, data in changed.items()):
                raise OSError('Installed files did not match verified candidate')
            receipt = {'status': 'installed', 'version': version, 'site': str(root),
                       'sha256': {name: sha(data) for name, data in changed.items()}}
            (backup / 'installed.json').write_text(json.dumps(receipt, indent=2) + '\n')
        except BaseException:
            for name, data in original.items():
                (root / FILES[name]).write_bytes(data)
            raise
        finally:
            for name in FILES:
                target = root / FILES[name]
                target.with_name(target.name + '.' + version + '.tmp').unlink(missing_ok=True)
        print(json.dumps(receipt))


if __name__ == '__main__':
    main()
