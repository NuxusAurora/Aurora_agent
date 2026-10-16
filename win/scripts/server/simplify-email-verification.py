# Historical one-off patch for the 2026-10-14 signup flow.
# Superseded by win/server/portal-registration/patch_registration.py.
# Do not replay against the current portal; see docs/portal-registration-verification.md.
"""Verify email ownership without changing the password selected at signup."""
from pathlib import Path
import fcntl,subprocess
lock=open('/var/lock/aurora-release.lock','a');fcntl.flock(lock,fcntl.LOCK_EX|fcntl.LOCK_NB)
backup=Path('/var/backups/nuxus-homepage/email-verify-once-20261014');backup.mkdir(mode=0o700)
api=Path('/opt/nuxus-portal/portal/api.py');root=Path('/var/www/nuxus-homepage/cn-current').resolve();app=root/'portal/app.js';index=root/'index.html'
old={p:p.read_bytes() for p in (api,app,index)}
for p,data in old.items():(backup/p.name).write_bytes(data)
text=old[api].decode();start=text.index('class Verification(Input):');end=text.index('class ResetPassword(Input):',start)
block=text[start:end].replace('password: str = Field(min_length=8,max_length=128)','password: str | None = Field(default=None,min_length=8,max_length=128)').replace('return Credentials.password_size(value)','return Credentials.password_size(value) if value is not None else None')
text=text[:start]+block+text[end:]
start=text.index('    def verify(data:Verification,request:Request):');end=text.index("    @app.post(PREFIX+'/auth/request-password-reset'",start)
block=text[start:end];assert block.count('encoded=hasher(data.password)')==1
block=block.replace("        rate(request,'password_work',120,900,'all')\n        encoded=hasher(data.password)\n",'')
old_update="c.execute('UPDATE users SET verified_at=?,password_hash=?,nickname=? WHERE id=?',(moment,encoded,data.nickname or user['nickname'],user['id']))"
new_update="c.execute('UPDATE users SET verified_at=?,nickname=? WHERE id=?',(moment,data.nickname or user['nickname'],user['id']))"
assert old_update in block;block=block.replace(old_update,new_update)
text=text[:start]+block+text[end:]
text=text.replace('Verify your Nuxus homepage email and set your password by opening:', 'Verify your Nuxus homepage email by opening:')
js=old[app].decode()
anchor="  $('#verify-form').addEventListener('submit'"
assert js.count(anchor)==1
js=js.replace(anchor,"  if(tokenPurpose!=='reset')$('#verify-form').querySelectorAll('.field').forEach(field=>field.remove());\n"+anchor)
js=js.replace('if(form.elements.password.value!==form.elements.passwordConfirm.value)',"if(tokenPurpose==='reset'&&form.elements.password.value!==form.elements.passwordConfirm.value)")
js=js.replace('{token:verificationToken,password:form.elements.password.value}',"tokenPurpose==='reset'?{token:verificationToken,password:form.elements.password.value}:{token:verificationToken}")
js=js.replace('邮箱已验证，密码已设置。请使用新密码重新登录。','邮箱已验证。请使用注册时的密码登录。')
test='''import re
from tests.test_portal import PortalTests
t=PortalTests();t.setUp()
try:
 r=t.post('/auth/signup',dict(email='verify@example.com',nickname='Verify',password='abcdefgh'));assert r.status_code==202,r.text
 t.deliver();token=re.search(r'#token=(\\S+)',t.mail.messages[-1]['body']).group(1)
 with t.db.transaction() as c: before=c.one('SELECT password_hash FROM users WHERE email=?',('verify@example.com',))['password_hash']
 r=t.post('/auth/verify-email',dict(token=token));assert r.status_code==200,r.text
 with t.db.transaction() as c:
  u=c.one('SELECT * FROM users WHERE email=?',('verify@example.com',));assert u['password_hash']==before and u['verified_at']
 assert t.post('/auth/verify-email',dict(token=token)).status_code==400
 assert t.post('/auth/login',dict(email='verify@example.com',password='abcdefgh')).status_code==200
 assert t.post('/auth/reset-password',dict(token='x'*32)).status_code==422
 r=t.client.post('/api/v1/auth/verify-email',json=dict(token='x'*32),headers={'Origin':'https://foreign.test'});assert r.status_code==403
 print('Verification without password, password preservation, original login, replay, reset validation and Origin checks passed')
finally:t.tearDown()
'''
try:
 api.write_text(text)
 subprocess.run(['/opt/nuxus-portal/.venv/bin/python','-c',test],cwd='/opt/nuxus-portal',check=True)
 app.write_text(js)
 index.write_text(old[index].decode().replace('20261015-guest1','20261015-verify-once1'))
 subprocess.run(['systemctl','restart','nuxus-portal-api.service'],check=True)
 subprocess.run(['systemctl','is-active','--quiet','nuxus-portal-api.service'],check=True)
 print('Email verification simplified; production user records untouched')
except BaseException:
 for p,data in old.items():p.write_bytes(data)
 subprocess.run(['systemctl','restart','nuxus-portal-api.service'],check=True)
 raise
