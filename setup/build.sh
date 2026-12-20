#!/bin/bash
# Builds dist/KeyBridge-Setup.exe on the Mac (needs Mono: brew install mono).
#   build.sh [output file]
set -e
cd "$(dirname "$0")/.."
out=${1:-dist/KeyBridge-Setup.exe}
tmp=$(mktemp -d); trap 'rm -rf "$tmp"' EXIT
opts=(-langversion:5 -sdk:4.5 -optimize -target:winexe -r:System.Windows.Forms.dll -r:System.Drawing.dll)
mcs "${opts[@]}" -r:System.Management.dll -out:"$tmp/KeyBridge.exe" src/*.cs
res=(-resource:"$tmp/KeyBridge.exe",KeyBridge.exe)
for f in tools/driver.ps1 tools/prep.ps1 tools/connect-mac.cmd tools/Uninstall.cmd README.txt; do res+=(-resource:"$f","${f##*/}"); done
mcs "${opts[@]}" "${res[@]}" -out:"$tmp/KeyBridge-Setup.exe" setup/Setup.cs
mkdir -p "$(dirname "$out")"; cp "$tmp/KeyBridge-Setup.exe" "$out"
echo "built $out"
