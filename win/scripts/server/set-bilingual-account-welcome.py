"""Keep both welcome lines in sync with the current portal account."""
from pathlib import Path
import fcntl
import re

lock = open('/var/lock/aurora-release.lock', 'a')
fcntl.flock(lock, fcntl.LOCK_EX | fcntl.LOCK_NB)
root = Path('/var/www/nuxus-homepage/cn-current').resolve()
assert root.parent == Path('/var/www/nuxus-homepage/releases')
index, app = root / 'index.html', root / 'portal/app.js'
html, js = index.read_text(), app.read_text()
old = '<p lang="en">Welcome to Aurora Space</p>'
assert html.count(old) == 1
html = html.replace(old, '<p id="gate-welcome-en" lang="en">Welcome to Aurora Space</p>')
old_js = "const welcome=$('#gate-title');if(welcome)welcome.textContent=session?.user?'欢迎回来，'+session.user.nickname:'欢迎来到极光空间';"
assert js.count(old_js) == 1
js = js.replace(old_js, old_js + "\n const englishWelcome=$('#gate-welcome-en');if(englishWelcome)englishWelcome.textContent=session?.user?'Welcome back, '+session.user.nickname:'Welcome to Aurora Space';")
html, count = re.subn(r'src="/portal/app\.js(?:\?[^\"]*)?"', 'src="/portal/app.js?v=20261015-bilingual-account1"', html)
assert count == 1
backup = Path('/var/backups/nuxus-homepage/welcome-bilingual-account-20261015')
backup.mkdir(mode=0o700)
(backup / 'index.html').write_text(index.read_text())
(backup / 'app.js').write_text(app.read_text())
app.write_text(js)
index.write_text(html)
print('Both welcome lines follow the authenticated account nickname.')
