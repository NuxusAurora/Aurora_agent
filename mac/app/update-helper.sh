#!/bin/zsh
set -eu
pid="$1"
target="$2"
candidate="$3"
version="$4"
[[ "$pid" == <-> && "$target" == /*.app && "$candidate" == /*/Aurora.app && "$target" != "$candidate" ]] || exit 2
[[ -d "$target" && -d "$candidate" && ! -L "$target" && ! -L "$candidate" ]] || exit 2
[[ "$(/usr/libexec/PlistBuddy -c 'Print :CFBundleIdentifier' "$candidate/Contents/Info.plist")" == com.aurora.mac ]] || exit 2
[[ "$(/usr/libexec/PlistBuddy -c 'Print :CFBundleShortVersionString' "$candidate/Contents/Info.plist")" == "$version" ]] || exit 2
/usr/bin/codesign --verify --deep "$candidate"
for i in {1..60}; do
  /bin/kill -0 "$pid" 2>/dev/null || break
  /bin/sleep 1
done
/bin/kill -0 "$pid" 2>/dev/null && exit 3
backup="${target}.backup-$(/usr/bin/uuidgen)"
stage="${target}.stage-$(/usr/bin/uuidgen)"
/usr/bin/ditto "$candidate" "$stage"
/usr/bin/codesign --verify --deep "$stage"
/bin/mv "$target" "$backup"
if /bin/mv "$stage" "$target"; then
  /usr/bin/open "$target" || { /bin/mv "$target" "${target}.failed-$(/usr/bin/uuidgen)"; /bin/mv "$backup" "$target"; /usr/bin/open "$target"; exit 4; }
else
  /bin/mv "$backup" "$target"
  /usr/bin/open "$target"
  exit 4
fi
