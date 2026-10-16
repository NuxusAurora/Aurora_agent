from pathlib import Path
import fcntl,re,shutil
lock=open('/var/lock/aurora-release.lock','a');fcntl.flock(lock,fcntl.LOCK_EX|fcntl.LOCK_NB)
root=Path('/var/www/nuxus-homepage/cn-current').resolve();backup=Path('/var/backups/nuxus-homepage/tools-20261014');backup.mkdir(mode=0o700)
for name in ('index.html','portal/app.js','portal/style.css'):shutil.copyfile(root/name,backup/Path(name).name)
html=(root/'index.html').read_text();js=(root/'portal/app.js').read_text();css=(root/'portal/style.css').read_text()
html,count=re.subn(r'<div class="sidebar-note">.*?</div>','',html,count=1);assert count==1
anchor='<a href="#chat" data-page="chat">';assert anchor in html
html=html.replace(anchor,'<a href="#tools" data-page="tools"><span class="nav-icon" data-icon="grid"></span>工具</a>\n        '+anchor)
assert "chat:'私人聊天频道'}" in js
js="import {toolsView,bindTools} from './tools-view.js';\nlet disposeTools=()=>{};\n"+js
js=js.replace("chat:'私人聊天频道'}","chat:'私人聊天频道',tools:'工具'}")
js=js.replace('pageEpoch++;clearNativeToken();','pageEpoch++;disposeTools();clearNativeToken();')
js=js.replace("page==='metaverse'?metaverseView():chatView()","page==='metaverse'?metaverseView():page==='tools'?toolsView():chatView()")
js=js.replace("bindContent();if(page==='chat')","bindContent();if(page==='tools')disposeTools=bindTools(content);if(page==='chat')")
css+='\n.tools-page{max-width:1040px;margin:0 auto}.tools-page>h2{font-size:22px;font-weight:500;margin:8px 0 30px}.aurora-tool{display:flex;align-items:center;gap:26px;padding:30px 0;border-top:1px solid #63717b66;border-bottom:1px solid #63717b66}.aurora-tool-mark{width:64px;flex-shrink:0;color:#edf2f5}.aurora-tool-mark svg{width:64px;height:64px}.aurora-tool-copy{flex:1}.aurora-tool-copy h3{font-size:27px;font-weight:500;margin:0 0 8px}.aurora-tool-copy p{margin:0 0 12px;color:#c2cbd1}.aurora-tool-copy span,.aurora-tool-action small{font-size:12px;color:#a7bbc8}.aurora-tool-action{display:flex;flex-direction:column;align-items:center;gap:10px}@media(max-width:600px){.aurora-tool{flex-wrap:wrap;gap:18px}.aurora-tool-action{width:100%;align-items:stretch;text-align:center}.aurora-tool-mark,.aurora-tool-mark svg{width:48px;height:48px}}\n'
shutil.copyfile('/home/ubuntu/aurora-domain-20261014/tools-view.js',root/'portal/tools-view.js');(root/'portal/tools-view.js').chmod(0o644)
(root/'portal/app.js').write_text(js);(root/'portal/style.css').write_text(css);(root/'index.html').write_text(html)
print('Tools route installed; sidebar note removed')
