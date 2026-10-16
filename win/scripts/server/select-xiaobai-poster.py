from pathlib import Path
import fcntl,shutil
lock=open('/var/lock/aurora-release.lock','a');fcntl.flock(lock,fcntl.LOCK_EX|fcntl.LOCK_NB)
root=Path('/var/www/nuxus-homepage/cn-current').resolve()
backup=Path('/var/backups/nuxus-homepage/xiaobai-poster-42s-20261014');backup.mkdir(mode=0o700)
source=Path('/home/ubuntu/aurora-domain-20261014/xiaobai-selected-frame-42s.jpg')
assert source.read_bytes()[:2]==b'\xff\xd8'
target=root/'assets/video/xiaobai-selected-frame-42s.jpg';shutil.copyfile(source,target);target.chmod(0o644)
for relative in ('portal/app.js','asset-state.json','assets/house-far-to-near-20261014.js'):
 path=root/relative;text=path.read_text();(backup/path.name).write_text(text)
 assert 'xiaobai-current-first-frame.jpg' in text
 path.write_text(text.replace('xiaobai-current-first-frame.jpg','xiaobai-selected-frame-42s.jpg'))
index=root/'index.html';text=index.read_text();(backup/'index.html').write_text(text)
index.write_text(text.replace('20261015-yuanqi-3s1','20261015-xiaobai-42s1'))
print('Xiaobai cover updated to frame at 42 seconds')
