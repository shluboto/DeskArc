# KeyBridge: prepares an install - unblocks the downloaded files and ends leftover KeyBridge connections.
param([string]$Folder)
try { Get-ChildItem -LiteralPath $Folder -Recurse -File | Unblock-File } catch {}
try {
    Get-CimInstance Win32_Process -Filter "Name='ssh.exe'" |
        Where-Object { $_.CommandLine -like '*id_keybridge*' } |
        ForEach-Object { Stop-Process -Id $_.ProcessId -Force -ErrorAction SilentlyContinue }
} catch {}
