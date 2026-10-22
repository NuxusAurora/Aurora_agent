"""Replace the LinkOS development tag with its existing download route."""
import argparse
import hashlib
import json
from pathlib import Path
import re

VERSION = '20261021-linkos-download1'
FILES = {'app.js': 'portal/app.js', 'index.html': 'index.html'}


def sha(data):
    return hashlib.sha256(data).hexdigest()


def once(text, old, new):
    if text.count(old) != 1:
        raise ValueError('Unexpected source; no files changed: ' + old[:80])
    return text.replace(old, new, 1)


def patch(original):
    app, html = (original[name].decode('utf-8') for name in FILES)
    pattern = r'(<article\b[^>]*\bid="project-linkos"[^>]*>)(.*?)(</article>)'
    matches = list(re.finditer(pattern, app, re.S))
    if len(matches) != 1:
        raise ValueError('Expected one LinkOS card')
    match = matches[0]
    old = "${tags(['工具', '开发中'])}"
    button = "<button class=\"showcase-watch\" type=\"button\" data-route=\"tools\">${glyph('download')}<span>前往下载</span>${glyph('arrow')}</button>"
    card = once(match.group(2), old, "${tags(['工具'])}\n            " + button)
    app = app[:match.start(2)] + card + app[match.end(2):]
    html, count = re.subn(r'src="/portal/app\.js(?:\?[^"]*)?"', 'src="/portal/app.js?v=' + VERSION + '"', html)
    if count != 1:
        raise ValueError('Expected one app entry')
    return {'app.js': app.encode('utf-8'), 'index.html': html.encode('utf-8')}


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
            for name in ('app.js', 'index.html'):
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
