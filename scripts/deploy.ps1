# WinkyIME - one-click deploy to the installed app + user data directories
# Usage: powershell.exe -NoProfile -ExecutionPolicy Bypass -File scripts\deploy.ps1
param(
    [string]$UserDir = (Join-Path $env:APPDATA 'WinkyIME'),
    [string]$WeaselRoot = 'C:\Program Files\WinkyIME',
    [string]$BackupDir = (Join-Path $env:LOCALAPPDATA 'WinkyIME\backup'),
    [switch]$RebrandBinaries,
    [switch]$RefreshShell
)

$ErrorActionPreference = 'Stop'
$Repo = Split-Path -Parent (Split-Path -Parent $MyInvocation.MyCommand.Path)
$Deployer = Join-Path $WeaselRoot 'WeaselDeployer.exe'
$Server = Join-Path $WeaselRoot 'WeaselServer.exe'

if (-not (Test-Path $Deployer)) { throw "WeaselDeployer not found: $Deployer" }
if (-not (Test-Path $UserDir)) { New-Item -ItemType Directory -Path $UserDir -Force | Out-Null }

# Keep the product's own registry namespace pointed at the active user folder.
$RegKey = 'HKCU:\Software\WinkyIME'
New-Item -Path $RegKey -Force | Out-Null
Set-ItemProperty -Path $RegKey -Name 'RimeUserDir' -Value $UserDir

# Stop server before replacing files
Get-Process WeaselServer, WeaselDeployer -ErrorAction SilentlyContinue |
    Stop-Process -Force -ErrorAction SilentlyContinue
Start-Sleep -Milliseconds 500

# Sync config and status icons
Copy-Item (Join-Path $Repo 'config\*.yaml') $UserDir -Force
$IconDir = Join-Path $UserDir 'icons'
if (-not (Test-Path $IconDir)) { New-Item -ItemType Directory -Path $IconDir -Force | Out-Null }
# Remove old icon names so Windows cannot serve a stale cached bitmap
$oldIcons = @(Get-ChildItem $IconDir -Filter '*.ico' -File |
    Where-Object { $_.Name -notlike 'winky-*' })
if ($oldIcons.Count -gt 0) { $oldIcons | Remove-Item -Force }
Copy-Item (Join-Path $Repo 'icons\*.ico') $IconDir -Force

# Optional: replace upstream 小狼毫 strings and embedded icons inside binaries.
# Always rebuild from the pristine originals: running UpdateResource twice on
# the same icon resources makes WeaselServer.exe crash with 0xC0000005.
if ($RebrandBinaries) {
    $OriginalDir = Join-Path $BackupDir 'original'
    if (Test-Path $OriginalDir) {
        $Stage = Join-Path $BackupDir 'stage'
        if (Test-Path $Stage) { Remove-Item $Stage -Recurse -Force }
        New-Item -ItemType Directory -Path $Stage -Force | Out-Null
        Get-ChildItem -Path $OriginalDir -File |
            Where-Object { $_.Extension -in '.exe', '.dll' } |
            Copy-Item -Destination $Stage -Force
        # Order matters: UpdateResource shifts .rsrc and everything after it.
        # Embed icons first, then rebrand (its final step appends the .winky
        # literal section). Any UpdateResource after .winky is written would
        # move .winky and leave stale RIP-relative pointers -> 0xC0000005.
        python (Join-Path $Repo 'scripts\embed-icons.py') --root $Stage
        if ($LASTEXITCODE -ne 0) { throw "Embedding icons failed ($LASTEXITCODE)" }
        python (Join-Path $Repo 'scripts\rebrand-binaries.py') --root $Stage
        if ($LASTEXITCODE -ne 0) { throw "Binary rebrand failed ($LASTEXITCODE)" }
        Copy-Item (Join-Path $Stage '*.exe') $WeaselRoot -Force
        Copy-Item (Join-Path $Stage '*.dll') $WeaselRoot -Force
    } else {
        Write-Warning "Original binaries not found at $OriginalDir; patching in place."
        python (Join-Path $Repo 'scripts\embed-icons.py') --root $WeaselRoot
        if ($LASTEXITCODE -ne 0) { throw "Embedding icons failed ($LASTEXITCODE)" }
        python (Join-Path $Repo 'scripts\rebrand-binaries.py') --root $WeaselRoot
        if ($LASTEXITCODE -ne 0) { throw "Binary rebrand failed ($LASTEXITCODE)" }
    }
}

# Disable the engine's own tray icon and TSF language-bar tray button (both
# carry the legacy Weasel menu). WinkyIME.exe --tray owns the notification
# area icon and its 设置中心 / 重新部署 / 退出 menu. Idempotent for both fresh
# originals and already-patched binaries; fails on an unknown engine build.
python (Join-Path $Repo 'scripts\patch-tray.py') --root $WeaselRoot
if ($LASTEXITCODE -ne 0) { throw "Tray patch failed ($LASTEXITCODE)" }

# The OS loads weasel.dll from System32/SysWOW64, not from the install
# directory: without these copies the taskbar keeps the original icons and
# hover text keeps the old brand. Back up originals once, then rename-swap
# (loaded DLLs allow rename but not overwrite).
$OriginalDir = Join-Path $BackupDir 'original'
$SystemTargets = @(
    @{ Src = 'weaselx64.dll'; Dst = (Join-Path $env:WINDIR 'System32\weasel.dll'); Backup = 'system32' },
    @{ Src = 'weasel.dll';    Dst = (Join-Path $env:WINDIR 'SysWOW64\weasel.dll'); Backup = 'syswow64' }
)
$BackupRoot = $OriginalDir
foreach ($t in $SystemTargets) {
    $src = Join-Path $WeaselRoot $t.Src
    if (-not (Test-Path $src)) { continue }
    $newHash = (Get-FileHash $src -Algorithm SHA256).Hash
    if ((Test-Path $t.Dst) -and ((Get-FileHash $t.Dst -Algorithm SHA256).Hash -eq $newHash)) {
        Write-Output "system DLL up to date: $($t.Dst)"
        continue
    }
    $bakDir = Join-Path $BackupRoot $t.Backup
    $bak = Join-Path $bakDir 'weasel.dll'
    if ((Test-Path $t.Dst) -and -not (Test-Path $bak)) {
        New-Item -ItemType Directory -Path $bakDir -Force | Out-Null
        Copy-Item $t.Dst $bak -Force
    }
    # Loaded DLLs can be renamed but not deleted; give each swap a unique
    # name so a leftover .winky-old file can never block the next deploy.
    $old = "$($t.Dst).winky-old-" + [Guid]::NewGuid().ToString('N').Substring(0, 8)
    if (Test-Path $t.Dst) {
        Move-Item -Path $t.Dst -Destination $old -Force
    }
    Copy-Item -Path $src -Destination $t.Dst -Force
    Write-Output "system DLL replaced: $($t.Dst)"
}

# Compile schema and restart server
& $Deployer /deploy
if ($LASTEXITCODE -ne 0) { throw "Rime deploy failed ($LASTEXITCODE)" }
Start-Process -FilePath $Server

# Windows caches language-bar icons in explorer.exe; restart it when requested
if ($RefreshShell) {
    Get-Process explorer -ErrorAction SilentlyContinue | Stop-Process -Force
    Start-Sleep -Milliseconds 800
    if (-not (Get-Process explorer -ErrorAction SilentlyContinue)) {
        Start-Process explorer.exe
    }
}

Write-Output "WinkyIME deployed to $UserDir"
