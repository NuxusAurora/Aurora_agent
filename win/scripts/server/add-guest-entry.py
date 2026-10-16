"""Expose public browsing without manufacturing an authenticated session."""
from pathlib import Path
import fcntl
lock=open('/var/lock/aurora-release.lock','a');fcntl.flock(lock,fcntl.LOCK_EX|fcntl.LOCK_NB)
root=Path('/var/www/nuxus-homepage/cn-current').resolve()
app=root/'portal/app.js';text=app.read_text()
anchor=' function selectTab(value){authTab=value;renderAccount();'
assert text.count(anchor)==1 and "id='guest-enter'" not in text
backup=Path('/var/backups/nuxus-homepage/guest-entry-20261014');backup.mkdir(mode=0o700);(backup/'app.js').write_text(text)
addition=""" const oldPreview=$('#preview-site');if(oldPreview)oldPreview.remove();
 const guest=document.createElement('button');guest.id='guest-enter';guest.type='button';guest.className='preview-entry';guest.textContent='游客登录';guest.onclick=()=>{const password=center.querySelector('input[type=password]');if(password)password.value='';enterDashboard();};center.append(guest);
"""
text=text.replace(anchor,addition+anchor)
text=text.replace("u?u.nickname:'访客预览'","u?u.nickname:'游客'").replace(":'未登录主页账号';$('#top-account-label')",":'游客模式';$('#top-account-label')")
app.write_text(text)
index=root/'index.html';text=index.read_text();(backup/'index.html').write_text(text)
index.write_text(text.replace('20261015-recovered-videos1','20261015-guest1'))
print('Guest entry added; no authentication or privileged API changes')
