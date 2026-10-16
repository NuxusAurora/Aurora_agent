"""Replace the two user-owned recovered videos; remove current-site old media."""
from pathlib import Path
import fcntl,hashlib,json,shutil,urllib.request
lock=open('/var/lock/aurora-release.lock','a');fcntl.flock(lock,fcntl.LOCK_EX|fcntl.LOCK_NB)
root=Path('/var/www/nuxus-homepage/cn-current').resolve()
assert root.parent==Path('/var/www/nuxus-homepage/releases')
backup=Path('/var/backups/nuxus-homepage/recovered-videos-20261014');backup.mkdir(mode=0o700)
items=[('yuanqi','BV1vxpd6GEG4','b4d53cb089694be093f97a40e52653b3333ae575f3e87b858bf1706ff63f9451'),('xiaobai','BV1nCHC6EESn','82ddb44b1cf56d6e1e52c170dc1e451f09aecf7cd79ce1b2c78b93595b9d2fde')]
files=[root/'portal/app.js',root/'assets/index-DcOioU9T.js',root/'asset-state.json',root/'index.html',root/'metaverse.html',root/'metaverse-clean-v2.html']
for path in files:(backup/path.name).write_bytes(path.read_bytes())
replacements={};old_paths=[];receipt=[]
for name,bvid,expected in items:
 source=Path('/home/ubuntu/aurora-domain-20261014')/(name+'-recovered.mp4')
 assert hashlib.sha256(source.read_bytes()).hexdigest()==expected
 new=name+'-'+bvid+'.mp4';destination=root/'assets/video'/new
 shutil.copyfile(source,destination);destination.chmod(0o644)
 for suffix in ('mp4','webm'):
  old=name+'-homepage.'+suffix;replacements[old]=new;old_paths.append(root/'assets/video'/old)
 with urllib.request.urlopen('https://nuxusaurora.cn/assets/video/'+new,timeout=30) as response:
  assert hashlib.sha256(response.read()).hexdigest()==expected
 receipt.append({'name':name,'source':bvid,'file':new,'sha256':expected,'size':destination.stat().st_size})
# Use a new compiled bundle URL so old cached scenes cannot select removed WebM files.
bundle=root/'assets/index-DcOioU9T.js';text=bundle.read_text()
for old,new in replacements.items():text=text.replace(old,new)
new_bundle=root/'assets/hall-recovered-videos-20261014.js';new_bundle.write_text(text);new_bundle.chmod(0o644)
for path in files:
 if path==bundle:continue
 text=path.read_text()
 for old,new in replacements.items():text=text.replace(old,new)
 if path.suffix=='.html':text=text.replace('index-DcOioU9T.js','hall-recovered-videos-20261014.js')
 if path.name=='index.html':text=text.replace('20261015-game-button1','20261015-recovered-videos1')
 path.write_text(text)
# Keep structural backups and earlier rollback sites; old current-site videos are deleted.
for path in old_paths:
 assert path.parent==root/'assets/video' and path.resolve()==path and not path.is_symlink()
for proc in Path('/proc').iterdir():
 if not proc.name.isdigit():continue
 try:
  for fd in (proc/'fd').iterdir():
   try:assert fd.resolve(strict=True) not in old_paths,'Old video download still active'
   except FileNotFoundError:pass
 except FileNotFoundError:pass
for path in old_paths:path.unlink(missing_ok=True)
result={'status':'verified','videos':receipt,'deleted_current_site_files':list(map(str,old_paths))}
(backup/'receipt.json').write_text(json.dumps(result,indent=2));print(json.dumps(result))
