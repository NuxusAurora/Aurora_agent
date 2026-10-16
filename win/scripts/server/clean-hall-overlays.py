"""Hide scene UI overlays for the user-requested clean scene screenshot."""
from pathlib import Path
import fcntl
lock=open('/var/lock/aurora-release.lock','a');fcntl.flock(lock,fcntl.LOCK_EX|fcntl.LOCK_NB)
root=Path('/var/www/nuxus-homepage/cn-current').resolve()
hall=root/'metaverse.html';html=hall.read_text()
backup=Path('/var/backups/nuxus-homepage/hall-clean-overlays-20261014');backup.mkdir(mode=0o700)
(backup/'metaverse.html').write_text(html)
css='''<style id="clean-scene-overlays">
html,body,#app,main,.tour{width:100%;height:100%;margin:0;overflow:hidden}
.masthead,.tour-footer,.page-footer,.prototype{display:none!important}
.scene{position:fixed!important;inset:0!important;width:100vw!important;height:100dvh!important}
.scene canvas{display:block;width:100%!important;height:100%!important}
</style>'''
assert '</head>' in html and 'clean-scene-overlays' not in html
hall.write_text(html.replace('</head>',css+'</head>'))
portal=root/'portal/style.css';text=portal.read_text();(backup/'portal-style.css').write_text(text)
portal.write_text(text+'\n#hall-stage #exit-hall{opacity:0}#hall-stage #exit-hall:hover,#hall-stage #exit-hall:focus-visible{opacity:1}\n')
# Keep license files and credits page intact; only remove this visible link.
index=root/'index.html';text=index.read_text();(backup/'index.html').write_text(text)
index.write_text(text.replace('<a href="/credits.html">素材来源与授权</a>',''))
print('Scene overlays and visible credits links hidden; license documents preserved')
