from pathlib import Path
import fcntl,re
lock=open('/var/lock/aurora-release.lock','a');fcntl.flock(lock,fcntl.LOCK_EX|fcntl.LOCK_NB)
root=Path('/var/www/nuxus-homepage/cn-current').resolve()
backup=Path('/var/backups/nuxus-homepage/remove-private-channel-20261014');backup.mkdir(mode=0o700)
index=root/'index.html';text=index.read_text();(backup/'index.html').write_text(text)
text,count=re.subn(r'\s*<a href="#chat" data-page="chat">.*?</a>','',text);assert count==1
text=text.replace('个人小屋与私人聊天频道','个人小屋').replace('20261015-far-near1','20261015-no-chat1')
text=text.replace('你仍可访问 <a href="https://element.io/download">Element 官方下载</a>。','')
index.write_text(text)
app=root/'portal/app.js';text=app.read_text();(backup/'app.js').write_text(text)
assert "chat:'私人聊天频道'," in text
text=text.replace("chat:'私人聊天频道',",'')
text=text.replace('<dt>聊天室</dt><dd>独立申请，需站主审核</dd>','')
text=text.replace('<p class="auth-notice">注册仅创建主页账号。私人聊天频道需要验证邮箱并单独申请，获得站主批准。</p>','')
text=text.replace("page==='tools'?toolsView():chatView()","page==='tools'?toolsView():showcaseView()")
text=text.replace("if(page==='chat')loadApplication(pageEpoch);",'')
start=text.index('function chatView(){');end=text.index('function bindContent(){',start)
text=text[:start]+text[end:]
app.write_text(text)
print('Private channel navigation and page removed; legacy #chat falls back to showcase')
