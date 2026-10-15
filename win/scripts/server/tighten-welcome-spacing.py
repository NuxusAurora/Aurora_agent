"""Use natural tracking for both welcome lines without changing their sizes."""
from pathlib import Path
import fcntl
import re

lock = open('/var/lock/aurora-release.lock', 'a')
fcntl.flock(lock, fcntl.LOCK_EX | fcntl.LOCK_NB)
root = Path('/var/www/nuxus-homepage/cn-current').resolve()
assert root.parent == Path('/var/www/nuxus-homepage/releases')
style, index = root / 'portal/style.css', root / 'index.html'
css, html = style.read_text(), index.read_text()
assert 'id="gate-title"' in html and 'id="gate-welcome-en"' in html
rule = '\n/* Natural tracking for bilingual account welcome. */\n.gate-heading #gate-title{letter-spacing:normal;padding-left:0}\n.gate-heading #gate-welcome-en{letter-spacing:normal}\n'
assert rule not in css
updated_html, count = re.subn(r'href="/portal/style\.css(?:\?[^\"]*)?"',
                            'href="/portal/style.css?v=20261015-welcome-spacing1"', html)
assert count == 1
backup = Path('/var/backups/nuxus-homepage/welcome-spacing-20261015')
backup.mkdir(mode=0o700)
(backup / 'style.css').write_text(css)
(backup / 'index.html').write_text(html)
style.write_text(css + rule)
index.write_text(updated_html)
assert style.read_text().endswith(rule)
assert 'style.css?v=20261015-welcome-spacing1' in index.read_text()
print('Welcome tracking normalized; title tracking compensation removed. Backup:', backup)
