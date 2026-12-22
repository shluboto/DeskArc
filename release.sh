#!/bin/bash
# Builds everything a release consists of into dist/. GitHub runs this; see
# .github/workflows/build.yml.
set -e
cd "$(dirname "$0")"
v=$(sed -n 's/.*const string Version = "\([0-9.]*\)".*/\1/p' src/Switcher.cs)
for f in \
  "src/App.cs:AssemblyVersion(\"$v.0\")" \
  "setup/Setup.cs:AssemblyVersion(\"$v.0\")" \
  "setup/Setup.cs:Version = \"$v\"" \
  "mac/Bridge.swift:appVersion = \"$v\"" \
  "mac/Info.plist:ShortVersionString</key><string>$v<" \
  "mac/Info.plist:BundleVersion</key><string>$v<"; do
  grep -qF "${f#*:}" "${f%%:*}" || {
    echo "${f%%:*} doesn't have version $v"
    exit 1
  }
done
mkdir -p dist
setup/build.sh dist/MagicBridge-Setup.exe
AAR="$PWD/dist/MagicBridge.aar" mac/build.sh dist/MagicBridge.dmg
# what the apps read to find and check an update
{
  echo "$v"
  (cd dist && shasum -a 256 MagicBridge-Setup.exe MagicBridge.dmg MagicBridge.aar)
} > dist/version.txt
cat dist/version.txt
