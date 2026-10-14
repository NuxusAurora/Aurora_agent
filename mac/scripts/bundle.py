"""Package official runtime without extracting symlinks or losing POSIX modes on Windows."""
import hashlib, json, os, pathlib, plistlib, stat, struct, sys, zipfile
root, runtime, arch, output, icon = map(pathlib.Path, sys.argv[1:])
arch = str(arch)
version = json.loads((root / 'package.json').read_text(encoding='utf-8'))['version']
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
            info.update(CFBundleName='Aurora', CFBundleDisplayName='Aurora', CFBundleIdentifier='com.aurora.mac', CFBundleIconFile='aurora.icns', CFBundleShortVersionString=version, CFBundleVersion=version, LSMinimumSystemVersion='13.0', NSAppleEventsUsageDescription='Aurora 在你确认后读取和操作 Mac 应用、Finder 与音乐播放器。', NSScreenCaptureUsageDescription='Aurora 在你确认后将窗口屏幕矩形保存为本机截图。')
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
    add(out, '使用说明.txt', ('Aurora Mac ' + version + ' / ' + arch + '\nmacOS 13+。这是未公证的独立Mac构建。\n运行“安装 Aurora.command”安装到 ~/Applications，并进行本机 ad-hoc 签名。旧版经本人确认后备份再替换，不关闭Gatekeeper。\n首次系统安全检查仍可能要求在隐私与安全性允许打开。\n账号连接独立Mac网关，默认 http://127.0.0.1:5285/，需要本轮同步网关。Windows网关不能用于此版本。\n更多功能含登录、恢复、手动更新、重启和关闭；登录不会自动更新。\n真实Mac运行、辅助功能/自动化/屏幕录制、钥匙串、视觉输入、近期软件及安装更新仍待硬件验收。\n').encode())
    command = '''#!/bin/zsh
set -e
base="${0:A:h}"
target="$HOME/Applications/Aurora.app"
mkdir -p "$HOME/Applications"
[[ ! -L "$target" ]] || exit 2
if [[ -e "$target" ]]; then
  [[ "$(/usr/libexec/PlistBuddy -c 'Print :CFBundleIdentifier' "$target/Contents/Info.plist")" == com.aurora.mac ]] || exit 2
  /usr/bin/osascript -e 'display dialog "安装新版 Aurora？旧应用会保留备份，用户数据保留。请先退出旧版 Aurora。" buttons {"取消", "安装"} default button "安装" cancel button "取消"'
  if /usr/bin/pgrep -f "$target/Contents/MacOS/Electron" >/dev/null; then
    print "请先退出旧版 Aurora 后再次安装。"
    exit 3
  fi
fi
stage="$HOME/Applications/.Aurora-stage-$(/usr/bin/uuidgen).app"
/usr/bin/ditto "$base/Aurora.app" "$stage"
/usr/bin/codesign --force --deep --preserve-metadata=entitlements --sign - "$stage"
/usr/bin/codesign --verify --deep "$stage"
backup="${target}.backup-$(/usr/bin/uuidgen)"
if [[ -e "$target" ]]; then /bin/mv "$target" "$backup"; fi
if ! /bin/mv "$stage" "$target"; then
  [[ ! -e "$backup" ]] || /bin/mv "$backup" "$target"
  exit 4
fi
/usr/bin/open "$target"
'''
    add(out, '安装 Aurora.command', command.encode(), 0o100755)
with zipfile.ZipFile(target) as z:
    info = plistlib.loads(z.read('Aurora.app/Contents/Info.plist'))
    assert info['CFBundleIdentifier'] == 'com.aurora.mac'
    assert info['CFBundleShortVersionString'] == version
    main = z.getinfo('Aurora.app/Contents/MacOS/Electron')
    assert main.external_attr >> 16 & 0o111, 'Main binary lost execute permissions'
    assert z.read(main)[:4] in [b'\xcf\xfa\xed\xfe', b'\xfe\xed\xfa\xcf'], 'Not Mach-O'
    cputype = int.from_bytes(z.read(main)[4:8], 'little')
    assert cputype == (0x100000c if arch == 'arm64' else 0x1000007), 'Wrong architecture'
    assert any(stat.S_ISLNK(i.external_attr >> 16) for i in z.infolist()), 'Framework symlinks lost'
    for directory in ['app', 'ui']:
        for file in (root / directory).rglob('*'):
            if file.is_file():
                assert z.read('Aurora.app/Contents/Resources/app/' + file.relative_to(root).as_posix()) == file.read_bytes(), 'Source mismatch: ' + str(file)
    assert z.read('Aurora.app/Contents/Resources/app/package.json') == (root / 'package.json').read_bytes()
    assert z.getinfo('安装 Aurora.command').external_attr >> 16 & 0o111
    assert z.testzip() is None
digest = hashlib.sha256(target.read_bytes()).hexdigest()
(output / (target.name + '.sha256')).write_text(digest + '  ' + target.name + '\n')
print(json.dumps({'file': str(target), 'bytes': target.stat().st_size, 'sha256': digest, 'architecture': arch, 'zip_verified': True}))
