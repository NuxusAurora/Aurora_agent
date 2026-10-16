from pathlib import Path
import fcntl,re
lock=open('/var/lock/aurora-release.lock','a');fcntl.flock(lock,fcntl.LOCK_EX|fcntl.LOCK_NB)
root=Path('/var/www/nuxus-homepage/cn-current').resolve()
backup=Path('/var/backups/nuxus-homepage/aurora-description-20261014');backup.mkdir(mode=0o700)
path=root/'portal/tools-view.js';text=path.read_text();assert '<p>桌面 AI 助手</p>' in text
(backup/'tools-view.js').write_text(text);path.write_text(text.replace('<p>桌面 AI 助手</p>','<p>个人终端AI助手</p>'))
app=root/'portal/app.js';text=app.read_text();(backup/'app.js').write_text(text)
text=re.sub(r"'\./tools-view\.js(?:\?[^']*)?'","'./tools-view.js?v=terminal-assistant1'",text);app.write_text(text)
index=root/'index.html';text=index.read_text();(backup/'index.html').write_text(text)
text=re.sub(r'src="/portal/app\.js(?:\?[^\"]*)?"','src="/portal/app.js?v=20261015-terminal-assistant1"',text);index.write_text(text)
print('Aurora description updated to 个人终端AI助手')
