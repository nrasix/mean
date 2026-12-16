#!/usr/bin/env bash
set -euo pipefail

cd "$(dirname "$0")"

case "$(uname -s)" in
  Linux) os=linux ;;
  Darwin) os=osx ;;
  MINGW*|MSYS*|CYGWIN*) os=win ;;
  *)
    echo "Неподдерживаемая ОС: $(uname -s)" >&2
    exit 1
    ;;
esac

case "$(uname -m)" in
  x86_64|amd64) arch=x64 ;;
  aarch64|arm64) arch=arm64 ;;
  *)
    echo "Неподдерживаемая архитектура: $(uname -m)" >&2
    exit 1
    ;;
esac

rid="${os}-${arch}"
echo "Сборка NativeAOT: ${rid}"

dotnet publish mewui/Mean.csproj \
  -c Release \
  -r "$rid" \
  --self-contained true \
  -p:PublishAot=true \
  -o artifacts
