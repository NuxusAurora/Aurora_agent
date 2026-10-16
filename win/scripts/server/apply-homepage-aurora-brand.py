from pathlib import Path
import fcntl
import shutil

lock=open('/var/lock/aurora-release.lock','a');fcntl.flock(lock,fcntl.LOCK_EX|fcntl.LOCK_NB)
root=Path('/var/www/nuxus-homepage/cn-current').resolve()
html_path=root/'index.html'; css_path=root/'portal/style.css'
html=html_path.read_text();css=css_path.read_text()
backup=Path('/var/backups/nuxus-homepage/aurora-brand-typing-20261014');backup.mkdir(mode=0o700)
(backup/'index.html').write_text(html);(backup/'style.css').write_text(css)
old='<svg viewBox="0 0 30 30" aria-hidden="true"><path d="m15 2 12 7v13l-12 7L3 22V9zM3 9l12 7 12-7M15 16v13"/></svg><span>NUXUS<small>PERSONAL SPACE</small></span>'
mark='<svg viewBox="0 0 32 32" aria-hidden="true" style="fill:currentColor;stroke:none"><path d="M16 1 20.3301 8.5 11.6699 8.5Z"/><path d="M28.9904 23.5 20.3301 23.5 24.6603 16Z"/><path d="M3.0096 23.5 7.3397 16 11.6699 23.5Z"/><path d="M12.5 9.9378 19.5 9.9378 23 16 19.5 22.0622 12.5 22.0622 9 16Z"/></svg><span>Aurora<small>PERSONAL SPACE</small></span>'
assert html.count(old)==1
html=html.replace(old,mark).replace('aria-label="NUXUS 作品展示"','aria-label="Aurora 作品展示"')
assert html.count('</head>')==1
html=html.replace('</head>','  <script src="/portal/aurora-mark-motion.js" defer></script>\n</head>')
css+='\n.gate-emblem svg,.brand > svg{transform-origin:center;transform-box:fill-box}\n'
shutil.copyfile('/home/ubuntu/aurora-domain-20261014/aurora-mark-motion.js',root/'portal/aurora-mark-motion.js')
(root/'portal/aurora-mark-motion.js').chmod(0o644)
css_path.write_text(css);html_path.write_text(html)
print('Aurora sidebar identity and input-driven marks installed')
