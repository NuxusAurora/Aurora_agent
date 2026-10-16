"""Apply the requested ICP footer to the user's editable v16 homepage source."""
from pathlib import Path
import sys

root = Path(sys.argv[1]).resolve()
html_path = root / 'src/index.html'
css_path = root / 'src/style.css'
html = html_path.read_text(encoding='utf-8')
anchor = '<a class="icp-link" href="https://beian.miit.gov.cn/" target="_blank" rel="noopener noreferrer">浙ICP备2026085460号</a>'
if anchor not in html:
    landing = '© NUXUSAURORA<span>MAKE ROOM FOR CURIOSITY</span>'
    dashboard = '<footer class="dashboard-footer"><span>NUXUSAURORA</span>'
    assert html.count(landing) == 1 and html.count(dashboard) == 1
    html = html.replace(landing, '© NUXUSAURORA' + anchor + '<span>MAKE ROOM FOR CURIOSITY</span>')
    html = html.replace(dashboard, dashboard + anchor)
assert html.count(anchor) == 2
html_path.write_text(html, encoding='utf-8')
css = css_path.read_text(encoding='utf-8')
rule = '.landing-bottom,.dashboard-footer{flex-wrap:wrap;gap:8px 16px}.icp-link{font-size:12px;line-height:1.5;letter-spacing:normal;white-space:nowrap}.icp-link:hover{text-decoration:underline}'
if rule not in css:
    css_path.write_text(css.rstrip() + '\n' + rule + '\n', encoding='utf-8')
print('ICP footer configured in landing and dashboard')
