from pathlib import Path
import fcntl,hashlib,json,shutil
lock=open('/var/lock/aurora-release.lock','a');fcntl.flock(lock,fcntl.LOCK_EX|fcntl.LOCK_NB)
root=Path('/var/www/nuxus-homepage/cn-current').resolve()
source=Path('/home/ubuntu/aurora-domain-20261014/metaverse-first-frame.png')
assert source.read_bytes()[:8]==b'\x89PNG\r\n\x1a\n'
backup=Path('/var/backups/nuxus-homepage/metaverse-preview-20261014');backup.mkdir(mode=0o700)
app=root/'portal/app.js';css=root/'portal/style.css';index=root/'index.html'
for path in (app,css,index):(backup/path.name).write_bytes(path.read_bytes())
destination=root/'assets/metaverse-first-frame.png'
shutil.copyfile(source,destination);destination.chmod(0o644)
text=app.read_text();assert text.count('/assets/metaverse-first-frame.jpg')==1
app.write_text(text.replace('/assets/metaverse-first-frame.jpg','/assets/metaverse-first-frame.png'))
css.write_text(css.read_text()+'\n.metaverse-first-frame{aspect-ratio:auto;height:auto;object-fit:contain}\n')
index.write_text(index.read_text().replace('20261015-clean2','20261015-preview1'))
receipt={'image':str(destination),'size':destination.stat().st_size,'sha256':hashlib.sha256(destination.read_bytes()).hexdigest(),'source':'User-provided clean screenshot; original PNG bytes preserved'}
(backup/'receipt.json').write_text(json.dumps(receipt,indent=2));print(json.dumps(receipt))
