from pathlib import Path
import fcntl,shutil
lock=open('/var/lock/aurora-release.lock','a');fcntl.flock(lock,fcntl.LOCK_EX|fcntl.LOCK_NB)
root=Path('/var/www/nuxus-homepage/cn-current').resolve()
backup=Path('/var/backups/nuxus-homepage/current-video-posters-20261014');backup.mkdir(mode=0o700)
replacements={}
for name in ('yuanqi','xiaobai'):
 filename=name+'-current-first-frame.jpg'
 source=Path('/home/ubuntu/aurora-domain-20261014')/filename
 assert source.read_bytes()[:2]==b'\xff\xd8'
 destination=root/'assets/video'/filename
 shutil.copyfile(source,destination);destination.chmod(0o644)
 replacements[name+'-poster.jpg']=filename
for relative in ('portal/app.js','asset-state.json','assets/house-far-to-near-20261014.js'):
 path=root/relative;text=path.read_text();(backup/path.name).write_text(text)
 for old,new in replacements.items():text=text.replace(old,new)
 path.write_text(text)
index=root/'index.html';text=index.read_text();(backup/'index.html').write_text(text)
index.write_text(text.replace('20261015-aurora-space1','20261015-video-posters1'))
print('Showcase and current house poster references use recovered-video first frames')
