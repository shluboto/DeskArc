# MagicBridge

Use an Apple Magic Keyboard and Magic Mouse on Windows 11 as if they belonged there, and move both between a PC and a Mac
with one key: **F16**, or any key you choose in Settings. No subscription and no extra hardware.

Look for its icon, two screens joined by an arc: near the clock on Windows, in the menu bar on the Mac.

## What it does

- **Keyboard:** Cmd works as Ctrl, control as the Windows key, the top row controls brightness, media and volume, and Option
  types the characters of a Mac layout: German, US and UK; Swiss German and French as a first draft, see
  [issue #5](https://github.com/shluboto/MagicBridge/issues/5). In full-screen games F1 to F12 stay normal F-keys.
- **Mouse:** swipe to scroll with Apple's own driver, or hold the right mouse button and move.
- **Switching:** F16 unpairs keyboard and mouse on one computer and pairs them on the other, in about 15 seconds.

**Tested with** a Magic Keyboard with Numeric Keypad and a Magic Mouse 2 (both Lightning) and a German layout. Other Apple
keyboards and mice should work; reports are collected in [issue #6](https://github.com/shluboto/MagicBridge/issues/6).

The full list of keys and settings is in [Help.txt](setup/Help.txt), which Settings on the PC also opens.

## Status

A personal project made for one set of hardware: Windows 11 (AMD64), a MacBook Air with Apple silicon, a Magic Keyboard
with numeric keypad and a Magic Mouse 2 (Lightning), with a German keyboard layout. Other models may need changes.

## Before you install

- **Scroll driver:** setup asks for your copy of Apple's unmodified `applewirelessmouse.sys`, or downloads it from
  [magic-mouse-v3-windows-fix](https://github.com/LesleyMurfin/magic-mouse-v3-windows-fix), checks its SHA256 and installs it
  with admin rights. The file is not part of this repository.
- **Network:** the Mac app listens on port 48216 in your network. Only a PC you have allowed can use it, and the connection is
  encrypted.
- **Private API:** the Mac part unpairs devices with a private macOS call, which a macOS update could break.
- **Intel or AMD PC for swiping:** Apple's scroll driver only exists for those processors. On other PCs setup leaves it out.
- **Not signed:** Windows and macOS each warn you when you first open the installers.

## Download

[The newest release](https://github.com/shluboto/MagicBridge/releases/latest) has `MagicBridge-Setup.exe` for the PC and
`MagicBridge.dmg` for the Mac. After that, **Check for Updates** in the MagicBridge menu on each computer is enough.

## Build

Both installers are built on a Mac and end up in `dist/`:

```sh
brew install mono     # C# compiler for the Windows part
setup/build.sh        # dist/MagicBridge-Setup.exe
mac/build.sh          # dist/MagicBridge.dmg
```

`tests/run.sh` tests the logic of both apps, also against each other, and shows how many lines the tests reach. It needs no real
devices. GitHub runs it for every change, then installs, updates and removes the app on a real Windows.

## Install

1. **PC:** open `MagicBridge-Setup.exe` and click Install. The last page shows what is left to do and lets you choose
   whether MagicBridge starts with Windows. Restart the PC once if it says so, for scrolling.
2. **Mac:** open `MagicBridge.dmg`, drag MagicBridge to Applications and open it there. macOS refuses it the first time: allow it
   under System Settings > Privacy & Security > Open Anyway. A welcome window shows the next steps; then choose your
   keyboard and mouse in the Settings window.
3. **Connect them:** leave the Settings window open. On the PC, choose Settings > Connect to Mac in the MagicBridge menu. Both
   computers show the same code: click Allow on the Mac, then Yes on the PC.

KeyBridge is the name this app had before. Both installers replace it and keep your settings. Update both computers, because
the old and the new version can't talk to each other.

## Switching

Press F16, then click the mouse once, because a resting Magic Mouse sleeps. Both computers must be on, awake and in the same
network, and the devices must not be plugged in by cable. On the PC, scrolling is set up again after each move, which
pauses the mouse for a few seconds; if it doesn't come back, click it.

**If the other computer is off,** choose **Bring here** in the menu of the one you're using.

**If a device gets stuck,** plug it into the Mac with its cable. The Mac pairs it at once.

**If the mouse is slow to respond after a pause on the PC,** open Device Manager > Bluetooth > your Bluetooth adapter >
Power Management and untick "Allow the computer to turn off this device to save power" ([#2](https://github.com/shluboto/MagicBridge/issues/2)).

## How it works

| Part | Where |
| --- | --- |
| Windows tray app: keys, scrolling, brightness, pairing | [src/](src/) |
| Windows installer and scroll driver setup | [setup/](setup/) |
| Mac app | [mac/](mac/) |

The PC keeps an encrypted connection to the Mac open, so no port is opened on the PC. The computer that has the devices unpairs
them and the other one pairs them. If that fails, the first one takes them back.

Not affiliated with or endorsed by Apple or Microsoft.

## License

[MIT](LICENSE). Apple's scroll driver is not part of this repository and not covered by it.
