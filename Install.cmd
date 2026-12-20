@echo off
rem MagicBridge installer: builds and starts MagicBridge, then installs the Magic Mouse scroll driver.
setlocal
cd /d "%~dp0"
set "DEST=%LOCALAPPDATA%\MagicBridge"
set "CSC=%SystemRoot%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%CSC%" set "CSC=%SystemRoot%\Microsoft.NET\Framework\v4.0.30319\csc.exe"
if not exist "%CSC%" (echo The .NET Framework compiler was not found.& pause& exit /b 1)

echo [1/2] Installing MagicBridge...
taskkill /im MagicBridge.exe /f /t >nul 2>&1
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0tools\prep.ps1" -Folder "%~dp0." >nul 2>&1
timeout /t 1 >nul
if not exist "%DEST%\mac" mkdir "%DEST%\mac"
copy /y mac\mb.sh "%DEST%\mac\" >nul
copy /y tools\connect-mac.cmd "%DEST%\" >nul
if exist "%DEST%\setup-pc.cmd" del "%DEST%\setup-pc.cmd"
copy /y mac\Install-Mac.command "%DEST%\mac\" >nul
copy /y README.txt "%DEST%\" >nul
"%CSC%" /nologo /optimize /target:winexe /out:"%DEST%\MagicBridge.exe" /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Management.dll src\*.cs
if errorlevel 1 (echo.& echo Building MagicBridge failed. Take a photo of this window for Claude.& pause& exit /b 1)
copy /y tools\Uninstall.cmd "%DEST%\" >nul
copy /y tools\driver.ps1 "%DEST%\" >nul
reg add "HKCU\Software\Microsoft\Windows\CurrentVersion\Run" /v MagicBridge /t REG_SZ /d "\"%DEST%\MagicBridge.exe\"" /f >nul
start "" "%DEST%\MagicBridge.exe"
echo       Done. MagicBridge runs now and starts with Windows. Look for the MB icon near the clock.
echo.
rem The driver step needs admin rights; skip it when everything is already in place.
reg query "HKLM\SYSTEM\CurrentControlSet\Services\applewirelessmouse" >nul 2>&1 && fc /b "tools\driver.ps1" "%ProgramFiles%\MagicBridge\driver.ps1" >nul 2>&1 && (echo [2/2] Magic Mouse scrolling driver: up to date.& echo.& echo All done. This window closes by itself.& timeout /t 5 >nul& exit /b 0)
echo [2/2] Magic Mouse scrolling driver. Windows will ask for permission...
powershell -NoProfile -Command "try { $p = Start-Process powershell -Verb RunAs -Wait -PassThru -ArgumentList '-NoProfile','-ExecutionPolicy','Bypass','-File','\"%DEST%\driver.ps1\"','install'; exit $p.ExitCode } catch { exit 3 }"
if errorlevel 3 (echo       Permission was declined, so the driver was not installed. Run Install.cmd again to retry.& pause& exit /b 1)
echo.
echo All done. This window closes by itself.
timeout /t 5 >nul
endlocal
