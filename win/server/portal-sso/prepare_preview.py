"""Create candidate frontend files from today's live site without publishing."""
from pathlib import Path
from patch_site import website_app, website_index, website_tools

root=Path('/var/www/nuxus-homepage/cn-current').resolve()
output=Path(__file__).resolve().parent/'preview'
output.mkdir()
for source,name,patch in [('index.html','index.html',website_index),('portal/app.js','app.js',website_app),('portal/tools-view.js','tools-view.js',website_tools)]:
    (output/name).write_text(patch((root/source).read_text()))
print('Candidate frontend prepared without publishing.')
