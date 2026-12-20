#!/bin/bash
# Builds dist/MagicBridge-Setup.exe on the Mac (needs Mono: brew install mono).
#   build.sh [output file]
set -e
cd "$(dirname "$0")/.."
out=${1:-dist/MagicBridge-Setup.exe}
tmp=$(mktemp -d); trap 'rm -rf "$tmp"' EXIT
opts=(-langversion:5 -sdk:4.5 -optimize -target:winexe -r:System.Windows.Forms.dll -r:System.Drawing.dll)
mcs "${opts[@]}" -r:System.Management.dll -out:"$tmp/MagicBridge.exe" src/*.cs
res=(-resource:"$tmp/MagicBridge.exe",MagicBridge.exe)
for f in tools/driver.ps1 tools/prep.ps1 tools/connect-mac.cmd tools/Uninstall.cmd README.txt; do res+=(-resource:"$f","${f##*/}"); done
mcs "${opts[@]}" "${res[@]}" -out:"$tmp/MagicBridge-Setup.exe" setup/Setup.cs
mkdir -p "$(dirname "$out")"; cp "$tmp/MagicBridge-Setup.exe" "$out"
echo "built $out"
