"""Add Aurora to the tools showcase and apply the requested LinkOS slogan."""
import argparse
import hashlib
import json
from pathlib import Path
import re

VERSION = '20261019-tool-copy1'
SLOGAN = '将Android与Windows的体验与iphone和mac比肩'
FILES = {'app.js': 'portal/app.js', 'tools-view.js': 'portal/tools-view.js', 'index.html': 'index.html'}


def once(text, old, new):
    if text.count(old) != 1:
        raise ValueError('Unexpected homepage source; no files changed: ' + old[:80])
    return text.replace(old, new, 1)


def patch(original):
    app, tools, html = (original[name].decode('utf-8') for name in FILES)
    app = once(app, '<span>工具 <small>(2)</small></span>', '<span>工具 <small>(3)</small></span>')
    anchor = "        ${jump('project-linkos', 'LinkOS', 'tool', 'tools')}"
    app = once(app, anchor, "        ${jump('project-aurora', 'Aurora', 'tool', 'tools')}\n" + anchor)
    mark = re.search(r'<div class="aurora-tool-mark" aria-hidden="true">(.*?)</div>', tools)
    if not mark:
        raise ValueError('Existing Aurora brand mark missing')
    mark_svg = once(mark.group(1), 'style="stroke:none"',
                    'style="fill:currentColor;stroke:none;width:64px;height:64px"')
    card = '''        <article class="showcase-project showcase-project--small" id="project-aurora" data-project-category="tools" hidden aria-labelledby="project-aurora-title">
          <div class="showcase-project-copy">
            <p class="showcase-project-handle">${glyph('link')}<span>#aurora</span></p>
            <h3 id="project-aurora-title" tabindex="-1">Aurora</h3>
            <p class="showcase-description">个人终端AI助手</p>
            ${tags(['工具', 'Windows'])}
            <button class="showcase-watch" type="button" data-route="tools">${glyph('download')}<span>前往下载</span>${glyph('arrow')}</button>
          </div>
          <div class="showcase-media-pending" aria-hidden="true">''' + mark_svg + '''</div>
        </article>
'''
    anchor = '        <article class="showcase-project showcase-project--small" id="project-linkos"'
    app = once(app, anchor, card + anchor)
    app = once(app, '面向 Windows 与 Android 的跨设备协同工具。', SLOGAN)
    tools = once(tools, '<h3>LinkOS</h3><p>手机与电脑互联</p>', '<h3>LinkOS</h3><p>' + SLOGAN + '</p>')
    app, count = re.subn(r"from './tools-view\.js(?:\?[^']*)?'", "from './tools-view.js?v=" + VERSION + "'", app)
    if count != 1:
        raise ValueError('Expected one tools module import')
    html, count = re.subn(r'src="/portal/app\.js(?:\?[^\"]*)?"', 'src="/portal/app.js?v=' + VERSION + '"', html)
    if count != 1:
        raise ValueError('Expected one app entry')
    return dict(zip(FILES, (value.encode('utf-8') for value in (app, tools, html))))


def sha(data):
    return hashlib.sha256(data).hexdigest()


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--prepare', type=Path)
    parser.add_argument('--output', type=Path)
    parser.add_argument('--deploy', type=Path, help='JSON object of verified original SHA-256 values')
    args = parser.parse_args()
    if args.prepare and args.output and not args.deploy:
        changed = patch({name: (args.prepare / name).read_bytes() for name in FILES})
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
        changed = patch(original)
        backup = Path('/var/backups/nuxus-homepage') / VERSION
        backup.mkdir(mode=0o700)
        for name, data in original.items():
            (backup / name).write_bytes(data)
        try:
            # Dependencies first, then their cache-busted entry points.
            for name in ('tools-view.js', 'app.js', 'index.html'):
                target = root / FILES[name]
                temporary = target.with_name(target.name + '.' + VERSION + '.tmp')
                temporary.write_bytes(changed[name])
                temporary.chmod(target.stat().st_mode)
                temporary.replace(target)
            if any((root / FILES[name]).read_bytes() != data for name, data in changed.items()):
                raise OSError('Installed files did not match verified candidate')
            receipt = {'status': 'installed', 'version': VERSION, 'site': str(root),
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
