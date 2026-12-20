#!/bin/bash
# "Install KeyBridge" (the app in KeyBridge.dmg): sets up KeyBridge on this Mac with normal macOS windows.
#   --update   used by the KB menu's update item: only asks when something needs you
PATH=/usr/bin:/bin:/usr/sbin:/sbin
UPDATE=0; [ "$1" = "--update" ] && UPDATE=1
R="$(cd "$(dirname "$0")/../Resources" && pwd)"
D="$HOME/.keybridge"; mkdir -p "$D"; chmod 700 "$D"
KB="$D/kb.sh"

# Texts reach AppleScript as arguments: macOS's bash 3.2 brace-expands {"a", "b"} inside nested quotes.
msg() { osascript -e 'on run a' -e 'display dialog (item 1 of a) buttons {"OK"} default button 1 with title "KeyBridge"' -e 'end run' -- "$1" >/dev/null 2>&1; }
ask() {
  local answer
  answer=$(osascript -e 'on run a' -e 'button returned of (display dialog (item 1 of a) buttons {"Cancel", item 2 of a} default button 2 with title "KeyBridge")' -e 'end run' -- "$1" "$2" 2>/dev/null)
  [ "$answer" = "$2" ]
}
note() { osascript -e 'on run a' -e 'display notification (item 1 of a) with title "KeyBridge"' -e 'end run' -- "$1" >/dev/null 2>&1; }
fail() { msg "$1"; exit 1; }

[ $UPDATE = 1 ] || ask "This installs KeyBridge on this Mac:

- KeyBridge Helper, with a KB icon in the menu bar (starts at login)
- F16 moves your Magic Keyboard and Mouse to the PC

Keep the keyboard and mouse connected to this Mac." "Install" || exit 0

# 1. Apple's free developer tools: KeyBridge Helper is built on this Mac
if ! xcode-select -p >/dev/null 2>&1 || ! xcrun --find swiftc >/dev/null 2>&1; then
  xcode-select --install >/dev/null 2>&1
  fail "KeyBridge needs Apple's free developer tools once. A window asks to install them: click Install and wait until it's done. Then open Install KeyBridge again."
fi

# 2. files
cp "$R/kb.sh" "$KB" && chmod 755 "$KB" && cp "$R/KeyBridgeHelper.swift" "$D/" || fail "KeyBridge's files couldn't be copied."
pkill -f "kb.sh ssh" 2>/dev/null   # old connections end (the PC's key always runs "kb.sh ssh"); the PC reconnects by itself

# 3. KeyBridge Helper (rebuilt only when it changed)
note "Setting up KeyBridge Helper..."
if ! out=$(bash "$KB" helper 2>&1); then
  if grep -qi license "$D/build.log" 2>/dev/null; then
    osascript -e 'do shell script "xcodebuild -license accept" with administrator privileges' >/dev/null 2>&1 && out=$(bash "$KB" helper 2>&1) ||
      fail "Xcode's license has to be accepted first: open Xcode once and agree. Then open Install KeyBridge again."
  else
    fail "KeyBridge Helper couldn't be built:

$out"
  fi
fi

# 4. Bluetooth access for the helper
sleep 2
while [ "$(bash "$KB" power 2>/dev/null)" != 1 ]; do
  ask "macOS asks whether \"KeyBridge Helper\" may use Bluetooth: please click Allow.

No question visible? System Settings > Privacy & Security > Bluetooth > turn on KeyBridge Helper. Also check that Bluetooth is on." "Check again" || exit 1
done

# 5. which devices move between Mac and PC (asked once)
if ! grep -q . "$D/devices" 2>/dev/null; then
  bash "$KB" paired > "$D/found"
  [ -s "$D/found" ] || fail "No Bluetooth devices are paired with this Mac. Connect the Magic Keyboard and Mouse to this Mac with their cables, then open Install KeyBridge again."
  list=$(cut -d' ' -f2- "$D/found" | sed 's/\\/\\\\/g; s/"/\\"/g; s/.*/"&"/' | paste -sd , -)
  pre=$(grep -iE 'magic|keyboard|tastatur|mouse|maus|trackpad' "$D/found" | cut -d' ' -f2- | sed 's/\\/\\\\/g; s/"/\\"/g; s/.*/"&"/' | paste -sd , -)
  chosen=$(osascript -e "choose from list {$list} with title \"KeyBridge\" with prompt \"Which devices should move between Mac and PC? (cmd-click to choose several)\" default items {$pre} with multiple selections allowed" 2>/dev/null)
  { [ -n "$chosen" ] && [ "$chosen" != false ]; } || fail "No devices chosen. Open Install KeyBridge again to choose them."
  : > "$D/devices"
  while read -r a name; do case ", $chosen, " in *", $name, "*) echo "$a $name" >> "$D/devices";; esac; done < "$D/found"
  rm -f "$D/found"
fi

# 6. Remote Login: the PC sends the switch command this way (its key may only run KeyBridge)
ssh_on() { nc -z -G 2 localhost 22 >/dev/null 2>&1; }
if ! ssh_on; then
  ask "The PC sends the switch command via \"Remote Login\". KeyBridge turns it on for your user only, and the PC's key may only run KeyBridge. macOS asks for your password next." "Continue" || exit 1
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
if grep -q keybridge "$HOME/.ssh/authorized_keys" 2>/dev/null; then
  if [ $UPDATE = 1 ]; then note "KeyBridge is up to date ($(bash "$KB" version))."
  else msg "KeyBridge is ready. The KB icon is in the menu bar, and F16 moves keyboard and mouse to the PC."; fi
else
  msg "KeyBridge is ready on this Mac.

Now on the PC: KB icon > Switch PC / Mac > Connect to Mac..., and enter:

$(whoami)@$ip"
fi
