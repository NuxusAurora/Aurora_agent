"""Replace the MP3Cut showcase placeholder with the user's original screenshot."""
from pathlib import Path
import fcntl
import hashlib
import re
import shutil
import sys

source = Path(sys.argv[1])
assert hashlib.sha256(source.read_bytes()).hexdigest() == sys.argv[2]
lock = open('/var/lock/aurora-release.lock', 'a')
fcntl.flock(lock, fcntl.LOCK_EX | fcntl.LOCK_NB)
root = Path('/var/www/nuxus-homepage/cn-current').resolve()
app = root / 'portal/app.js'
index = root / 'index.html'
old = '''<div class="showcase-media-pending" aria-label="MP3 轻剪 Windows 便携版">
            ${glyph('tool')}<span>MP3 轻剪</span><small>Windows 10 / 11 · x64</small>
          </div>'''
new = '''<div class="showcase-media"><a href="/assets/mp3cut-interface-20261015.png" target="_blank" rel="noopener noreferrer" aria-label="查看 MP3 轻剪完整软件截图"><img src="/assets/mp3cut-interface-20261015.png" alt="MP3 轻剪实际软件界面：录制电脑声音、选择 MP3、音频选区和导出 MP3" width="1958" height="1523" loading="lazy" style="display:block;width:100%;height:auto;border-radius:4px"></a></div>'''
text = app.read_text()
assert text.count(old) == 1
index_text, count = re.subn(r'portal/app\.js(?:\?[^"\s]*)?', 'portal/app.js?v=mp3cut-screenshot-20261015', index.read_text())
assert count == 1
backup = Path('/var/backups/nuxus-homepage/mp3cut-screenshot-20261015')
backup.mkdir(mode=0o700)
shutil.copyfile(app, backup / 'app.js')
shutil.copyfile(index, backup / 'index.html')
target = root / 'assets/mp3cut-interface-20261015.png'
assert not target.exists()
shutil.copyfile(source, target)
target.chmod(0o644)
app.write_text(text.replace(old, new))
index.write_text(index_text)
print('MP3Cut original screenshot installed; sha256:', hashlib.sha256(target.read_bytes()).hexdigest())
