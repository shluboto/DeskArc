#!/bin/bash
# Builds dist/MagicBridge-Setup.exe on the Mac (needs Mono: brew install mono).
#   build.sh [output file]
set -e
cd "$(dirname "$0")/.."
out=${1:-dist/MagicBridge-Setup.exe}
tmp=$(mktemp -d)
trap 'rm -rf "$tmp"' EXIT
opts=(-langversion:5 -sdk:4.5 -optimize -target:winexe)
opts+=(-r:System.Windows.Forms.dll -r:System.Drawing.dll -r:System.Management.dll)
[ -f assets/MagicBridge.ico ] && opts+=(-win32icon:assets/MagicBridge.ico)
mcs "${opts[@]}" -r:System.Security.dll -out:"$tmp/MagicBridge.exe" src/*.cs
mcs "${opts[@]}" \
  -resource:"$tmp/MagicBridge.exe",MagicBridge.exe \
  -resource:setup/Help.txt,Help.txt \
  -out:"$tmp/MagicBridge-Setup.exe" setup/*.cs src/ScrollTask.cs
mkdir -p "$(dirname "$out")"
cp "$tmp/MagicBridge-Setup.exe" "$out"
echo "built $out"
