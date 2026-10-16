from pathlib import Path
import fcntl
lock=open('/var/lock/aurora-release.lock','a');fcntl.flock(lock,fcntl.LOCK_EX|fcntl.LOCK_NB)
root=Path('/var/www/nuxus-homepage/cn-current').resolve()
backup=Path('/var/backups/nuxus-homepage/downloads-nav-20261014');backup.mkdir(mode=0o700)
index=root/'index.html';text=index.read_text();(backup/'index.html').write_text(text)
old='<a href="#tools" data-page="tools"><span class="nav-icon" data-icon="grid"></span>工具</a>'
new='<a href="#tools" data-page="tools"><span class="nav-icon" data-icon="download"></span>下载</a>'
assert text.count(old)==1
index.write_text(text.replace(old,new).replace('20261015-no-watch1','20261015-downloads1'))
app=root/'portal/app.js';text=app.read_text();(backup/'app.js').write_text(text)
assert "tools:'工具'" in text
app.write_text(text.replace("tools:'工具'","tools:'下载'").replace("'./tools-view.js'","'./tools-view.js?v=downloads1'"))
module=root/'portal/tools-view.js';text=module.read_text();(backup/'tools-view.js').write_text(text)
assert '<h2>工具</h2>' in text
module.write_text(text.replace('<h2>工具</h2>','<h2>下载</h2>'))
print('Download navigation title and downward-arrow icon configured')
