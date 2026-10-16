"""Start the existing interior camera transition after scene initialization."""
from pathlib import Path
import fcntl
lock=open('/var/lock/aurora-release.lock','a');fcntl.flock(lock,fcntl.LOCK_EX|fcntl.LOCK_NB)
root=Path('/var/www/nuxus-homepage/cn-current').resolve()
backup=Path('/var/backups/nuxus-homepage/house-auto-enter-20261014');backup.mkdir(mode=0o700)
source=root/'assets/hall-recovered-videos-20261014.js';text=source.read_text()
anchor='setOceanReflectionForDiagnostics:d})}ch();'
assert text.count(anchor)==1
text=text.replace(anchor,'setOceanReflectionForDiagnostics:d}),l.startExplore()}ch();')
bundle=root/'assets/house-auto-enter-20261014.js';bundle.write_text(text);bundle.chmod(0o644)
for name in ('metaverse.html','metaverse-clean-v2.html'):
 path=root/name;html=path.read_text();(backup/name).write_text(html)
 path.write_text(html.replace('hall-recovered-videos-20261014.js','house-auto-enter-20261014.js'))
fresh=root/'personal-house-auto-enter.html';fresh.write_text((root/'metaverse-clean-v2.html').read_text());fresh.chmod(0o644)
app=root/'portal/app.js';text=app.read_text();(backup/'app.js').write_text(text)
assert 'src="/metaverse-clean-v2.html"' in text
app.write_text(text.replace('src="/metaverse-clean-v2.html"','src="/personal-house-auto-enter.html"'))
index=root/'index.html';text=index.read_text();(backup/'index.html').write_text(text)
index.write_text(text.replace('20261015-verify-once1','20261015-auto-enter1'))
print('Existing startExplore transition runs once after successful scene setup')
