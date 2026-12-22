#!/bin/bash
# Builds dist/MagicBridge.dmg on the Mac (needs Xcode or Apple's command line tools).
#   build.sh [output file]
set -e
cd "$(dirname "$0")/.."
out=${1:-dist/MagicBridge.dmg}
tmp=$(mktemp -d)
trap 'rm -rf "$tmp"' EXIT
app="$tmp/dmg/MagicBridge.app/Contents"
mkdir -p "$app/MacOS" "$app/Resources" "$(dirname "$out")"
pids=()
for arch in arm64 x86_64; do
  xcrun swiftc -O -swift-version 5 -target $arch-apple-macos13.0 -o "$tmp/$arch" mac/*.swift &
  pids+=($!)
done
for pid in "${pids[@]}"; do
  wait "$pid"
done

lipo -create "$tmp/arm64" "$tmp/x86_64" -output "$app/MacOS/MagicBridge"
cat mac/Info.plist > "$app/Info.plist"
cat assets/MagicBridge.icns > "$app/Resources/MagicBridge.icns"
# The fixed requirement lets macOS recognise the next build as the same app, so the Bluetooth
# permission stays.
codesign --force -s - --identifier com.magicbridge.app \
  -r='designated => identifier "com.magicbridge.app"' "$tmp/dmg/MagicBridge.app"
[ -z "$AAR" ] || aa archive -d "$tmp/dmg" -o "$AAR" # for the app's own updates
ln -s /Applications "$tmp/dmg/Applications"
hdiutil create -volname MagicBridge -srcfolder "$tmp/dmg" -fs HFS+ -format UDZO -ov "$out" \
  >/dev/null 2>&1
echo "built $out"
