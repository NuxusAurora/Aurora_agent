"""Center the landing ICP link directly below the gate footer."""
from pathlib import Path
import fcntl

lock = open('/var/lock/aurora-release.lock', 'a')
fcntl.flock(lock, fcntl.LOCK_EX | fcntl.LOCK_NB)
root = Path('/var/www/nuxus-homepage/cn-current').resolve()
html_path, css_path = root / 'index.html', root / 'portal/style.css'
html, css = html_path.read_text(), css_path.read_text()
anchor = '<a class="icp-link" href="https://beian.miit.gov.cn/" target="_blank" rel="noopener noreferrer">浙ICP备2026085460号</a>'
old = '<div class="landing-bottom">© NUXUSAURORA' + anchor
assert html.count(old) == 1
assert html.count('<p class="gate-footer">作品 · 想法 · 相遇</p>') == 1
backup = Path('/var/backups/nuxus-homepage/icp-center-20261014')
backup.mkdir(mode=0o700)
(backup / 'index.html').write_text(html)
(backup / 'style.css').write_text(css)
html = html.replace(old, '<div class="landing-bottom">© NUXUSAURORA')
html = html.replace('<p class="gate-footer">作品 · 想法 · 相遇</p>', '<p class="gate-footer">作品 · 想法 · 相遇</p>\n      <div class="gate-icp">' + anchor + '</div>')
css += '\n.gate-icp{display:flex;justify-content:center;width:100%;margin-top:12px;text-align:center}.gate-icp .icp-link{display:inline-block;font-size:12px;line-height:1.5;letter-spacing:normal;white-space:nowrap;color:inherit}\n'
assert html.count(anchor) == 2
css_path.write_text(css)
html_path.write_text(html)
print('ICP centered below gate footer; dashboard footer preserved')
