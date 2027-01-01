#!/usr/bin/env bash
# Cekirdek testleri + (istege bagli) bas-siz arayuz testi + Windows tek dosya publish.
# Linux'ta arayuz testi icin libfontconfig1 gerekir; yoksa: SKIP_UI_TESTS=1 ./build.sh
set -euo pipefail
cd "$(dirname "$0")"

export DOTNET_CLI_TELEMETRY_OPTOUT=1
export DOTNET_NOLOGO=1

echo "== Cekirdek testleri =="
dotnet test tests/MVSepZinciri.Core.Tests/MVSepZinciri.Core.Tests.csproj -c Release --nologo

if [ "${SKIP_UI_TESTS:-0}" != "1" ]; then
  echo "== Arayuz (bas-siz) testi =="
  dotnet test tests/MVSepZinciri.UiSmokeTests/MVSepZinciri.UiSmokeTests.csproj -c Release --nologo
else
  echo "== Arayuz testi atlandi (SKIP_UI_TESTS=1) =="
fi

echo "== Windows tek dosya publish =="
rm -rf dist/win-x64
dotnet publish src/MVSepZinciri.App/MVSepZinciri.App.csproj -c Release -r win-x64 --self-contained true \
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true \
  -p:DebugType=None -p:DebugSymbols=false -o dist/win-x64 --nologo

count=$(find dist/win-x64 -maxdepth 1 -type f | wc -l)
if [ "$count" -ne 1 ] || [ ! -f dist/win-x64/MVSepZinciri.exe ]; then
  echo "HATA: dist/win-x64 icinde yalnizca MVSepZinciri.exe bekleniyordu (bulunan dosya: $count)." >&2
  exit 1
fi

size=$(du -h dist/win-x64/MVSepZinciri.exe | cut -f1)
echo "Hazir: dist/win-x64/MVSepZinciri.exe ($size)"
