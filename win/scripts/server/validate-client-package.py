#!/usr/bin/env python3
"""Validate every update payload before privileged installation. No network access."""
import hashlib
import json
from pathlib import Path
import re
import struct
import sys

MAXIMUM = 512 * 1024 * 1024
FIXED = {'Aurora-win-x64.exe', 'latest.json', 'deploy-client-updates.sh',
         'aurora-updates.conf', 'aurora-public-updates.conf', 'prune-releases.py', 'validate-client-package.py'}


def validate(root, current_version=None):
    root = Path(root)
    def file(name):
        path = root / name
        if path.is_symlink() or not path.is_file():
            raise ValueError('Missing real package file: ' + name)
        return path
    checksums = {}
    for line in file('package.sha256').read_text().splitlines():
        match = re.fullmatch(r'([a-fA-F0-9]{64})  ([A-Za-z0-9_.-]+)', line)
        if not match or match[2] in checksums:
            raise ValueError('Invalid checksum entry')
        checksums[match[2]] = match[1].lower()
    if file('latest.json').stat().st_size > 1024 * 1024:
        raise ValueError('Manifest too large')
    manifest = json.loads(file('latest.json').read_text())
    version = manifest['tag_name'].removeprefix('v')
    if not re.fullmatch(r'[0-9]+\.[0-9]+\.[0-9]+', version) or manifest['draft'] is not False or manifest['prerelease'] is not False:
        raise ValueError('Invalid version')
    if current_version:
        if not re.fullmatch(r'[0-9]+\.[0-9]+\.[0-9]+', current_version) or tuple(map(int, version.split('.'))) <= tuple(map(int, current_version.split('.'))):
            raise ValueError('Publication must advance the current version')
    if len(manifest['assets']) != 1:
        raise ValueError('Exactly one full package required')
    asset = manifest['assets'][0]
    def digest(value):
        if not isinstance(value, str) or not re.fullmatch(r'sha256:[a-fA-F0-9]{64}', value):
            raise ValueError('Invalid digest')
        return value[7:].lower()
    if asset['name'] != 'Aurora-win-x64.exe' or asset['download_path'] != f'updates/windows/{version}/Aurora-win-x64.exe':
        raise ValueError('Invalid full package path')
    full_hash = digest(asset['digest'])
    if type(asset['size']) is not int or not 0 < asset['size'] <= MAXIMUM or file(asset['name']).stat().st_size != asset['size']:
        raise ValueError('Invalid full package size')
    payloads = [asset['name']]
    deltas = manifest.get('deltas', [])
    if not isinstance(deltas, list) or len(deltas) > 8:
        raise ValueError('Too many deltas')
    expected_hashes = {asset['name']: full_hash}
    for delta in deltas:
        base_hash = digest(delta['base_digest'])
        name = f'delta-{base_hash}.aud'
        if delta['format'] != 'aurora-delta-v1' or delta['download_path'] != f'updates/windows/{version}/{name}' or name in payloads:
            raise ValueError('Invalid delta path/format')
        if type(delta['base_size']) is not int or not 0 < delta['base_size'] <= MAXIMUM or type(delta['size']) is not int or not 0 < delta['size'] < asset['size']:
            raise ValueError('Invalid delta size')
        patch = file(name)
        if patch.stat().st_size != delta['size']:
            raise ValueError('Delta length mismatch')
        with patch.open('rb') as stream:
            header = stream.read(88)
        if len(header) != 88:
            raise ValueError('Truncated delta header')
        magic, base_size, target_size, source, target = struct.unpack('<8sqq32s32s', header)
        if magic != b'AURD0001' or base_size != delta['base_size'] or target_size != asset['size'] or source.hex() != base_hash or target.hex() != full_hash:
            raise ValueError('Delta header does not match manifest')
        payloads.append(name)
        expected_hashes[name] = digest(delta['digest'])
    expected = FIXED | set(payloads)
    if set(checksums) != expected or {p.name for p in root.iterdir()} != expected | {'package.sha256'}:
        raise ValueError('Package file/checksum set mismatch')
    for name, checksum in checksums.items():
        path = file(name)
        if path.stat().st_size > (MAXIMUM if name in payloads else 1024 * 1024):
            raise ValueError('Package file too large')
        with path.open('rb') as stream:
            hasher = hashlib.sha256()
            for block in iter(lambda: stream.read(1024 * 1024), b''):
                hasher.update(block)
            actual = hasher.hexdigest()
        if actual != checksum or name in expected_hashes and actual != expected_hashes[name]:
            raise ValueError('Package digest mismatch: ' + name)
    return payloads


if __name__ == '__main__':
    print('\n'.join(validate(sys.argv[1], sys.argv[2] if len(sys.argv) > 2 else None)))
