"""Publish the verified YuanQi installer using the existing portal download gate."""
import argparse
import ast
import hashlib
import json
import os
from pathlib import Path
import re
import shutil
import subprocess
import tempfile
import time
import urllib.request

VERSION = '20261022-yuanqi1023'
INSTALLER = 'YuanQi-Setup-1.0.1023-x64.msi'
DOWNLOAD = 'yuanqi/1.0.1023/' + INSTALLER
SIZE = 136052736
DIGEST = 'c8b4f881aea041ec93323e08cfe531acad3df63dae2f4e0ef9030270245651cc'
FILES = {'app.js': 'portal/app.js', 'tools-view.js': 'portal/tools-view.js', 'index.html': 'index.html',
         'announcement.html': 'projects/yuanqi/updates/index.html'}


def sha(data):
    return hashlib.sha256(data).hexdigest()


def once(text, old, new):
    if text.count(old) != 1:
        raise ValueError('Unexpected source; no files changed: ' + old[:70])
    return text.replace(old, new, 1)


def patch(original):
    app, tools, html, backend = (original[name].decode('utf-8') for name in ('app.js', 'tools-view.js', 'index.html', 'aurora_sso.py'))
    article = re.search(r'<article\b[^>]*\bid="project-yuanqi"[^>]*>.*?</article>', app, re.S)
    if not article or app.count('id="project-yuanqi"') != 1:
        raise ValueError('Expected exactly one YuanQi game article')
    anchor = "${tags(['3D 游戏', '探索冒险', '即时战斗', '回合策略'])}"
    button = '<button class="showcase-watch" type="button" data-route="tools">${glyph(\'download\')}<span>前往下载</span>${glyph(\'arrow\')}</button>'
    changed = once(article.group(), anchor, anchor + '\n          ' + button)
    app = app[:article.start()] + changed + app[article.end():]
    card = ('<article class="aurora-tool" id="yuanqi-download"><div class="aurora-tool-copy">'
            '<h3><a data-project-announcement href="/projects/yuanqi/updates/">元气</a></h3><p>3D 游戏 · 探索冒险</p><span>1.0.1023 · 130 MB</span>'
            '<a class="project-notice-link" data-project-announcement href="/projects/yuanqi/updates/">更新公告</a>'
            '</div><div class="aurora-tool-action"><a class="button primary" href="/downloads/'
            + DOWNLOAD + '" download>下载 Windows 版</a><small>Windows 10 / 11 · x64</small></div></article>')
    tools = once(tools, '<section class="tools-page"><h2>下载</h2>', '<section class="tools-page"><h2>下载</h2>' + card)
    app, count = re.subn(r"from './tools-view\.js(?:\?[^']*)?'", "from './tools-view.js?v=" + VERSION + "'", app)
    if count != 1:
        raise ValueError('Expected one tools import')
    html, count = re.subn(r'src="/portal/app\.js(?:\?[^"]*)?"', 'src="/portal/app.js?v=' + VERSION + '"', html)
    if count != 1:
        raise ValueError('Expected one homepage entry')
    allowed = re.search(r'(?m)^        allowed = (\{[^\n]+\})$', backend)
    if not allowed or DOWNLOAD in ast.literal_eval(allowed.group(1)):
        raise ValueError('Unexpected download whitelist or installer already registered')
    replacement = allowed.group(1)[:-1] + ', ' + repr(DOWNLOAD) + ':' + repr(INSTALLER) + '}'
    backend = backend[:allowed.start(1)] + replacement + backend[allowed.end(1):]
    compile(backend, 'aurora_sso.py', 'exec')
    announcement = original['announcement.html'].decode('utf-8')
    release = ('<article id="windows-1-0-1023"><h2>Windows 1.0.1023</h2>'
               '<p class="meta"><time datetime="2026-10-22">2026 年 10 月 22 日</time> · Windows x64</p>'
               '<ul><li>提供完整 Windows 安装包，包含双刀连斩与相关招式演出。</li>'
               '<li>包含绝世龙爪、封面与首页检查更新入口。</li>'
               '<li>1.0.1022 安装版可从首页检查更新；更早测试版使用完整安装包。</li></ul>'
               '<p><a href="/downloads/' + DOWNLOAD + '" download>下载 Windows 1.0.1023</a></p></article>')
    announcement = once(announcement, '<article id="first-release">', release + '<article id="first-release">')
    return dict(zip(('app.js', 'tools-view.js', 'index.html', 'aurora_sso.py', 'announcement.html'),
                    (v.encode('utf-8') for v in (app, tools, html, backend, announcement))))


def write_atomic(path, data):
    temporary = path.with_name(path.name + '.' + VERSION + '.tmp')
    try:
        with temporary.open('xb') as stream:
            stream.write(data)
        temporary.chmod(path.stat().st_mode)
        os.replace(temporary, path)
    finally:
        temporary.unlink(missing_ok=True)


def ready():
    for attempt in range(30):
        try:
            with urllib.request.urlopen('http://127.0.0.1:8787/api/v1/health/ready', timeout=2) as response:
                if response.status == 200:
                    return
        except (OSError, urllib.error.URLError):
            pass
        time.sleep(.2)
    raise RuntimeError('Portal readiness failed')


def check_isolated(source):
    with tempfile.TemporaryDirectory(prefix='yuanqi-route-') as directory:
        root = Path(directory)
        for name in ('portal', 'tests', 'migrations'):
            shutil.copytree(Path('/opt/nuxus-portal') / name, root / name,
                            ignore=shutil.ignore_patterns('__pycache__', '*.pyc'))
        shutil.copyfile(source / 'aurora_sso.py', root / 'portal/aurora_sso.py')
        for name in ('test_portal_sso.py', 'test_yuanqi_route.py'):
            shutil.copyfile(source / name, root / 'tests' / name)
        environment = dict(os.environ, PYTHONPATH=str(root), PYTHONDONTWRITEBYTECODE='1')
        subprocess.run(['/opt/nuxus-portal/.venv/bin/python', '-m', 'unittest',
                        'tests.test_yuanqi_route'], cwd=root, env=environment, check=True)


def deploy(source):
    import fcntl
    if os.geteuid() != 0:
        raise RuntimeError('Use the configured sudo access')
    expected = json.loads((source / 'verified-hashes.json').read_text())
    package = Path('/opt/yuanqi-updates/windows/1.0.1023/YuanQi-Setup-x64.msi')
    if package.stat().st_size != SIZE:
        raise ValueError('Unexpected installer size')
    with package.open('rb') as stream:
        if hashlib.file_digest(stream, 'sha256').hexdigest() != DIGEST:
            raise ValueError('Installer digest differs')
    with open('/var/lock/aurora-release.lock', 'a') as lock:
        fcntl.flock(lock, fcntl.LOCK_EX | fcntl.LOCK_NB)
        root = Path('/var/www/nuxus-homepage/cn-current').resolve(strict=True)
        if root.parent != Path('/var/www/nuxus-homepage/releases'):
            raise ValueError('Unexpected site root')
        targets = {name: root / relative for name, relative in FILES.items()}
        targets['aurora_sso.py'] = Path('/opt/nuxus-portal/portal/aurora_sso.py')
        original = {name: path.read_bytes() for name, path in targets.items()}
        if {name: sha(data) for name, data in original.items()} != expected['original']:
            raise ValueError('Live baseline changed; no files changed')
        changed = patch(original)
        if {name: sha(data) for name, data in changed.items()} != expected['candidate']:
            raise ValueError('Candidate differs from the reviewed version')
        destination = root / 'downloads/yuanqi/1.0.1023'
        if destination.exists() or destination.is_symlink():
            raise ValueError('Installer version directory already exists')
        destination.parent.mkdir(exist_ok=True)
        destination.mkdir()
        installed = []
        try:
            with (destination / INSTALLER).open('xb') as stream, package.open('rb') as incoming:
                shutil.copyfileobj(incoming, stream)
            (destination / INSTALLER).chmod(0o644)
            with (destination / INSTALLER).open('rb') as stream:
                if hashlib.file_digest(stream, 'sha256').hexdigest() != DIGEST:
                    raise RuntimeError('Installed installer digest differs')
            for name in ('aurora_sso.py', 'announcement.html', 'tools-view.js', 'app.js', 'index.html'):
                write_atomic(targets[name], changed[name])
                installed.append(name)
            subprocess.run(['systemctl', 'restart', 'nuxus-portal-api'], check=True)
            ready()
            if any(path.read_bytes() != changed[name] for name, path in targets.items()):
                raise RuntimeError('Installed text differs')
        except BaseException:
            for name in reversed(installed):
                write_atomic(targets[name], original[name])
            subprocess.run(['systemctl', 'restart', 'nuxus-portal-api'], check=False)
            (destination / INSTALLER).unlink(missing_ok=True)
            destination.rmdir()
            raise
        receipt = {'status': 'installed', 'version': VERSION, 'installerVersion': '1.0.1023',
                   'bytes': SIZE, 'sha256': DIGEST,
                   'download': 'https://nuxusaurora.cn/downloads/' + DOWNLOAD,
                   'files': {name: sha(data) for name, data in changed.items()}}
        (source / 'installed.json').write_text(json.dumps(receipt, indent=2) + '\n')
        print(json.dumps(receipt))


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--prepare', type=Path)
    parser.add_argument('--output', type=Path)
    parser.add_argument('--check-isolated', type=Path)
    parser.add_argument('--deploy', type=Path)
    args = parser.parse_args()
    if args.prepare and args.output and not (args.check_isolated or args.deploy):
        original = {name: (args.prepare / name).read_bytes() for name in (*FILES, 'aurora_sso.py')}
        changed = patch(original)
        args.output.mkdir(parents=True, exist_ok=False)
        for name, data in changed.items():
            (args.output / name).write_bytes(data)
        hashes = {'original': {name: sha(data) for name, data in original.items()},
                  'candidate': {name: sha(data) for name, data in changed.items()}}
        (args.output / 'verified-hashes.json').write_text(json.dumps(hashes, indent=2) + '\n')
        print(json.dumps(hashes))
    elif args.check_isolated and not (args.prepare or args.output or args.deploy):
        check_isolated(args.check_isolated)
    elif args.deploy and not (args.prepare or args.output or args.check_isolated):
        deploy(args.deploy)
    else:
        parser.error('Use --prepare/--output, --check-isolated DIR, or --deploy DIR')


if __name__ == '__main__':
    main()
