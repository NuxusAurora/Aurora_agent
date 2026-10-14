#!/usr/bin/env python3
"""Prune direct version directories after publication has been verified."""
import json
from pathlib import Path
import re
import shutil
import sys


def prune(root, current, previous, receipt, pattern, *, process_root='/proc'):
    root, current, receipt = map(Path, (root, current, receipt))
    previous = Path(previous) if previous else None
    if root.is_symlink() or root.resolve(strict=True) != root:
        raise ValueError('Version root must be a canonical directory')
    keep = {current} | ({previous} if previous else set())
    for path in keep:
        if path.parent != root or path.is_symlink() or not path.is_dir():
            raise ValueError('Retained release must be a direct real directory')
        if path.resolve(strict=True) != path or not re.fullmatch(pattern, path.name):
            raise ValueError('Invalid retained release')
    if receipt.resolve().is_relative_to(root):
        raise ValueError('Receipt must be outside the version root')
    candidates = []
    for path in root.iterdir():
        if path in keep or not re.fullmatch(pattern, path.name):
            continue
        if path.is_symlink() or not path.is_dir() or path.resolve(strict=True) != path:
            raise ValueError('Unsafe version entry: ' + str(path))
        candidates.append(path)
    # Fail before deletion if a process uses any candidate as executable, cwd,
    # mapped library, or open file (including downloads).
    for proc in Path(process_root).iterdir():
        if not proc.name.isdigit():
            continue
        refs = []
        try:
            for name in ('exe', 'cwd'):
                try:
                    refs.append((proc / name).resolve(strict=True))
                except FileNotFoundError:
                    pass
            for fd in (proc / 'fd').iterdir():
                try:
                    refs.append(fd.resolve(strict=True))
                except FileNotFoundError:
                    pass
            for line in (proc / 'maps').read_text().splitlines():
                fields = line.split(None, 5)
                if len(fields) == 6 and fields[5].startswith('/'):
                    refs.append(Path(fields[5].removesuffix(' (deleted)')))
        except FileNotFoundError:
            continue  # Process exited during enumeration.
        for ref in refs:
            if any(ref == path or path in ref.parents for path in candidates):
                raise ValueError('Release is in use: ' + str(ref))
    result = {'kept': sorted(map(str, keep)), 'planned': sorted(map(str, candidates)),
              'deleted': [], 'status': 'started'}
    def save():
        with receipt.open('w') as stream:
            json.dump(result, stream, indent=2)
        receipt.chmod(0o600)
    save()
    try:
        for path in candidates:
            if path.is_symlink() or path.resolve(strict=True) != path:
                raise ValueError('Version path changed before deletion')
            shutil.rmtree(path)
            result['deleted'].append(str(path))
            save()
        result['status'] = 'verified'
        save()
    except Exception:
        result['status'] = 'failed'
        save()
        raise
    print('release_cleanup=' + json.dumps(result))


if __name__ == '__main__':
    prune(*sys.argv[1:])
