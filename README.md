# DeskArc

Use an Apple Magic Keyboard and Magic Mouse on Windows 11 as if they belonged there, and move both between a PC and a Mac
with one key: **F16**, or any key you choose in Settings. No subscription and no extra hardware.

Look for its icon, two screens joined by an arc: near the clock on Windows, in the menu bar on the Mac.

## What it does

- **Keyboard:** Cmd works as Ctrl, control as the Windows key, the top row controls brightness, media and volume, and Option
  types the characters of a Mac layout: German, Swiss, US, UK, French, Belgian, Italian, Spanish, Latin American,
  Portuguese, Brazilian, Danish, Norwegian, Swedish and Finnish, taken from macOS (reports are welcome in
  [issue #5](https://github.com/shluboto/DeskArc/issues/5)). In full-screen games F1 to F12 stay normal F-keys.
- **Mouse:** swipe to scroll with Apple's own driver, or hold the right mouse button and move.
- **Switching:** F16 unpairs keyboard and mouse on one computer and pairs them on the other, in about 10 seconds.
- **Headphones:** AirPods and other Bluetooth headphones can move along.

**Tested with** a Magic Keyboard with Numeric Keypad and a Magic Mouse 2 (both Lightning) and a German layout. Other Apple
keyboards and mice should work; reports are collected in [issue #6](https://github.com/shluboto/DeskArc/issues/6).

The full list of keys and settings is in [Help.txt](windows/Setup/Help.txt), which Settings on the PC also opens.

## Status

A personal project made for one set of hardware: Windows 11 (AMD64), a MacBook Air with Apple silicon, a Magic Keyboard
with numeric keypad and a Magic Mouse 2 (Lightning), with a German keyboard layout. Other models may need changes.

## Before you install

- **Scroll driver:** swiping needs Apple's driver for the Magic Mouse. Setup can download it from Apple's own server (95 MB of
  the Boot Camp software) or takes your copy, checks its SHA256 and installs it with admin rights. The files are part neither
  of this repository nor of the installer.
- **Apple's licence:** Apple [licenses](https://support.apple.com/kb/HT3981) the Boot Camp software for Apple-branded computers
  only. Decide for yourself whether to install the driver. If you choose Skip in setup, everything else works, and you scroll
  by holding the right mouse button and moving the mouse.
- **Network:** the Mac app listens on port 48216 in your network. Only a PC you have allowed can use it, and the connection is
  encrypted.
- **Private API:** the Mac part unpairs devices with a private macOS call, which a macOS update could break.
- **Intel or AMD PC for swiping:** Apple's scroll driver only exists for those processors. On other PCs setup leaves it out.
- **Not signed:** Windows and macOS each warn you when you first open the installers.

## Download

[The newest release](https://github.com/shluboto/DeskArc/releases/latest) has `DeskArc-Setup.exe` for the PC and
`DeskArc.dmg` for the Mac. After that, **Check for Updates** in the DeskArc menu on each computer is enough.

## Build

Both apps are built and tested on a Mac with Xcode, the [.NET SDK](https://dotnet.microsoft.com/download) and
[XcodeGen](https://github.com/yonaskolb/XcodeGen) (`brew install --cask dotnet-sdk` and `brew install xcodegen`):

```sh
swift test --package-path mac          # the Mac app's logic
dotnet test --project windows/Tests    # the PC app's logic, also against the Mac's code
dotnet build windows/Setup -c Release  # windows/artifacts/bin/Setup/release/DeskArc-Setup.exe
cd mac && xcodegen && open DeskArc.xcodeproj   # the Mac app in Xcode
```

The tests need no real devices. GitHub runs them for every change, checks how many lines they reach, builds both installers,
then installs, updates and removes the app on a real Windows: see [build.yml](.github/workflows/build.yml).

## Install

1. **PC:** open `DeskArc-Setup.exe` and click Install. The last page shows what is left to do and lets you choose
   whether DeskArc starts with Windows. Restart the PC once if it says so, for scrolling.
2. **Mac:** open `DeskArc.dmg`, drag DeskArc to Applications and open it there. macOS refuses it the first time: allow it
   under System Settings > Privacy & Security > Open Anyway. A welcome window shows the next steps; then choose your
   keyboard and mouse in the Settings window.
3. **Connect them:** leave the Settings window open. On the PC, choose Settings > Connect to Mac in the DeskArc menu. Both
   computers show the same code: click Allow on the Mac, then Yes on the PC.

**Coming from MagicBridge?** That was this app's name up to version 2.10.0. Install DeskArc by hand on both computers, because
MagicBridge can't update itself to the new name. Your settings and the connection are taken over, and the old app is removed.

## Switching

Press F16, then click the mouse once, because a resting Magic Mouse sleeps. Both computers must be on, awake and in the same
network, and the devices must not be plugged in by cable. With Apple's complete driver the mouse scrolls right
away on the PC. Without it (your own copy of only the driver file, or a USB-C Magic Mouse) scrolling is set up again after each
move, which pauses the mouse for a few seconds; if it doesn't come back, click it.

**Headphones move along** if you tick them in the Mac's Settings. Pair them with the PC once, in Windows' Bluetooth settings.
They follow keyboard and mouse a few seconds later, but only when they are connected to the computer you leave: in use with a
phone they stay there. Tested with AirPods Pro.

**If the other computer is off,** choose **Bring here** in the menu of the one you're using.

**If a device gets stuck,** plug it into the Mac with its cable. The Mac pairs it at once.

**If the mouse is slow to respond after a pause on the PC,** open Device Manager > Bluetooth > your Bluetooth adapter >
Power Management and untick "Allow the computer to turn off this device to save power" ([#2](https://github.com/shluboto/DeskArc/issues/2)).

## How it works

| Part | Where |
| --- | --- |
| Windows tray app: keys, scrolling, brightness, pairing | [windows/App/](windows/App/) |
| Windows installer and scroll driver setup | [windows/Setup/](windows/Setup/) |
| Windows tests | [windows/Tests/](windows/Tests/) |
| Mac app | [mac/App/](mac/App/), its logic in [mac/Sources/DeskArcCore/](mac/Sources/DeskArcCore/) |
| Mac tests | [mac/Tests/](mac/Tests/) |
| Icons | [shared/](shared/) |

The PC keeps an encrypted connection to the Mac open, so no port is opened on the PC. The computer that has the devices unpairs
them and the other one pairs them. If that fails, the first one takes them back. Headphones stay paired with both computers and
only connect and disconnect.

Not affiliated with or endorsed by Apple or Microsoft.

## License

[MIT](LICENSE). Apple's scroll driver is not part of this repository and not covered by it.
