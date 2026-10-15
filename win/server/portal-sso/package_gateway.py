"""Create the immutable Linux upload archive with LF-only checksum metadata."""
import argparse
import hashlib
from pathlib import Path
import re
import shutil
import tarfile

parser=argparse.ArgumentParser()
parser.add_argument('--published',type=Path,required=True)
parser.add_argument('--source',type=Path,required=True)
parser.add_argument('--revision',required=True)
parser.add_argument('--archive',type=Path,required=True)
args=parser.parse_args()
assert re.fullmatch('[0-9a-f]{7,40}',args.revision)
assert not args.archive.exists()
for name in ('aurora-gateway.service','deploy-release.sh','prune-releases.py'):
    shutil.copyfile(args.source/'win/scripts/server'/name,args.published/name)
(args.published/'source-commit.txt').write_bytes((args.revision+'\n').encode())
files=sorted(p for p in args.published.iterdir() if p.is_file() and p.name!='package.sha256')
manifest=''.join(hashlib.sha256(p.read_bytes()).hexdigest()+'  '+p.name+'\n' for p in files).encode()
assert b'\r' not in manifest
assert re.search(rb'^[a-f0-9]{64}  prune-releases\.py$',manifest,re.M)
(args.published/'package.sha256').write_bytes(manifest)
with tarfile.open(args.archive,'w:gz') as archive:
    for file in sorted(args.published.iterdir()):
        assert file.is_file()
        archive.add(file,arcname=file.name,recursive=False)
with tarfile.open(args.archive) as archive:
    assert archive.extractfile('package.sha256').read()==manifest
print(f'LF manifest verified; {len(files)} release files; archive={args.archive}')
