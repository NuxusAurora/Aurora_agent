#!/bin/sh
set -eu
cd "$(dirname "$0")"
: "${AURORA_GATEWAY_ADMIN_KEY:?请设置随机管理密钥，至少43字符}"
export AURORA_GATEWAY_URLS="${AURORA_GATEWAY_URLS:-http://127.0.0.1:5285}"
export AURORA_GATEWAY_DATA="${AURORA_GATEWAY_DATA:-$HOME/.local/share/AuroraMacGateway}"
umask 077
exec dotnet run --project src/Aurora.Gateway/Aurora.Gateway.csproj -c Release
