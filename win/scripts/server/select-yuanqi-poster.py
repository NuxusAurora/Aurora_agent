from pathlib import Path
import fcntl,shutil
lock=open('/var/lock/aurora-release.lock','a');fcntl.flock(lock,fcntl.LOCK_EX|fcntl.LOCK_NB)
root=Path('/var/www/nuxus-homepage/cn-current').resolve()
backup=Path('/var/backups/nuxus-homepage/yuanqi-poster-3s-20261014');backup.mkdir(mode=0o700)
source=Path('/home/ubuntu/aurora-domain-20261014/yuanqi-selected-frame-3s.jpg')
assert source.read_bytes()[:2]==b'\xff\xd8'
target=root/'assets/video/yuanqi-selected-frame-3s.jpg';shutil.copyfile(source,target);target.chmod(0o644)
for relative in ('portal/app.js','asset-state.json','assets/house-far-to-near-20261014.js'):
 path=root/relative;text=path.read_text();(backup/path.name).write_text(text)
 assert 'yuanqi-current-first-frame.jpg' in text
 path.write_text(text.replace('yuanqi-current-first-frame.jpg','yuanqi-selected-frame-3s.jpg'))
index=root/'index.html';text=index.read_text();(backup/'index.html').write_text(text)
index.write_text(text.replace('20261015-video-posters1','20261015-yuanqi-3s1'))
print('Yuanqi cover updated to selected video frame at 3 seconds')
