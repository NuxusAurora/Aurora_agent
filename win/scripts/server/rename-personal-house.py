from pathlib import Path
import fcntl
lock=open('/var/lock/aurora-release.lock','a');fcntl.flock(lock,fcntl.LOCK_EX|fcntl.LOCK_NB)
root=Path('/var/www/nuxus-homepage/cn-current').resolve()
backup=Path('/var/backups/nuxus-homepage/personal-house-name-20261014');backup.mkdir(mode=0o700)
for relative in ('index.html','portal/app.js'):
 path=root/relative;text=path.read_text();(backup/path.name).write_text(text)
 text=text.replace('元宇宙','个人小屋')
 if relative=='index.html':text=text.replace('20261015-preview1','20261015-house1')
 path.write_text(text)
print('Visible labels renamed to personal house; metaverse route retained')
