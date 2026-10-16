from pathlib import Path
import fcntl
lock=open('/var/lock/aurora-release.lock','a');fcntl.flock(lock,fcntl.LOCK_EX|fcntl.LOCK_NB)
root=Path('/var/www/nuxus-homepage/cn-current').resolve()
path=root/'portal/app.js';text=path.read_text()
lines=text.splitlines(keepends=True)
matches=[i for i,line in enumerate(lines) if 'const watch = ' in line and '观看视频' in line]
assert len(matches)==1
backup=Path('/var/backups/nuxus-homepage/remove-watch-buttons-20261014');backup.mkdir(mode=0o700)
(backup/'app.js').write_text(text)
lines[matches[0]]="  const watch = () => '';\n"
path.write_text(''.join(lines))
index=root/'index.html';text=index.read_text();(backup/'index.html').write_text(text)
index.write_text(text.replace('20261015-house1','20261015-no-watch1'))
print('All showcase watch-video buttons removed at shared renderer')
