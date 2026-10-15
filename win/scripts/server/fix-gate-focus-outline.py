"""Suppress browser outlines on the programmatic gate focus anchors only."""
from pathlib import Path
import fcntl
import re

lock = open('/var/lock/aurora-release.lock', 'a')
fcntl.flock(lock, fcntl.LOCK_EX | fcntl.LOCK_NB)
root = Path('/var/www/nuxus-homepage/cn-current').resolve()
assert root.parent == Path('/var/www/nuxus-homepage/releases')
style, index = root / 'portal/style.css', root / 'index.html'
css, html = style.read_text(), index.read_text()
rule = '#main.gate:focus, #gate-title:focus { outline: none; }'
assert rule not in css
html, count = re.subn(r'href="/portal/style\.css(?:\?[^\"]*)?"',
                      'href="/portal/style.css?v=20261015-gate-focus1"', html)
assert count == 1
backup = Path('/var/backups/nuxus-homepage/gate-focus-20261015')
backup.mkdir(mode=0o700)
(backup / 'style.css').write_text(css)
(backup / 'index.html').write_text(index.read_text())
style.write_text(css + '\n/* Focus anchors are not interactive controls. */\n' + rule + '\n')
index.write_text(html)
print('Gate focus-anchor outlines suppressed; interactive focus-visible rules preserved.')
