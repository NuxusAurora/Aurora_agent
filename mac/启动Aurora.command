#!/bin/zsh
set -e
cd "${0:A:h}"
if ! command -v node >/dev/null; then
  print "源码启动需要 Node.js 22+。普通使用请下载 mac/artifacts 中的应用包。"
  exit 1
fi
if [[ ! -d node_modules ]]; then npm ci; fi
npm start
