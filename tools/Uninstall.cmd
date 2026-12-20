@echo off
rem Removes MagicBridge and the Magic Mouse scroll driver.
setlocal
echo Removing the Magic Mouse driver. Windows will ask for permission...
powershell -NoProfile -Command "try { $p = Start-Process powershell -Verb RunAs -Wait -PassThru -ArgumentList '-NoProfile','-ExecutionPolicy','Bypass','-File','\"%~dp0driver.ps1\"','uninstall'; exit $p.ExitCode } catch { exit 3 }"
if errorlevel 3 (echo Permission was declined. Nothing was removed.& pause& exit /b 1)
taskkill /im MagicBridge.exe /f /t >nul 2>&1
taskkill /im KeyBridge.exe /f /t >nul 2>&1
reg delete "HKCU\Software\Microsoft\Windows\CurrentVersion\Run" /v MagicBridge /f >nul 2>&1
reg delete "HKCU\Software\Microsoft\Windows\CurrentVersion\Uninstall\MagicBridge" /f >nul 2>&1
rmdir /s /q "%APPDATA%\MagicBridge" >nul 2>&1
echo MagicBridge was removed. This folder deletes itself now.
timeout /t 3 >nul
start "" /min cmd /c "timeout /t 2 >nul & rmdir /s /q "%LOCALAPPDATA%\MagicBridge""
exit
