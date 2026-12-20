# MagicBridge

Use an Apple Magic Keyboard and Magic Mouse on Windows 11 as if they belonged there, and move both between a PC and a Mac
with one key: **F16**. No subscription and no extra hardware.

Look for the **MB** icon: near the clock on Windows, in the menu bar on the Mac.

## What it does

- **Keyboard:** Cmd works as Ctrl, control as the Windows key, the top row controls brightness, media and volume, and Option
  types the characters of a German Mac layout. In full-screen games F1 to F12 stay normal F-keys.
- **Mouse:** swipe to scroll with Apple's own driver, or hold the right mouse button and move.
- **Switching:** F16 unpairs keyboard and mouse on one computer and pairs them on the other, in about 15 seconds.

The full list of keys and settings is in [README.txt](README.txt), which is also installed with the app.

## Status

A personal project that works on one set of hardware: Windows 11 (AMD64), a MacBook Air with Apple silicon, a Magic Keyboard
with numeric keypad and a Magic Mouse 2 (Lightning), with a German keyboard layout. Other models may need changes.

## Before you install

- **Scroll driver:** setup downloads Apple's unmodified `applewirelessmouse.sys` from
  [magic-mouse-v3-windows-fix](https://github.com/LesleyMurfin/magic-mouse-v3-windows-fix), checks its SHA256 and installs it
  with admin rights. The file is not part of this repository.
- **Remote Login:** the PC reaches the Mac over SSH, so the Mac installer switches on Remote Login for your user. The PC's
  key may only run MagicBridge's script.
- **Private API:** the Mac part unpairs devices with a private macOS call, which a macOS update could break.
- **Not signed:** Windows and macOS each warn you when you first open the installers.

## Build

Both installers are built on a Mac and end up in `dist/`:

```sh
brew install mono     # C# compiler for the Windows part
setup/build.sh        # dist/MagicBridge-Setup.exe
mac/build.sh          # dist/MagicBridge.dmg
```

The Mac installer compiles its menu bar app on the Mac it runs on, so that Mac needs Xcode or Apple's command line tools.

## Install

1. **PC:** pair the Magic Mouse with the PC, run `MagicBridge-Setup.exe` and click Install.
2. **Mac:** open `MagicBridge.dmg` and double-click "Install MagicBridge". macOS refuses it the first time: allow it under
   System Settings > Privacy & Security > Open Anyway.
3. **Connect them:** the Mac installer ends by showing a line like `anna@192.168.1.20`. On the PC, choose MB icon >
   Switch PC / Mac > Connect to Mac..., enter that line and type the Mac password once.

### Coming from KeyBridge

KeyBridge is the name this app had before. Run both new installers once, in any order: they take over your settings, devices
and the connection between the computers, and remove the old app. macOS asks again whether the app may use Bluetooth.

## Switching

Press F16, then click the mouse once, because a resting Magic Mouse sleeps. Both computers must be on, awake and in the same
network, and the devices must not be plugged in by cable. On the PC, scrolling is set up again after each move, which
disconnects the mouse for a moment: click it once more.

**If a device gets stuck,** plug it into the Mac with its cable. The Mac pairs it at once.

## How it works

| Part | Where |
| --- | --- |
| Windows tray app: keys, scrolling, brightness, pairing | [src/](src/) |
| Windows installer | [setup/](setup/) |
| Scroll driver setup, connecting to the Mac, uninstall | [tools/](tools/) |
| Mac installer, switching script and menu bar app | [mac/](mac/) |

The PC keeps an SSH connection to the Mac open, so no port is opened on the PC. The computer that has the devices unpairs
them and the other one pairs them. If that fails, the first one takes them back.

Not affiliated with or endorsed by Apple or Microsoft.

## License

[MIT](LICENSE). Apple's scroll driver is not part of this repository and not covered by it.
