#!/bin/bash
# MagicBridge, Mac side: moves the Magic Keyboard/Mouse between this Mac and the PC. EXPERIMENTAL.
# Installed and updated by "Install MagicBridge" (MagicBridge.dmg). Used by MagicBridge Helper and the PC.
#   mb.sh to-pc            hand the devices to the PC (F16, or the MB menu)
#   mb.sh report | check   diagnosis for the MB menu
#   mb.sh grab | release | status | devices | paired
PATH=/opt/homebrew/bin:/usr/local/bin:/usr/bin:/bin:/usr/sbin:/sbin
[ -n "$MB_TEST_PATH" ] && [ -z "$SSH_CONNECTION" ] && PATH="$MB_TEST_PATH:$PATH"
D="$HOME/.magicbridge"; mkdir -p "$D"; chmod 700 "$D"
CONF="$D/devices"; TAKE="$D/take"; HELD="$D/held"; ACK="$D/ack"; PC="$D/pc-online"
ACK_WAIT=${MB_ACK_WAIT:-130}
MB_VERSION=1.1.0

say() {
  echo "$1"
  echo "$(date '+%F %T') $1" >> "$D/log"
  command -v osascript >/dev/null && osascript -e "display notification \"$1\" with title \"MagicBridge\"" >/dev/null 2>&1
  return 0
}
log() { echo "$(date '+%F %T') $*" >> "$D/log"; }

# macOS has no "timeout" command
limited() {
  local s=$1 p n=0; shift
  "$@" >> "$D/log" 2>&1 & p=$!
  while kill -0 $p 2>/dev/null; do
    sleep 0.5; n=$((n+1))
    if [ $n -ge $((s*2)) ]; then kill $p 2>/dev/null; wait $p 2>/dev/null; log "timeout: $*"; return 1; fi
  done
  wait $p
}

ids() { [ -f "$CONF" ] && cut -d' ' -f1 "$CONF"; }
# macOS only lets an app in the login session use Bluetooth, not a Remote Login session.
# So every Bluetooth call goes to "MagicBridge Helper", a tiny app that runs this script with MB_HELPER=1.
MAC_RE='^[0-9a-fA-F]{2}([-:][0-9a-fA-F]{2}){5}$'
blue() {
  if [ -n "$MB_HELPER" ]; then command blueutil "$@"; return; fi
  local id="$$.$RANDOM" n=0 r
  printf '%s\n' "$@" > "$D/req.$id.tmp" && mv "$D/req.$id.tmp" "$D/req.$id"
  while [ ! -f "$D/resp.$id" ]; do
    sleep 0.1; n=$((n+1))
    if [ $n -ge ${MB_BLUE_WAIT:-500} ]; then rm -f "$D/req.$id"; echo "MagicBridge Helper is not running" >&2; return 99; fi
  done
  r=$(head -n1 "$D/resp.$id"); tail -n +2 "$D/resp.$id"; rm -f "$D/resp.$id"
  return "${r:-1}"
}

# Run by MagicBridge Helper several times a second: answers pending Bluetooth requests.
serve() {
  local f id out rc a
  for f in "$D"/req.*; do
    [ -f "$f" ] || continue
    case "$f" in *.tmp) continue;; esac
    id=${f##*/req.}
    a=(); while IFS= read -r l; do a+=("$l"); done < "$f"; rm -f "$f"
    rc=2; out="not allowed"
    case "${a[0]}" in
      --power|--paired) [ ${#a[@]} = 1 ] && { out=$(limited_out 10 blueutil "${a[0]}"); rc=$?; };;
      --is-connected|--unpair|--pair|--connect)
        [ ${#a[@]} = 2 ] && [[ "${a[1]}" =~ $MAC_RE ]] && { out=$(limited_out 15 blueutil "${a[0]}" "${a[1]}"); rc=$?; };;
    esac
    printf '%s\n%s\n' "$rc" "$out" > "$D/resp.$id.tmp" && mv "$D/resp.$id.tmp" "$D/resp.$id"
  done
  # requests nobody picked up within a minute are dropped
  find "$D" -maxdepth 1 -name 'resp.*' -mmin +1 -delete 2>/dev/null
}

limited_out() {
  local s=$1 p n=0 t="$D/out.$$"; shift
  "$@" > "$t" 2>&1 & p=$!
  while kill -0 $p 2>/dev/null; do
    sleep 0.2; n=$((n+1))
    if [ $n -ge $((s*5)) ]; then kill $p 2>/dev/null; wait $p 2>/dev/null; cat "$t"; rm -f "$t"; return 124; fi
  done
  wait $p; local r=$?; cat "$t"; rm -f "$t"; return $r
}

connected() { [ "$(blue --is-connected "$1" 2>/dev/null)" = 1 ]; }

status() {
  local p; p=$(MB_BLUE_WAIT=50 blue --power 2>&1)
  [ $? = 99 ] && { pgrep -x MagicBridge >/dev/null && { echo "MagicBridge Helper is busy with another switch, try again in a minute"; return 1; }
    echo "MagicBridge Helper is not running (log out and in, or open Install MagicBridge again)"; return 1; }
  [ "$p" = 1 ] || { echo "Bluetooth is off, or MagicBridge Helper is not allowed to use it (System Settings > Privacy > Bluetooth)"; return 1; }
  [ -s "$CONF" ] || { echo "no devices chosen yet (open Install MagicBridge again)"; return 1; }
  echo READY
}

# The device addresses among the arguments, or all set-up devices if none are given.
pick() {
  local w out=""
  for w in "$@"; do [[ "$w" =~ $MAC_RE ]] && out="$out $w"; done
  if [ -n "$out" ]; then echo $out; else ids; fi
}

release() {
  local i
  echo "release $$" > "$D/owner" # stops a connection attempt that is still running
  for i in $(pick "$@"); do log "release $i"; limited 6 blue --unpair "$i"; done
}

grab() {
  local i all=1 end=$((SECONDS + ${MB_GRAB_WAIT:-75})) list failed=""
  list=$(pick "$@")
  echo "grab $$" > "$D/owner"
  while [ $SECONDS -lt $end ]; do
    all=1
    for i in $list; do
      [ "$(cat "$D/owner")" = "grab $$" ] || { echo FAILED; return 1; }
      connected "$i" && continue
      log "grab $i"
      limited 8 blue --unpair "$i"     # drop this Mac's old pairing; the device only keeps its newest one
      limited 40 blue --pair "$i"
      limited 15 blue --connect "$i"
      connected "$i" || all=0
    done
    [ $all = 1 ] && { echo GRABBED; return 0; }
    sleep 1
  done
  for i in $list; do connected "$i" || failed="$failed $i"; done
  echo "FAILED$failed"; return 1
}

# The PC keeps this running over SSH while it is on.
# Every listening connection passes on each request once. The request stays until the switch is
# over, so a stale connection (e.g. left over from an old PC program) can't swallow it.
listen() {
  local n=0 seen="" id rseen="" r
  while :; do
    date +%s > "$PC.$$" && mv -f "$PC.$$" "$PC"   # never empty for pc_online
    id=$(cat "$TAKE" 2>/dev/null)
    if [ -n "$id" ] && [ "$id" != "$seen" ]; then seen=$id; echo TAKE || exit 0; fi
    r=$(cat "$D/report-req" 2>/dev/null)
    if [ -n "$r" ] && [ "$r" != "$rseen" ]; then rseen=$r; echo "REPORT $r" || exit 0; fi
    n=$((n+1)); [ $((n % 10)) = 0 ] && { echo . || exit 0; }
    sleep 0.3
  done
}

pc_online() { local t; t=$(cat "$PC" 2>/dev/null); [ $(( $(date +%s) - ${t:-0} )) -lt 10 ]; }

# The set-up devices that are paired with this Mac, as "address name" lines.
held() {
  local have a nm; have=$(paired | cut -d' ' -f1)
  while read -r a nm; do printf '%s\n' "$have" | grep -qixF "$a" && echo "$a $nm"; done < "$CONF"
}

# Apple devices plugged in by cable: they don't answer over Bluetooth.
cabled() { ioreg -p IOUSB -w0 | grep -oE 'Magic (Keyboard|Mouse|Trackpad)' | sort -u | paste -sd , - | sed 's/,/ and /g'; }

to_pc() {
  local n=0 cable mine
  echo "$(date '+%F %T') to-pc started (by ${MB_FROM:-$(ps -o comm= -p $PPID 2>/dev/null)})" >> "$D/log"
  status >/dev/null || { say "Not ready: $(status)"; return 1; }
  pc_online || { say "The PC isn't reachable. Nothing was changed."; return 1; }
  cable=$(cabled)
  [ -z "$cable" ] || { say "Unplug the cable first ($cable), then press F16 again. Nothing was changed."; return 1; }
  held > "$HELD"; mine=$(cut -d' ' -f1 "$HELD")
  [ -n "$mine" ] || { say "Keyboard and mouse aren't on this Mac. Nothing was changed."; return 1; }
  say "Moving keyboard and mouse to the PC - click the mouse once to wake it."
  rm -f "$ACK"; sleep 0.7; release $mine; echo "$$-$(date +%s)" > "$TAKE"
  while [ ! -f "$ACK" ] && [ $n -lt $ACK_WAIT ]; do sleep 1; n=$((n+1)); done
  rm -f "$TAKE"
  local ack; ack=$(cat "$ACK" 2>/dev/null)
  case "$ack" in
    ok) say "Keyboard and mouse are on the PC."; return 0;;
    "fail "*) say "Only part arrived on the PC. Taking the rest back - click the mouse once to wake it."
              set -f; grab ${ack#fail }; set +f;;   # only what the PC couldn't connect
    *) say "The PC couldn't connect. Taking them back - click the mouse once to wake it."; grab $mine;;
  esac
}

# Paired devices as "address name" lines (asks MagicBridge Helper).
paired() { MB_BLUE_WAIT=100 blue --paired | sed -E 's/^address: ([0-9a-fA-F-]+),.*name: "([^"]*)".*/\1 \2/'; }

setup() {
  paired > "$D/found"
  if grep -iE 'Magic (Keyboard|Mouse|Trackpad)' "$D/found" > "$D/auto" && [ -s "$D/auto" ]; then
    echo "Found:"; sed 's/^[^ ]* /  /' "$D/auto"
    printf 'Move these between Mac and PC? (y/n) '
    read -r a
    case "$a" in [yYjJ]*) cp "$D/auto" "$CONF"; rm -f "$D/found" "$D/auto"; echo "Saved."; return 0;; esac
  fi
  rm -f "$D/auto"
  cat -n "$D/found"
  printf 'Numbers of your keyboard and mouse, separated by spaces: '
  read -r nums
  : > "$CONF"
  for n in $nums; do case $n in *[!0-9]*) ;; *) sed -n "${n}p" "$D/found" >> "$CONF";; esac; done
  rm -f "$D/found"; echo "Saved:"; cat "$CONF"
}

# Short check for the MB menu.
check() {
  local s; s=$(status 2>&1)
  echo "Mac: $s"
  if pc_online; then echo "PC: connected"; else echo "PC: not connected (is it on, and is MagicBridge running there?)"; fi
  [ -s "$CONF" ] && { echo "Devices:"; while read -r a n; do echo "  $n: $( [ "$(blue --is-connected "$a" 2>/dev/null)" = 1 ] && echo on this Mac || echo not on this Mac)"; done < "$CONF"; }
}

# Full diagnosis of both computers, for pasting into the chat.
report() {
  local id="r$$-$(date +%s)" n=0
  echo "$id" > "$D/report-req"
  echo "===== MagicBridge Mac $MB_VERSION, $(date '+%F %T')"
  echo "macOS: $(sw_vers -productVersion 2>/dev/null) ($(uname -m)), user $(whoami), address $(ipconfig getifaddr en0 2>/dev/null || ipconfig getifaddr en1 2>/dev/null)"
  echo "helper: $(pgrep -x MagicBridge >/dev/null && echo running || echo NOT running), status: $(status 2>&1)"
  echo "remote login: $(nc -z -G 2 localhost 22 >/dev/null 2>&1 && echo on || echo OFF), PC key: $(grep -c magicbridge "$HOME/.ssh/authorized_keys" 2>/dev/null || echo 0)"
  echo "PC listening: $(pc_online && echo yes || echo NO), listen connections: $(pgrep -f 'mb.sh ssh' | wc -l | tr -d ' ')"
  echo "devices:"; while read -r a nm; do echo "  $a $nm: connected=$(blue --is-connected "$a" 2>/dev/null)"; done < "$CONF"
  echo "--- Mac log"; tail -40 "$D/log" 2>/dev/null | grep -v '^$'
  while [ $n -lt 200 ]; do [ "$(head -1 "$D/pc-report.txt" 2>/dev/null)" = "$id" ] && break; sleep 0.1; n=$((n+1)); done
  echo
  if [ "$(head -1 "$D/pc-report.txt" 2>/dev/null)" = "$id" ]; then tail -n +2 "$D/pc-report.txt"
  else
    echo "===== PC: no answer (is it on, and is MagicBridge running there?)"
    [ -f "$D/pc-report.txt" ] && { echo "last PC report ($(head -1 "$D/pc-report.txt")):"; tail -n +2 "$D/pc-report.txt"; }
  fi
  rm -f "$D/report-req"
}

# Newest "MagicBridge*.dmg" in Downloads: installs it without questions (the MB menu's update item).
update() {
  local dmg mnt
  dmg=$(ls -t "$HOME"/Downloads/MagicBridge*.dmg 2>/dev/null | head -1)
  [ -n "$dmg" ] || { echo "No MagicBridge.dmg in Downloads. Download the newest one from the chat first."; return 1; }
  mnt=$(mktemp -d /tmp/magicbridge.XXXX)
  hdiutil attach -nobrowse -readonly -mountpoint "$mnt" "$dmg" >/dev/null 2>&1 || { echo "Couldn't open $dmg"; return 1; }
  rm -rf "$D/update"; mkdir -p "$D/update"
  cp -R "$mnt/Install MagicBridge.app" "$D/update/" 2>/dev/null
  hdiutil detach "$mnt" >/dev/null 2>&1; rmdir "$mnt" 2>/dev/null
  [ -x "$D/update/Install MagicBridge.app/Contents/MacOS/install" ] || { echo "That disk image doesn't contain Install MagicBridge."; return 1; }
  # runs on its own, because it may restart MagicBridge Helper (which started this)
  nohup "$D/update/Install MagicBridge.app/Contents/MacOS/install" --update > "$D/update.log" 2>&1 &
  echo "Installing $(basename "$dmg")..."
}

trust() {
  case "$1" in "ssh-ed25519 "*) ;; *) echo "That doesn't look like a MagicBridge key"; return 1;; esac
  [ "$(printf '%s' "$1" | wc -l)" -eq 0 ] || { echo "The key must be a single line"; return 1; }
  mkdir -p "$HOME/.ssh"; chmod 700 "$HOME/.ssh"
  local f="$HOME/.ssh/authorized_keys"
  [ -s "$f" ] && [ -n "$(tail -c1 "$f")" ] && echo >> "$f"
  grep -qF "$1" "$f" 2>/dev/null || echo "restrict,command=\"\$HOME/.magicbridge/mb.sh ssh\" $1" >> "$f"
  chmod 600 "$f"; echo "The PC may now run MagicBridge commands on this Mac, and nothing else."
}

install() {
  cp "$0" "$D/mb.sh"; chmod 755 "$D/mb.sh"; echo "Installed as ~/.magicbridge/mb.sh"
  [ -f "$(dirname "$0")/MagicBridgeHelper.swift" ] && cp "$(dirname "$0")/MagicBridgeHelper.swift" "$D/"
  [ -s "$CONF" ] && grep -q . "$CONF" && [ "$(wc -l < "$CONF")" -ge 2 ] && { echo "Devices already set up:"; sed 's/^[^ ]* /  /' "$CONF"; return 0; }
  setup
}

# The helper app: a small native app built here from MagicBridgeHelper.swift. It controls Bluetooth
# itself, because macOS doesn't pass an app's Bluetooth permission on to tools it starts.
helper() {
  # the program is called MagicBridge: macOS cuts process names to 16 characters, so pgrep -x needs a short one
  local app="$HOME/Applications/MagicBridge Helper.app" plist="$HOME/Library/LaunchAgents/com.magicbridge.helper.plist"
  local src="$D/MagicBridgeHelper.swift"
  [ -f "$src" ] || { echo "MagicBridgeHelper.swift is missing - open Install MagicBridge again."; return 1; }
  if ! xcode-select -p >/dev/null 2>&1 || ! xcrun --find swiftc >/dev/null 2>&1; then
    echo "The Swift compiler is needed once to build the helper."
    echo "Run:  xcode-select --install   , then open Install MagicBridge again."
    return 1
  fi
  if [ -x "$app/Contents/MacOS/MagicBridge" ] && cmp -s "$src" "$app/Contents/Resources/source.swift"; then
    echo "MagicBridge Helper is up to date."; pgrep -x MagicBridge >/dev/null || open -a "$app"; return 0
  fi
  mkdir -p "$HOME/Applications" "$HOME/Library/LaunchAgents"
  osascript -e 'tell application "MagicBridge Helper" to quit' >/dev/null 2>&1
  pkill -x MagicBridge 2>/dev/null; sleep 1
  rm -rf "$app"; mkdir -p "$app/Contents/MacOS"
  echo "Building MagicBridge Helper (takes a moment)..."
  xcrun swiftc -O -swift-version 5 -framework IOBluetooth -framework AppKit -framework Carbon -o "$app/Contents/MacOS/MagicBridge" "$src" 2> "$D/build.log" || {
    echo "Building failed. Details: ~/.magicbridge/build.log"
    grep -q -i license "$D/build.log" && echo "Xcode's license must be accepted first:  sudo xcodebuild -license accept"
    return 1; }
  cat > "$app/Contents/Info.plist" <<P
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0"><dict>
<key>CFBundleIdentifier</key><string>com.magicbridge.helper</string>
<key>CFBundleName</key><string>MagicBridge Helper</string>
<key>CFBundleExecutable</key><string>MagicBridge</string>
<key>CFBundlePackageType</key><string>APPL</string>
<key>CFBundleShortVersionString</key><string>1.0</string>
<key>LSUIElement</key><true/>
<key>NSBluetoothAlwaysUsageDescription</key><string>MagicBridge moves your Magic Keyboard and Mouse between this Mac and your PC.</string>
</dict></plist>
P
  mkdir -p "$app/Contents/Resources"; cp "$src" "$app/Contents/Resources/source.swift"
  codesign --force -s - "$app" 2>/dev/null
  tccutil reset BluetoothAlways com.magicbridge.helper >/dev/null 2>&1   # forget the permission of the old helper
  cat > "$plist" <<P
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0"><dict>
<key>Label</key><string>com.magicbridge.helper</string>
<key>ProgramArguments</key><array><string>/usr/bin/open</string><string>-a</string><string>$app</string></array>
<key>RunAtLoad</key><true/>
</dict></plist>
P
  open -a "$app"
}

# The commands the PC may send. "devices" during a switch to the PC: only what this Mac had.
run() {
  case "$1" in
    status) status;; devices) if [ -f "$TAKE" ]; then cat "$HELD"; else cat "$CONF"; fi 2>/dev/null;; grab) grab;; release) release;;
    maclog) tail -40 "$D/log" 2>/dev/null | grep -v '^$';;
    "pcreport "*) case "${1#pcreport }" in manual|r[0-9]*-[0-9]*) { echo "${1#pcreport }"; head -c 300000; } > "$D/pc-report.txt";; esac;;
    "grab "*) set -f; grab ${1#grab }; set +f;;
    "release "*) set -f; release ${1#release }; set +f;;
    listen) listen;; ok|fail|"fail "*) echo "$1" > "$ACK";;
    serve) [ -n "$MB_HELPER" ] && serve;;
    *) return 2;;
  esac
}

case "$1" in
  ssh) run "$SSH_ORIGINAL_COMMAND" || exit $?;;
  install) install;; setup) setup;; helper) helper;; trust) trust "$2";; to-pc) to_pc;;
  check) check;; report) report;; update) update;; paired) paired;; version) echo "$MB_VERSION";;
  power) MB_BLUE_WAIT=50 blue --power;;
  *) run "$1"; r=$?; [ $r = 2 ] && sed -n '2,7p' "$0"; exit $r;;
esac
