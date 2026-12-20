#!/bin/bash
# "Install MagicBridge" (the app in MagicBridge.dmg): sets up MagicBridge on this Mac with normal macOS windows.
#   --update   used by the MB menu's update item: only asks when something needs you
PATH=/usr/bin:/bin:/usr/sbin:/sbin
UPDATE=0; [ "$1" = "--update" ] && UPDATE=1
R="$(cd "$(dirname "$0")/../Resources" && pwd)"
D="$HOME/.magicbridge"; OLD="$HOME/.keybridge"   # KeyBridge is the name this app had before
MB="$D/mb.sh"

# Texts reach AppleScript as arguments: macOS's bash 3.2 brace-expands {"a", "b"} inside nested quotes.
msg() { osascript -e 'on run a' -e 'display dialog (item 1 of a) buttons {"OK"} default button 1 with title "MagicBridge"' -e 'end run' -- "$1" >/dev/null 2>&1; }
ask() {
  local answer
  answer=$(osascript -e 'on run a' -e 'button returned of (display dialog (item 1 of a) buttons {"Cancel", item 2 of a} default button 2 with title "MagicBridge")' -e 'end run' -- "$1" "$2" 2>/dev/null)
  [ "$answer" = "$2" ]
}
note() { osascript -e 'on run a' -e 'display notification (item 1 of a) with title "MagicBridge"' -e 'end run' -- "$1" >/dev/null 2>&1; }
fail() { msg "$1"; exit 1; }

[ $UPDATE = 1 ] || ask "This installs MagicBridge on this Mac:

- MagicBridge Helper, with a MB icon in the menu bar (starts at login)
- F16 moves your Magic Keyboard and Mouse to the PC

Keep the keyboard and mouse connected to this Mac." "Install" || exit 0

# 1. Apple's free developer tools: MagicBridge Helper is built on this Mac
if ! xcode-select -p >/dev/null 2>&1 || ! xcrun --find swiftc >/dev/null 2>&1; then
  xcode-select --install >/dev/null 2>&1
  fail "MagicBridge needs Apple's free developer tools once. A window asks to install them: click Install and wait until it's done. Then open Install MagicBridge again."
fi

# 2. files
mkdir -p "$D"; chmod 700 "$D"
[ -s "$OLD/devices" ] && [ ! -s "$D/devices" ] && cp -p "$OLD/devices" "$D/devices"
cp "$R/mb.sh" "$MB" && chmod 755 "$MB" && cp "$R/MagicBridgeHelper.swift" "$D/" || fail "MagicBridge's files couldn't be copied."
pkill -f "mb.sh ssh" 2>/dev/null   # old connections end (the PC's key always runs "mb.sh ssh"); the PC reconnects by itself

# 3. MagicBridge Helper (rebuilt only when it changed)
note "Setting up MagicBridge Helper..."
if ! out=$(bash "$MB" helper 2>&1); then
  if grep -qi license "$D/build.log" 2>/dev/null; then
    osascript -e 'do shell script "xcodebuild -license accept" with administrator privileges' >/dev/null 2>&1 && out=$(bash "$MB" helper 2>&1) ||
      fail "Xcode's license has to be accepted first: open Xcode once and agree. Then open Install MagicBridge again."
  else
    fail "MagicBridge Helper couldn't be built:

$out"
  fi
fi

# The new helper runs: the PC's key now starts the new script, and the old parts go.
if [ -d "$OLD" ]; then
  pkill -x KeyBridgeHelper 2>/dev/null   # first, or F16 would start two switches
  keys="$HOME/.ssh/authorized_keys"
  if grep -q '\.keybridge/kb\.sh' "$keys" 2>/dev/null; then
    cp -p "$keys" "$D/authorized_keys.before" && sed 's#\.keybridge/kb\.sh#.magicbridge/mb.sh#' "$D/authorized_keys.before" > "$D/keys.new" &&
      [ -s "$D/keys.new" ] && cat "$D/keys.new" > "$keys" || fail "The PC's access couldn't be moved to MagicBridge. Nothing of KeyBridge was removed."
    rm -f "$D/keys.new"
  fi
  pkill -f "kb.sh ssh" 2>/dev/null
  [ -f "$OLD/log" ] && cp -p "$OLD/log" "$D/keybridge.log"
  rm -f "$HOME/Library/LaunchAgents/com.keybridge.helper.plist"
  rm -rf "$HOME/Applications/KeyBridge Helper.app" "$OLD"
  tccutil reset BluetoothAlways com.keybridge.helper >/dev/null 2>&1
fi

# 4. Bluetooth access for the helper
sleep 2
while [ "$(bash "$MB" power 2>/dev/null)" != 1 ]; do
  ask "macOS asks whether \"MagicBridge Helper\" may use Bluetooth: please click Allow.

No question visible? System Settings > Privacy & Security > Bluetooth > turn on MagicBridge Helper. Also check that Bluetooth is on." "Check again" || exit 1
done

# 5. which devices move between Mac and PC (asked once)
if ! grep -q . "$D/devices" 2>/dev/null; then
  bash "$MB" paired > "$D/found"
  [ -s "$D/found" ] || fail "No Bluetooth devices are paired with this Mac. Connect the Magic Keyboard and Mouse to this Mac with their cables, then open Install MagicBridge again."
  list=$(cut -d' ' -f2- "$D/found" | sed 's/\\/\\\\/g; s/"/\\"/g; s/.*/"&"/' | paste -sd , -)
  pre=$(grep -iE 'magic|keyboard|tastatur|mouse|maus|trackpad' "$D/found" | cut -d' ' -f2- | sed 's/\\/\\\\/g; s/"/\\"/g; s/.*/"&"/' | paste -sd , -)
  chosen=$(osascript -e "choose from list {$list} with title \"MagicBridge\" with prompt \"Which devices should move between Mac and PC? (cmd-click to choose several)\" default items {$pre} with multiple selections allowed" 2>/dev/null)
  { [ -n "$chosen" ] && [ "$chosen" != false ]; } || fail "No devices chosen. Open Install MagicBridge again to choose them."
  : > "$D/devices"
  while read -r a name; do case ", $chosen, " in *", $name, "*) echo "$a $name" >> "$D/devices";; esac; done < "$D/found"
  rm -f "$D/found"
fi

# 6. Remote Login: the PC sends the switch command this way (its key may only run MagicBridge)
ssh_on() { nc -z -G 2 localhost 22 >/dev/null 2>&1; }
if ! ssh_on; then
  ask "The PC sends the switch command via \"Remote Login\". MagicBridge turns it on for your user only, and the PC's key may only run MagicBridge. macOS asks for your password next." "Continue" || exit 1
  u=$(whoami)
  osascript -e "do shell script \"dseditgroup -o read com.apple.access_ssh >/dev/null 2>&1 || dseditgroup -o create -q com.apple.access_ssh; dseditgroup -o edit -a $u -t user com.apple.access_ssh; launchctl load -w /System/Library/LaunchDaemons/ssh.plist; systemsetup -setremotelogin on; true\" with administrator privileges" >/dev/null 2>&1
  sleep 2
  while ! ssh_on; do
    open "x-apple.systempreferences:com.apple.Sharing-Settings.extension"
    ask "Please switch on \"Remote Login\" in the window that just opened." "Done" || exit 1
  done
fi

# 7. done
ip=$(ipconfig getifaddr en0 2>/dev/null || ipconfig getifaddr en1 2>/dev/null)
if grep -q magicbridge "$HOME/.ssh/authorized_keys" 2>/dev/null; then
  if [ $UPDATE = 1 ]; then note "MagicBridge is up to date ($(bash "$MB" version))."
  else msg "MagicBridge is ready. The MB icon is in the menu bar, and F16 moves keyboard and mouse to the PC."; fi
else
  msg "MagicBridge is ready on this Mac.

Now on the PC: MB icon > Switch PC / Mac > Connect to Mac..., and enter:

$(whoami)@$ip"
fi
