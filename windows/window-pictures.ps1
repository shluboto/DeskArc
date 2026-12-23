# Shows the app's windows and menu light, dark and in high contrast, at 100 % and 150 %, and
# takes pictures: GitHub's Windows has a small screen without scaling. Also checks the keyboard
# in Settings. $setup: path of MagicBridge-Setup.exe, which carries the app.
param($setup)
$ErrorActionPreference = 'Stop'
$folder = New-Item -ItemType Directory -Force screenshots
Add-Type -AssemblyName System.Windows.Forms, System.Drawing
$app = Join-Path $env:TEMP 'MagicBridge-pictures.exe'
$carrier = [Reflection.Assembly]::LoadFrom((Resolve-Path $setup).Path)
$resource = $carrier.GetManifestResourceStream('MagicBridge.exe')
$file = [IO.File]::Create($app)
$resource.CopyTo($file)
$file.Close()
$assembly = [Reflection.Assembly]::LoadFrom($app)
$theme = $assembly.GetType('MagicBridge.Theme')
$any = [Reflection.BindingFlags]'Static, Instance, Public, NonPublic'
$themes = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize'
[System.Windows.Forms.Application]::EnableVisualStyles()

# PowerShell wraps some values, which .NET then doesn't recognise.
function New-Window($type, $arguments) {
    $values = New-Object object[] $arguments.Count
    for ($i = 0; $i -lt $values.Count; $i++) {
        $values[$i] = $arguments[$i].PSObject.BaseObject
    }

    $assembly.GetType("MagicBridge.$type").GetConstructors()[0].Invoke($values)
}

function Show-For($milliseconds) {
    $until = (Get-Date).AddMilliseconds($milliseconds)
    while ((Get-Date) -lt $until) {
        [System.Windows.Forms.Application]::DoEvents()
        Start-Sleep -Milliseconds 20
    }
}

function Picture($name) {
    $area = [System.Windows.Forms.Screen]::PrimaryScreen.Bounds
    $bitmap = New-Object System.Drawing.Bitmap $area.Width, $area.Height
    $graphics = [System.Drawing.Graphics]::FromImage($bitmap)
    $graphics.CopyFromScreen($area.Location, [System.Drawing.Point]::Empty, $area.Size)
    $bitmap.Save("$folder\$name.png")
    $graphics.Dispose()
    $bitmap.Dispose()
}

function New-Settings {
    $nothing = [Action]{ }
    New-Window SettingsWindow @(
        (New-Object MagicBridge.Settings),
        $nothing,
        [Action[]]@($nothing, $nothing, $nothing, $nothing, $nothing, $nothing),
        [Func[bool]]{ $true },
        [Action[bool]]{ param($on) $script:switched = $on },
        'F16',
        [Func[MagicBridge.Hotkey, string]]{ param($key) $script:chosen = "$key"; $null },
        [Action[bool]]{ })
}

function Press($keys) {
    [System.Windows.Forms.SendKeys]::SendWait($keys)
    Show-For 200
}

# Only a choice from the opened list may change the switch key.
function Try-SwitchKey($settings) {
    $box = @(All-Controls $settings |
        Where-Object { $_ -is [System.Windows.Forms.ComboBox] })[0]
    [void]$box.Focus()
    $script:chosen = $null
    foreach ($keys in '{DOWN}', 'f', '{END}') { Press $keys }
    if ($script:chosen -or $box.Text -ne 'F16') { throw 'a closed dropdown changed the key' }

    foreach ($keys in ' ', '{DOWN}', '{ESC}') { Press $keys }
    if ($script:chosen -or $box.Text -ne 'F16') { throw 'Esc did not keep the key' }

    foreach ($keys in ' ', '{DOWN}') { Press $keys }
    if ($script:chosen) { throw 'the key changed before it was chosen' }

    Press '{ENTER}'
    if ($script:chosen -ne 'F17') { throw "Enter chose '$script:chosen', not F17" }

    'ok    the switch key only changes from the opened list'
}

function All-Controls($parent) {
    foreach ($control in $parent.Controls) {
        $control
        All-Controls $control
    }
}

Add-Type @'
using System;
using System.Runtime.InteropServices;
public static class HighContrast
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct Setting { public int Size; public int Flags; public string Scheme; }
    [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "SystemParametersInfoW")]
    static extern bool Change(int action, int size, ref Setting setting, int notify);
    public static bool TurnOn()
    {
        Setting setting = new Setting { Flags = 1, Scheme = "High Contrast Black" };
        setting.Size = Marshal.SizeOf(setting);
        return Change(0x43, setting.Size, ref setting, 2); // SPI_SETHIGHCONTRAST
    }
}
'@

# The menu's look; its entries are the app's.
function New-Menu {
    $menu = New-Object System.Windows.Forms.ContextMenuStrip
    [void]$menu.Items.Add('MagicBridge: on, Mac connected')
    $menu.Items[0].Enabled = $false
    [void]$menu.Items.Add('-')
    [void]$menu.Items.Add('Move to Mac')
    $menu.Items[2].ShortcutKeyDisplayString = 'F16'
    [void]$menu.Items.Add('Mac keys and scrolling')
    $menu.Items[3].Checked = $true
    if ($theme.GetField('Dark').GetValue($null) -or
        $theme.GetField('Contrast').GetValue($null)) {
        $menu.Renderer = $assembly.GetType('MagicBridge.ThemeMenu').GetConstructors()[0].
            Invoke($null)
    }

    $menu
}

foreach ($look in 'light', 'dark', 'contrast') {
    Set-ItemProperty $themes AppsUseLightTheme ([int]($look -eq 'light')) -Type DWord
    if ($look -eq 'contrast') {
        if (-not [HighContrast]::TurnOn()) { throw 'no high contrast' }
        Show-For 4000
    }

    foreach ($percent in 100, 150) {
        [void]$theme.GetMethod('Read').Invoke($null, $null)
        $theme.GetField('Scale').SetValue($null, [single]($percent / 100))
        $name = "$look-$percent"

        $settings = New-Settings
        $settings.ShowState('Connected', @('Keyboard: on this PC', 'Mouse: on the Mac'))
        $settings.Show()
        $settings.Activate()
        Show-For 500
        Try-SwitchKey $settings
        $menu = New-Menu
        $menu.Show(20, 300)
        Show-For 300
        Picture "settings-$name"
        $menu.Close()
        $boxes = @(All-Controls $settings | Where-Object { $_.GetType().Name -eq 'SwitchBox' })
        $reverse = $boxes | Where-Object { $_.AccessibleName -eq 'Reverse scroll direction' }
        [void]$reverse.Focus()
        [System.Windows.Forms.SendKeys]::SendWait('{TAB}')
        Show-For 200
        $script:switched = $null
        [System.Windows.Forms.SendKeys]::SendWait(' ')
        Show-For 500
        Picture "settings-end-$name"
        if ($script:switched -ne $false) { throw 'Tab and Space do not work the switch' }
        $settings.Close()

        $connect = New-Window ConnectWindow @([Action[string, byte[]]]{ })
        $connect.Show()
        Show-For 300
        Picture "connect-$name"
        [void]$connect.GetType().GetMethod('ShowCode', $any).Invoke($connect, @('123 456'))
        Show-For 300
        Picture "connect-code-$name"
        $connect.Close()

        [void]$assembly.GetType('MagicBridge.TrayApp').GetMethod('ShowReportWindow', $any).
            Invoke($null, @("A report`n" * 60))
        Show-For 300
        Picture "report-$name"
        foreach ($window in @([System.Windows.Forms.Application]::OpenForms)) {
            $window.Close()
        }
    }
}
