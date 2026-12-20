#!/bin/bash
# Tests the connection and switching code of both apps against each other on this Mac (needs Xcode and Mono). No real devices.
set -e
cd "$(dirname "$0")/.."
tmp=$(mktemp -d); trap 'kill $server 2>/dev/null; rm -rf "$tmp"' EXIT
mkdir "$tmp/data"; port=$((49200 + RANDOM % 10000))
xcrun swiftc -swift-version 5 -o "$tmp/server" tests/main.swift mac/Link.swift mac/Bridge.swift mac/Radio.swift &
build=$!
mcs -langversion:5 -out:"$tmp/client.exe" tests/Client.cs src/Link.cs
wait $build
"$tmp/server" "$tmp/data" $port > "$tmp/log" & server=$!
for _ in 1 2 3 4 5 6 7 8 9 10; do grep -q ready "$tmp/log" && break; sleep 0.2; done
mono "$tmp/client.exe" "$tmp/data" $port "$tmp/log" || { cat "$tmp/log"; exit 1; }
