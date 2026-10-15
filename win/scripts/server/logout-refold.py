"""Reuse the login close/update/open animation after successful logout."""
from pathlib import Path
import fcntl
import re

lock = open('/var/lock/aurora-release.lock', 'a')
fcntl.flock(lock, fcntl.LOCK_EX | fcntl.LOCK_NB)
root = Path('/var/www/nuxus-homepage/cn-current').resolve()
assert root.parent == Path('/var/www/nuxus-homepage/releases')
app, index = root / 'portal/app.js', root / 'index.html'
js, html = app.read_text(), index.read_text()
old = "await api.post('/auth/logout',{});await refreshSession();showGate();"
assert js.count(old) == 1
js = js.replace(old, "await api.post('/auth/logout',{});await refreshSession(false);gateReveal.replaceContent(()=>{syncAccount();renderAccount();},{focus:true});")
html, count = re.subn(r'src="/portal/app\.js(?:\?[^\"]*)?"',
                      'src="/portal/app.js?v=20261015-logout-refold1"', html)
assert count == 1
backup = Path('/var/backups/nuxus-homepage/logout-refold-20261015')
backup.mkdir(mode=0o700)
(backup / 'app.js').write_text(app.read_text())
(backup / 'index.html').write_text(index.read_text())
app.write_text(js)
index.write_text(html)
print('Successful logout now closes, updates welcome/account content, and reopens.')
