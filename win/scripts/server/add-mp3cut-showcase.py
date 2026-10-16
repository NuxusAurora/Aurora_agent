"""Append MP3Cut to the existing showcase using its navigation contracts."""
from pathlib import Path
import fcntl
import re
import shutil

lock = open('/var/lock/aurora-release.lock', 'a')
fcntl.flock(lock, fcntl.LOCK_EX | fcntl.LOCK_NB)
root = Path('/var/www/nuxus-homepage/cn-current').resolve()
app = root / 'portal/app.js'
index = root / 'index.html'
text = app.read_text()
assert 'id="project-mp3cut"' not in text
old = "${glyph('tool')}<span>工具 <small>(1)</small></span>"
assert text.count(old) == 1
text = text.replace(old, "${glyph('tool')}<span>工具 <small>(2)</small></span>")
anchor = "${jump('project-linkos', 'LinkOS', 'tool', 'tools')}"
assert text.count(anchor) == 1
text = text.replace(anchor, anchor + "\n        ${jump('project-mp3cut', 'MP3 轻剪', 'tool', 'tools')}")
anchor = '        <article class="showcase-project showcase-project--small" id="project-xiaobai"'
assert text.count(anchor) == 1
row = '''        <article class="showcase-project showcase-project--small" id="project-mp3cut" data-project-category="tools" aria-labelledby="project-mp3cut-title">
          <div class="showcase-project-copy">
            <p class="showcase-project-handle">${glyph('link')}<span>#mp3cut</span></p>
            <h3 id="project-mp3cut-title" tabindex="-1">MP3 轻剪</h3>
            <p class="showcase-description">本地 MP3 剪辑与电脑声音录制工具。</p>
            ${tags(['MP3 剪辑', '声音录制', 'Windows 便携版'])}
            <button class="showcase-watch" type="button" data-route="tools">${glyph('download')}<span>前往下载</span>${glyph('arrow')}</button>
          </div>
          <div class="showcase-media-pending" aria-label="MP3 轻剪 Windows 便携版">
            ${glyph('tool')}<span>MP3 轻剪</span><small>Windows 10 / 11 · x64</small>
          </div>
        </article>
'''
text = text.replace(anchor, row + anchor)
index_text, count = re.subn(r'portal/app\.js(?:\?[^"\s]*)?', 'portal/app.js?v=mp3cut-showcase-20261015', index.read_text())
assert count == 1
backup = Path('/var/backups/nuxus-homepage/mp3cut-showcase-20261015')
backup.mkdir(mode=0o700)
shutil.copyfile(app, backup / 'app.js')
shutil.copyfile(index, backup / 'index.html')
app.write_text(text)
index.write_text(index_text)
print('MP3Cut showcase installed: tools count 2, quick jump, download navigation; backup:', backup)
