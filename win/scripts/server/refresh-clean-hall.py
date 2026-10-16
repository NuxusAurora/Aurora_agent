from pathlib import Path
import fcntl
lock=open('/var/lock/aurora-release.lock','a');fcntl.flock(lock,fcntl.LOCK_EX|fcntl.LOCK_NB)
root=Path('/var/www/nuxus-homepage/cn-current').resolve()
backup=Path('/var/backups/nuxus-homepage/hall-cache-fix-20261014');backup.mkdir(mode=0o700)
for name in ('index.html','portal/app.js'): (backup/Path(name).name).write_bytes((root/name).read_bytes())
css='''html,body,#app,main,.tour{width:100%!important;height:100%!important;margin:0!important;overflow:hidden!important;max-height:100dvh!important}
.masthead,.masthead *,.tour-footer,.tour-footer *,.page-footer,.page-footer *,.prototype{display:none!important;visibility:hidden!important}
.scene{position:fixed!important;inset:0!important;width:100vw!important;height:100dvh!important}
.scene canvas{display:block!important;width:100%!important;height:100%!important}
'''
(root/'assets/clean-scene-v2.css').write_text(css);(root/'assets/clean-scene-v2.css').chmod(0o644)
html=(root/'metaverse.html').read_text().replace('</head>','<link rel="stylesheet" href="/assets/clean-scene-v2.css"></head>')
clean=root/'metaverse-clean-v2.html';clean.write_text(html);clean.chmod(0o644)
app=root/'portal/app.js';text=app.read_text();assert 'src="/metaverse.html"' in text
app.write_text(text.replace('src="/metaverse.html"','src="/metaverse-clean-v2.html"'))
index=root/'index.html';text=index.read_text()
text=text.replace('href="/portal/style.css"','href="/portal/style.css?v=20261015-clean2"').replace('src="/portal/app.js"','src="/portal/app.js?v=20261015-clean2"')
index.write_text(text)
print('New scene URL and external overlay stylesheet installed; portal resource versions bumped')
