"""Filter showcase cards together with their existing category navigation."""
import argparse
import hashlib
import json
from pathlib import Path
import re


VERSION = '20261019-isolated-showcase1'


def once(text, old, new):
    if text.count(old) != 1:
        raise ValueError('Unexpected homepage layout; no files changed: ' + old[:80])
    return text.replace(old, new, 1)


def patch(app, html):
    start = app.index('function bindShowcaseNavigation(root) {')
    end = app.index('/* Replace only the existing showcaseView()', start)
    navigation = app[start:end]
    navigation = once(navigation,
        "    const label = shell.querySelector('[data-showcase-jump-label]');",
        """    shell.querySelectorAll('[data-project-category]').forEach(project => {
      project.hidden = project.dataset.projectCategory !== category;
      if (project.hidden) project.querySelectorAll('video').forEach(video => video.pause());
    });
    shell.querySelectorAll('.showcase-small-projects').forEach(group => {
      group.hidden = !group.querySelector('[data-project-category]:not([hidden])');
    });
    const label = shell.querySelector('[data-showcase-jump-label]');""")
    navigation = once(navigation, "  shell.addEventListener('click', event => {",
        "  markCategory(shell.querySelector('[data-showcase-category][aria-pressed=\"true\"]')?.dataset.showcaseCategory || 'games');\n  shell.addEventListener('click', event => {")
    navigation = once(navigation,
        '// Category selection only reveals its work links; it does not scroll.',
        '// Keep category buttons, work links and project cards in sync.')
    navigation = once(navigation,
        "    const heading = target.querySelector('h3');\n    heading?.focus({preventScroll: true});\n    markCategory(target.dataset.projectCategory);",
        "    markCategory(target.dataset.projectCategory);\n    const heading = target.querySelector('h3');\n    heading?.focus({preventScroll: true});")
    navigation = once(navigation,
        '// Keep #showcase as the page route. Only navigation links are filtered;\n    // every full project section remains present and visible.',
        '// Keep #showcase as the page route while jumping within the current category.')
    app = app[:start] + navigation + app[end:]
    app = once(app, '<div class="showcase-projects">',
                    '<div class="showcase-projects" id="showcase-project-list">')
    app = once(app, '<div class="showcase-small-projects">',
                    '<div class="showcase-small-projects" hidden>')
    app, count = re.subn(r'(<article\b[^>]*data-project-category="(?:tools|widgets)")',
                         r'\1 hidden', app)
    if count != 3:
        raise ValueError('Expected exactly two tool cards and one widget card')
    old_controls = 'aria-controls="showcase-project-jumps"'
    if app.count(old_controls) != 3:
        raise ValueError('Expected exactly three category buttons')
    app = app.replace(old_controls,
        'aria-controls="showcase-project-jumps showcase-project-list"')
    html, count = re.subn(r'src="/portal/app\.js(?:\?[^\"]*)?"',
                          f'src="/portal/app.js?v={VERSION}"', html)
    if count != 1:
        raise ValueError('Expected one app module entry')
    return app, html


def digest(value):
    return hashlib.sha256(value).hexdigest()


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--prepare', type=Path, help='Directory with app.js and index.html snapshots')
    parser.add_argument('--output', type=Path)
    parser.add_argument('--deploy', action='store_true')
    parser.add_argument('--expected-app-sha256')
    parser.add_argument('--expected-index-sha256')
    args = parser.parse_args()
    if args.prepare and args.output and not args.deploy:
        app, html = patch((args.prepare / 'app.js').read_text(encoding='utf-8'),
                          (args.prepare / 'index.html').read_text(encoding='utf-8'))
        args.output.mkdir(parents=True, exist_ok=False)
        (args.output / 'app.js').write_bytes(app.encode('utf-8'))
        (args.output / 'index.html').write_bytes(html.encode('utf-8'))
        print('Prepared isolated showcase candidate:', args.output)
        return
    if not args.deploy or not args.expected_app_sha256 or not args.expected_index_sha256:
        parser.error('Use --prepare/--output, or --deploy with both expected SHA-256 values')
    import fcntl
    with open('/var/lock/aurora-release.lock', 'a') as lock:
        fcntl.flock(lock, fcntl.LOCK_EX | fcntl.LOCK_NB)
        root = Path('/var/www/nuxus-homepage/cn-current').resolve(strict=True)
        if root.parent != Path('/var/www/nuxus-homepage/releases'):
            raise ValueError('Unexpected current release path')
        app, index = root / 'portal/app.js', root / 'index.html'
        original_app, original_index = app.read_bytes(), index.read_bytes()
        if (digest(original_app), digest(original_index)) != (
                args.expected_app_sha256, args.expected_index_sha256):
            raise ValueError('Live source changed since verification; no files changed')
        new_app, new_html = patch(original_app.decode('utf-8'), original_index.decode('utf-8'))
        backup = Path('/var/backups/nuxus-homepage') / VERSION
        backup.mkdir(mode=0o700)
        (backup / 'app.js').write_bytes(original_app)
        (backup / 'index.html').write_bytes(original_index)
        try:
            app.write_bytes(new_app.encode('utf-8'))
            index.write_bytes(new_html.encode('utf-8'))
            if app.read_bytes() != new_app.encode('utf-8') or index.read_bytes() != new_html.encode('utf-8'):
                raise OSError('Deployment readback mismatch')
            receipt = {'status': 'installed', 'version': VERSION, 'site': str(root),
                       'backup': str(backup), 'app_sha256': digest(app.read_bytes()),
                       'index_sha256': digest(index.read_bytes())}
            (backup / 'installed.json').write_text(json.dumps(receipt, indent=2) + '\n')
        except BaseException:
            app.write_bytes(original_app)
            index.write_bytes(original_index)
            raise
        print(json.dumps(receipt))


if __name__ == '__main__':
    main()
