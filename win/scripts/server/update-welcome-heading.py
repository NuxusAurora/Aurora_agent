"""Apply the requested welcome/brand text hierarchy to the current website."""
from pathlib import Path
import fcntl
import re

lock = open('/var/lock/aurora-release.lock', 'a')
fcntl.flock(lock, fcntl.LOCK_EX | fcntl.LOCK_NB)
root = Path('/var/www/nuxus-homepage/cn-current').resolve()
assert root.parent == Path('/var/www/nuxus-homepage/releases')
backup = Path('/var/backups/nuxus-homepage/welcome-heading-20261015')
backup.mkdir(mode=0o700)
index = root / 'index.html'
app = root / 'portal/app.js'
html, js = index.read_text(), app.read_text()
changes = {
    '<div class="landing-brand">Aurora空间<span>AURORA SPACE</span></div>':
        '<div class="landing-brand">AURORA SPACE</div>',
    '<h1 tabindex="-1" id="gate-title">Aurora空间</h1><p>欢迎来到Aurora空间</p>':
        '<h1 tabindex="-1" id="gate-title">欢迎来到Aurora空间</h1>',
    '<span>Aurora空间<small>AURORA SPACE</small></span>':
        '<span>AURORA SPACE</span>',
}
for old, new in changes.items():
    assert html.count(old) == 1, old
    html = html.replace(old, new)
old = "const welcome=$('#gate-title')?.nextElementSibling;"
assert js.count(old) == 1
js = js.replace(old, "const welcome=$('#gate-title');")
html, count = re.subn(r'src="/portal/app\.js(?:\?[^\"]*)?"',
                      'src="/portal/app.js?v=20261015-welcome-heading1"', html)
assert count == 1
assert html.count('id="gate-title"') == 1
assert '<h1 tabindex="-1" id="gate-title">欢迎来到Aurora空间</h1>' in html
assert '<span>AURORA SPACE</span>' in html
assert "welcome.textContent=session?.user?'欢迎回来，'+session.user.nickname:'欢迎来到Aurora空间'" in js
(backup / 'index.html').write_text(index.read_text())
(backup / 'app.js').write_text(app.read_text())
app.write_text(js)
index.write_text(html)
print('Welcome uses the existing h1 typography; English brand is the primary label.')
