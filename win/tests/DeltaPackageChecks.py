"""Isolated update-package contract checks; no service or network operations."""
import hashlib
import importlib.util
import json
from pathlib import Path
import struct
import sys
import tempfile

spec = importlib.util.spec_from_file_location('validator', Path(__file__).resolve().parents[1] / 'scripts/server/validate-client-package.py')
validator = importlib.util.module_from_spec(spec)
spec.loader.exec_module(validator)
output = Path(sys.argv[1]).resolve()
output.mkdir(parents=True, exist_ok=True)
passed = 0


def fixture(root, delta=True):
    for name in validator.FIXED:
        (root / name).write_bytes(b'fixture')
    payload = b'full-executable-fixture' * 1000
    (root / 'Aurora-win-x64.exe').write_bytes(payload)
    target_hash = hashlib.sha256(payload).hexdigest()
    manifest = dict(tag_name='v2.0.1', draft=False, prerelease=False, assets=[dict(
        name='Aurora-win-x64.exe', size=len(payload), digest='sha256:' + target_hash,
        download_path='updates/windows/2.0.1/Aurora-win-x64.exe')])
    if delta:
        source_hash = 'a' * 64
        name = 'delta-' + source_hash + '.aud'
        patch = struct.pack('<8sqq32s32s', b'AURD0001', 20000, len(payload), bytes.fromhex(source_hash), bytes.fromhex(target_hash)) + b'compressed-fixture'
        (root / name).write_bytes(patch)
        manifest['deltas'] = [dict(format='aurora-delta-v1', base_size=20000, base_digest='sha256:' + source_hash,
            size=len(patch), digest='sha256:' + hashlib.sha256(patch).hexdigest(), download_path='updates/windows/2.0.1/' + name)]
    return manifest


def save(root, manifest):
    (root / 'latest.json').write_text(json.dumps(manifest))
    lines = [hashlib.sha256(p.read_bytes()).hexdigest() + '  ' + p.name for p in sorted(root.iterdir()) if p.name != 'package.sha256']
    (root / 'package.sha256').write_text('\n'.join(lines) + '\n')


for mode in ('legacy-full', 'valid-delta', 'advance-version', 'same-version', 'older-version', 'traversal', 'cross-origin', 'header-mismatch', 'size-mismatch', 'unknown-format', 'duplicate', 'many', 'corrupt', 'missing', 'extra', 'checksum-traversal'):
    with tempfile.TemporaryDirectory(dir=output) as folder:
        root = Path(folder)
        manifest = fixture(root, mode != 'legacy-full')
        delta = manifest.get('deltas', [None])[0]
        patch = root / ('delta-' + 'a' * 64 + '.aud')
        if mode == 'traversal': delta['download_path'] = 'updates/windows/2.0.1/../../secret'
        if mode == 'cross-origin': delta['download_path'] = 'https://evil.invalid/patch'
        if mode == 'header-mismatch': patch.write_bytes(patch.read_bytes()[:56] + bytes(32) + b'fixture')
        if mode == 'size-mismatch': delta['size'] = 1
        if mode == 'unknown-format': delta['format'] = 'unsupported'
        if mode == 'duplicate': manifest['deltas'] *= 2
        if mode == 'many': manifest['deltas'] *= 9
        save(root, manifest)
        if mode == 'corrupt': patch.write_bytes(patch.read_bytes()[:-1] + b'!')
        if mode == 'missing': patch.unlink()
        if mode == 'extra': (root / 'unhashed.exe').write_bytes(b'extra')
        if mode == 'checksum-traversal':
            with (root / 'package.sha256').open('a') as stream: stream.write('0' * 64 + '  ../outside\n')
        try:
            current = {'advance-version': '2.0.0', 'same-version': '2.0.1', 'older-version': '2.0.2'}.get(mode)
            result = validator.validate(root, current)
            if mode not in ('legacy-full', 'valid-delta', 'advance-version'):
                raise AssertionError('Invalid package accepted: ' + mode)
            assert len(result) == (1 if mode == 'legacy-full' else 2)
        except (ValueError, FileNotFoundError):
            if mode in ('legacy-full', 'valid-delta', 'advance-version'):
                raise
        passed += 1
        print('PASS', mode)
(output / 'checks.json').write_text(json.dumps({'passed': passed}))
print('Passed', passed, 'package checks.')
