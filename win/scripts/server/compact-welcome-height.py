"""Bring the welcome section borders closer to the bilingual text."""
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
rule = '\n/* Compact welcome spacing above and below both text lines. */\n.gate .gate-heading{padding:14px 0}\n'
assert rule not in css
updated, count = re.subn(r'href="/portal/style\.css(?:\?[^\"]*)?"',
                       'href="/portal/style.css?v=20261015-welcome-height1"', html)
assert count == 1
backup = Path('/var/backups/nuxus-homepage/welcome-height-20261015')
backup.mkdir(mode=0o700)
(backup / 'style.css').write_text(css)
(backup / 'index.html').write_text(html)
style.write_text(css + rule)
index.write_text(updated)
assert style.read_text().endswith(rule)
print('Welcome vertical padding: 14px top/bottom; backup:', backup)
