# MagicBridge: notes for coding agents

What it is, how to install, use and build it: [README.md](README.md).

The app was called KeyBridge before. The old name stays only where the installers take over or remove an old setup:
`mac/install.sh`, `setup/Setup.cs`, `Config.TakeOver` in `src/App.cs`, `tools/driver.ps1`, `tools/prep.ps1`, `tools/Uninstall.cmd`.

This repository is public. Never commit device addresses, IP addresses, user names, logs or diagnosis reports.
Private notes go in `CLAUDE.local.md`, which git ignores.

## Layout
- `src/` – Windows tray app (C# 5, .NET Framework 4, WinForms). Builds with csc (Windows) or mcs.
  - `Engine.cs` key remapping logic (pure, no Windows calls), `MouseLogic.cs` right-drag scroll,
    `Native.cs` Win32 (SendInput, raw input, brightness via WMI / DDC-CI / HDR SDR white level
    (undocumented DisplayConfigSetDeviceInfo type 0xFFFFFFEE), click-through dimming fallback),
    `App.cs` tray menu, hooks, scroll-repair trigger, report window, update from Downloads,
    `Switcher.cs` Bluetooth pairing (bthprops) + SSH to the Mac, partial switching, diagnosis report,
    Mac re-discovery (pinned host key alias `magicbridge-mac`, /24 scan of port 22),
    `RepairWatch.cs` asks for a click when the mouse stays away after the scroll repair (pure),
    `Diagnostics.cs` raw input viewer ("Key and mouse test").
- `setup/Setup.cs` – MagicBridge-Setup.exe; embeds MagicBridge.exe + tools/*; `/update` = silent.
- `tools/driver.ps1` – Magic Mouse scroll driver: downloads Apple's unmodified, Microsoft-signed
  applewirelessmouse.sys (pinned commit + SHA256 from github.com/LesleyMurfin/magic-mouse-v3-windows-fix),
  sets LowerFilters on the BTHENUM HID node; `repair` mode run by scheduled task "MagicBridge mouse repair"
  (SYSTEM, copy in Program Files, users may only run it). It leaves Fast Startup alone on purpose.
- `tools/prep.ps1`, `connect-mac.cmd` (pushes the PC's ed25519 key to the Mac once, password asked),
  `Uninstall.cmd`.
- `mac/mb.sh` – Mac side (installed to ~/.magicbridge/mb.sh). Forced-command target of the PC's SSH key
  (`restrict,command=...`). Switch protocol: listen loop (PC keeps `ssh mac listen` open), TAKE / ACK,
  `grab`/`release` with address lists, `report`/`check`/`update`/`paired`/`power`.
  All Bluetooth goes through `blue()` → request files in ~/.magicbridge → MagicBridge Helper.
- `mac/MagicBridgeHelper.swift` – menu bar app (LSUIElement, LaunchAgent com.magicbridge.helper) built ON the
  Mac by `mb.sh helper` with swiftc; does IOBluetooth in-process (power, paired, connect, pair, unpair via
  private `remove`), global F16 hotkey (Carbon RegisterEventHotKey), MB menu (test, report, log, update).
- `mac/install.sh` – executable of "Install MagicBridge.app" inside MagicBridge.dmg (osascript dialogs).

## Lessons learned (don't repeat)
- macOS: a Bluetooth permission granted to an app does NOT cover tools it launches (blueutil from an
  applet/sshd got power=0). Do Bluetooth in-process in the helper. Each rebuild changes the ad-hoc
  signature → `tccutil reset BluetoothAlways com.magicbridge.helper` → user must click Allow again; the
  helper is only rebuilt when the Swift source changed (copy kept in the app's Resources/source.swift).
- Shortcuts.app keyboard shortcuts didn't catch F16 (Terminal printed "~"); the Carbon hotkey works.
- A Magic Device keeps only its newest pairing. Unpair the stale pairing before pairing again.
- PC: pair with general bonding (`BluetoothAuthenticateDeviceEx` requirement 4). With 0 (no bonding) the device works until its
  connection drops and can then never reconnect. Keyboard and mouse both pair by numeric comparison (method 3).
- A device plugged in by cable doesn't answer over Bluetooth (pairing result 258); `to-pc` refuses then.
- PC: never delete a pairing made seconds ago; the scroll repair (pnputil /restart-device) briefly
  disconnects the mouse → do not run it during a switch (Switcher.Busy).
- Code 4 from pairing = page timeout (device not answering / asleep): click the mouse to wake it.
- Timing: PC pairs up to 40 s per device; Mac waits 130 s for the PC's ACK; PC waits 240 s for the Mac's grab.
- Installing over a running MagicBridge left an orphaned ssh.exe listen connection that swallowed the
  TAKE signal → kill with `taskkill /t`, prep.ps1, and the TAKE file is now an id every listener reads.
- Windows: ".local" names unreliable → use IP; MagicBridge re-finds the Mac by pinned host key.
- Some monitors (seen on a Philips OLED) hide brightness in HDR; DDC "succeeds" but reads back unchanged → verify by read-back.
- macOS's /bin/bash is 3.2: {"a", "b"} in nested quotes inside "$(...)" is brace-expanded, so the command runs
  twice with broken text. Pass texts to osascript as arguments (`on run a`). Test Mac scripts with /bin/bash.
- Over SSH the PC's connections show up as `mb.sh ssh`, never `mb.sh listen` (forced command).
- mb.sh `run()`: several case branches share a line, so a `#` comment in between disables the rest. After changing
  mb.sh, test every command the PC sends (`SSH_ORIGINAL_COMMAND=... mb.sh ssh`), not just to-pc.
- `date > file` empties the file first; readers can see it empty → write a temp file and `mv` it.
- Files downloaded with Safari keep com.apple.quarantine, also inside a DMG built from them → Gatekeeper asks
  again ("Open Anyway") for each changed build.
- PowerShell 5.1: a function returning a single [pscustomobject] has no .Count → wrap in @().

## Build and test
- MagicBridge-Setup.exe on the Mac: `setup/build.sh` (needs Mono from Homebrew). Version: Switcher.cs, App.cs, Setup.cs.
- PC app: `csc /target:winexe /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Management.dll src\*.cs`
  (or mono `mcs -langversion:5 -sdk:4.5 ...`). Setup: compile setup/Setup.cs with
  `-resource:` for MagicBridge.exe, tools/driver.ps1, prep.ps1, connect-mac.cmd, Uninstall.cmd, README.txt.
- There are no automated tests in the repo. `Engine.cs` has no Windows dependency, so it can be tested anywhere.
- mb.sh can be simulated with a fake `blueutil` on PATH (`MB_TEST_PATH`) and a loop
  `MB_HELPER=1 bash mb.sh serve` standing in for the helper.
- dist/MagicBridge.dmg: `mac/build.sh`. Version: mb.sh (`MB_VERSION`) and mac/Info.plist.
- Mac helper: `bash ~/.magicbridge/mb.sh helper` builds and starts it; build errors in ~/.magicbridge/build.log.
- Logs: PC `%APPDATA%\MagicBridge\switch.log`, `brightness.log`; Mac `~/.magicbridge/log`.
