from pathlib import Path
import fcntl
lock=open('/var/lock/aurora-release.lock','a');fcntl.flock(lock,fcntl.LOCK_EX|fcntl.LOCK_NB)
root=Path('/var/www/nuxus-homepage/cn-current').resolve();app=root/'portal/app.js';text=app.read_text()
old='<a class="showcase-game-link" href="${GAME}" ${external} aria-label="在新标签页打开 Fold-Castle 游戏">打开游戏 ${glyph(\'arrow\')}</a>'
new='<a class="showcase-watch" href="${GAME}" ${external} aria-label="在新标签页打开 Fold-Castle 游戏">${glyph(\'play\')}<span>打开游戏</span>${glyph(\'arrow\')}</a>'
assert text.count(old)==1
backup=Path('/var/backups/nuxus-homepage/game-button-style-20261014');backup.mkdir(mode=0o700);(backup/'app.js').write_text(text)
app.write_text(text.replace(old,new))
index=root/'index.html';text=index.read_text();(backup/'index.html').write_text(text)
index.write_text(text.replace('20261015-downloads1','20261015-game-button1'))
print('Game link reuses previous watch button appearance; destination unchanged')
