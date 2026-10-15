"""Remove only the Fold-Castle launch action from the current homepage."""
from pathlib import Path
import fcntl
import re


def patch(app, html):
    target = '<a class="showcase-watch" href="${GAME}" ${external} aria-label="在新标签页打开 Fold-Castle 游戏">${glyph(\'play\')}<span>打开游戏</span>${glyph(\'arrow\')}</a>'
    actions = '          <div class="showcase-project-actions">${watch(\'slapjam\', \'Fold-Castle\')}' + target + '</div>\n'
    constant = "const GAME='https://slapjam-play.jacky2007a.chatgpt.site/rts.html';\n"
    note = '          <p class="showcase-project-note">私人预览，需要获准访问</p>\n'
    for fragment in (actions, constant, note):
        assert app.count(fragment) == 1, 'Unexpected homepage layout; no files changed'
    assert "const watch = () => '';" in app, 'Watch action must remain disabled'
    candidate = app.replace(actions, '').replace(constant, '').replace(note, '')
    assert '${GAME}' not in candidate
    html, count = re.subn(r'src="/portal/app\.js(?:\?[^\"]*)?"',
                          'src="/portal/app.js?v=20261015-no-foldcastle-launch1"', html)
    assert count == 1, 'Unexpected app module entry'
    return candidate, html


if __name__ == '__main__':
    with open('/var/lock/aurora-release.lock', 'a') as lock:
        fcntl.flock(lock, fcntl.LOCK_EX | fcntl.LOCK_NB)
        root = Path('/var/www/nuxus-homepage/cn-current').resolve(strict=True)
        app, index = root / 'portal/app.js', root / 'index.html'
        original_app, original_html = app.read_text(), index.read_text()
        new_app, new_html = patch(original_app, original_html)
        backup = Path('/var/backups/nuxus-homepage/remove-foldcastle-launch-20261015')
        backup.mkdir(mode=0o700)
        (backup / 'app.js').write_text(original_app)
        (backup / 'index.html').write_text(original_html)
        try:
            app.write_text(new_app)
            index.write_text(new_html)
            assert app.read_text() == new_app and index.read_text() == new_html
        except BaseException:
            app.write_text(original_app)
            index.write_text(original_html)
            raise
        print(f'Fold-Castle launch removed; backup: {backup}; site: {root}')
