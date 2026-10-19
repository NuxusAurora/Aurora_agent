"""Sync LinkOS download copy with its current showcase description."""
import argparse
import hashlib
import json
from pathlib import Path
import re

VERSION = '20261019-linkos-copy1'
FILES = {'app.js': 'portal/app.js', 'tools-view.js': 'portal/tools-view.js', 'index.html': 'index.html'}


def sha(data):
    return hashlib.sha256(data).hexdigest()


def once(text, old, new):
    if text.count(old) != 1:
        raise ValueError('Unexpected source; no files changed: ' + old[:80])
    return text.replace(old, new, 1)


def patch(original):
    app, tools, html = (original[name].decode('utf-8') for name in FILES)
    article = re.search(r'<article\b[^>]*\bid="project-linkos"[^>]*>(.*?)</article>', app, re.S)
    description = re.search(r'<p class="showcase-description">([^<]+)</p>', article.group(1)) if article else None
    if not description:
        raise ValueError('Expected one LinkOS showcase description')
    tools = once(tools, '<h3>LinkOS</h3><p>手机与电脑互联</p>',
                 '<h3>LinkOS</h3><p>' + description.group(1) + '</p>')
    app, count = re.subn(r"from './tools-view\.js(?:\?[^']*)?'", "from './tools-view.js?v=" + VERSION + "'", app)
    if count != 1:
        raise ValueError('Expected one tools module import')
    html, count = re.subn(r'src="/portal/app\.js(?:\?[^"]*)?"', 'src="/portal/app.js?v=' + VERSION + '"', html)
    if count != 1:
        raise ValueError('Expected one app entry')
    return dict(zip(FILES, (value.encode('utf-8') for value in (app, tools, html))))


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--prepare', type=Path)
    parser.add_argument('--output', type=Path)
    parser.add_argument('--deploy', type=Path, help='Verified original SHA-256 values as JSON')
    args = parser.parse_args()
    if args.prepare and args.output and not args.deploy:
        original = {name: (args.prepare / name).read_bytes() for name in FILES}
        changed = patch(original)
        args.output.mkdir(parents=True, exist_ok=False)
        for name, data in changed.items():
            (args.output / name).write_bytes(data)
        print(json.dumps({'original': {name: sha(data) for name, data in original.items()},
                          'candidate': {name: sha(data) for name, data in changed.items()}}))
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
        original = {name: (root / relative).read_bytes() for name, relative in FILES.items()}
        if {name: sha(data) for name, data in original.items()} != expected:
            raise ValueError('Live files changed since validation; no files changed')
        changed = patch(original)
        backup = Path('/var/backups/nuxus-homepage') / VERSION
        backup.mkdir(mode=0o700)
        for name, data in original.items():
            (backup / name).write_bytes(data)
        try:
            for name in ('tools-view.js', 'app.js', 'index.html'):
                target = root / FILES[name]
                temporary = target.with_name(target.name + '.' + VERSION + '.tmp')
                temporary.write_bytes(changed[name])
                temporary.chmod(target.stat().st_mode)
                temporary.replace(target)
            if any((root / FILES[name]).read_bytes() != data for name, data in changed.items()):
                raise OSError('Installed files differ from candidate')
            receipt = {'status': 'installed', 'version': VERSION,
                       'sha256': {name: sha(data) for name, data in changed.items()}}
            (backup / 'installed.json').write_text(json.dumps(receipt, indent=2) + '\n')
        except BaseException:
            for name, data in original.items():
                (root / FILES[name]).write_bytes(data)
            raise
        finally:
            for name in FILES:
                target = root / FILES[name]
                target.with_name(target.name + '.' + VERSION + '.tmp').unlink(missing_ok=True)
        print(json.dumps(receipt))


if __name__ == '__main__':
    main()
