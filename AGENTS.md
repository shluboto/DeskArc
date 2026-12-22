# MagicBridge: notes for coding agents

What it is, how to install, use and build it: [README.md](README.md).

This repository is public. Never commit device addresses, IP addresses, user names, logs or diagnosis reports.
Private notes go in `CLAUDE.local.md`, which git ignores.

## Rules
- Both apps install and run like ordinary Windows and Mac apps. No PowerShell, `.cmd` or shell scripts and no command-line
  tools at run time, not even hidden: use the system's own interfaces. Scripts are only for building and testing.
- The app was called KeyBridge before. The old name stays only where an old setup is replaced: `mac/KeyBridge.swift`,
  `setup/Setup.cs`, `setup/ScrollDriver.cs`, `Config.TakeOver` in `src/App.cs`.
- The version is in `src/App.cs`, `src/Switcher.cs`, `setup/Setup.cs` (twice), `mac/Bridge.swift` and `mac/Info.plist`;
  `release.sh` checks that they agree. A pushed tag `v<version>` publishes a release, and every installed app offers it: only tag
  when the owner says so.
- Logic goes where the tests reach it, and calls to Windows or macOS go in the files around it. `tests/run.sh` lists the measured
  files and fails below its limits (per file and together). Don't move logic out of them to raise the number.
- Both updaters trust the GitHub release: they check the files against its `version.txt`, fetched over HTTPS. There is no
  signature of our own: the owner decided (2026-12-22) that an offline signing step per release isn't worth it, so don't add one
  unasked, and keep the hash check.
- Raise `Level` in `setup/ScrollDriver.cs` when the driver setup or the repair changes. Otherwise updates keep the old copy.

## Code conventions
Code is written for reading. Swift code is checked by SwiftLint (`.swiftlint.yml`, run by `tests/run.sh` and CI); the C# and the
scripts have no linter here, so these rules are read for.
- **Names** say what a thing is: `device`, `address`, `pendingAccent`, never `d`, `a`, `k`. Single letters only for a loop index
  or `x`/`y`; abbreviations only where everyone reads them (`id`, `ip`, `ms`, `hmac`, `vk` for a Windows virtual-key code).
  A closure or delegate longer than a short one-liner names its parameters, never `$0`.
- **One statement per line**; a single guard (`if (x) return;`, `guard x else { return }`) may stay on one line. Lines up to
  95 characters, ~80 preferred; P/Invoke declarations and literals a script reads by pattern are the exception.
- **A call that breaks** goes one argument per line, a long condition one clause per line. Hoist a chained or non-trivial
  expression into a named local before using it; declare a local where it is used.
- **Blank-line paragraphs**: a blank line before the value a function returns or its final call, around every multi-line
  block (`if`, loop, `switch`, `try`, closure) when code follows in the same scope, and between members. Tests read arrange,
  act, assert, with one check per line.
- **Size**: a function does one thing and fits on a screen (~30 lines); a longer one is split into named steps.
- A `//` comment goes above a line or at its end, never between two statements: it would swallow the second.

## Layout
- `src/`: Windows tray app (C# 5, .NET Framework 4.5, WinForms). `Engine.cs` (keys), `MouseLogic.cs` and `RepairWatch.cs` make no
  Windows calls, and neither do `Pairing.cs` and `Switcher.cs`. `Native.cs` sets HDR brightness with an undocumented DisplayConfigSetDeviceInfo type.
- `setup/`: the installer. It starts itself again with admin rights for the scroll driver, and the scheduled task runs its copy
  in Program Files as SYSTEM.
- `mac/`: the menu bar app (Swift). `Bridge.swift` has the switching logic and knows Bluetooth only through `Radio`.

## Connection
The PC opens TCP connections to the Mac, each for one command. Messages have a 4-byte length in front. `src/Link.cs` and
`mac/Link.swift` must stay in step.
- **Pairing** (only while the Mac's Settings window is open): the PC sends an RSA key and the hash of a random number; the Mac
  answers with its own random number and the new key, encrypted for that RSA key; then the PC reveals its number. Both show a
  code made from everything sent. The hash comes first, so that nobody in between can search for a matching code.
- **Commands:** both prove with HMAC over fresh random numbers that they know the key. Then AES-256-CBC with HMAC-SHA256 over a
  message counter, the IV and the text.
- **Switch to the PC:** the PC keeps `listen` open. The Mac unpairs its devices and sends `TAKE`; the PC asks for `devices`, pairs
  them and sends `ok` or `fail <addresses>`; the Mac takes back what failed, or everything if no answer comes in time.

## Lessons learned (don't repeat)
- macOS: a Bluetooth permission covers only the app itself, not tools it starts. It is tied to the code signature, so
  `mac/build.sh` signs with a fixed designated requirement; without it every build has to be allowed again.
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
  `tests/windows-install.ps1` checks the absent case; the present case needs the hardware check.
- PC: swipe scrolling needs a kernel filter driver; a normal app can't do it. The Magic Mouse is one HID collection of usage
  page 1 / usage 2 (mouse), which Windows' mouse driver holds exclusively (opening it fails with access denied), and its
  touch data travels in those reports (tested on the real mouse, 2026-12-21). A driver of our own needs paid signing, so
  Apple's driver stays.
- An update runs the installed version's updater, so a fix to the updater helps only from the next update. Before a release
  that changes Check for Updates, try it on both computers; a broken updater leaves only installing the new version by hand.
- Mac: macOS removes a pairing a moment after `remove`, and a pairing's finished message may belong to the previous device:
  `MacRadio.pair` waits for the device's own `isPaired`.
- Some monitors (seen on a Philips OLED) hide brightness in HDR; DDC "succeeds" but reads back unchanged → verify by read-back.
- Files downloaded with Safari keep com.apple.quarantine, also inside a DMG built from them → Gatekeeper asks
  again ("Open Anyway") for each changed build.

## Build and test
- `setup/build.sh`, `mac/build.sh`, `tests/run.sh`. Run the tests after every change to the connection or the switching.
- Mono can't run the Windows interface or its system calls: say so when only the build was checked.
- Changes to switching, pairing or the scroll repair also need the hardware check before a release: the owner switches, copies
  the diagnosis report on the Mac, and `pbpaste | python3 -I tests/hardware-check.py pc` (or `mac`) must pass.
- Logs: PC `%APPDATA%\MagicBridge\switch.log` and `%ProgramData%\MagicBridge\driver.log`; Mac
  `~/Library/Application Support/MagicBridge/log.txt`.
