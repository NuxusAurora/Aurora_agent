"""Publish a verified, complete MP3Cut portable ZIP and append its download row."""
from pathlib import Path
import fcntl
import hashlib
import json
import os
import re
import shutil
import sys
import zipfile

upload = Path(sys.argv[1]).resolve()
expected = sys.argv[2].lower()
assert re.fullmatch(r'[a-f0-9]{64}', expected)
archive = upload / 'MP3Cut-Windows-x64-portable.zip'
assert hashlib.sha256(archive.read_bytes()).hexdigest() == expected
with zipfile.ZipFile(archive) as package:
    names = package.namelist()
    assert 'MP3Cut/MP3Cut.exe' in names
    assert any(n.startswith('MP3Cut/_internal/') for n in names)
    assert any(n.startswith('MP3Cut/licenses/') for n in names)
    assert 'MP3Cut/THIRD_PARTY_NOTICES.md' in names
    assert package.testzip() is None

lock = open('/var/lock/aurora-release.lock', 'a')
fcntl.flock(lock, fcntl.LOCK_EX | fcntl.LOCK_NB)
root = Path('/var/www/nuxus-homepage/cn-current').resolve()
module = root / 'portal/tools-view.js'
text = module.read_text()
app = root / 'portal/app.js'
index = root / 'index.html'
app_text = app.read_text()
index_text = index.read_text()
app_new, count = re.subn(r"\./tools-view\.js(?:\?[^'\"]*)?", './tools-view.js?v=mp3cut-20261015', app_text)
assert count == 1
index_new, count = re.subn(r'portal/app\.js(?:\?[^"\s]*)?', 'portal/app.js?v=mp3cut-20261015', index_text)
assert count == 1
assert '/downloads/mp3cut/' not in text
assert text.count('</section>') == 1
destination = root / 'downloads/mp3cut/20261015'
assert not destination.exists()
backup = Path('/var/backups/nuxus-homepage/mp3cut-20261015')
backup.mkdir(mode=0o700)
shutil.copyfile(module, backup / 'tools-view.js')
shutil.copyfile(app, backup / 'app.js')
shutil.copyfile(index, backup / 'index.html')
size = archive.stat().st_size
row = ('<article class="aurora-tool"><div class="aurora-tool-copy">'
       '<h3>MP3 轻剪</h3><p>MP3 剪辑 · 电脑声音录制</p>'
       f'<span>便携版 · {round(size / 1048576)} MB</span></div>'
       '<div class="aurora-tool-action"><a class="button primary" '
       'href="/downloads/mp3cut/20261015/MP3Cut-Windows-x64-portable.zip" '
       'download>下载 Windows 版</a><small>Windows 10 / 11 · x64 · 解压使用</small>'
       '</div></article>')
destination.mkdir(parents=True, mode=0o755)
target = destination / archive.name
shutil.copyfile(archive, target)
target.chmod(0o644)
assert hashlib.sha256(target.read_bytes()).hexdigest() == expected
temporary = module.with_suffix('.mp3cut.tmp')
temporary.write_text(text.replace('</section>', row + '</section>'))
temporary.chmod(0o644)
os.replace(temporary, module)
app.write_text(app_new)
index.write_text(index_new)
receipt = {'path': str(target), 'size': size, 'sha256': expected,
           'backup': str(backup), 'homepage': str(root)}
(backup / 'receipt.json').write_text(json.dumps(receipt, indent=2))
print(json.dumps(receipt))
