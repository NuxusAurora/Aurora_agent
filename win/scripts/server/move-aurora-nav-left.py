"""Move existing Aurora actions into the portal's primary navigation."""
from pathlib import Path
import fcntl
import re
import shutil

lock = open('/var/lock/aurora-release.lock', 'a')
fcntl.flock(lock, fcntl.LOCK_EX | fcntl.LOCK_NB)
root = Path('/var/www/nuxus-homepage/cn-current').resolve()
backup = Path('/var/backups/nuxus-homepage/aurora-nav-left-20261015')
js_path = root / 'portal/aurora-nav.js'
css_path = root / 'portal/aurora-nav.css'
index_path = root / 'index.html'
app_path = root / 'portal/app.js'
style_path = root / 'portal/style.css'
style = style_path.read_text()
js, css, index, app = [p.read_text() for p in (js_path, css_path, index_path, app_path)]
old = "const rail=document.createElement('aside');rail.className='aurora-right-nav';rail.setAttribute('aria-label','Aurora导航');"
assert old in js
js = js.replace(old, "const rail=document.createElement('div');rail.className='aurora-sidebar-nav';")
old_mount = "rail.append(manage,admin);document.querySelector('#page-content').before(rail);"
assert old_mount in js
js = js.replace(old_mount, "rail.append(manage,admin);document.querySelector('#primary-nav').append(rail);")
js = js.replace('rail.append(manage,admin);', "manage.className=admin.className='aurora-nav-action';rail.append(manage,admin);")
assert 'nav a{' in style
style = style.replace('nav a', 'nav :is(a,.aurora-nav-action)')
# Preserve button semantics and all existing session/binding/SSO handlers.
css_start = css.index('.aurora-binding{')
css = css[css_start:]
css = re.sub(r'@media\(max-width:1100px\)\{.*$', '', css, flags=re.S)
css = '''.aurora-sidebar-nav{display:contents}
.dashboard #primary-nav .aurora-sidebar-nav button{width:100%;background:transparent;text-align:left;font-family:inherit}
.dashboard #primary-nav .aurora-sidebar-nav button::before{content:'';width:22px;height:22px;flex-shrink:0;background:currentColor;mask:var(--aurora-nav-icon) center/contain no-repeat}
.dashboard #primary-nav .aurora-sidebar-nav button{--aurora-nav-icon:url("data:image/svg+xml,%3Csvg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 24 24' fill='none' stroke='black' stroke-width='1.7' stroke-linecap='round' stroke-linejoin='round'%3E%3Crect x='3' y='4' width='18' height='13' rx='2'/%3E%3Cpath d='M8 21h8m-4-4v4'/%3E%3C/svg%3E")}
.dashboard #primary-nav .aurora-sidebar-nav button:hover:not(:disabled){background:#ffffff05;border-color:#81909866;color:#f4f5f5}
.dashboard #primary-nav .aurora-sidebar-nav button:disabled{opacity:.45;cursor:default}
''' + css
assert 'aurora-right-nav' not in css and 'margin-right:220px' not in css
index = re.sub(r'aurora-nav\.css\?[^"\s]+', 'aurora-nav.css?v=20261015-left1', index)
index = re.sub(r'href="/portal/style\.css(?:\?[^"\s]*)?"', 'href="/portal/style.css?v=20261015-left1"', index)
index = re.sub(r'src="/portal/app\.js(?:\?[^"\s]*)?"', 'src="/portal/app.js?v=20261015-left1"', index)
app, count = re.subn(r'aurora-nav\.js\?[^\'"\s]+', 'aurora-nav.js?v=20261015-left1', app)
assert count == 1
backup.mkdir(mode=0o700)
for path in (js_path, css_path, index_path, app_path, style_path):
    shutil.copyfile(path, backup / path.name)
try:
    for path, content in zip((js_path, css_path, index_path, app_path, style_path), (js, css, index, app, style)):
        path.write_text(content)
    assert "document.querySelector('#primary-nav').append(rail)" in js_path.read_text()
    print('OK: Aurora actions moved to primary sidebar; right content reservation removed; SSO handlers preserved.')
    print('Backup:', backup)
except Exception:
    for path in (js_path, css_path, index_path, app_path, style_path):
        shutil.copyfile(backup / path.name, path)
    raise
