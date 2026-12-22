#!/bin/bash
# Builds everything a release consists of into dist/. GitHub runs this; see
# .github/workflows/build.yml.
set -e
cd "$(dirname "$0")"
version=$(sed -n 's/.*const string Version = "\([0-9.]*\)".*/\1/p' src/Switcher.cs)
# file:text that must be in it
for check in \
  "src/App.cs:AssemblyVersion(\"$version.0\")" \
  "setup/Setup.cs:AssemblyVersion(\"$version.0\")" \
  "setup/Setup.cs:Version = \"$version\"" \
  "mac/Bridge.swift:appVersion = \"$version\"" \
  "mac/Info.plist:ShortVersionString</key><string>$version<" \
  "mac/Info.plist:BundleVersion</key><string>$version<"; do
  file=${check%%:*}
  grep -qF "${check#*:}" "$file" || {
    echo "$file doesn't have version $version"
    exit 1
  }
done

mkdir -p dist
setup/build.sh dist/MagicBridge-Setup.exe
AAR="$PWD/dist/MagicBridge.aar" mac/build.sh dist/MagicBridge.dmg
# what the apps read to find and check an update
{
  echo "$version"
  (cd dist && shasum -a 256 MagicBridge-Setup.exe MagicBridge.dmg MagicBridge.aar)
} > dist/version.txt
cat dist/version.txt
