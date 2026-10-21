"""Attach the user-provided LinkOS film to the existing showcase player."""
import argparse
import hashlib
import json
from pathlib import Path
import re
import shutil
import urllib.request

VERSION = '20261020-linkos-promo1'
TEXT = ('portal/app.js', 'index.html')
SITE = Path('/var/www/nuxus-homepage/cn-current')


def sha(path):
    with path.open('rb') as stream:
        return hashlib.file_digest(stream, 'sha256').hexdigest()


def inside(root, relative):
    if not isinstance(relative, str) or Path(relative).is_absolute():
        raise ValueError('Expected a relative package path')
    target = root / relative
    if target.is_symlink() or not target.resolve().is_relative_to(root.resolve()):
        raise ValueError('Unsafe path: ' + str(target))
    return target


def prepare(snapshot, output, video, poster):
    movie = 'linkos-promo-' + sha(video)[:12] + '.mp4'
    cover = 'linkos-poster-4s-' + sha(poster)[:12] + '.jpg'
    original = {name: inside(snapshot, name).read_bytes() for name in TEXT}
    app = original['portal/app.js'].decode('utf-8')
    pattern = r'(<article\b[^>]*\bid="project-linkos"[^>]*>)(.*?)(</article>)'
    matches = list(re.finditer(pattern, app, re.S))
    if len(matches) != 1:
        raise ValueError('Expected one LinkOS card')
    card = matches[0]
    body, count = re.subn(
        r'<div class="showcase-media-pending"[^>]*>.*?</div>',
        "${video('linkos', 'LinkOS', '" + cover + "', '" + movie + "')}",
        card.group(2), flags=re.S)
    if count != 1 or 'showcase-video-linkos' in app or "video('linkos'" in app:
        raise ValueError('Expected the unmodified LinkOS media placeholder')
    app = app[:card.start(2)] + body + app[card.end(2):]
    html, count = re.subn(r'(src="/portal/app\.js)(?:\?[^" ]*)?"',
                          r'\1?v=' + VERSION + '"', original['index.html'].decode('utf-8'))
    if count != 1:
        raise ValueError('Expected one homepage app entry')
    output.mkdir(parents=True, exist_ok=False)
    changes = {}
    for relative, content in zip(TEXT, (app, html)):
        target = inside(output, relative)
        target.parent.mkdir(parents=True, exist_ok=True)
        target.write_bytes(content.encode('utf-8'))
        changes[relative] = {'before': hashlib.sha256(original[relative]).hexdigest(), 'after': sha(target)}
    payload = {}
    for source, name in ((video, movie), (poster, cover)):
        relative = 'assets/video/' + name
        target = inside(output, relative)
        target.parent.mkdir(parents=True, exist_ok=True)
        shutil.copyfile(source, target)
        payload[relative] = {'sha256': sha(target), 'size': target.stat().st_size}
    manifest = {'version': VERSION, 'changes': changes, 'payload': payload}
    (output / 'manifest.json').write_text(json.dumps(manifest, indent=2) + '\n', encoding='utf-8')
    print(json.dumps(manifest))


def public_sha(relative):
    with urllib.request.urlopen('https://nuxusaurora.cn/' + relative + '?v=' + VERSION, timeout=60) as response:
        if response.status != 200:
            raise OSError('Public asset unavailable: ' + relative)
        return hashlib.file_digest(response, 'sha256').hexdigest()


def install(package):
    import fcntl
    manifest = json.loads((package / 'manifest.json').read_text(encoding='utf-8'))
    if manifest['version'] != VERSION or set(manifest['changes']) != set(TEXT):
        raise ValueError('Unexpected package manifest')
    payload = manifest['payload']
    if (len(payload) != 2 or
            not any(re.fullmatch(r'assets/video/linkos-promo-[a-f0-9]{12}\.mp4', name) for name in payload) or
            not any(re.fullmatch(r'assets/video/linkos-poster-4s-[a-f0-9]{12}\.jpg', name) for name in payload)):
        raise ValueError('Unexpected LinkOS payload')
    for relative, info in payload.items():
        path = inside(package, relative)
        if sha(path) != info['sha256'] or path.stat().st_size != info['size']:
            raise ValueError('Payload differs from validated candidate: ' + relative)
    for relative, info in manifest['changes'].items():
        if sha(inside(package, relative)) != info['after']:
            raise ValueError('Candidate changed: ' + relative)
    with open('/var/lock/aurora-release.lock', 'a') as lock:
        fcntl.flock(lock, fcntl.LOCK_EX | fcntl.LOCK_NB)
        root = SITE.resolve(strict=True)
        if root.parent != Path('/var/www/nuxus-homepage/releases'):
            raise ValueError('Unexpected current release')
        for relative, info in manifest['changes'].items():
            if sha(inside(root, relative)) != info['before']:
                raise ValueError('Live source changed since validation: ' + relative)
        for relative in payload:
            if inside(root, relative).exists():
                raise ValueError('Asset already exists: ' + relative)
        backup = package / 'rollback'
        backup.mkdir(mode=0o700)
        originals = {name: inside(root, name).read_bytes() for name in TEXT}
        for relative, content in originals.items():
            target = inside(backup, relative)
            target.parent.mkdir(parents=True, exist_ok=True)
            target.write_bytes(content)
        installed = []
        try:
            for relative, info in payload.items():
                target = inside(root, relative)
                with target.open('xb') as stream:
                    installed.append(target)
                    stream.write(inside(package, relative).read_bytes())
                target.chmod(0o644)
                if public_sha(relative) != info['sha256']:
                    raise OSError('Public payload mismatch: ' + relative)
            for relative in TEXT:
                target = inside(root, relative)
                temporary = target.with_name(target.name + '.' + VERSION + '.tmp')
                with temporary.open('xb') as stream:
                    stream.write(inside(package, relative).read_bytes())
                temporary.chmod(target.stat().st_mode)
                temporary.replace(target)
            for relative, info in manifest['changes'].items():
                if public_sha(relative) != info['after']:
                    raise OSError('Public text mismatch: ' + relative)
        except BaseException:
            for relative, content in originals.items():
                target = inside(root, relative)
                temporary = target.with_name(target.name + '.' + VERSION + '.restore')
                temporary.write_bytes(content)
                temporary.chmod(target.stat().st_mode)
                temporary.replace(target)
            for target in installed:
                target.unlink(missing_ok=True)
            raise
        finally:
            for relative in TEXT:
                target = inside(root, relative)
                target.with_name(target.name + '.' + VERSION + '.tmp').unlink(missing_ok=True)
        receipt = {'status': 'installed', 'site': str(root), 'manifest': manifest}
        (package / 'installed.json').write_text(json.dumps(receipt, indent=2) + '\n', encoding='utf-8')
        print(json.dumps(receipt))


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--prepare', type=Path)
    parser.add_argument('--output', type=Path)
    parser.add_argument('--video', type=Path)
    parser.add_argument('--poster', type=Path)
    parser.add_argument('--deploy', type=Path)
    args = parser.parse_args()
    if args.prepare and args.output and args.video and args.poster and not args.deploy:
        prepare(args.prepare, args.output, args.video, args.poster)
    elif args.deploy and not any((args.prepare, args.output, args.video, args.poster)):
        install(args.deploy)
    else:
        parser.error('Use --prepare/--output/--video/--poster or --deploy')
