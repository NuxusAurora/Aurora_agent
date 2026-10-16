from pathlib import Path
import fcntl,re
lock=open('/var/lock/aurora-release.lock','a');fcntl.flock(lock,fcntl.LOCK_EX|fcntl.LOCK_NB)
root=Path('/var/www/nuxus-homepage/cn-current').resolve()
backup=Path('/var/backups/nuxus-homepage/account-welcome-20261014');backup.mkdir(mode=0o700)
app=root/'portal/app.js';text=app.read_text();(backup/'app.js').write_text(text)
anchor="function syncAccount(){\n const u=session?.user;"
assert text.count(anchor)==1
text=text.replace(anchor,"function syncAccount(){\n const welcome=$('#gate-title')?.nextElementSibling;if(welcome)welcome.textContent=session?.user?'欢迎回来，'+session.user.nickname:'欢迎来到Aurora空间';\n const u=session?.user;")
app.write_text(text)
index=root/'index.html';text=index.read_text();(backup/'index.html').write_text(text)
text,count=re.subn(r'src="/portal/app\.js(?:\?[^\"]*)?"','src="/portal/app.js?v=20261015-welcome1"',text);assert count==1
index.write_text(text)
print('Welcome message follows authenticated portal nickname via textContent')
