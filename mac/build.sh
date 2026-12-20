#!/bin/bash
# Builds dist/KeyBridge.dmg on the Mac.
#   build.sh [output file]
set -e
cd "$(dirname "$0")/.."
out=${1:-dist/KeyBridge.dmg}
tmp=$(mktemp -d); trap 'rm -rf "$tmp"' EXIT
app="$tmp/Install KeyBridge.app/Contents"
mkdir -p "$app/MacOS" "$app/Resources" "$(dirname "$out")"
cat mac/Info.plist > "$app/Info.plist"
cat mac/install.sh > "$app/MacOS/install"; chmod 755 "$app/MacOS/install"
cat mac/kb.sh > "$app/Resources/kb.sh"; chmod 755 "$app/Resources/kb.sh"
cat mac/KeyBridgeHelper.swift > "$app/Resources/KeyBridgeHelper.swift"
cat README.txt > "$tmp/README.txt"
hdiutil create -volname KeyBridge -srcfolder "$tmp" -fs HFS+ -format UDZO -ov "$out" >/dev/null 2>&1
echo "built $out"
