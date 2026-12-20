#!/bin/bash
# Builds dist/MagicBridge.dmg on the Mac.
#   build.sh [output file]
set -e
cd "$(dirname "$0")/.."
out=${1:-dist/MagicBridge.dmg}
tmp=$(mktemp -d); trap 'rm -rf "$tmp"' EXIT
app="$tmp/Install MagicBridge.app/Contents"
mkdir -p "$app/MacOS" "$app/Resources" "$(dirname "$out")"
cat mac/Info.plist > "$app/Info.plist"
cat mac/install.sh > "$app/MacOS/install"; chmod 755 "$app/MacOS/install"
cat mac/mb.sh > "$app/Resources/mb.sh"; chmod 755 "$app/Resources/mb.sh"
cat mac/MagicBridgeHelper.swift > "$app/Resources/MagicBridgeHelper.swift"
cat README.txt > "$tmp/README.txt"
hdiutil create -volname MagicBridge -srcfolder "$tmp" -fs HFS+ -format UDZO -ov "$out" >/dev/null 2>&1
echo "built $out"
