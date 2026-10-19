"""Prepare, install, then explicitly clean current-site Fold-Castle media."""
import argparse
import hashlib
import json
from pathlib import Path
import re
import shutil
import urllib.request

VERSION = '20261019-foldcastle-film1'
SITE = Path('/var/www/nuxus-homepage/cn-current')
OLD = ('slapjam-homepage.mp4', 'slapjam-homepage.webm', 'slapjam-poster.jpg')


def digest(path):
    with path.open('rb') as stream:
        return hashlib.file_digest(stream, 'sha256').hexdigest()


def public_digest(relative):
    url = 'https://nuxusaurora.cn/' + relative + '?v=' + VERSION
    with urllib.request.urlopen(url, timeout=60) as response:
        assert response.status == 200
        return hashlib.file_digest(response, 'sha256').hexdigest()


def inside(root, relative):
    path = root / relative
    if path.is_symlink() or not path.resolve().is_relative_to(root.resolve()):
        raise ValueError('Unsafe path: ' + str(path))
    return path


def prepare(snapshot, output, video, poster):
    output.mkdir(parents=True, exist_ok=False)
    media = 'foldcastle-spring-' + digest(video)[:12]
    replacements = dict(zip(OLD, (media + '.mp4', media + '.mp4', media + '.jpg')))
    changes = {}
    for path in sorted(snapshot.rglob('*')):
        if not path.is_file():
            continue
        relative = path.relative_to(snapshot).as_posix()
        original = path.read_text(encoding='utf-8')
        updated = original
        for old, new in replacements.items():
            updated = updated.replace(old, new)
        if path.suffix == '.html':
            updated = re.sub(r'(src=["\'](?:/|\./)portal/app\.js)(?:\?[^"\']*)?',
                             rf'\1?v={VERSION}', updated)
            updated = re.sub(r'(src=["\']\./assets/(?:index-DcOioU9T|house-auto-enter-20261014|hall-recovered-videos-20261014|house-far-to-near-20261014)\.js)(?:\?[^"\']*)?',
                             rf'\1?v={VERSION}', updated)
        if updated != original:
            target = inside(output, relative)
            target.parent.mkdir(parents=True, exist_ok=True)
            target.write_bytes(updated.encode('utf-8'))
            changes[relative] = {'before': digest(path), 'after': digest(target)}
    assert 'portal/app.js' in changes and 'index.html' in changes
    payload = {}
    for origin, name in ((video, media + '.mp4'), (poster, media + '.jpg')):
        relative = 'assets/video/' + name
        target = inside(output, relative)
        target.parent.mkdir(parents=True, exist_ok=True)
        shutil.copyfile(origin, target)
        payload[relative] = {'sha256': digest(target), 'size': target.stat().st_size}
    manifest = {'version': VERSION, 'changes': changes, 'payload': payload}
    (output / 'manifest.json').write_text(json.dumps(manifest, indent=2), encoding='utf-8')
    print(json.dumps(manifest))


def install(package, clean=False):
    import fcntl
    manifest = json.loads((package / 'manifest.json').read_text())
    assert manifest['version'] == VERSION
    with open('/var/lock/aurora-release.lock', 'a') as lock:
        fcntl.flock(lock, fcntl.LOCK_EX | fcntl.LOCK_NB)
        root = SITE.resolve(strict=True)
        assert root.parent == Path('/var/www/nuxus-homepage/releases')
        for relative, info in manifest['payload'].items():
            assert digest(inside(package, relative)) == info['sha256']
        for relative, info in manifest['changes'].items():
            assert digest(inside(package, relative)) == info['after']
            assert digest(inside(root, relative)) == info['after' if clean else 'before'], 'Live source changed: ' + relative
        if clean:
            for path in root.rglob('*'):
                if path.is_file() and path.suffix in ('.js', '.json', '.html'):
                    assert not any(old in path.read_text() for old in OLD), 'Old media still referenced: ' + str(path)
            for relative, info in manifest['payload'].items():
                assert digest(inside(root, relative)) == info['sha256']
            paths = [inside(root, 'assets/video/' + name) for name in OLD]
            for proc in Path('/proc').iterdir():
                if not proc.name.isdigit():
                    continue
                try:
                    for fd in (proc / 'fd').iterdir():
                        try:
                            assert fd.resolve(strict=True) not in paths, 'Old media download active'
                        except FileNotFoundError:
                            pass
                except FileNotFoundError:
                    pass
            removed = []
            for path in paths:
                size = path.stat().st_size
                path.unlink()
                removed.append({'path': str(path), 'bytes': size})
            assert all(not path.exists() for path in paths)
            print(json.dumps({'status': 'cleaned', 'version': VERSION, 'deleted': removed}))
            return
        originals = {relative: inside(root, relative).read_bytes() for relative in manifest['changes']}
        backup = package / 'rollback'
        backup.mkdir(mode=0o700)
        for relative, content in originals.items():
            target = inside(backup, relative)
            target.parent.mkdir(parents=True, exist_ok=True)
            target.write_bytes(content)
        try:
            for relative, info in manifest['payload'].items():
                target = inside(root, relative)
                assert not target.exists(), 'Destination already exists'
                shutil.copyfile(inside(package, relative), target)
                target.chmod(0o644)
                assert public_digest(relative) == info['sha256']
            for relative in manifest['changes']:
                target = inside(root, relative)
                temporary = target.with_name(target.name + '.foldcastle-tmp')
                assert not temporary.exists()
                temporary.write_bytes(inside(package, relative).read_bytes())
                temporary.chmod(0o644)
                temporary.replace(target)
            for relative, info in manifest['changes'].items():
                assert public_digest(relative) == info['after'], 'Public readback mismatch: ' + relative
        except BaseException:
            for relative, content in originals.items():
                inside(root, relative).write_bytes(content)
            raise
        print(json.dumps({'status': 'installed', 'site': str(root), 'manifest': manifest}))


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--prepare', type=Path)
    parser.add_argument('--output', type=Path)
    parser.add_argument('--video', type=Path)
    parser.add_argument('--poster', type=Path)
    parser.add_argument('--deploy', type=Path)
    parser.add_argument('--clean', type=Path)
    args = parser.parse_args()
    if args.prepare and args.output and args.video and args.poster:
        prepare(args.prepare, args.output, args.video, args.poster)
    elif args.deploy or args.clean:
        install(args.deploy or args.clean, clean=bool(args.clean))
    else:
        parser.error('Use --prepare/--output/--video/--poster, --deploy, or --clean')
