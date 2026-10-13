"""Package official runtime without extracting symlinks or losing POSIX modes on Windows."""
import hashlib, json, os, pathlib, plistlib, stat, struct, sys, zipfile
root, runtime, arch, output, icon = map(pathlib.Path, sys.argv[1:])
arch = str(arch)
target = output / f"Aurora-mac-{arch}.zip"
def add(out, name, data, mode=0o100644):
    item = zipfile.ZipInfo(name)
    item.create_system = 3
    item.external_attr = mode << 16
    item.compress_type = zipfile.ZIP_DEFLATED
    out.writestr(item, data)
with zipfile.ZipFile(runtime) as source, zipfile.ZipFile(target, 'w', compression=zipfile.ZIP_DEFLATED, compresslevel=6) as out:
    for item in source.infolist():
        if not item.filename.startswith('Electron.app/') or item.is_dir():
            continue
        if '/_CodeSignature/' in item.filename or item.filename.endswith('/default_app.asar'):
            continue
        data = source.read(item)
        name = item.filename.replace('Electron.app/', 'Aurora.app/', 1)
        if name == 'Aurora.app/Contents/Info.plist':
            info = plistlib.loads(data)
            info.update(CFBundleName='Aurora', CFBundleDisplayName='Aurora', CFBundleIdentifier='com.aurora.mac', CFBundleIconFile='aurora.icns', CFBundleShortVersionString='1.0.0', LSMinimumSystemVersion='13.0', NSAppleEventsUsageDescription='Aurora 在你确认后读取和操作 Mac 应用、Finder 与音乐播放器。', NSScreenCaptureUsageDescription='Aurora 在你确认后将窗口屏幕矩形保存为本机截图。')
            data = plistlib.dumps(info)
        item.filename = name
        item.create_system = 3
        out.writestr(item, data)
    image = icon.read_bytes()
    add(out, 'Aurora.app/Contents/Resources/aurora.icns', b'icns' + struct.pack('>I', len(image) + 16) + b'ic10' + struct.pack('>I', len(image) + 8) + image)
    for directory in ['app', 'ui']:
        for file in sorted((root / directory).rglob('*')):
            if file.is_file():
                add(out, 'Aurora.app/Contents/Resources/app/' + file.relative_to(root).as_posix(), file.read_bytes())
    add(out, 'Aurora.app/Contents/Resources/app/package.json', (root / 'package.json').read_bytes())
    add(out, '使用说明.txt', ('Aurora Mac ' + arch + '\nmacOS 13+。这是未公证的独立Mac构建。\n运行“安装 Aurora.command”将应用复制到 ~/Applications 并进行本机 ad-hoc 签名。不会关闭Gatekeeper。\n首次系统安全检查仍可能要求在隐私与安全性允许打开。\n账号连接独立Mac网关，默认 http://127.0.0.1:5285/。Windows网关不能用于此版本。\n真实Mac运行、辅助功能/自动化/屏幕录制、钥匙串与音乐尚待硬件验收。\n').encode())
    command = '''#!/bin/zsh
set -e
base="${0:A:h}"
target="$HOME/Applications/Aurora.app"
if [[ -e "$target" ]]; then
  print "Aurora.app 已存在，请先手动移动旧版本后再安装。"
  exit 1
fi
mkdir -p "$HOME/Applications"
/usr/bin/ditto "$base/Aurora.app" "$target"
/usr/bin/codesign --force --deep --preserve-metadata=entitlements --sign - "$target"
/usr/bin/open "$target"
'''
    add(out, '安装 Aurora.command', command.encode(), 0o100755)
with zipfile.ZipFile(target) as z:
    info = plistlib.loads(z.read('Aurora.app/Contents/Info.plist'))
    assert info['CFBundleIdentifier'] == 'com.aurora.mac'
    main = z.getinfo('Aurora.app/Contents/MacOS/Electron')
    assert main.external_attr >> 16 & 0o111, 'Main binary lost execute permissions'
    assert z.read(main)[:4] in [b'\xcf\xfa\xed\xfe', b'\xfe\xed\xfa\xcf'], 'Not Mach-O'
    cputype = int.from_bytes(z.read(main)[4:8], 'little')
    assert cputype == (0x100000c if arch == 'arm64' else 0x1000007), 'Wrong architecture'
    assert any(stat.S_ISLNK(i.external_attr >> 16) for i in z.infolist()), 'Framework symlinks lost'
    assert z.read('Aurora.app/Contents/Resources/app/app/main.cjs') == (root / 'app/main.cjs').read_bytes()
    assert z.testzip() is None
digest = hashlib.sha256(target.read_bytes()).hexdigest()
(output / (target.name + '.sha256')).write_text(digest + '  ' + target.name + '\n')
print(json.dumps({'file': str(target), 'bytes': target.stat().st_size, 'sha256': digest, 'architecture': arch, 'zip_verified': True}))
