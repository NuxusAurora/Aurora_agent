"""Initialize the exterior pose before the existing camera dolly transition."""
from pathlib import Path
import fcntl
lock=open('/var/lock/aurora-release.lock','a');fcntl.flock(lock,fcntl.LOCK_EX|fcntl.LOCK_NB)
root=Path('/var/www/nuxus-homepage/cn-current').resolve()
source=root/'assets/house-auto-enter-20261014.js';text=source.read_text()
old='E0={from:m.position.clone(),quaternion:m.quaternion.clone(),fov:m.fov,elapsed:0,paused:!1},i("entering")'
new='const exterior=du(m.aspect<1.1?s9.mobilePoses:s9.poses,0);m.position.fromArray(exterior.position),m.lookAt(new L(...exterior.target)),m.fov=exterior.fov,m.updateProjectionMatrix();E0={from:m.position.clone(),quaternion:m.quaternion.clone(),fov:m.fov,elapsed:0,paused:!1},i("entering")'
assert text.count(old)==1 and text.count('E0.elapsed/1.35')==1
text=text.replace(old,new).replace('E0.elapsed/1.35','E0.elapsed/3')
destination=root/'assets/house-far-to-near-20261014.js';assert not destination.exists()
destination.write_text(text);destination.chmod(0o644)
backup=Path('/var/backups/nuxus-homepage/house-far-to-near-20261014');backup.mkdir(mode=0o700)
for name in ('metaverse.html','metaverse-clean-v2.html','personal-house-auto-enter.html'):
 path=root/name;html=path.read_text();(backup/name).write_text(html)
 path.write_text(html.replace('house-auto-enter-20261014.js','house-far-to-near-20261014.js'))
new_page=root/'personal-house-far-to-near.html';new_page.write_text((root/'personal-house-auto-enter.html').read_text());new_page.chmod(0o644)
app=root/'portal/app.js';text=app.read_text();(backup/'app.js').write_text(text)
assert 'src="/personal-house-auto-enter.html"' in text
app.write_text(text.replace('src="/personal-house-auto-enter.html"','src="/personal-house-far-to-near.html"'))
index=root/'index.html';text=index.read_text();(backup/'index.html').write_text(text)
index.write_text(text.replace('20261015-auto-enter1','20261015-far-near1'))
print('Exterior camera pose initialized before three-second smooth dolly')
