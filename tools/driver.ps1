# MagicBridge: installs or removes Apple's Magic Mouse scroll driver (applewirelessmouse.sys).
# Apple's unmodified, Microsoft-signed driver is downloaded from the MagicTray project
# (github.com/LesleyMurfin/magic-mouse-v3-windows-fix, MIT) at a fixed version and checked
# against its known SHA256. Boot settings, Fast Startup and Secure Boot are not touched.
param([ValidateSet('install','uninstall','repair')][string]$Mode = 'install')
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'

$Service  = 'applewirelessmouse'
$Target   = Join-Path $env:SystemRoot 'System32\drivers\applewirelessmouse.sys'
$Url      = 'https://raw.githubusercontent.com/LesleyMurfin/magic-mouse-v3-windows-fix/ab7d56a5beabf6d413571df26fef4047697817c8/v1-binary-patch/apple-driver/applewirelessmouse.sys'
$Sha256   = '08F33D7E3ECE2C73950A9706F1C4C9057894EAEAF1C4FB355F261F3C2333378F'
$Data     = Join-Path $env:ProgramData 'MagicBridge'
$Backup   = Join-Path $Data 'lowerfilters-backup.txt'
$Safe     = Join-Path $env:ProgramFiles 'MagicBridge'   # admin-only folder for the copy the repair task runs
$TaskName = 'MagicBridge mouse repair'

# Removes what this script set up under the app's former name, KeyBridge.
function Remove-Old {
    $t = 'KeyBridge mouse repair'
    if (Get-ScheduledTask -TaskName $t -ErrorAction SilentlyContinue) { Unregister-ScheduledTask -TaskName $t -Confirm:$false }
    foreach ($d in (Join-Path $env:ProgramFiles 'KeyBridge'), (Join-Path $env:ProgramData 'KeyBridge')) {
        if (Test-Path -LiteralPath $d) { Remove-Item -LiteralPath $d -Recurse -Force -ErrorAction SilentlyContinue }
    }
}

New-Item -ItemType Directory -Force -Path $Data | Out-Null
try { Start-Transcript -Path (Join-Path $Data "driver-$Mode.log") -Force | Out-Null } catch {}

function Say([string]$t, [string]$c = 'Gray') { Write-Host $t -ForegroundColor $c }
function Finish([int]$code, [switch]$Quick) { try { Stop-Transcript | Out-Null } catch {}; if ($Quick) { Start-Sleep 3 } elseif ($Mode -ne 'repair') { Write-Host ''; Read-Host 'Press Enter to close' | Out-Null }; exit $code }
function Ask([string]$q) { (Read-Host "$q (Y/N)") -match '^[YyJj]' }
$AppleRe  = 'VID&(0001004C|000205AC|05AC|004C).*PID&(0323|0269|0310|030D)'
# Bluetooth mouse nodes, read straight from the registry (works without the PnP module).
function Mice {
    $r = @()
    foreach ($k in (Get-ChildItem 'HKLM:\SYSTEM\CurrentControlSet\Enum\BTHENUM' -ErrorAction SilentlyContinue)) {
        if ($k.PSChildName -notmatch '00001124' -or $k.PSChildName -notmatch $AppleRe) { continue }
        foreach ($i in (Get-ChildItem -LiteralPath $k.PSPath -ErrorAction SilentlyContinue)) {
            $id = "BTHENUM\$($k.PSChildName)\$($i.PSChildName)"
            $d = Get-PnpDevice -InstanceId $id -ErrorAction SilentlyContinue
            $name = if ($d) { $d.FriendlyName } else { (Get-ItemProperty -LiteralPath $i.PSPath -ErrorAction SilentlyContinue).FriendlyName }
            $st = if ($d) { $d.Status } else { 'unknown' }
            $r += [pscustomobject]@{ InstanceId = $id; FriendlyName = $name; Status = $st }
        }
    }
    @($r)
}
# What Windows knows about Apple devices, for when nothing matches.
function ShowApple {
    Say 'Apple devices Windows knows about:' Yellow
    $any = $false
    foreach ($root in 'BTHENUM', 'BTHLEDevice', 'HID', 'USB') {
        foreach ($k in (Get-ChildItem "HKLM:\SYSTEM\CurrentControlSet\Enum\$root" -ErrorAction SilentlyContinue)) {
            if ($k.PSChildName -match 'VID&(0001004C|000205AC|05AC|004C)|VID_05AC|VID_004C|Apple') { Say "  $root\$($k.PSChildName)"; $any = $true }
        }
    }
    if (-not $any) { Say '  none' }
}
function Filters([string]$id) {
    $v = (Get-ItemProperty -LiteralPath "HKLM:\SYSTEM\CurrentControlSet\Enum\$id" -Name LowerFilters -ErrorAction SilentlyContinue).LowerFilters
    if ($v) { @($v) } else { @() }
}

if ($Mode -eq 'uninstall') {
    Say 'Removing the Magic Mouse scroll driver...' Cyan
    if (Get-ScheduledTask -TaskName $TaskName -ErrorAction SilentlyContinue) { Unregister-ScheduledTask -TaskName $TaskName -Confirm:$false; Say '  Repair task removed' Green }
    Remove-Old
    if (Test-Path $Safe) { Remove-Item -LiteralPath $Safe -Recurse -Force -ErrorAction SilentlyContinue }
    $keys = Get-ChildItem 'HKLM:\SYSTEM\CurrentControlSet\Enum\BTHENUM' -ErrorAction SilentlyContinue | Get-ChildItem -ErrorAction SilentlyContinue
    foreach ($k in $keys) {
        $v = @((Get-ItemProperty -LiteralPath $k.PSPath -Name LowerFilters -ErrorAction SilentlyContinue).LowerFilters)
        if ($v -contains $Service) {
            $rest = @($v | Where-Object { $_ -and $_ -ne $Service })
            if ($rest.Count) { Set-ItemProperty -LiteralPath $k.PSPath -Name LowerFilters -Value ([string[]]$rest) -Type MultiString }
            else { Remove-ItemProperty -LiteralPath $k.PSPath -Name LowerFilters }
            Say "  Filter removed from $($k.PSChildName)" Green
        }
    }
    if (Get-Item "HKLM:\SYSTEM\CurrentControlSet\Services\$Service" -ErrorAction SilentlyContinue) { & sc.exe delete $Service | Out-Null; Say '  Service removed' Green }
    if (Test-Path $Target) {
        try { Remove-Item -LiteralPath $Target -Force; Say '  Driver file removed' Green }
        catch { Say '  The driver file is in use; it does nothing anymore and can stay.' Yellow }
    }
    Remove-Item -LiteralPath $Backup -ErrorAction SilentlyContinue
    Say 'Done. Restart the PC to finish.' Green
    Finish 0
}

# ---------------- repair (run by the scheduled task, as SYSTEM, without questions) ----------------
if ($Mode -eq 'repair') {
    if (-not (Test-Path $Target) -or (Get-FileHash -LiteralPath $Target -Algorithm SHA256).Hash -ne $Sha256) { Say 'driver missing'; Finish 1 }
    foreach ($m in (Mice)) {
        $cur = @(Filters $m.InstanceId | Where-Object { $_ })
        if ($cur -contains $Service) { continue }
        New-ItemProperty -LiteralPath "HKLM:\SYSTEM\CurrentControlSet\Enum\$($m.InstanceId)" -Name LowerFilters -Value ([string[]](@($Service) + $cur)) -PropertyType MultiString -Force | Out-Null
        Say "filter added: $($m.InstanceId)"
        if ($m.Status -eq 'OK') {
            # restart the mouse so the filter loads now, without restarting Windows
            & pnputil.exe /restart-device "$($m.InstanceId)" | Out-Null
            if ($LASTEXITCODE -ne 0) { try { Disable-PnpDevice -InstanceId $m.InstanceId -Confirm:$false; Start-Sleep 2; Enable-PnpDevice -InstanceId $m.InstanceId -Confirm:$false } catch { Say "restart failed: $($_.Exception.Message)" } }
            Say 'mouse restarted'
        }
    }
    Finish 0
}

function Install-RepairTask {
    New-Item -ItemType Directory -Force -Path $Safe | Out-Null
    Copy-Item -LiteralPath $PSCommandPath -Destination (Join-Path $Safe 'driver.ps1') -Force
    & icacls.exe $Safe /inheritance:r /grant:r '*S-1-5-18:(OI)(CI)F' '*S-1-5-32-544:(OI)(CI)F' '*S-1-5-32-545:(OI)(CI)RX' | Out-Null
    $act = New-ScheduledTaskAction -Execute 'powershell.exe' -Argument "-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File `"$Safe\driver.ps1`" repair"
    $set = New-ScheduledTaskSettingsSet -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries -ExecutionTimeLimit (New-TimeSpan -Minutes 2) -MultipleInstances IgnoreNew
    Register-ScheduledTask -TaskName $TaskName -Action $act -Settings $set -Principal (New-ScheduledTaskPrincipal -UserId 'S-1-5-18' -RunLevel Highest) -Force | Out-Null
    # Signed-in users may start (not change) the task, so MagicBridge can run it after a re-pair.
    $s = New-Object -ComObject Schedule.Service; $s.Connect()
    $s.GetFolder('\').GetTask($TaskName).SetSecurityDescriptor('D:(A;;FA;;;SY)(A;;FA;;;BA)(A;;GRGX;;;AU)', 0)
    $oldBackup = Join-Path $env:ProgramData 'KeyBridge\lowerfilters-backup.txt'
    if ((Test-Path -LiteralPath $oldBackup) -and -not (Test-Path -LiteralPath $Backup)) { Copy-Item -LiteralPath $oldBackup -Destination $Backup }
    Remove-Old
    Say '  Automatic scroll repair set up' Green
}

Say 'Magic Mouse scroll driver' Cyan
if ($env:PROCESSOR_ARCHITECTURE -ne 'AMD64') { Say 'This driver only works on Intel/AMD 64-bit Windows. Nothing was changed.' Yellow; Finish 1 }

$mice = @(Mice)
$installed = (Test-Path "HKLM:\SYSTEM\CurrentControlSet\Services\$Service") -and (Test-Path $Target) -and ((Get-FileHash -LiteralPath $Target -Algorithm SHA256).Hash -eq $Sha256)
if (-not $mice.Count -and $installed) {
    # an update while the mouse is on the Mac: just refresh the automatic repair
    try { Install-RepairTask } catch { Say "  Automatic scroll repair could not be updated: $($_.Exception.Message)" Yellow }
    Say 'Driver is installed (the mouse is not on this PC right now).' Green
    Finish 0 -Quick
}
if (-not $mice.Count) { Say 'No Magic Mouse found. Make sure it is connected (the pointer moves), then run Install.cmd again.' Yellow; ShowApple; Say 'If the mouse is connected, take a photo of this window for Claude.' Yellow; Finish 1 }
foreach ($m in $mice) { Say "  Found: $($m.FriendlyName)  ($($m.Status))" }

$changed = $false
$already = (Test-Path $Target) -and ((Get-FileHash -LiteralPath $Target -Algorithm SHA256).Hash -eq $Sha256)
if ((Test-Path $Target) -and -not $already) { Say 'A different applewirelessmouse driver is already installed. Nothing was changed; ask Claude.' Yellow; Finish 1 }

$needs = -not $already -or @($mice | Where-Object { (@(Filters $_.InstanceId) -notcontains $Service) }).Count -gt 0
if ($needs) {
Say 'Creating a restore point...'
$rp = $true
try { Checkpoint-Computer -Description 'Before MagicBridge mouse driver' -RestorePointType MODIFY_SETTINGS -WarningAction SilentlyContinue }
catch { $rp = $false; Say "  Couldn't create a restore point: $($_.Exception.Message)" Yellow }
if ($rp) { Say '  OK' Green }
elseif (-not (Ask 'Continue without a restore point? Uninstall.cmd can still remove the driver')) { Say 'Nothing was changed.'; Finish 1 }
}

if (-not $already) {
    Say 'Downloading Apple''s driver...'
    $tmp = Join-Path $env:TEMP 'applewirelessmouse.sys'
    try {
        [Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
        Invoke-WebRequest -UseBasicParsing -Uri $Url -OutFile $tmp
    } catch { Say "  Download failed: $($_.Exception.Message). Check the internet connection and try again." Yellow; Finish 1 }
    if ((Get-FileHash -LiteralPath $tmp -Algorithm SHA256).Hash -ne $Sha256) {
        Remove-Item -LiteralPath $tmp -Force; Say '  The file is not the expected one. Stopped for safety; nothing was changed.' Red; Finish 1
    }
    $sig = Get-AuthenticodeSignature -LiteralPath $tmp
    if ($sig.Status -in 'HashMismatch', 'NotSigned', 'Incompatible') { Remove-Item -LiteralPath $tmp -Force; Say "  Signature problem ($($sig.Status)). Stopped; nothing was changed." Red; Finish 1 }
    Say "  Verified. Signature: $($sig.Status), $($sig.SignerCertificate.Subject)" Green
    Copy-Item -LiteralPath $tmp -Destination $Target -Force
    $changed = $true
    Remove-Item -LiteralPath $tmp -Force
}

$reg = "HKLM:\SYSTEM\CurrentControlSet\Services\$Service"
if (-not (Test-Path $reg)) { New-Item -Path $reg -Force | Out-Null }
Set-ItemProperty $reg -Name Type -Value 1 -Type DWord
Set-ItemProperty $reg -Name Start -Value 1 -Type DWord
Set-ItemProperty $reg -Name ErrorControl -Value 1 -Type DWord
Set-ItemProperty $reg -Name ImagePath -Value '\SystemRoot\System32\drivers\applewirelessmouse.sys' -Type ExpandString
Set-ItemProperty $reg -Name DisplayName -Value 'Apple Magic Mouse scrolling (MagicBridge)' -Type String
Say '  Driver registered' Green

foreach ($m in $mice) {
    $cur = @(Filters $m.InstanceId | Where-Object { $_ })
    if ($cur -contains $Service) { Say "  Already set up: $($m.FriendlyName)" Green; continue }
    Add-Content -LiteralPath $Backup -Value ("{0}`t{1}" -f $m.InstanceId, ($cur -join ','))
    $new = [string[]](@($Service) + $cur)
    try {
        New-ItemProperty -LiteralPath "HKLM:\SYSTEM\CurrentControlSet\Enum\$($m.InstanceId)" -Name LowerFilters -Value $new -PropertyType MultiString -Force | Out-Null
        Say "  Scrolling enabled for: $($m.FriendlyName)" Green
        $changed = $true
    } catch { Say "  Couldn't set up $($m.FriendlyName): $($_.Exception.Message)" Red; Say '  Run Uninstall.cmd, then ask Claude.' Yellow; Finish 1 }
}

try { Install-RepairTask } catch { Say "  Automatic scroll repair could not be set up: $($_.Exception.Message)" Yellow }
if (-not $changed) { Say ''; Say 'Everything is up to date. No restart needed.' Green; Finish 0 -Quick }
Say ''
Say 'Installed. A restart is needed (a restart always starts Windows completely fresh).' Green
Say 'If scrolling does not work afterwards, switch the mouse off and on once.'
if (Ask 'Restart now') { try { Stop-Transcript | Out-Null } catch {}; Restart-Computer -Force; exit 0 }
Say 'Restart later via Start > Power > Restart (not Shut down).'
Finish 0
