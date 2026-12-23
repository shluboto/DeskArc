# MagicBridge: notes for coding agents

What it is, how to install, use and build it: [README.md](README.md).

This repository is public. Never commit device addresses, IP addresses, user names, logs or diagnosis reports.
Private notes go in `CLAUDE.local.md`, which git ignores.

## Rules
- Both apps install and run like ordinary Windows and Mac apps. No PowerShell, `.cmd` or shell scripts and no command-line
  tools at run time, not even hidden: use the system's own interfaces. Scripts are only for building and testing.
- The app was called KeyBridge before. The old name stays only where an old setup is replaced:
  `mac/Sources/MagicBridgeCore/KeyBridge.swift`, `windows/Setup/Setup.cs`, `windows/Setup/ScrollDriver.cs`,
  `Config.TakeOver` in `windows/App/App.cs`.
- The version is in `windows/App/App.cs`, `windows/App/Switcher.cs`, `windows/Setup/Setup.cs` (twice),
  `mac/Sources/MagicBridgeCore/Bridge.swift` and `mac/App/Info.plist`; `windows/Tests/VersionTests.cs` checks that they agree
  and that `CHANGELOG.md` has a section for it. That section goes on the release page: write it for users, not for developers,
  and each point on one line, because GitHub keeps line breaks there.
  A pushed tag `v<version>` publishes a release, and every installed app offers it: only tag when the owner says so, and never
  a commit whose message has `[skip ci]`, because GitHub then starts no release run.
- Logic goes where the tests reach it, and calls to Windows or macOS go in the files around it. The measured files are the ones
  `windows/Tests/Tests.csproj` compiles and the Mac coverage step in `.github/workflows/build.yml` lists; each side fails below
  98 % of their lines together. Don't move logic out of them to raise the number.
- Both updaters trust the GitHub release: they check the files against its `version.txt`, fetched over HTTPS. There is no
  signature of our own: the owner decided (2026-12-22) that an offline signing step per release isn't worth it, so don't add one
  unasked, and keep the hash check.
- Each app follows its own platform's design guide, wording included. One exception on purpose: a switch that fails says so in
  a notification, although Apple wants alerts for errors, because an alert would interrupt whoever pressed the switch key.
  macOS may show the Mac's messages seconds late, or not at all while its display is mirrored. The owner doesn't want a sign of
  our own on the screen instead (2026-12-23), so don't add one unasked.
- Raise `Level` in `windows/Setup/ScrollDriver.cs` when the driver setup or the repair changes. Otherwise updates keep the old copy.

## Code conventions
Code is written for reading. Swift code is checked by SwiftLint (`.swiftlint.yml`, run by CI); the C# has no linter here, so these
rules are read for.
- **Names** say what a thing is: `device`, `address`, `pendingAccent`, never `d`, `a`, `k`. Single letters only for a loop index
  or `x`/`y`; abbreviations only where everyone reads them (`id`, `ip`, `ms`, `hmac`, `vk` for a Windows virtual-key code).
  A closure or delegate longer than a short one-liner names its parameters, never `$0`.
- **One statement per line**; a single guard (`if (x) return;`, `guard x else { return }`) may stay on one line. Lines up to
  95 characters, ~80 preferred; P/Invoke declarations and literals a script reads by pattern are the exception.
- **A call that breaks** goes one argument per line, a long condition one clause per line. Hoist a chained or non-trivial
  expression into a named local before using it; declare a local where it is used.
- **Blank-line paragraphs**: a blank line before the value a function returns or its final call, around every multi-line
  block (`if`, loop, `switch`, `try`, closure) when code follows in the same scope, and between members. Tests read arrange,
  act, assert, with one assertion per line; a test's name says what behaviour it checks.
- **Size**: a function does one thing and fits on a screen (~30 lines); a longer one is split into named steps.
- A `//` comment goes above a line or at its end, never between two statements: it would swallow the second.

## Layout
One folder per computer, each with its app, installer and tests; `shared/` holds what both use (the icons).
- `windows/`: a .NET solution (`MagicBridge.slnx`). Build output goes to `windows/artifacts/`.
  - `App/`: the tray app (C# 5, .NET Framework 4.5, WinForms). `Engine.cs` (keys), `OptionLayer.cs`, `MouseLogic.cs`, `MouseQueue.cs`,
    `RepairWatch.cs`, `Pairing.cs`, `Headphones.cs` and `Switcher.cs` make no Windows calls.
    `MouseHook.cs` runs on a thread of its own.
    `Native.cs` sets HDR brightness with an undocumented DisplayConfigSetDeviceInfo type. `Theme.cs` gives every window its
    size, colours and fonts, also in the installer: use `Theme.Px`, `Theme.Font` and its colours, never fixed ones.
  - `Setup/`: the installer, which carries the app's exe. It starts itself again with admin rights for the scroll driver, and
    the scheduled task runs its copy in Program Files as SYSTEM.
  - `Tests/`: xUnit on modern .NET, compiling the app's logic files directly; `ProtectedData.cs` stands in for Windows'
    DPAPI there. `MacServer.cs` builds and starts the Mac test server for the tests that need it.
  - `install-test.ps1`: CI's install, update and removal on a real Windows. `window-pictures.ps1`: the windows light, dark
    and in high contrast, at 100 % and 150 %, and the keyboard in Settings. Look at the pictures before a release.
  - `app.manifest`: makes both programs system-DPI-aware.
- `mac/`: a Swift package plus an Xcode project generated by XcodeGen from `project.yml` (git keeps only `project.yml`).
  - `Sources/MagicBridgeCore/`: the logic. `Bridge.swift` has the switching and knows Bluetooth only through `Radio`.
  - `App/`: the menu bar app's windows and menu; the Xcode project compiles it with the logic as one app.
  - `Sources/TestServer/`: the Mac's connection and switching code with pretend Bluetooth, for the Windows tests.
  - `Tests/`: Swift Testing; `MainQueueTests` use XCTest, because Swift Testing runs a main-actor test inside a main-queue
    block, where the main queue can deliver nothing else.
- `tools/option-layers.swift`: writes `windows/App/OptionLayers.cs`, the characters Option types, from macOS' own keyboard
  layouts. To add a layout, add its keys there; never type the characters by hand (the UK ones were wrong that way).
- `tools/hardware-check.py`: checks a diagnosis report after a switch on the real hardware.

## Connection
The PC opens TCP connections to the Mac, each for one command. Messages have a 4-byte length in front. `windows/App/Link.cs` and
`mac/Sources/MagicBridgeCore/Link.swift` must stay in step.
- **Pairing** (only while the Mac's Settings window is open): the PC sends an RSA key and the hash of a random number; the Mac
  answers with its own random number and the new key, encrypted for that RSA key; then the PC reveals its number. Both show a
  code made from everything sent. The hash comes first, so that nobody in between can search for a matching code.
- **Commands:** both prove with HMAC over fresh random numbers that they know the key. Then AES-256-CBC with HMAC-SHA256 over a
  message counter, the IV and the text.
- **Switch to the PC:** the PC keeps `listen` open. The Mac unpairs its devices and sends `TAKE`; the PC asks for `devices`, pairs
  them and sends `ok` or `fail <addresses>`; the Mac takes back what failed, or everything if no answer comes in time.
- **Order:** the Mac names its devices with keyboards first (`orderedDevices`), and both sides pair one after the other in that
  order. A resting mouse can take 25 s to answer the PC (pairing result 258) and would hold up everything after it.
- **Headphones** (chosen on the Mac, in a list of their own, because the PC pairs everything in `devices` as an input device):
  after a switch to the PC it asks for `headphones here` (those connected to the Mac) and connects them, which takes them from
  the Mac. After a switch to the Mac it disconnects its own and sends `connect <addresses>`. An older version on either side
  leaves them where they are.

## Lessons learned (don't repeat)
- macOS: a Bluetooth permission covers only the app itself, not tools it starts. It is tied to the code signature, so
  `mac/project.yml` signs with a fixed designated requirement; without it every build has to be allowed again.
- Shortcuts.app keyboard shortcuts didn't catch F16 (Terminal printed "~"); the Carbon hotkey works.
- A Magic Device keeps only its newest pairing. Unpair the stale pairing before pairing again.
- PC: pair with general bonding (`BluetoothAuthenticateDeviceEx` requirement 4). With 0 (no bonding) the device works until its
  connection drops and can then never reconnect. Keyboard and mouse both pair by numeric comparison (method 3).
- A device plugged in by cable doesn't answer over Bluetooth (pairing result 258); `Bridge.toPC` refuses then.
- PC: never delete a pairing made seconds ago; the scroll repair (restarting the device) briefly
  disconnects the mouse → do not run it during a switch (Switcher.Busy).
- PC: keep the scroll filter (LowerFilters) off a mouse's device entry until Windows has set the mouse up; Windows keeps the
  entry of a mouse that left. On real hardware (2026-12-21) the mouse stopped connecting after switches where the filter was
  in place at pairing, and stayed dead, also without the filter, until it was removed in Windows' Bluetooth settings and
  the PC restarted. With a clean entry the repair (filter, then restart) brought it back in 1.5 s without a click.
  `windows/install-test.ps1` checks the absent case; the present case needs the hardware check.
- PC: swipe scrolling needs a kernel filter driver; a normal app can't do it. The Magic Mouse is one HID collection of usage
  page 1 / usage 2 (mouse), which Windows' mouse driver holds exclusively (opening it fails with access denied), and its
  touch data travels in those reports (tested on the real mouse, 2026-12-21). A driver of our own needs paid signing, so
  Apple's driver stays.
- PC: Apple's complete package (`ApplePackage.cs`) ends the pause after each switch: Windows then sets the filter itself while
  pairing (tested on a Magic Mouse 2, 2026-12-23). The repair stays for mice the package doesn't name and for a lone driver
  file. Right after the package's installation the mouse may not respond until a restart.
- Apple's files never go into this repository, the installer or a link to somebody's copy: the licence forbids passing them on
  (the owner, 2026-12-23). Setup fetches them from Apple; the positions in `ApplePackage.cs` belong to that one download.
- PC: Windows connects and disconnects Bluetooth audio with KSPROPSETID_BtAudio (documented by Microsoft). Its success only
  means that the driver tries: AirPods Pro took 2 to 8 s to arrive (2026-12-23). A Mac takes them back by itself once they are free.
- PC: a closed WinForms dropdown changes its value with every arrow key, letter or wheel notch, and the first one in a window has
  the focus when it opens: that turned F16 into F17 unnoticed. `OnlyFromOpenList` in `SettingsWindow.cs` stops it;
  `window-pictures.ps1` checks it.
- An update runs the installed version's updater, so a fix to the updater helps only from the next update. Before a release
  that changes Check for Updates, try it on both computers; a broken updater leaves only installing the new version by hand.
- Mac: macOS removes a pairing a moment after `remove`, and a pairing's finished message may belong to the previous device:
  `MacRadio.pair` waits for the device's own `isPaired`.
- PC: never call `SendInput` from the mouse hook, nor start a second one inside a key's. Windows delivers the next event while
  the first call still runs; the nested call hung in the kernel (memory dump, 2026-12-22): lag first, then no keys, no menu, and
  a process only a PC restart could end. The mouse hook queues for another thread, `TrayApp.SendKeys` sends one after another.
- PC: the mouse hook's point is in the screen's pixels, but `GetCursorPos` and `GetPhysicalCursorPos` are scaled for this app
  on a screen whose scaling differs from the main one's: use `Native.CursorInPixels`.
- Some monitors (seen on a Philips OLED) hide brightness in HDR; DDC "succeeds" but reads back unchanged → verify by read-back.
- Files downloaded with Safari keep com.apple.quarantine, also inside a DMG built from them → Gatekeeper asks
  again ("Open Anyway") for each changed build.

## Build and test
- The commands are in the README ("Build"); CI runs them in `.github/workflows/build.yml`. Run `swift test` and `dotnet test`
  after every change to the connection or the switching. A MacBook on battery goes to sleep during them, which looks like a
  test that hangs: put `caffeinate -i` in front.
- The Windows tests run on a Mac, but only the logic: the Windows interface and its system calls are built, not run. Say so
  when only the build was checked; the CI install test on a real Windows covers part of the rest.
- Changes to switching, pairing or the scroll repair also need the hardware check before a release: the owner switches, copies
  the diagnosis report on the Mac, and `pbpaste | python3 -I tools/hardware-check.py pc` (or `mac`) must pass.
- Changes to the installer or the scroll driver's download are tried on a PC without them: uninstall MagicBridge, restart, install.
  A PC that has Apple's complete driver is neither asked nor downloads anything.
- Logs: PC `%APPDATA%\MagicBridge\switch.log` and `%ProgramData%\MagicBridge\driver.log`; Mac
  `~/Library/Application Support/MagicBridge/log.txt`.
