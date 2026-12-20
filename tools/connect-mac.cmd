@echo off
rem Connects MagicBridge on this PC to the Mac. Asked once for the Mac password.
setlocal
set "LOGIN=%~1"
set "SSHK=%SystemRoot%\System32\OpenSSH\ssh-keygen.exe"
set "SSH=%SystemRoot%\System32\OpenSSH\ssh.exe"
set "DIR=%APPDATA%\MagicBridge"
title MagicBridge - Connect to Mac
if not exist "%SSH%" (echo The OpenSSH Client is missing. Install it under Settings, System, Optional features, then try again.& pause& exit /b 1)
if not exist "%DIR%" mkdir "%DIR%"
if not exist "%DIR%\id_magicbridge" "%SSHK%" -q -t ed25519 -N "" -C magicbridge -f "%DIR%\id_magicbridge"
if not exist "%DIR%\id_magicbridge.pub" (echo The key could not be created.& pause& exit /b 1)
echo Connecting to %LOGIN% ...
echo If asked "Are you sure you want to continue connecting", type yes.
echo Then enter the Mac password of that user. It is not shown while you type.
echo.
"%SSH%" -o StrictHostKeyChecking=ask %LOGIN% "~/.magicbridge/mb.sh trust \"$(cat)\"" < "%DIR%\id_magicbridge.pub"
if errorlevel 1 (echo.& echo That didn't work. Check that the Mac is on, in the same network, and that the Mac installer finished.& pause& exit /b 1)
echo.
echo Connected. MagicBridge now tests the connection.
timeout /t 3 >nul
exit /b 0
