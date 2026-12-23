# Installs, updates and removes MagicBridge on a real Windows (GitHub's, with admin rights and
# no Bluetooth) and takes pictures.
$ErrorActionPreference = 'Stop'
$setup = (Resolve-Path dist/MagicBridge-Setup.exe).Path
$app = "$env:LOCALAPPDATA\Programs\MagicBridge\MagicBridge.exe"
$driver = 'HKLM:\SYSTEM\CurrentControlSet\Services\applewirelessmouse'
$run = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
$apps = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\MagicBridge'
$script:bad = 0
New-Item -ItemType Directory -Force screenshots | Out-Null
Add-Type -AssemblyName System.Windows.Forms, System.Drawing

function Check($what, $ok) {
    if ($ok) {
        "ok    $what"
    } else {
        "FAIL  $what"
        $script:bad++
    }
}

function Wait-For($condition) {
    for ($i = 0; $i -lt 120; $i++) {
        if (& $condition) { return $true }
        Start-Sleep -Milliseconds 500
    }

    $false
}

function Picture($name) {
    $screen = [System.Windows.Forms.SystemInformation]::VirtualScreen
    $bitmap = New-Object System.Drawing.Bitmap $screen.Width, $screen.Height
    $graphics = [System.Drawing.Graphics]::FromImage($bitmap)
    $graphics.CopyFromScreen($screen.Location, [System.Drawing.Point]::Empty, $screen.Size)
    $bitmap.Save("$PWD\screenshots\$name.png")
    $graphics.Dispose()
    $bitmap.Dispose()
}

function Press($process) {
    [void](New-Object -ComObject WScript.Shell).AppActivate($process.Id)
    Start-Sleep -Milliseconds 500
    [System.Windows.Forms.SendKeys]::SendWait('{ENTER}')
}

# Start-Process -Wait would also wait for the app that the installer starts.
function Run-Setup($arguments) {
    $process = Start-Process $setup $arguments -PassThru
    $null = $process.Handle
    if ($process.WaitForExit(90000)) {
        $process.ExitCode
    } else {
        Picture 'stuck'
        'none, still running'
    }
}

function Value($key, $name) { (Get-ItemProperty $key -ErrorAction SilentlyContinue).$name }

function Has-Filter($key) { (Value $key LowerFilters) -contains 'applewirelessmouse' }

# an old KeyBridge
New-Item -ItemType Directory -Force "$env:APPDATA\KeyBridge", "$env:LOCALAPPDATA\KeyBridge" |
    Out-Null
Set-Content "$env:APPDATA\KeyBridge\settings.ini" "ReverseScroll=True`r`nMac=anna@192.0.2.7"
if (-not (Test-Path $run)) { New-Item -Force $run | Out-Null }
Set-ItemProperty $run KeyBridge 'old'

# a Magic Mouse, as Windows remembers one; only SYSTEM may write there
$mouse = 'SYSTEM\CurrentControlSet\Enum\BTHENUM\' +
    '{00001124-0000-1000-8000-00805f9b34fb}_VID&0001004c_PID&0269\' +
    'b&1&0&020000000001_C00000000'
function As-System($arguments) {
    $action = New-ScheduledTaskAction -Execute reg.exe -Argument $arguments
    Register-ScheduledTask 'mb test' -Force -User SYSTEM -RunLevel Highest -Action $action |
        Out-Null
    Start-ScheduledTask 'mb test'
    Start-Sleep 3
    Unregister-ScheduledTask 'mb test' -Confirm:$false
}
As-System "add `"HKLM\$mouse`" /v Service /t REG_SZ /d HidBth /f"
Check 'pretend mouse' (Test-Path "HKLM:\$mouse")

# Windows' own copy of Apple's driver package
function Package {
    $store = "$env:SystemRoot\System32\DriverStore\FileRepository"
    (Get-ChildItem $store -Directory -Filter 'applewirelessmouse.inf_*').FullName
}

# install with the window; the driver is downloaded from Apple, which is what Enter chooses
$installer = Start-Process $setup -PassThru
Start-Sleep 4
Picture '1-install'

Press $installer
Check 'copied' (Wait-For { Test-Path $app })
Start-Sleep 5
Picture '2-driver'
Check 'the driver waits for an answer' (-not (Test-Path $driver))
[System.Windows.Forms.SendKeys]::SendWait('{ENTER}')
Start-Sleep -Milliseconds 600
Picture '2-downloading'
Check 'driver set up' (Wait-For { Test-Path $driver })
Check 'Apple''s package is installed' (Wait-For { Package })
Start-Sleep 10
Check 'the download is cleaned up' (-not (Test-Path "$env:TEMP\MagicBridge-driver-*"))
Picture '3-last-page'
Check 'the app waits for Finish' (-not (Get-Process MagicBridge -ErrorAction SilentlyContinue))

Press $installer
$running = { Get-Process MagicBridge -ErrorAction SilentlyContinue }
Check 'the app runs after Finish' (Wait-For $running)
Start-Sleep 6
Picture '4-connect'
[System.Windows.Forms.SendKeys]::SendWait('{ESC}')
Start-Sleep 1
Start-Process $app
Start-Sleep 4
Picture '5-settings'
Check 'opening it again shows Settings' ((Get-Process MagicBridge).Count -eq 1)

Check 'starts with Windows' ((Value $run MagicBridge) -eq "`"$app`"")
Check 'KeyBridge no longer starts' ($null -eq (Value $run KeyBridge))
Check 'in the list of apps' ((Value $apps DisplayName) -eq 'MagicBridge')
$startMenu = "$env:APPDATA\Microsoft\Windows\Start Menu\Programs\MagicBridge.lnk"
Check 'in the Start menu' (Test-Path $startMenu)
$keyBridgeGone = -not (Test-Path "$env:APPDATA\KeyBridge") -and
    -not (Test-Path "$env:LOCALAPPDATA\KeyBridge")
Check 'KeyBridge is gone' $keyBridgeGone
Check 'its settings are kept' (
    (Get-Content "$env:APPDATA\MagicBridge\settings.ini") -contains 'ReverseScroll=True')
$driverLog = Get-Content -Raw "$env:ProgramData\MagicBridge\driver.log"
Check 'the log says so' ($driverLog -match 'Apple''s package installed')
$copy = New-Item -ItemType Directory -Force "$env:TEMP\own copy"
Copy-Item "$(Package)\AppleWirelessMouse.*" $copy
Check 'three files to keep' ((Get-ChildItem $copy).Count -eq 3)
Check 'driver file' (Test-Path "$env:SystemRoot\System32\drivers\applewirelessmouse.sys")
$task = Get-ScheduledTask 'MagicBridge mouse repair' -ErrorAction SilentlyContinue
Check 'repair task runs as SYSTEM' ($task -and $task.Principal.UserId -in 'SYSTEM', 'S-1-5-18')
# The pretend mouse has an entry but isn't connected, like a mouse that moved to the Mac: it
# must start without the filter
Check 'no filter for a mouse that isn''t here' (-not (Has-Filter "HKLM:\$mouse"))
As-System "add `"HKLM\$mouse`" /v LowerFilters /t REG_MULTI_SZ /d applewirelessmouse /f"
Start-ScheduledTask 'MagicBridge mouse repair'
Check 'the repair takes it off again' (Wait-For { -not (Has-Filter "HKLM:\$mouse") })

# a PC that is connected to a Mac starts as well (2.4.0 and 2.5.0 didn't)
Get-Process MagicBridge -ErrorAction SilentlyContinue | Stop-Process -Force
Start-Sleep 1
Add-Type -AssemblyName System.Security
$secret = [Security.Cryptography.ProtectedData]::Protect([byte[]](1..32), $null, 'CurrentUser')
Add-Content "$env:APPDATA\MagicBridge\settings.ini" `
    "Mac=192.0.2.7`r`nMacKey=$([Convert]::ToBase64String($secret))"
Start-Process $app
Start-Sleep 5
Picture '6-with-mac'
Check 'starts with a Mac set up' (Get-Process MagicBridge -ErrorAction SilentlyContinue)
Check 'no crash' (-not (Test-Path "$env:APPDATA\MagicBridge\crash.log"))
# A mouse that starts with the filter in place doesn't work, so nothing is written for a mouse
# that isn't there
As-System "delete `"HKLM\$mouse`" /f"
Check 'pretend mouse removed' (-not (Test-Path "HKLM:\$mouse"))
Start-ScheduledTask 'MagicBridge mouse repair'
Start-Sleep 5
Check 'nothing written ahead' (-not (Test-Path "HKLM:\$mouse"))

# update, as the app does it; "Start with Windows" was switched off before
Remove-ItemProperty $run MagicBridge
$old = (Get-Process MagicBridge).Id
$code = Run-Setup '/quiet'
Check "quiet update, code $code" ($code -eq 0)
Check 'new app runs' (Wait-For {
    $new = Get-Process MagicBridge -ErrorAction SilentlyContinue
    $new -and $new.Id -ne $old
})
Check 'still off' ($null -eq (Value $run MagicBridge))

# remove: a mouse entry that has the filter loses it, or the mouse would stop working without
# the driver
As-System "add `"HKLM\$mouse`" /v LowerFilters /t REG_MULTI_SZ /d applewirelessmouse /f"
Check 'filter there before removing' (Has-Filter "HKLM:\$mouse")
$code = Run-Setup '/uninstall /quiet'
Check "removed, code $code" ($code -eq 0)
$nothingLeft = -not (Test-Path $app) -and -not (Test-Path $driver) -and
    -not (Test-Path $apps) -and -not (Test-Path "$env:ProgramFiles\MagicBridge") -and
    -not (Test-Path "$env:APPDATA\MagicBridge") -and
    -not (Get-Process MagicBridge -ErrorAction SilentlyContinue)
Check 'nothing is left' $nothingLeft
Check 'no repair task' (
    -not (Get-ScheduledTask 'MagicBridge mouse repair' -ErrorAction SilentlyContinue))
Check 'no filter' (-not (Has-Filter "HKLM:\$mouse"))
Check 'no package' (-not (Package))

# the driver from a copy of one's own: the whole package, then only the driver file
$code = Run-Setup "/driver `"$copy`""
Check "own copy of all files, code $code" ($code -eq 10 -and (Package) -and (Test-Path $driver))
$code = Run-Setup '/driver-remove'
Check "removed again, code $code" ($code -eq 0 -and -not (Package) -and -not (Test-Path $driver))
Remove-Item "$copy\*.inf", "$copy\*.cat"
$code = Run-Setup "/driver `"$copy`""
Check "own driver file only, code $code" (
    $code -eq 10 -and -not (Package) -and (Test-Path $driver))
Get-Content "$env:ProgramData\MagicBridge\driver.log" -ErrorAction SilentlyContinue
$code = Run-Setup '/driver-remove'
Check "nothing left of it, code $code" ($code -eq 0 -and -not (Test-Path $driver))
if ($script:bad) { throw "$script:bad checks failed" }
