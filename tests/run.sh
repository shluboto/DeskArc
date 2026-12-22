#!/bin/bash
# Tests the logic of both apps and measures how much of it the tests reach (needs Xcode and
# Mono). No real devices.
# Not measured, because it only passes calls on to Windows or macOS or draws windows: see
# "outside" below.
set -e
cd "$(dirname "$0")/.."
want=90 all=98   # per file, and all files together
win=(Engine MouseLogic RepairWatch Config Pairing Update Link Switcher Hotkey)
mac=(Bridge Link Model KeyBridge Update Hotkey)
tmp=$(mktemp -d)
trap 'kill $server 2>/dev/null || true; rm -rf "$tmp"' EXIT
mkdir "$tmp/data" "$tmp/unit"
port=$((49200 + RANDOM % 10000))
swift=(xcrun swiftc -swift-version 5 -profile-generate -profile-coverage-mapping)
"${swift[@]}" -o "$tmp/server" \
  tests/mac/server/main.swift mac/{Link,Bridge,Radio}.swift &
server_build=$!
"${swift[@]}" -o "$tmp/unittests" \
  tests/mac/unit/main.swift mac/{Link,Bridge,Radio,Model,KeyBridge,Update,Hotkey}.swift &
unit_build=$!
mcs -debug -langversion:latest -r:System.Security.dll -out:"$tmp/tests.exe" \
  tests/windows/*.cs $(printf 'src/%s.cs ' "${win[@]}")

# small signed apps for the update test
app() { # folder version identifier
  mkdir -p "$1/MagicBridge.app/Contents/MacOS"
  cp /usr/bin/true "$1/MagicBridge.app/Contents/MacOS/MagicBridge"
  sed "s/<string>[0-9.]*<\/string>/<string>$2<\/string>/; s/com.magicbridge.app/$3/" \
    mac/Info.plist > "$1/MagicBridge.app/Contents/Info.plist"
  codesign --force -s - --identifier "$3" -r="designated => identifier \"$3\"" \
    "$1/MagicBridge.app" 2>/dev/null
}
app "$tmp/unit/old" 1.0.0 com.magicbridge.app
app "$tmp/good" 9.9.9 com.magicbridge.app
app "$tmp/other" 9.9.9 com.example.other
cp -R "$tmp/good" "$tmp/evil"
echo >> "$tmp/evil/MagicBridge.app/Contents/Info.plist"
for name in good evil other; do
  aa archive -d "$tmp/$name" -o "$tmp/unit/$name.aar"
done

wait $server_build
wait $unit_build

LLVM_PROFILE_FILE="$tmp/server.profraw" "$tmp/server" "$tmp/data" $port > "$tmp/log" &
server=$!
for _ in 1 2 3 4 5 6 7 8 9 10; do
  grep -q ready "$tmp/log" && break
  sleep 0.2
done
LLVM_PROFILE_FILE="$tmp/unit.profraw" "$tmp/unittests" "$tmp/unit" > "$tmp/unit.log" 2>&1 &
unit=$!
ok=0
mono --debug --profile=coverage:output="$tmp/win.xml" \
  "$tmp/tests.exe" "$tmp/data" $port "$tmp/log" \
  || {
    ok=1
    tail -30 "$tmp/log"
  }
wait $unit || ok=1
cat "$tmp/unit.log"
wait $server || true

sources=$(printf 'mac/%s.swift ' "${mac[@]}")
xcrun llvm-profdata merge -o "$tmp/mac.prof" "$tmp/server.profraw" "$tmp/unit.profraw"
xcrun llvm-cov export -summary-only -instr-profile "$tmp/mac.prof" \
  "$tmp/unittests" -object "$tmp/server" $sources > "$tmp/mac.json"
python3 tests/coverage.py "$tmp/win.xml" "$tmp/mac.json" $want $all "${win[*]}" "${mac[*]}" \
  || ok=1
[ -z "$COVERAGE_DETAILS" ] \
  || xcrun llvm-cov show -instr-profile "$tmp/mac.prof" \
    "$tmp/unittests" -object "$tmp/server" $sources \
  | grep -E "^ *[0-9]+\| +0\|" \
  || true

# The Swift code's layout rules (AGENTS.md, "Code conventions"); CI installs SwiftLint.
if command -v swiftlint > /dev/null; then
  swiftlint lint --strict --quiet || { echo "SwiftLint found problems"; ok=1; }
else
  echo "SwiftLint is not installed: the Swift layout was not checked"
fi
exit $ok
