KeyBridge 1.0 - Apple keyboard and mouse on Windows 11
======================================================

1. INSTALL
   PC:  run KeyBridge-Setup.exe and click Install. (Windows may warn once because the
        program isn't signed: "More info" > "Run anyway".) The Magic Mouse should be
        paired with the PC for the scroll driver.
   Mac: open KeyBridge.dmg, double-click "Install KeyBridge". The first time macOS
        refuses it: System Settings > Privacy & Security > "Open Anyway".
   Updates: download the new file, then KB icon (PC tray / Mac menu bar) >
        "Install update from Downloads".
   Remove: Windows Settings > Apps > KeyBridge > Uninstall.

   KB icon near the clock: left-click = on/off, right-click = settings.

   Cmd+C, V, Z ...        as on a Mac (Cmd works as Ctrl)
   Cmd+Tab                switch apps
   Cmd+Space              Windows search
   Cmd+Q / Cmd+M          close / minimize window
   control                Windows key: alone = Start, control+E = Explorer,
                          control+L = lock, control+D = desktop ...
   Cmd+Shift+3 / 4 / 5    screenshot / area / screen recording
   Cmd or Option+arrows   start/end of line, word by word
   Top row (no Fn needed) F1/F2 brightness, F3 Task View, F4 search, F5 dictation,
                          F6 notifications, F7-F9 media, F10 mute, F11/F12 volume
                          (with HDR on: Windows' SDR brightness; if nothing else
                          works, F1/F2 darken the picture)
   In full-screen games   F1-F12 are normal F-keys (quicksave, overlays ...)
   Right Cmd (held)       stands in for Fn: F1-F12, Home, End, PgUp, PgDn, Delete
   Number pad             always types numbers; "clear" = Esc; "=" types =
   Option+L, 5, 6, 7 ...  @ [ ] | { } as on a German Mac (German layout only)

2. MOUSE SCROLLING
   Works at once, without a driver: hold the right mouse button and move the mouse up,
   down, left or right. A normal right-click still works. Holding right Cmd and moving
   the mouse does the same. "Reverse scroll direction" is in the menu.
   While this is on, dragging with the right button isn't available; turn it off there.

   Swiping on the mouse works after Install.cmd and a restart. It pauses while the
   mouse is charging by cable. If the mouse is paired again (e.g. back from the Mac),
   KeyBridge restores the scroll setting by itself within a few seconds.

3. SWITCHING BETWEEN PC AND MAC
   After installing on the Mac, it shows a line like anna@192.168.1.20. On the PC:
   KB icon > Switch PC / Mac > Connect to Mac..., enter it, and type the Mac password once.
   Then F16 moves keyboard and mouse to the other computer, on both sides.
   Click the mouse once right after pressing F16 (a resting Magic Mouse sleeps).
   Both computers must be on, awake and in the same network. If the Mac gets a new
   address, KeyBridge finds it again by itself.
   Stuck? Plug the device into the Mac with its cable: the Mac pairs it at once.

4. DIAGNOSIS
   Mac menu bar: KB > "Copy diagnosis report (Mac + PC)", then paste it into the chat.
   PC tray: KB > "Diagnosis report (copy for Claude)".

KNOWN LIMITS
   - If a second keyboard is connected, the remapping applies to that one too.
   - It has no effect in programs that run as administrator.
   - Windows usually hides the real Fn key; the diagnostics will show if yours is visible.
   - After switching between PC and Mac, the swipe driver may need setting up again.

REMOVE
   PC: Windows Settings > Apps > KeyBridge > Uninstall, then restart.
   Mac: quit KeyBridge Helper (KB menu), delete ~/Applications/KeyBridge Helper.app,
   ~/Library/LaunchAgents/com.keybridge.helper.plist and ~/.keybridge, and the KeyBridge
   line in ~/.ssh/authorized_keys; turn Remote Login off again.
