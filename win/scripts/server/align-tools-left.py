from pathlib import Path
import fcntl
lock=open('/var/lock/aurora-release.lock','a');fcntl.flock(lock,fcntl.LOCK_EX|fcntl.LOCK_NB)
root=Path('/var/www/nuxus-homepage/cn-current').resolve()
path=root/'portal/style.css';text=path.read_text()
backup=Path('/var/backups/nuxus-homepage/tools-align-left-20261014');backup.mkdir(mode=0o700);(backup/'style.css').write_text(text)
rule='''
/* Shared left edge for tool identity, metadata and download controls. */
.tools-page .aurora-tool{flex-direction:column;align-items:flex-start;gap:18px;text-align:left}
.tools-page .aurora-tool-mark,.tools-page .aurora-tool-mark svg{width:40px;height:40px}
.tools-page .aurora-tool-copy{width:100%;flex:initial;text-align:left}
.tools-page .aurora-tool-action{width:100%;align-items:flex-start;text-align:left}
.tools-page .aurora-tool-copy h3,.tools-page .aurora-tool-copy p{margin-left:0;text-align:left}
'''
assert rule not in text
path.write_text(text+rule)
print('Tool titles, descriptions, metadata and downloads share left alignment')
